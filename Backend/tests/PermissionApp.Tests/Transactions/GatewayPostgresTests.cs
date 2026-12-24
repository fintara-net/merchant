using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Organisations.Places;
using PermissionApp.Application.Features.Transactions;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Infrastructure.Transactions;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Transactions;

/// <summary>
/// The Transactions page's SQL against a real PostgreSQL, with made-up sales and online payments.
/// Skipped unless TEST_POSTGRES holds the connection string of a server where databases and logins may
/// be created (Backend/FINTARA-GATEWAY.md). Run it on PostgreSQL 10 as well: that's what UAT has.
/// </summary>
public sealed class GatewayPostgresTests : IClassFixture<GatewayPostgresTests.Server>, IDisposable
{
    public static bool HasServer => Server.Setting is not null;
    private const string NoServer = "TEST_POSTGRES isn't set";

    private readonly Server _server;
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly CapturingLoggerProvider _log = new();
    private readonly User _root = NewUser("root", UserType.SuperAdmin, null);
    private readonly Tenant _himal = Tenant.CreateMerchant("Himal Traders", "MER-001", "123456789", "9800000000", "owner@himal.test");
    private readonly Tenant _everest = Tenant.CreateMerchant("Everest Mart", "MER-002", "987654321", "9800000002", "owner@everest.test");
    private readonly Tenant _lalit = Tenant.CreateMerchant("Lalit Stores", "MER-003", "987654322", "9800000003", "owner@lalit.test");
    private readonly Tenant _testBank = Tenant.CreateBank("Test Bank", "TESTNPKA");
    private readonly Tenant _otherBank = Tenant.CreateBank("Other Bank", "OTHRNPKA");
    private readonly Branch _kathmandu;
    private readonly Branch _newRoad;
    private readonly Branch _empty;

