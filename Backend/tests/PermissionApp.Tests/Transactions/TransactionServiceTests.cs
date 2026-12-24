using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Application.Features.Organisations.Places;
using PermissionApp.Application.Features.Transactions;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Transactions;

public sealed class TransactionServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly FakeTransactionSource _source = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 18, 20, 0, 0, TimeSpan.Zero));
    private readonly TransactionService _service;
    private readonly Tenant _himal;
    private readonly Tenant _everest;
    private readonly Tenant _bank;
    private readonly User _superAdmin;
    private readonly User _merchantUser;
    private readonly User _bankUser;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public TransactionServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        _himal = Tenant.CreateMerchant("Himal Traders", "MER-001", "123456789", "9800000000", "owner@himal.test");
        _everest = Tenant.CreateMerchant("Everest Mart", "MER-002", "987654321", "9800000002", "owner@everest.test");
        _bank = Tenant.CreateBank("Test Bank", "TESTNPKA");
        _db.Tenants.AddRange(_himal, _everest, _bank);

        _superAdmin = NewUser("root", UserType.SuperAdmin, null);
        _merchantUser = NewUser("himal", UserType.Merchant, _himal.Id);
        _bankUser = NewUser("teller", UserType.Bank, _bank.Id);
        _db.Users.AddRange(_superAdmin, _merchantUser, _bankUser);
        _db.SaveChanges();

        _service = new TransactionService(
            new EfUserRepository(_db), new EfTenantRepository(_db), _source, new EfTerminalDirectory(_db), new EfAuditLog(_db), _time,
            new OrgScopeService(new EfOrgPlaceStore(_db)));
    }

    private static User NewUser(string username, UserType type, Guid? organisationId) =>
        new(username, $"{username}@example.test", "hash", "Test", "User", "9800000001", type, organisationId);

    private static TransactionQuery Query(
        string? range = null, string? status = null, string? mode = null, Guid? bank = null, Guid? merchant = null,
        string? searchBy = null, string? q = null) =>
        new(range, status, mode, bank, merchant, searchBy, q, Page: 1, PageSize: 10);

    [Fact]
    public async Task A_merchant_user_only_sees_their_own_merchant_even_when_asking_for_another()
    {
        await _service.SearchAsync(_merchantUser.Id, Query(merchant: _everest.Id), Token);

        Assert.Equal(["MER-001"], _source.LastSearch!.MerchantCodes);
    }

    [Fact]
    public async Task A_bank_user_only_sees_their_own_bank_even_when_asking_for_another()
    {
        await _service.SearchAsync(_bankUser.Id, Query(bank: Guid.NewGuid()), Token);

        Assert.Equal("TESTNPKA", _source.LastSearch!.SwiftCode);
    }

    [Fact]
    public async Task The_super_admin_sees_every_merchant_and_bank_without_filters()
    {
        await _service.SearchAsync(_superAdmin.Id, Query(), Token);

        Assert.Null(_source.LastSearch!.MerchantCodes);
        Assert.Null(_source.LastSearch.SwiftCode);
    }

    [Fact]
    public async Task An_unknown_merchant_filter_returns_nothing_without_reading_transactions()
    {
        var page = await _service.SearchAsync(_superAdmin.Id, Query(merchant: Guid.NewGuid()), Token);

        Assert.Equal(0, page.Total);
        Assert.Null(_source.LastSearch);
    }

    [Fact]
    public async Task Store_search_matches_merchant_names_within_the_users_scope()
    {
        await _service.SearchAsync(_superAdmin.Id, Query(searchBy: "store", q: "everest"), Token);
        Assert.Equal(["MER-002"], _source.LastSearch!.MerchantCodes);

        _source.LastSearch = null;
        var page = await _service.SearchAsync(_merchantUser.Id, Query(searchBy: "store", q: "everest"), Token);
        Assert.Equal(0, page.Total);
        Assert.Null(_source.LastSearch);
    }

    [Fact]
    public async Task Search_fields_and_filters_are_passed_through()
    {
        await _service.SearchAsync(_superAdmin.Id, Query(status: "voided", mode: "qr", searchBy: "card", q: " 1234 "), Token);
        var search = _source.LastSearch!;
        Assert.Equal("voided", search.Status);
        Assert.Equal("qr", search.Mode);
        Assert.Equal("1234", search.CardNumber);
        Assert.Null(search.TerminalId);

        await _service.SearchAsync(_superAdmin.Id, Query(status: "nonsense", searchBy: "tid", q: "TERM-01"), Token);
        Assert.Null(_source.LastSearch!.Status);
        Assert.Equal("TERM-01", _source.LastSearch.TerminalId);
    }

    [Fact]
    public async Task Periods_follow_calendar_days_in_Nepal_time()
    {
        // 20:00 UTC on 18 November is 01:45 on 19 November in Nepal
        var nepalMidnight = new DateTime(2026, 11, 18, 18, 15, 0, DateTimeKind.Utc);

        await _service.SearchAsync(_superAdmin.Id, Query(range: "today"), Token);
        Assert.Equal(nepalMidnight, _source.LastSearch!.FromUtc);
        Assert.Null(_source.LastSearch.ToUtc);

        await _service.SearchAsync(_superAdmin.Id, Query(range: "yesterday"), Token);
        Assert.Equal(nepalMidnight.AddDays(-1), _source.LastSearch.FromUtc);
        Assert.Equal(nepalMidnight, _source.LastSearch.ToUtc);

        await _service.SearchAsync(_superAdmin.Id, Query(), Token);
        Assert.Equal(nepalMidnight.AddDays(-6), _source.LastSearch.FromUtc);

        await _service.SearchAsync(_superAdmin.Id, Query(range: "month"), Token);
        Assert.Equal(new DateTime(2026, 10, 31, 18, 15, 0, DateTimeKind.Utc), _source.LastSearch.FromUtc);
    }

    [Fact]
    public async Task Rows_get_dashboard_names_paisa_amounts_and_payment_modes()
    {
        _source.Records =
        [
            Record("MER-001", "TESTNPKA", 1500.50m, "Fonepay", "voided"),
            Record("MER-999", "OTHERXXX", 10m, "Switch", "success"),
            Record(null, null, 0.01m, "Card", "failed"),
        ];

        var page = await _service.SearchAsync(_superAdmin.Id, Query(), Token);

        Assert.Equal(3, page.Total);
        var (known, unmatched, blank) = (page.Items[0], page.Items[1], page.Items[2]);
        Assert.Equal(("Himal Traders", "Test Bank", 150050L, "qr", "voided"),
            (known.StoreName, known.BankName, known.Amount, known.PaymentMode, known.Status));
        Assert.Equal(("MER-999", "OTHERXXX", "card"), (unmatched.StoreName, unmatched.BankName, unmatched.PaymentMode));
        Assert.Equal(("Unknown merchant", "", 1L), (blank.StoreName, blank.BankName, blank.Amount));
    }

    // ── Online payments ────────────────────────────────────────

    private static TransactionRecord Online(string? merchant, string? bankCode, string? bankName, int months) =>
        new("gateway-7", merchant, null, null, "ORD-1", bankCode, null, null, DateTime.UtcNow, 250m, "NPR",
            TransactionRecord.OnlineChannel, "pending", bankName, months, "ORD-1", "GTX-1");

    [Fact]
    public async Task Online_payments_have_their_own_mode_bank_name_emi_months_and_references()
    {
        _source.OnlinePayments = OnlinePaymentsStatus.Available;
        _source.Records =
        [
            Online("MER-001", "TESTNPKA", "Bank as the gateway calls it", 12),
            Online("MER-001", "OTHERXXX", "Other Bank", 0),
            Online(null, null, null, 0),
        ];

        var page = await _service.SearchAsync(_superAdmin.Id, Query(mode: "online"), Token);

        Assert.Equal("online", _source.LastSearch!.Mode);
        Assert.Equal("available", page.OnlinePayments);
        Assert.Equal(("gateway-7", "online", "Himal Traders", 12, "ORD-1", "GTX-1"),
            (page.Items[0].Id, page.Items[0].PaymentMode, page.Items[0].StoreName, page.Items[0].TenureMonths,
                page.Items[0].OrderId, page.Items[0].GatewayTransactionId));
        // The dashboard's own bank name first, then the gateway's
        Assert.Equal(["Test Bank", "Other Bank", ""], page.Items.Select(i => i.BankName));
        Assert.Equal("Unknown merchant", page.Items[2].StoreName);
    }

    [Fact]
    public async Task A_list_that_reads_nothing_still_says_whether_online_payments_are_set_up()
    {
        var nobody = Query(merchant: Guid.NewGuid());
        Assert.Equal("off", (await _service.SearchAsync(_superAdmin.Id, nobody, Token)).OnlinePayments);

        _source.ReadsOnlinePayments = true;
        Assert.Equal("available", (await _service.SearchAsync(_superAdmin.Id, nobody, Token)).OnlinePayments);
    }

    [Fact]
    public async Task An_export_that_would_miss_online_payments_is_refused()
    {
        _source.Records = [Record("MER-001", null, 10m, "Card", "success")];
        _source.OnlinePayments = OnlinePaymentsStatus.Unavailable;

        var refused = await Assert.ThrowsAsync<ConflictException>(() => _service.ExportAsync(_superAdmin.Id, Query(), Token));

        Assert.Contains("Online payments are unavailable", refused.Message);
        // The list itself still works
        Assert.Single((await _service.SearchAsync(_superAdmin.Id, Query(), Token)).Items);
    }

    [Fact]
    public async Task The_overview_has_no_online_payments()
    {
        var overview = await _service.OverviewAsync(_superAdmin.Id, Query(range: "today"), Token);

        Assert.Equal(["card", "qr"], overview.Modes.Keys);
    }

    [Theory]
    [InlineData("MER-0001", true)]
    [InlineData("MER001", true)]
    [InlineData("ABCDEFGHIJ1234567890", true)]
    [InlineData("ABCDEFGHIJ12345678901", false)]
    [InlineData("AB", false)]
    [InlineData("-MER01", false)]
    [InlineData("MER01-", false)]
    [InlineData("mer-01", false)]
    [InlineData("MER_01", false)]
    public void Merchant_codes_allow_up_to_20_capitals_numbers_or_hyphens(string code, bool valid)
    {
        var request = new MerchantCompanyRequest(
            "Himal Traders", code, "123456789", "REG-1", new DateOnly(2020, 1, 1), "9800000000", "owner@himal.test");

        Assert.Equal(valid, new MerchantCompanyRequestValidator().Validate(request).IsValid);
    }

    private static TransactionRecord Record(
        string? merchant, string? swift, decimal amount, string channel, string status, string? tid = "TERM-01") =>
        new(Guid.NewGuid().ToString(), merchant, null, tid, "RRN1", swift, null, null, DateTime.UtcNow, amount, "NPR", channel, status);

    /// <summary>Himal's Kathmandu branch with its New Road outlet and terminal TID-01; Everest has TID-99.</summary>
    private (Branch Branch, Branch Outlet) AddHimalOutlet()
    {
        var branch = Branch.CreateForOnboarding(_himal.Id, null, 0, "Kathmandu", "01-4412345");
        var outlet = Branch.CreateForOnboarding(_himal.Id, branch.Id, 0, "New Road", "9800000030");
        var everestBranch = Branch.CreateForOnboarding(_everest.Id, null, 0, "Pokhara", "061-534567");
        var everestOutlet = Branch.CreateForOnboarding(_everest.Id, everestBranch.Id, 0, "Lakeside", "9800000031");
        _db.Branches.AddRange(branch, outlet, everestBranch, everestOutlet);
        _db.Terminals.AddRange(new Terminal(outlet.Id, "TID-01"), new Terminal(everestOutlet.Id, "TID-99"));
        _db.SaveChanges();
        return (branch, outlet);
    }

    [Fact]
    public async Task Each_sale_shows_the_outlet_and_branch_of_its_terminal()
    {
        var (branch, outlet) = AddHimalOutlet();
        _source.Records =
        [
            Record("MER-001", null, 10m, "Card", "success", tid: "TID-01"),
            Record("MER-001", null, 10m, "Card", "success", tid: null),
            Record("MER-001", null, 10m, "Card", "success", tid: "TID-UNKNOWN"),
            // Everest's terminal on a Himal sale: never borrowed from another merchant
            Record("MER-001", null, 10m, "Card", "success", tid: "TID-99"),
        ];

        var page = await _service.SearchAsync(_superAdmin.Id, Query(), Token);

        Assert.Equal((outlet.Id.ToString(), "New Road", branch.Id.ToString(), "Kathmandu"),
            (page.Items[0].OutletId, page.Items[0].OutletName, page.Items[0].BranchId, page.Items[0].BranchName));
        Assert.All(page.Items.Skip(1), item => Assert.Null(item.OutletName));
    }

    [Fact]
    public async Task A_branch_or_outlet_filter_reads_only_its_terminals()
    {
        var (branch, outlet) = AddHimalOutlet();

        await _service.SearchAsync(_superAdmin.Id, Query() with { BranchId = branch.Id }, Token);
        Assert.Equal(["TID-01"], _source.LastSearch!.TerminalIds);

        await _service.SearchAsync(_superAdmin.Id, Query() with { OutletId = outlet.Id }, Token);
        Assert.Equal(["TID-01"], _source.LastSearch!.TerminalIds);
    }

    // ── Branch and outlet managers ─────────────────────────────

    /// <summary>A Himal user who works at one outlet or branch.</summary>
    private User PlacedUser(string username, Branch place)
    {
        var role = new Role(null, $"role-{username}", $"role-{username}", null, isSystemRole: true, isActive: true);
        var user = NewUser(username, UserType.Merchant, _himal.Id);
        _db.Roles.Add(role);
        _db.Users.Add(user);
        _db.UserRoles.Add(new UserRole(user.Id, _himal.Id, role.Id));
        _db.UserBranches.Add(new UserBranch(user.Id, _himal.Id, place.Id, isActive: true));
        _db.SaveChanges();
        return user;
    }

    /// <summary>A second Himal outlet, Thamel (TID-02), under the same branch</summary>
    private Branch AddThamel(Branch branch)
    {
        var thamel = Branch.CreateForOnboarding(_himal.Id, branch.Id, 1, "Thamel", "9800000032");
        _db.Branches.Add(thamel);
        _db.Terminals.Add(new Terminal(thamel.Id, "TID-02"));
        _db.SaveChanges();
        return thamel;
    }

    [Fact]
    public async Task Transactions_are_forced_to_the_outlet_managers_terminals()
    {
        var (branch, newRoad) = AddHimalOutlet();
        var thamel = AddThamel(branch);
        var manager = PlacedUser("new-road", newRoad);

        await _service.SearchAsync(manager.Id, Query(), Token);
        Assert.Equal(["TID-01"], _source.LastSearch!.TerminalIds);

        // Asking for the other outlet shows nothing, without reading
        _source.LastSearch = null;
        var other = await _service.SearchAsync(manager.Id, Query() with { OutletId = thamel.Id }, Token);
        Assert.Equal(0, other.Total);
        Assert.Null(_source.LastSearch);

        await _service.SearchSettlementsAsync(manager.Id, Query(), Token);
        Assert.Equal(["TID-01"], _source.LastSettlementSearch!.TerminalIds);
    }

    [Fact]
    public async Task A_branch_managers_transactions_are_their_branchs_outlets()
    {
        var (branch, _) = AddHimalOutlet();
        AddThamel(branch);
        var manager = PlacedUser("kathmandu", branch);

        await _service.SearchAsync(manager.Id, Query(), Token);

        Assert.Equal(["TID-01", "TID-02"], _source.LastSearch!.TerminalIds!.Order());
    }

    [Fact]
    public async Task A_branch_of_another_merchant_cannot_be_requested()
    {
        AddHimalOutlet();
        var everestBranch = _db.Branches.Single(b => b.TenantId == _everest.Id && b.ParentBranchId == null);

        var page = await _service.SearchAsync(_merchantUser.Id, Query() with { BranchId = everestBranch.Id }, Token);

        Assert.Equal(0, page.Total);
        Assert.Null(_source.LastSearch);
    }

    // ── Settlements ────────────────────────────────────────────

    [Fact]
    public async Task Settlements_are_limited_to_the_users_merchant_and_named_by_outlet()
    {
        AddHimalOutlet();
        _source.Settlements =
        [
            new(Guid.NewGuid(), "MER-001", "TID-01", "B1", "RRN9", "NPR", 1500.50m, 12, "Approved", "00", null,
                new DateTime(2026, 11, 18, 15, 0, 0, DateTimeKind.Utc)),
        ];

        var page = await _service.SearchSettlementsAsync(_merchantUser.Id, Query(merchant: _everest.Id, status: "approved"), Token);

        Assert.Equal(["MER-001"], _source.LastSettlementSearch!.MerchantCodes);
        Assert.Equal("approved", _source.LastSettlementSearch.Status);
        var s = page.Items.Single();
        Assert.Equal(("Himal Traders", "New Road", "Kathmandu", 150050L, "approved", 12),
            (s.StoreName, s.OutletName, s.BranchName, s.Amount, s.Status, s.TransactionCount));
    }

    [Fact]
    public async Task Bank_users_see_no_settlements_because_settlements_carry_no_bank()
    {
        var page = await _service.SearchSettlementsAsync(_bankUser.Id, Query(), Token);

        Assert.Equal(0, page.Total);
        Assert.Null(_source.LastSettlementSearch);
    }

    // ── Overview ───────────────────────────────────────────────

    [Fact]
    public async Task The_overview_has_every_hour_of_today_and_every_status()
    {
        // 20:00 UTC on 18 November is 01:45 on 19 November in Nepal
        _source.Summary = new OverviewSummary(
            [new StatusTotal("success", 3, 300m), new StatusTotal("voided", 1, 50m)],
            [new ModeTotal("card", 2, 250m), new ModeTotal("qr", 1, 50m)],
            [new SeriesTotal(new DateTime(2026, 11, 19, 1, 0, 0), 3, 300m)],
            []);

        var overview = await _service.OverviewAsync(_superAdmin.Id, Query(range: "today", status: "failed", mode: "qr"), Token);

        Assert.Equal("hour", _source.LastBucket);
        Assert.Null(_source.LastSearch!.Status); // totals cover every status and mode
        Assert.Null(_source.LastSearch.Mode);
        Assert.Equal(24, overview.Series.Count);
        Assert.Equal(("2026-11-19T00:00", 0), (overview.Series[0].Start, overview.Series[0].Count));
        Assert.Equal(("2026-11-19T01:00", 3, 30000L), (overview.Series[1].Start, overview.Series[1].Count, overview.Series[1].Amount));
        Assert.Equal(new OverviewAmount(3, 30000), overview.Successful);
        Assert.Equal(6, overview.Statuses.Count);
        Assert.Equal(new OverviewAmount(0, 0), overview.Statuses["failed"]);
        Assert.Equal(new OverviewAmount(1, 5000), overview.Modes["qr"]);
    }

    [Fact]
    public async Task The_overview_counts_days_for_longer_periods_and_names_top_outlets()
    {
        AddHimalOutlet();
        _source.Summary = new OverviewSummary([], [], [], [new TerminalTotal("TID-01", "MER-001", 4, 400m)]);

        var overview = await _service.OverviewAsync(_superAdmin.Id, Query(range: "7d"), Token);

        Assert.Equal("day", _source.LastBucket);
        Assert.Equal(7, overview.Series.Count);
        Assert.Equal("2026-11-13T00:00", overview.Series[0].Start);
        Assert.Equal(("New Road", "Kathmandu", "Himal Traders", 40000L),
            (overview.TopOutlets[0].OutletName, overview.TopOutlets[0].BranchName, overview.TopOutlets[0].StoreName, overview.TopOutlets[0].Amount));
    }

    // ── Export ─────────────────────────────────────────────────

    [Fact]
    public async Task An_export_holds_every_matching_transaction_and_is_audited()
    {
        _source.Records = [Record("MER-001", null, 10m, "Card", "success"), Record("MER-001", null, 20m, "Card", "failed")];

        var rows = await _service.ExportAsync(_superAdmin.Id, Query(), Token);

        Assert.Equal(2, rows.Count);
        Assert.Equal(TransactionService.MaxExportRows, _source.LastSearch!.PageSize);
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.Action == "transactions.exported", Token));
    }

    [Fact]
    public async Task An_export_too_big_for_one_file_is_refused()
    {
        _source.TotalOverride = TransactionService.MaxExportRows + 1;

        await Assert.ThrowsAsync<ConflictException>(() => _service.ExportAsync(_superAdmin.Id, Query(), Token));
    }

    [Fact]
    public async Task A_branch_without_terminals_has_no_transactions_to_read()
    {
        var empty = Branch.CreateForOnboarding(_himal.Id, null, 1, "Biratnagar", "021-123456");
        _db.Branches.Add(empty);
        _db.SaveChanges();

        var page = await _service.SearchAsync(_superAdmin.Id, Query() with { BranchId = empty.Id }, Token);

        Assert.Equal(0, page.Total);
        Assert.Null(_source.LastSearch);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private sealed class FakeTransactionSource : ITransactionSource
    {
        public TransactionSearch? LastSearch { get; set; }
        public List<TransactionRecord> Records { get; set; } = [];
        public HashSet<string> MerchantsWithActivity { get; } = [];

        public SettlementSearch? LastSettlementSearch { get; set; }
        public List<SettlementRecord> Settlements { get; set; } = [];
        public OverviewSummary Summary { get; set; } = new([], [], [], []);
        public string? LastBucket { get; set; }

        public Task<TransactionRecordPage> SearchAsync(TransactionSearch search, CancellationToken cancellationToken = default)
        {
            LastSearch = search;
            // Pretends the store has as many rows as asked for in Total when TotalOverride is set
            return Task.FromResult(new TransactionRecordPage(Records, TotalOverride ?? Records.Count, OnlinePayments));
        }

        public string OnlinePayments { get; set; } = OnlinePaymentsStatus.Off;
        public bool ReadsOnlinePayments { get; set; }

        public int? TotalOverride { get; set; }

        public Task<SettlementRecordPage> SearchSettlementsAsync(SettlementSearch search, CancellationToken cancellationToken = default)
        {
            LastSettlementSearch = search;
            return Task.FromResult(new SettlementRecordPage(Settlements, Settlements.Count));
        }

        public Task<OverviewSummary> SummariseAsync(TransactionSearch search, string bucket, CancellationToken cancellationToken = default)
        {
            LastSearch = search;
            LastBucket = bucket;
            return Task.FromResult(Summary);
        }

        public Task<bool> HasMerchantActivityAsync(string merchantCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(MerchantsWithActivity.Contains(merchantCode));
    }
}
