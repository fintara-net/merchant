using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common;
using PermissionApp.Application.Common.Storage;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Application.Features.Branches;
using PermissionApp.Application.Features.Lending.Applications;
using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Application.Features.Lending.PaymentChecks;
using PermissionApp.Application.Features.Organisations.Places;
using PermissionApp.Application.Features.Products;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Authentication;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Infrastructure.PlusGateway.Off;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Lending;

/// <summary>
/// The background check: paid sales are booked with nobody looking, as the system. Each step runs in
/// its own scope with its own database context, as in the app, so two of them can really collide.
/// </summary>
public sealed class PaymentCheckTests : IDisposable
{
    private static readonly TimeSpan QrValidFor = TimeSpan.FromSeconds(LoanRules.QrExpirySeconds);

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private readonly FakePlusGateway _gateway = new();
    private readonly CapturingLoggerProvider _logs = new();
    private readonly PaymentCheckSettings _settings = new();
    private readonly List<string> _numbersTaken = [];
    private readonly ServiceProvider _services;
    private readonly PaymentCheckProcessor _checks;
    private readonly User _store;
    private readonly Product _phone;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public PaymentCheckTests()
    {
        _connection.Open();
        _services = Services(_gateway);
        _checks = _services.GetRequiredService<PaymentCheckProcessor>();

        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();
        var merchant = Tenant.CreateMerchant("Kingsway Mobiles", "MER-001", "123456789", "9800000000", "owner@kingsway.test");
        _store = new User("kingsway", "kingsway@example.test", "hash", "Test", "User", "9800000009", UserType.Merchant, merchant.Id);
        var tvs = new ProductCategory("tv", "Televisions", needsImei: false);
        _phone = new Product(null, tvs.Id, "LG-55UHD", "LG 55\" UHD Smart TV", "LG", 112_499m, null, []);
        db.AddRange(merchant, _store, tvs, _phone);
        db.SaveChanges();
    }

    /// <summary>The app's own services for loans, on the test's database and gateway.</summary>
    private ServiceProvider Services(IPlusGatewayClient gateway) => new ServiceCollection()
        .AddSingleton<ILoggerFactory>(_logs.Factory())
        .AddSingleton(typeof(ILogger<>), typeof(Logger<>))
        .AddDbContext<AppDbContext>(o => o.UseSqlite(_connection))
        .AddSingleton<TimeProvider>(_clock)
        .AddSingleton(gateway)
        .AddSingleton(Options.Create(_settings))
        .AddSingleton(Options.Create(new VccSettings()))
        .AddSingleton<ISecretProtector>(new AesGcmSecretProtector(Options.Create(new TwoFactorSettings
        {
            EncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            Issuer = "Fintara"
        })))
        .AddSingleton<IFileStorage, MemoryFileStorage>()
        .AddScoped<EfLoanStore>()
        .AddScoped<ILoanStore>(sp => new CountingStore(sp.GetRequiredService<EfLoanStore>(), _numbersTaken))
        .AddScoped<IProductStore, EfProductStore>()
        .AddScoped<IUserRepository, EfUserRepository>()
        .AddScoped<ITenantRepository, EfTenantRepository>()
        .AddScoped<IBranchRepository, EfBranchRepository>()
        .AddScoped<IOrgPlaceStore, EfOrgPlaceStore>()
        .AddScoped<IAuditLog, EfAuditLog>()
        .AddScoped<ITransactionRunner, EfTransactionRunner>()
        .AddScoped<OrgScopeService>()
        .AddScoped<SaleMerchant>()
        .AddScoped<LoanApplicationService>()
        .AddSingleton<PaymentCheckProcessor>()
        .BuildServiceProvider();

    /// <summary>The real store, noting each running number asked for (even one a rollback gives back).</summary>
    private sealed class CountingStore(ILoanStore inner, List<string> taken) : ILoanStore
    {
        public Task AddAsync(LoanApplication application, CancellationToken cancellationToken = default) => inner.AddAsync(application, cancellationToken);

        public Task<LoanApplication?> GetAsync(Guid id, CancellationToken cancellationToken = default) => inner.GetAsync(id, cancellationToken);

        public Task<IReadOnlyList<LoanApplication>> ListAsync(LoanFilter filter, CancellationToken cancellationToken = default) =>
            inner.ListAsync(filter, cancellationToken);