    /// <summary>Everest is MER-003 at the gateway, which is also Lalit's code on the dashboard.</summary>
    private static readonly GatewayMerchantIds MerchantIds = new([KeyValuePair.Create("MER-002", (string?)"MER-003")]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public GatewayPostgresTests(Server server)
    {
        _server = server;
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _db.Tenants.AddRange(_himal, _everest, _lalit, _testBank, _otherBank);
        _db.Users.Add(_root);
        _kathmandu = Branch.CreateForOnboarding(_himal.Id, null, 0, "Kathmandu", "01-4412345");
        _newRoad = Branch.CreateForOnboarding(_himal.Id, _kathmandu.Id, 0, "New Road", "9800000030");
        var thamel = Branch.CreateForOnboarding(_himal.Id, _kathmandu.Id, 1, "Thamel", "9800000032");
        _empty = Branch.CreateForOnboarding(_himal.Id, _kathmandu.Id, 2, "Patan", "9800000033");
        _db.Branches.AddRange(_kathmandu, _newRoad, thamel, _empty);
        _db.Terminals.AddRange(new Terminal(_newRoad.Id, "TID-01"), new Terminal(thamel.Id, "TID-02"));
        _db.SaveChanges();
    }

    private static User NewUser(string username, UserType type, Guid? organisationId) =>
        new(username, $"{username}@example.test", "hash", "Test", "User", "9800000001", type, organisationId);

    private User UserOf(Tenant organisation, Branch? place = null)
    {
        var user = NewUser("staff", organisation.Type == TenantType.Bank ? UserType.Bank : UserType.Merchant, organisation.Id);
        _db.Users.Add(user);
        if (place is not null)
        {
            var role = new Role(null, "role-staff", "role-staff", null, isSystemRole: true, isActive: true);
            _db.Roles.Add(role);
            _db.UserRoles.Add(new UserRole(user.Id, organisation.Id, role.Id));
            _db.UserBranches.Add(new UserBranch(user.Id, organisation.Id, place.Id, isActive: true));
        }
        _db.SaveChanges();
        return user;
    }

    private ITransactionSource Source(GatewayDatabase? gateway = null) => new CombinedTransactionSource(
        new PostgresTransactionSource(_server.Sales),
        new PostgresGatewayTransactions(gateway ?? _server.Gateway, MerchantIds, _log.Factory().CreateLogger<PostgresGatewayTransactions>()),
        NullLogger<CombinedTransactionSource>.Instance);

    private TransactionService Service(ITransactionSource? source = null) => new(
        new EfUserRepository(_db), new EfTenantRepository(_db), source ?? Source(), new EfTerminalDirectory(_db), new EfAuditLog(_db),
        new FakeTimeProvider(Server.Now), new OrgScopeService(new EfOrgPlaceStore(_db)));

    private static readonly TransactionQuery Everything = new("7d", null, null, null, null, null, null, 1, 100);

    /// <summary>What the user sees, as "RRN or order ID".</summary>
    private async Task<string[]> SeenAsync(User user, TransactionQuery query) =>
        (await Service().SearchAsync(user.Id, query, Token)).Items.Select(i => i.OrderId ?? i.Rrn).ToArray();

    // ── The list ───────────────────────────────────────────────

    [Fact(Skip = NoServer, SkipUnless = nameof(HasServer))]
    public async Task Sales_and_online_payments_are_one_list_newest_first_with_correct_pages()
    {
        string[] expected = ["ORD-1", "SALE-CARD", "ORD-1", "ORD-2", "SALE-QR", "ORD-3", "ORD-4", "SALE-OTHER", "ORD-5", "ORD-6", "SALE-OLD"];
        Assert.Equal(expected, await SeenAsync(_root, Everything));

        foreach (var size in new[] { 1, 2, 3, 4, 7 })
        {
            var ids = new List<string>();
            var pages = new List<string>();
            for (var page = 1; page <= expected.Length / size + 2; page++)
            {
                var result = await Service().SearchAsync(_root.Id, Everything with { Page = page, PageSize = size }, Token);
                Assert.Equal(expected.Length, result.Total);
                pages.AddRange(result.Items.Select(i => i.OrderId ?? i.Rrn));
                ids.AddRange(result.Items.Select(i => i.Id));
            }
            Assert.Equal(expected, pages);
            Assert.Equal(expected.Length, ids.Distinct().Count());
        }
    }

    [Fact(Skip = NoServer, SkipUnless = nameof(HasServer))]
    public async Task An_online_payment_carries_everything_the_gateway_knows_and_keeps_its_id()
    {
        var search = Everything with { SearchBy = "rrn", Q = "GTX-1" };
        var t = Assert.Single((await Service().SearchAsync(_root.Id, search, Token)).Items);
        var again = Assert.Single((await Service().SearchAsync(_root.Id, search, Token)).Items);

        Assert.Equal(("gateway-1", "gateway-1"), (t.Id, again.Id));
        Assert.Equal(("Himal Traders", "TID-01", "New Road", "Kathmandu"), (t.StoreName, t.TerminalId, t.OutletName, t.BranchName));
        Assert.Equal(("RRN-G1", "ORD-1", "GTX-1", "Test Bank", 12), (t.Rrn, t.OrderId, t.GatewayTransactionId, t.BankName, t.TenureMonths));
        Assert.Equal((100050L, "NPR", "online", "success"), (t.Amount, t.Currency, t.PaymentMode, t.Status));
        Assert.Equal(new DateTime(2026, 11, 18, 19, 50, 0, DateTimeKind.Utc), t.CreatedAt);
        Assert.Equal(("", ""), (t.CardNumber, t.ApprovalCode));
    }

    [Fact(Skip = NoServer, SkipUnless = nameof(HasServer))]
    public async Task Only_a_definite_success_shows_as_successful_and_unknown_statuses_are_logged_once()
    {
        var source = Source();
        var page = await Service(source).SearchAsync(_root.Id, Everything with { Mode = "online" }, Token);
        await Service(source).SearchAsync(_root.Id, Everything with { Mode = "online" }, Token);

        Assert.Equal(["success", "failed", "pending", "pending", "pending", "success", "success"], page.Items.Select(i => i.Status));
        var unknown = _log.Lines.Where(l => l.StartsWith("Warning")).ToList();
        Assert.Equal(2, unknown.Count);
        Assert.Contains(unknown, l => l.Contains("Approved By Provider"));
        Assert.Contains(unknown, l => l.Contains("Status=success"));
    }

    // ── Filters ────────────────────────────────────────────────

    [Theory(Skip = NoServer, SkipUnless = nameof(HasServer))]
    [InlineData("today", null, null, null, null, "ORD-1 SALE-CARD ORD-1 ORD-2 SALE-QR")]
    [InlineData("yesterday", null, null, null, null, "ORD-3 ORD-4 SALE-OTHER ORD-5")]
    [InlineData("7d", "success", null, null, null, "ORD-1 SALE-CARD SALE-OTHER ORD-5 ORD-6 SALE-OLD")]
    [InlineData("7d", "failed", null, null, null, "ORD-1 SALE-QR")]
    [InlineData("7d", "pending", null, null, null, "ORD-2 ORD-3 ORD-4")]
    [InlineData("7d", "voided", null, null, null, "")]
    [InlineData("7d", null, "card", null, null, "SALE-CARD SALE-OTHER SALE-OLD")]
    [InlineData("7d", null, "qr", null, null, "SALE-QR")]
    [InlineData("7d", null, "online", null, null, "ORD-1 ORD-1 ORD-2 ORD-3 ORD-4 ORD-5 ORD-6")]
    [InlineData("7d", null, null, "tid", "TID-01", "ORD-1 SALE-CARD ORD-6")]
    [InlineData("7d", null, null, "rrn", "RRN-G1", "ORD-1")]
    [InlineData("7d", null, null, "rrn", "ORD-1", "ORD-1 ORD-1")]
    [InlineData("7d", null, null, "rrn", "GTX-2", "ORD-1")]
    [InlineData("7d", null, null, "rrn", "SALE-QR", "SALE-QR")]
    [InlineData("7d", null, null, "rrn", "ORD-", "")]
    [InlineData("7d", null, null, "card", "5037", "SALE-CARD")]
    [InlineData("7d", null, null, "store", "everest", "ORD-1 SALE-OTHER")]
    [InlineData("7d", null, null, "store", "lalit", "")]
    [InlineData("30d", null, null, null, "", "ORD-1 SALE-CARD ORD-1 ORD-2 SALE-QR ORD-3 ORD-4 SALE-OTHER ORD-5 ORD-6 SALE-OLD ORD-7")]
    public async Task Every_filter_applies_to_both(string range, string? status, string? mode, string? searchBy, string? q, string expected)
    {
        var seen = await SeenAsync(_root, Everything with { Range = range, Status = status, Mode = mode, SearchBy = searchBy, Q = q });

        Assert.Equal(expected.Split(' ', StringSplitOptions.RemoveEmptyEntries), seen);
    }

    [Fact(Skip = NoServer, SkipUnless = nameof(HasServer))]
    public async Task Fintara_can_filter_by_merchant_bank_and_outlet()
    {
        Assert.Equal(["ORD-1", "SALE-OTHER"], await SeenAsync(_root, Everything with { MerchantId = _everest.Id }));
        Assert.Equal(["ORD-1", "SALE-CARD", "ORD-1"], await SeenAsync(_root, Everything with { BankId = _testBank.Id }));
        Assert.Equal(["ORD-1", "SALE-CARD", "ORD-6"], await SeenAsync(_root, Everything with { MerchantId = _himal.Id, OutletId = _newRoad.Id }));
    }

    // ── Who sees what ──────────────────────────────────────────

    [Fact(Skip = NoServer, SkipUnless = nameof(HasServer))]
    public async Task A_merchant_sees_only_their_own_even_when_another_uses_the_same_order_id()
    {
        var himal = UserOf(_himal);

        Assert.Equal(["ORD-1", "SALE-CARD", "ORD-2", "SALE-QR", "ORD-3", "ORD-4", "ORD-6", "SALE-OLD"], await SeenAsync(himal, Everything));
        // Asking for another merchant, or for the order ID they share, changes nothing
        var shared = await Service().SearchAsync(himal.Id, Everything with { MerchantId = _everest.Id, SearchBy = "rrn", Q = "ORD-1" }, Token);
        Assert.Equal("gateway-1", Assert.Single(shared.Items).Id);
    }

    [Fact(Skip = NoServer, SkipUnless = nameof(HasServer))]
    public async Task A_merchant_with_another_gateway_id_sees_that_ids_payments()
    {
        var t = (await Service().SearchAsync(UserOf(_everest).Id, Everything with { Mode = "online" }, Token)).Items.Single();

        Assert.Equal(("gateway-2", "Everest Mart"), (t.Id, t.StoreName));
    }

    [Fact(Skip = NoServer, SkipUnless = nameof(HasServer))]
    public async Task A_merchant_whose_code_is_someone_elses_gateway_id_sees_nothing_of_theirs()
    {
        Assert.Empty(await SeenAsync(UserOf(_lalit), Everything));
    }

    [Fact(Skip = NoServer, SkipUnless = nameof(HasServer))]
    public async Task An_outlet_user_sees_only_payments_from_their_terminals()
    {
        Assert.Equal(["ORD-1", "SALE-CARD", "ORD-6"], await SeenAsync(UserOf(_himal, _newRoad), Everything));
    }

    [Fact(Skip = NoServer, SkipUnless = nameof(HasServer))]
    public async Task A_branch_user_sees_their_outlets_terminals_and_never_payments_without_one()
    {
        Assert.Equal(["ORD-1", "SALE-CARD", "ORD-3", "ORD-6"], await SeenAsync(UserOf(_himal, _kathmandu), Everything));
    }

    [Fact(Skip = NoServer, SkipUnless = nameof(HasServer))]
    public async Task An_outlet_without_terminals_sees_nothing()
    {
        Assert.Empty(await SeenAsync(UserOf(_himal, _empty), Everything));
    }

    [Fact(Skip = NoServer, SkipUnless = nameof(HasServer))]
    public async Task A_bank_sees_payments_with_exactly_its_swift_code()
    {
        // Across merchants, but only this bank's; the payment without a bank is nobody's
        Assert.Equal(["ORD-1", "SALE-CARD", "ORD-1"], await SeenAsync(UserOf(_testBank), Everything with { BankId = _otherBank.Id }));
    }

    [Fact(Skip = NoServer, SkipUnless = nameof(HasServer))]
    public async Task A_bank_the_gateway_names_differently_sees_no_online_payments()
    {
        // The gateway has "Other Bank" as othrnpka, in lower case
        Assert.Equal(["SALE-OTHER"], await SeenAsync(UserOf(_otherBank), Everything));
    }

    // ── Export, activity and trouble ───────────────────────────

    [Fact(Skip = NoServer, SkipUnless = nameof(HasServer))]
    public async Task The_export_holds_both_in_the_same_order_as_the_list()
    {
        var rows = await Service().ExportAsync(_root.Id, Everything with { PageSize = 2 }, Token);

        Assert.Equal(await SeenAsync(_root, Everything), rows.Select(r => r.OrderId ?? r.Rrn));
    }

    [Fact(Skip = NoServer, SkipUnless = nameof(HasServer))]
    public async Task Activity_counts_online_payments_under_the_merchants_gateway_id()
    {
        var gateway = new PostgresGatewayTransactions(_server.Gateway, MerchantIds, NullLogger<PostgresGatewayTransactions>.Instance);

        Assert.True(await gateway.HasMerchantAsync("MER-001", Token));
        Assert.True(await gateway.HasMerchantAsync("MER-002", Token));
        Assert.False(await gateway.HasMerchantAsync("MER-003", Token)); // Everest's, not Lalit's
        Assert.False(await gateway.HasMerchantAsync("MER-404", Token));
        Assert.True(await Source().HasMerchantActivityAsync("MER-001", Token));
    }

    [Fact(Skip = NoServer, SkipUnless = nameof(HasServer))]
    public async Task With_the_gateway_down_every_sale_still_shows()
    {
        await using var down = new GatewayDatabase("Host=127.0.0.1;Port=1;Username=nobody;Database=none");
        var service = Service(Source(down));

        var page = await service.SearchAsync(_root.Id, Everything, Token);
        Assert.Equal(("unavailable", 4), (page.OnlinePayments, page.Total));
        Assert.Equal(["SALE-CARD", "SALE-QR", "SALE-OTHER", "SALE-OLD"], page.Items.Select(i => i.Rrn));

        await Assert.ThrowsAsync<ConflictException>(() => service.ExportAsync(_root.Id, Everything, Token));
        Assert.Equal(3, (await service.ExportAsync(_root.Id, Everything with { Mode = "card" }, Token)).Count);
        await Assert.ThrowsAsync<ConflictException>(() => Source(down).HasMerchantActivityAsync("MER-404", Token));
    }

    // ── The login in the setup document ────────────────────────

    [Theory(Skip = NoServer, SkipUnless = nameof(HasServer))]
    [InlineData("""SELECT "customerName" FROM public.transactions""")]
    [InlineData("""SELECT "customerEmail" FROM public.transactions""")]
    [InlineData("""SELECT "customerPhone" FROM public.transactions""")]
    [InlineData("SELECT * FROM public.transactions")]
    [InlineData("SELECT count(*) FROM public.merchants")]
    [InlineData("SELECT count(*) FROM txn.transactions")]
    [InlineData("UPDATE public.transactions SET status = 'SUCCESS'")]
    [InlineData("SET default_transaction_read_only = off; UPDATE public.transactions SET status = 'SUCCESS'")]
    [InlineData("SET default_transaction_read_only = off; DELETE FROM public.banks")]
    public async Task The_documented_login_cannot_read_personal_data_or_secrets_or_write(string sql)
    {
        await using var connection = await _server.Gateway.DataSource.OpenConnectionAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Token));

