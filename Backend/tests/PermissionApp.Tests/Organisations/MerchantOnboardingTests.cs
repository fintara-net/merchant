using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Application.Features.Transactions;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace PermissionApp.Tests.Organisations;

public sealed class MerchantOnboardingTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly StubTransactions _transactions = new();
    private readonly MerchantOnboardingService _service;
    private readonly Guid _actor;
    private readonly MemoryFileStorage _files = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public MerchantOnboardingTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        _db.Tenants.Add(Tenant.CreateMerchant("Himal Traders", "MER-001", "123456789", "9800000000", "owner@himal.test"));
        var superAdmin = new User("root", "root@example.test", "hash", "Test", "User", "9800000001", UserType.SuperAdmin, null);
        _db.Users.Add(superAdmin);
        _db.SaveChanges();
        _actor = superAdmin.Id;

        var tenants = new EfTenantRepository(_db);
        _service = new MerchantOnboardingService(
            tenants, new EfMerchantOnboardingStore(_db), _transactions, new EfAuditLog(_db),
            new EfUserRepository(_db), new MerchantScope(tenants), _files, TimeProvider.System,
            NullLogger<MerchantOnboardingService>.Instance);
    }

    // ── Sample input ───────────────────────────────────────────

    private static MerchantCompanyRequest Company(string code = "MER-002", string pan = "987654321") =>
        new("Everest Mart Pvt Ltd", code, pan, "REG-2071/72", new DateOnly(2015, 4, 14), "9800000002", " Accounts@Everest.test ");

    /// <summary>Shareholders keeping the saved papers (for the validator, and for saves after the first)</summary>
    private static ShareholdersRequest Shareholders(params decimal[] shares) => new(
        shares.Select((s, i) => new ShareholderInput($"Owner {i + 1}", s, "9800000010", $"owner{i}@everest.test")).ToList(),
        OnboardingFiles.Keep, OnboardingFiles.Keep);

    /// <summary>Shareholders with both papers freshly uploaded</summary>
    private async Task<ShareholdersRequest> ShareholdersWithFilesAsync(Guid id, params decimal[] shares) => Shareholders(shares) with
    {
        RegistrationCertificate = await _service.UploadAsync(_actor, id, "registration", "registration.pdf"),
        PanVatCertificate = await _service.UploadAsync(_actor, id, "pan-vat", "pan.pdf")
    };

    private static ContactInput Person(string name) => new(name, "9800000020", $"{name.ToLowerInvariant()}@everest.test");

    private static ContactsRequest Contacts() => new(Person("Sita"), Person("Ram"), Person("Gita"));

    private static OutletsRequest Outlets(params BranchInput[] branches) => new(branches);

    private static BranchInput Branch(string name, params OutletInput[] outlets) => new(null, name, "01-4412345", outlets);

    private static OutletInput Outlet(string name, params string[] tids) => new(null, name, "9800000030", tids);

    private static AccountInput Account(Guid? outletId = null, DocumentInput? cheque = null) =>
        new(outletId, "Nabil Bank", "Everest Mart Pvt Ltd", "0123456789012", "Kathmandu", cheque ?? OnboardingFiles.Keep);

    /// <summary>An account with a freshly uploaded cheque copy</summary>
    private async Task<AccountInput> AccountWithChequeAsync(Guid id, Guid? outletId = null) =>
        Account(outletId, await _service.UploadAsync(_actor, id, "cheque", "cheque.pdf"));

    private async Task<Guid> StartAsync() => (await _service.StartAsync(_actor, Company(), Token)).Id;

    // ── Step 1 ─────────────────────────────────────────────────

    [Fact]
    public async Task Starting_onboarding_saves_the_company_as_an_inactive_draft()
    {
        var started = await _service.StartAsync(_actor, Company(), Token);

        Assert.Equal("draft", started.Status);
        Assert.Equal(["company"], started.CompletedSteps);
        Assert.Equal("accounts@everest.test", started.Company.Email);

        var saved = await _db.Tenants.SingleAsync(t => t.Id == started.Id, Token);
        Assert.Equal(MerchantOnboardingStatus.Draft, saved.OnboardingStatus);
        Assert.NotEqual(TenantStatus.Active, saved.Status);
    }

    [Fact]
    public async Task Merchant_code_and_PAN_must_be_unique()
    {
        var error = await Assert.ThrowsAsync<ConflictException>(() =>
            _service.StartAsync(_actor, Company(code: "MER-001", pan: "123456789"), Token));

        Assert.Contains("merchantCode", error.FieldErrors.Keys);
        Assert.Contains("panNumber", error.FieldErrors.Keys);
    }

    [Fact]
    public async Task The_merchant_code_cannot_change_once_transactions_use_it()
    {
        var id = await StartAsync();
        _transactions.ActiveCodes.Add("MER-002");

        var error = await Assert.ThrowsAsync<ConflictException>(() =>
            _service.SaveCompanyAsync(_actor, id, Company(code: "MER-003"), Token));
        Assert.Contains("merchantCode", error.FieldErrors.Keys);
    }

    // ── Steps 2 to 6 ───────────────────────────────────────────

    [Fact]
    public async Task Shareholders_and_documents_are_saved_and_replaced_on_each_save()
    {
        var id = await StartAsync();

        await _service.SaveShareholdersAsync(_actor, id, await ShareholdersWithFilesAsync(id, 60, 40), Token);
        var saved = await _service.SaveShareholdersAsync(_actor, id, Shareholders(100), Token);

        Assert.Single(saved.Shareholders.Shareholders);
        Assert.Equal("registration.pdf", saved.Shareholders.RegistrationCertificate!.FileName);
        Assert.Contains("shareholders", saved.CompletedSteps);
        Assert.Equal(1, await _db.MerchantShareholders.CountAsync(Token));
        Assert.Equal(2, await _db.MerchantDocuments.CountAsync(Token));
    }

    [Fact]
    public async Task Contacts_are_saved_once_per_role()
    {
        var id = await StartAsync();

        await _service.SaveContactsAsync(_actor, id, Contacts(), Token);
        var saved = await _service.SaveContactsAsync(_actor, id, Contacts() with { Finance = Person("Hari") }, Token);

        Assert.Equal("Hari", saved.Contacts.Finance!.Name);
        Assert.Contains("contacts", saved.CompletedSteps);
        Assert.Equal(3, await _db.MerchantContacts.CountAsync(Token));
    }

    [Fact]
    public async Task Branches_outlets_and_terminals_are_saved_in_order()
    {
        var id = await StartAsync();

        var saved = await _service.SaveOutletsAsync(_actor, id, Outlets(
            Branch("Kathmandu", Outlet("New Road", "TID-01", "TID-02"), Outlet("Thamel")),
            Branch("Pokhara", Outlet("Lakeside", "TID-03"))), Token);

        Assert.Equal(["Kathmandu", "Pokhara"], saved.Branches.Select(b => b.Name));
        Assert.Equal(["New Road", "Thamel"], saved.Branches[0].Outlets.Select(o => o.Name));
        Assert.Equal(["TID-01", "TID-02"], saved.Branches[0].Outlets[0].Terminals);
        Assert.Contains("outlets", saved.CompletedSteps);

        var outlets = await _db.Branches.Where(b => b.TenantId == id && b.ParentBranchId != null).CountAsync(Token);
        Assert.Equal(3, outlets);
    }

    [Fact]
    public async Task Saving_outlets_again_keeps_existing_ones_and_their_accounts()
    {
        var id = await StartAsync();
        var first = await _service.SaveOutletsAsync(_actor, id, Outlets(
            Branch("Kathmandu", Outlet("New Road", "TID-01"), Outlet("Thamel"))), Token);
        var branch = first.Branches[0];
        var newRoad = branch.Outlets[0];
        var thamel = branch.Outlets[1];
        await _service.SaveSettlementAsync(_actor, id,
            new SettlementRequest(await AccountWithChequeAsync(id), [await AccountWithChequeAsync(id, newRoad.Id), await AccountWithChequeAsync(id, thamel.Id)]), Token);

        // Rename New Road and move its TID, drop Thamel
        var second = await _service.SaveOutletsAsync(_actor, id, Outlets(
            new BranchInput(branch.Id, "Kathmandu", "01-4412345",
                [new OutletInput(newRoad.Id, "New Road Plaza", "9800000030", ["TID-01", "TID-09"])])), Token);

        var kept = second.Branches.Single().Outlets.Single();
        Assert.Equal((newRoad.Id, "New Road Plaza"), (kept.Id, kept.Name));
        Assert.Equal(["TID-01", "TID-09"], kept.Terminals);
        // New Road's account stays; Thamel's went with Thamel
        Assert.Equal([newRoad.Id], second.Settlement.OutletAccounts.Select(a => a.OutletId!.Value));
    }

    [Fact]
    public async Task A_terminal_cannot_belong_to_two_merchants()
    {
        var first = await StartAsync();
        await _service.SaveOutletsAsync(_actor, first, Outlets(Branch("Kathmandu", Outlet("New Road", "TID-01"))), Token);
        var second = (await _service.StartAsync(_actor, Company(code: "MER-003", pan: "555666777"), Token)).Id;

        var error = await Assert.ThrowsAsync<ConflictException>(() => _service.SaveOutletsAsync(
            _actor, second, Outlets(Branch("Pokhara", Outlet("Lakeside", "TID-01"))), Token));
        Assert.Contains("TID-01", error.FieldErrors["branches"]);
    }

    [Fact]
    public async Task Outlet_accounts_must_use_the_merchants_own_outlets()
    {
        var id = await StartAsync();

        var error = await Assert.ThrowsAsync<ConflictException>(() => _service.SaveSettlementAsync(
            _actor, id, new SettlementRequest(Account(), [Account(Guid.NewGuid())]), Token));
        Assert.Contains("outletAccounts", error.FieldErrors.Keys);
    }

    // ── Submit and approve ─────────────────────────────────────

    [Fact]
    public async Task Submitting_needs_every_step_then_approval_activates_the_merchant()
    {
        var id = await StartAsync();
        var early = await Assert.ThrowsAsync<ConflictException>(() => _service.SubmitAsync(_actor, id, Token));
        Assert.Contains("shareholders", early.Message);

        await _service.SaveShareholdersAsync(_actor, id, await ShareholdersWithFilesAsync(id, 100), Token);
        await _service.SaveContactsAsync(_actor, id, Contacts(), Token);
        await _service.SaveOutletsAsync(_actor, id, Outlets(Branch("Kathmandu", Outlet("New Road"))), Token);
        await _service.SaveBusinessAsync(_actor, id, new BusinessRequest("private-limited", "retail"), Token);
        await _service.SaveSettlementAsync(_actor, id, new SettlementRequest(await AccountWithChequeAsync(id), []), Token);

        var submitted = await _service.SubmitAsync(_actor, id, Token);
        Assert.Equal("submitted", submitted.Status);
        Assert.Equal(OnboardingSteps.Required, submitted.CompletedSteps);

        var approved = await _service.ApproveAsync(_actor, id, Token);
        Assert.Equal("active", approved.Status);
        Assert.Equal(TenantStatus.Active, (await _db.Tenants.SingleAsync(t => t.Id == id, Token)).Status);

        // Details stay editable after approval (Edit details opens them), and it stays active
        var edited = await _service.SaveBusinessAsync(_actor, id, new BusinessRequest("partnership", "retail"), Token);
        Assert.Equal(("partnership", "active"), (edited.Business!.BusinessType, edited.Status));
    }

    [Fact]
    public async Task Only_a_submitted_merchant_can_be_approved()
    {
        var id = await StartAsync();

        await Assert.ThrowsAsync<ConflictException>(() => _service.ApproveAsync(_actor, id, Token));
    }

    [Fact]
    public async Task Merchants_added_the_old_way_are_already_onboarded()
    {
        var existing = await _db.Tenants.SingleAsync(t => t.Code == "MER-001", Token);

        Assert.Equal("active", (await _service.GetAsync(_actor, existing.Id, Token)).Status);
    }

    [Fact]
    public async Task Banks_are_not_merchants()
    {
        var bank = Tenant.CreateBank("Test Bank", "TESTNPKA");
        _db.Tenants.Add(bank);
        await _db.SaveChangesAsync(Token);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.GetAsync(_actor, bank.Id, Token));
    }

    // ── Validation ─────────────────────────────────────────────

    [Theory]
    [InlineData("REG-2071/72", "2015-04-14", true)]
    [InlineData("", "2015-04-14", false)]
    [InlineData("REG#1", "2015-04-14", false)]
    [InlineData("REG-1", null, false)]
    [InlineData("REG-1", "1899-12-31", false)]
    [InlineData("REG-1", "2999-01-01", false)]
    public void Registration_number_and_date_are_checked(string number, string? date, bool valid)
    {
        var request = Company() with
        {
            RegistrationNumber = number,
            RegistrationDate = date is null ? null : DateOnly.Parse(date),
            Email = "accounts@everest.test"
        };

        Assert.Equal(valid, new MerchantCompanyRequestValidator().Validate(request).IsValid);
    }

    [Fact]
    public void Shares_must_add_up_to_100_and_document_slots_are_required()
    {
        var validator = new ShareholdersRequestValidator();

        Assert.True(validator.Validate(Shareholders(33.34m, 33.33m, 33.33m)).IsValid);
        Assert.Contains(validator.Validate(Shareholders(60, 30)).Errors, e => e.PropertyName == "Shareholders");
        Assert.Contains(validator.Validate(Shareholders(100) with { PanVatCertificate = null }).Errors,
            e => e.PropertyName == "PanVatCertificate");
        Assert.Contains(validator.Validate(Shareholders(100) with { RegistrationCertificate = null }).Errors,
            e => e.PropertyName == "RegistrationCertificate");
    }

    [Fact]
    public void A_terminal_entered_twice_is_caught_before_saving()
    {
        var result = new OutletsRequestValidator().Validate(Outlets(
            Branch("Kathmandu", Outlet("New Road", "TID-01")), Branch("Pokhara", Outlet("Lakeside", "TID-01"))));

        Assert.Contains(result.Errors, e => e.PropertyName == "Branches" && e.ErrorMessage.Contains("TID-01"));
    }

    [Fact]
    public void Business_choices_come_from_the_fixed_lists()
    {
        var validator = new BusinessRequestValidator();

        Assert.True(validator.Validate(new BusinessRequest("private-limited", "retail")).IsValid);
        Assert.False(validator.Validate(new BusinessRequest("pirate-limited", "retail")).IsValid);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private sealed class StubTransactions : ITransactionSource
    {
        public HashSet<string> ActiveCodes { get; } = [];

        public Task<TransactionRecordPage> SearchAsync(TransactionSearch search, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TransactionRecordPage([], 0));

        public Task<SettlementRecordPage> SearchSettlementsAsync(SettlementSearch search, CancellationToken cancellationToken = default) =>
            Task.FromResult(new SettlementRecordPage([], 0));

        public Task<OverviewSummary> SummariseAsync(TransactionSearch search, string bucket, CancellationToken cancellationToken = default) =>
            Task.FromResult(new OverviewSummary([], [], [], []));

        public Task<bool> HasMerchantActivityAsync(string merchantCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(ActiveCodes.Contains(merchantCode));
    }
}