        public Task<IReadOnlyList<AwaitingPayment>> AwaitingPaymentAsync(LoanScope scope, DateTime qrExpiresFrom, CancellationToken cancellationToken = default) =>
            inner.AwaitingPaymentAsync(scope, qrExpiresFrom, cancellationToken);

        public Task<long> NextNumberAsync(string name, CancellationToken cancellationToken = default)
        {
            taken.Add(name);
            return inner.NextNumberAsync(name, cancellationToken);
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => inner.SaveChangesAsync(cancellationToken);
    }

    public void Dispose()
    {
        _services.Dispose();
        _connection.Dispose();
    }

    private async Task<T> LoansAsync<T>(Func<LoanApplicationService, Task<T>> step)
    {
        await using var scope = _services.CreateAsyncScope();
        return await step(scope.ServiceProvider.GetRequiredService<LoanApplicationService>());
    }

    private async Task<T> DbAsync<T>(Func<AppDbContext, Task<T>> read)
    {
        await using var scope = _services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task<LoanApplication> RowAsync(Guid id) =>
        DbAsync(db => db.LoanApplications.Include(a => a.Instalments).SingleAsync(a => a.Id == id, Token));

    private Task<LoanApplicationResponse> OpenAsync(Guid id) => LoansAsync(l => l.GetAsync(_store.Id, id, Token));

    /// <summary>An EMI loan showing its QR</summary>
    private async Task<Guid> LoanAtQrAsync(string mode = "QR", long? cashPaisa = null)
    {
        var created = await LoansAsync(l => l.CreateAsync(_store.Id,
            new NewLoanApplicationRequest(_phone.Id, 6, "BANK001", "00115161234", "Ram Bahadur Thapa", "9841234521", null), Token));
        await LoansAsync(l => l.VerifyOtpAsync(_store.Id, created.Id, new VerifyOtpRequest("123456"), Token));
        await LoansAsync(l => l.ChooseDownPaymentAsync(_store.Id, created.Id, new DownPaymentRequest(mode, cashPaisa, null, null), Token));
        return created.Id;
    }

    /// <summary>A VCC sale showing its QR</summary>
    private async Task<Guid> VccAtQrAsync() =>
        (await LoansAsync(l => l.StartVccAsync(_store.Id, new NewVccSaleRequest(_phone.Id, 6, "BANK001", null), Token))).Id;

    private Task<int> CheckAsync() => _checks.RunOnceAsync(Token);

    private Task<long> LastNumberAsync(string name) =>
        DbAsync(db => db.LoanNumberCounters.Where(c => c.Name == name).Select(c => c.Value).SingleAsync(Token));

    private Task<List<AuditLog>> AuditAsync(Guid id, string action) =>
        DbAsync(db => db.AuditLogs.Where(l => l.EntityId == id && l.Action == action).ToListAsync(Token));

    // ── What the bank says ─────────────────────────────────────

    [Fact]
    public async Task A_paid_loan_is_booked_with_nobody_opening_it()
    {
        var id = await LoanAtQrAsync();

        Assert.Equal(1, await CheckAsync());

        var row = await RowAsync(id);
        Assert.Equal(LoanStage.Booked, row.Stage);
        Assert.NotNull(row.QrPaidAt);
        Assert.Matches(@"^LN-\d{6}-0001$", row.LoanAccountNo!);
        Assert.Matches(@"^DOI-\d{6}-\d{4}$", row.DeliveryInvoiceNo!);
        Assert.Equal(6, row.Instalments.Count);
        // By the system: nobody pressed anything
        Assert.Equal(Guid.Empty, Assert.Single(await AuditAsync(id, "loan.booked")).ActorUserId);
        Assert.Equal(0, await CheckAsync());
    }

    [Fact]
    public async Task A_paid_vcc_sale_is_booked_with_a_doi_and_no_loan_account()
    {
        var id = await VccAtQrAsync();

        await CheckAsync();

        var row = await RowAsync(id);
        Assert.Equal((LoanStage.Booked, null, 6), (row.Stage, row.LoanAccountNo, row.Instalments.Count));
        Assert.Matches(@"^DOI-\d{6}-\d{4}$", row.DeliveryInvoiceNo!);
    }

    [Fact]
    public async Task Sales_booked_in_the_background_are_in_the_settlements_and_figures()
    {
        await LoanAtQrAsync();
        await VccAtQrAsync();
        var query = new LoanSettlementQuery("today", null, null, null, null);
        var before = await LoansAsync(l => l.SettlementsAsync(_store.Id, query, Token));

        await CheckAsync();

        var after = await LoansAsync(l => l.SettlementsAsync(_store.Id, query, Token));
        var summary = await LoansAsync(l => l.SummaryAsync(_store.Id, Token));
        Assert.Equal((0, 2), (before.Total, after.Total));
        Assert.Equal(2, summary.SettlementDue.Count);
    }

    [Fact]
    public async Task With_cash_to_take_a_paid_qr_waits_for_the_receipt()
    {
        var id = await LoanAtQrAsync("CASH_AND_QR", 100_000);

        await CheckAsync();

        Assert.Equal((LoanStage.CashPending, null), ((await RowAsync(id)).Stage, (await RowAsync(id)).LoanAccountNo));
        Assert.Single(await AuditAsync(id, "loan.qr_paid"));
        Assert.Equal(0, await CheckAsync());
    }

    [Theory]
    [InlineData(PaymentState.Pending)]
    [InlineData(PaymentState.Failed)]
    public async Task An_unpaid_or_failed_qr_changes_nothing_and_is_asked_about_again(PaymentState state)
    {
        var (loan, vcc) = (await LoanAtQrAsync(), await VccAtQrAsync());
        var before = (await RowAsync(loan)).Version;
        _gateway.Payment = state;

        Assert.Equal(2, await CheckAsync());

        Assert.Equal((LoanStage.DownPaymentPending, before), ((await RowAsync(loan)).Stage, (await RowAsync(loan)).Version));
        Assert.Equal(LoanStage.DownPaymentPending, (await RowAsync(vcc)).Stage);
        _gateway.Payment = PaymentState.Paid;
        Assert.Equal(2, await CheckAsync());
        Assert.Equal((LoanStage.Booked, LoanStage.Booked), ((await RowAsync(loan)).Stage, (await RowAsync(vcc)).Stage));
    }

    // ── The gateway is down, paused, busy or off ───────────────

    [Fact]
    public async Task With_the_gateway_down_nothing_changes_and_the_sales_are_booked_once_its_back()
    {
        var (loan, vcc) = (await LoanAtQrAsync(), await VccAtQrAsync());
        _gateway.Failures["payment"] = new PlusGatewayUnavailableException("down");

        await CheckAsync();
        var stage = (await RowAsync(loan)).Stage;
        _gateway.Failures.Clear();
        await CheckAsync();

        Assert.Equal(LoanStage.DownPaymentPending, stage);
        Assert.Equal((LoanStage.Booked, LoanStage.Booked), ((await RowAsync(loan)).Stage, (await RowAsync(vcc)).Stage));
    }

    [Fact]
    public async Task While_calls_are_paused_nothing_is_asked_and_a_pass_stops_as_soon_as_they_are()
    {
        await LoanAtQrAsync();
        await VccAtQrAsync();
        _gateway.IsAvailable = false;
        Assert.Equal(0, await CheckAsync());

        // Repeated failures pause the calls in the middle of a pass
        _gateway.IsAvailable = true;
        _gateway.DuringPaymentCheck = _ =>
        {
            _gateway.IsAvailable = false;
            throw new PlusGatewayUnavailableException("down");
        };
        Assert.Equal(1, await CheckAsync());
        Assert.Single(_gateway.PaymentChecks);

        // The one that wasn't reached isn't forgotten
        _gateway.DuringPaymentCheck = null;
        _gateway.IsAvailable = true;
        Assert.Equal(2, await CheckAsync());
    }

    [Fact]
    public async Task With_the_gateway_off_the_check_does_nothing()
    {
        var id = await LoanAtQrAsync();
        await using var off = Services(new GatewayOff());

        Assert.Equal(0, await off.GetRequiredService<PaymentCheckProcessor>().RunOnceAsync(Token));

        Assert.Equal(LoanStage.DownPaymentPending, (await RowAsync(id)).Stage);
        Assert.DoesNotContain(_logs.Lines, l => l.Contains("Payment check"));
    }

    [Fact]
    public async Task When_the_gateway_asks_to_slow_down_every_check_waits_as_long_as_it_said()
    {
        await LoanAtQrAsync();
        await VccAtQrAsync();
        _gateway.Failures["payment"] = new PlusGatewayRejectedException(GatewayRejection.SlowDown, retryAfterSeconds: 45);
        Assert.Equal(1, await CheckAsync());

        _gateway.Failures.Clear();
        _clock.Advance(TimeSpan.FromSeconds(44));
        Assert.Equal(0, await CheckAsync());
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(2, await CheckAsync());
    }

    [Fact]
    public async Task One_sales_trouble_doesnt_stop_the_others()
    {
        var (first, second) = (await LoanAtQrAsync(), await VccAtQrAsync());
        var troubled = (await RowAsync(first)).Reference;
        _gateway.DuringPaymentCheck = a => a.Reference == troubled ? throw new InvalidOperationException("boom") : Task.CompletedTask;

        Assert.Equal(2, await CheckAsync());

        Assert.Equal((LoanStage.DownPaymentPending, LoanStage.Booked), ((await RowAsync(first)).Stage, (await RowAsync(second)).Stage));
        Assert.Contains(_logs.Lines, l => l.StartsWith("Error") && l.Contains(first.ToString()) && l.Contains("InvalidOperationException"));
    }

    // ── Two at once ────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task When_the_open_screen_books_it_first_the_pass_carries_on_and_nothing_is_booked_twice(bool vcc)
    {
        var contested = vcc ? await VccAtQrAsync() : await LoanAtQrAsync();
        var other = await VccAtQrAsync();
        var reference = (await RowAsync(contested)).Reference;
        var (accounts, invoices) = (await LastNumberAsync("loan_account"), await LastNumberAsync("delivery_invoice"));
        DuringTheCheckOf(reference, async () => Assert.Equal("BOOKED", (await OpenAsync(contested)).Stage));

        Assert.Equal(2, await CheckAsync());

        var row = await RowAsync(contested);
        Assert.Equal((LoanStage.Booked, 6), (row.Stage, row.Instalments.Count));
        Assert.Equal(LoanStage.Booked, (await RowAsync(other)).Stage);
        Assert.Single(await AuditAsync(contested, "loan.booked"));
        // The one that lost used up no number: one account for the loan, one DOI for each sale
        Assert.Equal((accounts + (vcc ? 0 : 1), invoices + 2), (await LastNumberAsync("loan_account"), await LastNumberAsync("delivery_invoice")));
        Assert.DoesNotContain(_logs.Lines, l => l.StartsWith("Error"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task When_the_check_books_it_first_the_open_screen_shows_it_booked(bool vcc)
    {
        var id = vcc ? await VccAtQrAsync() : await LoanAtQrAsync();
        DuringTheCheckOf((await RowAsync(id)).Reference, async () => Assert.Equal(1, await CheckAsync()));

        var opened = await OpenAsync(id);

        Assert.Equal(("BOOKED", "PAID", 6), (opened.Stage, opened.Qr!.Status, opened.Instalments.Count));
        Assert.Equal((await RowAsync(id)).DeliveryInvoiceNo, opened.Booking!.DeliveryInvoiceNo);
        Assert.Single(await AuditAsync(id, "loan.booked"));
    }

    [Fact]
    public async Task When_the_check_books_it_first_the_check_payment_button_says_it_changed()
    {
        var id = await LoanAtQrAsync();
        DuringTheCheckOf((await RowAsync(id)).Reference, CheckAsync);

        await Assert.ThrowsAsync<ConflictException>(() =>
            LoansAsync(l => l.CompletePaymentAsync(_store.Id, id, new CompletePaymentRequest(null), Token)));

        Assert.Equal((LoanStage.Booked, 1L), ((await RowAsync(id)).Stage, await LastNumberAsync("loan_account")));
        Assert.Single(await AuditAsync(id, "loan.booked"));
    }

    [Fact]
    public async Task A_sale_cancelled_during_the_check_stays_cancelled()
    {
        var id = await LoanAtQrAsync();
        DuringTheCheckOf((await RowAsync(id)).Reference,
            () => LoansAsync(l => l.CancelAsync(_store.Id, id, new CancelLoanRequest("CANCELLED_BY_STORE"), Token)));

        await CheckAsync();

        var row = await RowAsync(id);
        Assert.Equal((LoanStage.Cancelled, null, null), (row.Stage, row.QrPaidAt, row.LoanAccountNo));
        Assert.Contains(_logs.Lines, l => l.Contains("changed by someone else"));
    }

    /// <summary>
    /// The second one must stop at the payment itself. If it got as far as the EMIs, PostgreSQL would
    /// refuse them as duplicates: a server error instead of "someone else changed this" (SQLite
    /// reports the conflict first, so only the order shows it here).
    /// </summary>
    [Fact]
    public async Task The_second_one_stops_before_taking_a_number_or_writing_an_emi()
    {
        var id = await LoanAtQrAsync();
        _numbersTaken.Clear();
        DuringTheCheckOf((await RowAsync(id)).Reference, () => OpenAsync(id));

        await CheckAsync();

        Assert.Equal(["loan_account", "delivery_invoice"], _numbersTaken);
    }

    /// <summary>The first check of this application is overtaken by <paramref name="other"/>, which runs to its end first.</summary>
    private void DuringTheCheckOf(string reference, Func<Task> other) =>
        _gateway.DuringPaymentCheck = async a =>
        {
            if (a.Reference != reference) return;
            _gateway.DuringPaymentCheck = null;
            await other();
        };

    // ── How often, and for how long ────────────────────────────

    [Fact]
    public async Task A_qr_is_checked_every_pass_until_it_expires_then_less_and_less_often()
    {
        await LoanAtQrAsync();
        _gateway.Payment = PaymentState.Pending;
        Assert.Equal((1, 1), (await CheckAsync(), await CheckAsync()));

        // Expired a second ago: once a minute
        _clock.Advance(QrValidFor + TimeSpan.FromSeconds(1));
        Assert.Equal((1, 0), (await CheckAsync(), await CheckAsync()));
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal((1, 0), (await CheckAsync(), await CheckAsync()));

        // Three hours later: every half hour
        _clock.Advance(TimeSpan.FromHours(3));
        Assert.Equal((1, 0), (await CheckAsync(), await CheckAsync()));
        _clock.Advance(TimeSpan.FromMinutes(29));
        Assert.Equal(0, await CheckAsync());
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(1, await CheckAsync());
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(1, 60)]
    [InlineData(15 * 60, 60)]
    [InlineData(15 * 60 + 1, 300)]
    [InlineData(2 * 3600, 300)]
    [InlineData(2 * 3600 + 1, 1800)]
    [InlineData(23 * 3600, 1800)]
    public void The_wait_grows_with_the_age_of_the_qr(int secondsSinceExpiry, int waitSeconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(waitSeconds), PaymentCheckSettings.IntervalFor(TimeSpan.FromSeconds(secondsSinceExpiry)));
    }

    [Theory]
    [InlineData(24)]
    [InlineData(2)]
    public async Task Checking_stops_after_the_configured_time_and_a_late_payment_before_that_counts(int hours)
    {
        _settings.KeepCheckingHours = hours;
        var (late, tooLate) = (await LoanAtQrAsync(), await VccAtQrAsync());
        await DbAsync(db => db.LoanApplications.Where(a => a.Id == tooLate)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.QrExpiresAt, a => a.QrExpiresAt!.Value.AddMinutes(-2)), Token));

        _clock.Advance(QrValidFor + TimeSpan.FromHours(hours) - TimeSpan.FromMinutes(1));
        Assert.Equal(1, await CheckAsync());

        Assert.Equal((LoanStage.Booked, LoanStage.DownPaymentPending), ((await RowAsync(late)).Stage, (await RowAsync(tooLate)).Stage));
        // Opening it still asks, as before
        Assert.Equal("BOOKED", (await OpenAsync(tooLate)).Stage);
    }

    [Fact]
    public async Task Only_sales_waiting_for_a_qr_the_bank_knows_are_asked_about()
    {
        var beforeGateway = await LoanAtQrAsync();
        await DbAsync(db => db.LoanApplications.Where(a => a.Id == beforeGateway)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.GatewayReference, (string?)null), Token));
        var cancelled = await VccAtQrAsync();
        await LoansAsync(l => l.CancelAsync(_store.Id, cancelled, new CancelLoanRequest("CANCELLED_BY_STORE"), Token));
        await LoansAsync(l => l.CreateAsync(_store.Id,
            new NewLoanApplicationRequest(_phone.Id, 6, "BANK001", "00115161234", "Ram Bahadur Thapa", "9841234521", null), Token));

        Assert.Equal(0, await CheckAsync());
        Assert.Empty(_gateway.PaymentChecks);
    }

    [Fact]
    public async Task A_full_pass_leaves_the_rest_for_the_next_one()
    {
        for (var i = 0; i < PaymentCheckProcessor.BatchSize + 3; i++) await VccAtQrAsync();
        _gateway.Payment = PaymentState.Pending;

        Assert.Equal(PaymentCheckProcessor.BatchSize, await CheckAsync());
        await CheckAsync();

        // Nobody waits behind sales that were already asked about
        Assert.Equal(PaymentCheckProcessor.BatchSize + 3, _gateway.PaymentChecks.Distinct().Count());
    }
}