        Assert.Contains(refused.SqlState, new[] { PostgresErrorCodes.InsufficientPrivilege, PostgresErrorCodes.ReadOnlySqlTransaction });
        await using var reset = new NpgsqlCommand("RESET ALL", connection);
        await reset.ExecuteNonQueryAsync(Token);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    /// <summary>A temporary database with both stores' tables, and the login from the setup document.</summary>
    public sealed class Server : IAsyncLifetime
    {
        public static readonly string? Setting = Environment.GetEnvironmentVariable("TEST_POSTGRES") is { Length: > 0 } s ? s : null;

        /// <summary>01:45 on 19 November in Nepal.</summary>
        public static readonly DateTimeOffset Now = new(2026, 11, 18, 20, 0, 0, TimeSpan.Zero);

        private readonly string _name = $"dashboard_test_{Guid.NewGuid():N}";
        public TransactionsDatabase Sales { get; private set; } = null!;
        public GatewayDatabase Gateway { get; private set; } = null!;

        public async ValueTask InitializeAsync()
        {
            if (Setting is null) return;
            await RunAsync(Setting, $"CREATE DATABASE {_name}");
            var admin = new NpgsqlConnectionStringBuilder(Setting) { Database = _name }.ConnectionString;
            await RunAsync(admin, Tables);
            await RunAsync(admin, Rows);

            var password = Guid.NewGuid().ToString("N");
            await RunAsync(admin, SetupSql()
                .Replace("dashboard_reader", _name).Replace("REPLACE_PASSWORD", password).Replace("REPLACE_DATABASE", _name));
            Sales = new TransactionsDatabase(NpgsqlDataSource.Create(admin));
            Gateway = new GatewayDatabase(new NpgsqlConnectionStringBuilder(admin) { Username = _name, Password = password }.ConnectionString);
        }

