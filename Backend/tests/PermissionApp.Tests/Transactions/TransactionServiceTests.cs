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

        _service = new TransactionService(new EfUserRepository(_db), new EfTenantRepository(_db), _source, _time);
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

    [Fact]
    public async Task A_merchant_code_cannot_change_once_transactions_use_it()
    {
        _source.MerchantsWithActivity.Add("MER-001");
        var organisations = NewOrganisationService();

        var error = await Assert.ThrowsAsync<ConflictException>(() =>
            organisations.UpdateMerchantAsync(_superAdmin.Id, _himal.Id, MerchantRequest(_himal, "MER-009"), Token));
        Assert.Contains("merchantCode", error.FieldErrors.Keys);

        // Other details can still change while the code stays the same
        var renamed = await organisations.UpdateMerchantAsync(
            _superAdmin.Id, _himal.Id, MerchantRequest(_himal, "MER-001") with { Name = "Himal Traders Pvt" }, Token);
        Assert.Equal("Himal Traders Pvt", renamed.Name);
    }

    [Fact]
    public async Task A_merchant_code_can_change_while_no_transactions_use_it()
    {
        var updated = await NewOrganisationService()
            .UpdateMerchantAsync(_superAdmin.Id, _everest.Id, MerchantRequest(_everest, "MER-0002"), Token);

        Assert.Equal("MER-0002", updated.MerchantCode);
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
        var request = new MerchantRequest("Himal Traders", code, "123456789", "9800000000", "owner@himal.test", "active");

        Assert.Equal(valid, new MerchantRequestValidator().Validate(request).IsValid);
    }

    private OrganisationService NewOrganisationService() =>
        new(new EfTenantRepository(_db), new EfUserRepository(_db), new EfAuditLog(_db), _source);

    private static MerchantRequest MerchantRequest(Tenant merchant, string code) =>
        new(merchant.Name, code, merchant.PanNumber!, merchant.PhoneNumber!, merchant.Email!, "active");

    private static TransactionRecord Record(string? merchant, string? swift, decimal amount, string channel, string status) =>
        new(Guid.NewGuid(), merchant, null, "TERM-01", "RRN1", swift, null, null, DateTime.UtcNow, amount, "NPR", channel, status);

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

        public Task<TransactionRecordPage> SearchAsync(TransactionSearch search, CancellationToken cancellationToken = default)
        {
            LastSearch = search;
            return Task.FromResult(new TransactionRecordPage(Records, Records.Count));
        }

        public Task<bool> HasMerchantActivityAsync(string merchantCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(MerchantsWithActivity.Contains(merchantCode));
    }
}