        public async ValueTask DisposeAsync()
        {
            if (Setting is null) return;
            if (Gateway is not null) await Gateway.DisposeAsync();
            if (Sales is not null) await Sales.DisposeAsync();
            NpgsqlConnection.ClearAllPools();
            await RunAsync(Setting, $"DROP DATABASE IF EXISTS {_name}");
            await RunAsync(Setting, $"DROP ROLE IF EXISTS {_name}");
        }

        private static async Task RunAsync(string connectionString, string sql)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync();
        }

        /// <summary>The SQL block of Backend/FINTARA-GATEWAY.md, so the document can't drift from what works.</summary>
        private static string SetupSql()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FINTARA-GATEWAY.md"))) dir = dir.Parent;
            var text = File.ReadAllText(Path.Combine(dir!.FullName, "FINTARA-GATEWAY.md"));
            return Regex.Match(text, "```sql\r?\n(.*?)```", RegexOptions.Singleline).Groups[1].Value;
        }

        private const string Tables = """
            CREATE SCHEMA txn;
            CREATE TABLE txn.transactions (
                id uuid PRIMARY KEY, merchant_id text, outlet_id text, terminal_id text, rrn text NOT NULL, swift_code text, card_no text,
                auth_code text, received_at_utc timestamptz NOT NULL, total_amount numeric(18,2) NOT NULL, currency_code text NOT NULL,
                channel text NOT NULL, status text NOT NULL, transaction_type text NOT NULL, batch_number text, trace_no text,
                original_batch_number text, original_rrn text, original_trace_no text);
            CREATE TABLE txn.settlements (
                id uuid PRIMARY KEY, merchant_id text NOT NULL, terminal_id text NOT NULL, batch_number text NOT NULL, rrn text,
                currency_code text NOT NULL, settlement_amount numeric(18,2) NOT NULL, transaction_count int NOT NULL, status text NOT NULL,
                status_code text, message text, settled_at_utc timestamptz NOT NULL);
            CREATE TABLE public.banks (id serial PRIMARY KEY, "bankCode" text NOT NULL, name text NOT NULL);
            CREATE TABLE public.merchants (id serial PRIMARY KEY, "merchantId" text NOT NULL, secret text NOT NULL);
            CREATE TABLE public.transactions (
                id serial PRIMARY KEY, "orderId" text NOT NULL, "merchantId" text NOT NULL, "terminalId" text, amount numeric(18,2) NOT NULL,
                currency text NOT NULL, "bankId" int REFERENCES public.banks, "tenureMonths" int, status text NOT NULL,
                "gatewayTransactionId" text, crrn text, stan text, "customerName" text, "customerEmail" text, "customerPhone" text,
                "createdAt" timestamptz NOT NULL, "updatedAt" timestamptz NOT NULL, UNIQUE ("merchantId", "orderId"));
            """;

        private const string Rows = """
            INSERT INTO public.banks ("bankCode", name) VALUES ('TESTNPKA', 'Test Bank at the gateway'), ('othrnpka', 'Other Bank');
            INSERT INTO public.merchants ("merchantId", secret) VALUES ('MER-001', 'made-up');
            INSERT INTO public.transactions
                ("orderId", "merchantId", "terminalId", amount, currency, "bankId", "tenureMonths", status, "gatewayTransactionId", crrn, "createdAt", "updatedAt", "customerName")
            VALUES
                ('ORD-1', 'MER-001', 'TID-01', 1000.50, 'NPR', 1, 12, 'SUCCESS', 'GTX-1', 'RRN-G1', '2026-11-18 19:50Z', now(), 'Made Up'),
                ('ORD-1', 'MER-003', NULL, 200, 'NPR', 1, NULL, 'FAILED', 'GTX-2', NULL, '2026-11-18 19:30Z', now(), 'Made Up'),
                ('ORD-2', 'MER-001', NULL, 300, 'NPR', NULL, NULL, 'PENDING', NULL, '', '2026-11-18 19:00Z', now(), 'Made Up'),
                ('ORD-3', 'MER-001', 'TID-02', 400, '524', 2, 6, 'Approved By Provider', NULL, NULL, '2026-11-18 18:14:59Z', now(), 'Made Up'),
                ('ORD-4', 'MER-001', 'TID-99', 500, 'NPR', NULL, NULL, 'success', NULL, NULL, '2026-11-18 17:00Z', now(), 'Made Up'),
                ('ORD-5', 'NOT-ON-DASHBOARD', 'TID-05', 600, 'NPR', NULL, NULL, 'SUCCESS', NULL, NULL, '2026-11-18 10:00Z', now(), 'Made Up'),
                ('ORD-6', 'MER-001', 'TID-01', 700, 'NPR', NULL, NULL, 'SUCCESS', NULL, NULL, '2026-11-15 10:00Z', now(), 'Made Up'),
                ('ORD-7', 'MER-001', 'TID-01', 800, 'NPR', NULL, NULL, 'SUCCESS', NULL, NULL, '2026-11-01 10:00Z', now(), 'Made Up');
            INSERT INTO txn.transactions
                (id, merchant_id, terminal_id, rrn, swift_code, card_no, received_at_utc, total_amount, currency_code, channel, status, transaction_type)
            VALUES
                (md5('1')::uuid, 'MER-001', 'TID-01', 'SALE-CARD', 'TESTNPKA', '451132******5037', '2026-11-18 19:40Z', 10, 'NPR', 'Card', 'Approved', 'Purchase'),
                (md5('2')::uuid, 'MER-001', NULL, 'SALE-QR', NULL, NULL, '2026-11-18 18:30Z', 20, 'NPR', 'Fonepay', 'Declined', 'Purchase'),
                (md5('3')::uuid, 'MER-002', NULL, 'SALE-OTHER', 'OTHRNPKA', NULL, '2026-11-18 12:00Z', 30, 'NPR', 'Card', 'Approved', 'Purchase'),
                (md5('4')::uuid, 'MER-001', NULL, 'SALE-OLD', NULL, NULL, '2026-11-14 12:00Z', 40, 'NPR', 'Switch', 'Approved', 'Purchase');
            """;
    }
}
