using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Application.Features.Lending.Applications;
using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Application.Features.Organisations.Places;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Authentication;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Infrastructure.Persistence.Interceptors;
using PermissionApp.Infrastructure.PlusGateway.Off;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Lending;

public sealed class LoanApplicationServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private readonly MemoryFileStorage _files = new();
    private readonly FakePlusGateway _gateway = new();
    private readonly LoanApplicationService _loans;
    private readonly Tenant _kingsway;
    private readonly User _fintara;
    private readonly User _kingswayUser;
    private readonly User _himalUser;
    private readonly Product _iphone;
    private readonly Product _samsung;
    private readonly Product _tv;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public LoanApplicationServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(new AuditableEntitySaveChangesInterceptor(new HttpContextAccessor()))
            .Options);
        _db.Database.EnsureCreated();

        _kingsway = Tenant.CreateMerchant("Kingsway Mobiles", "MER-001", "123456789", "9800000000", "owner@kingsway.test");
        var himal = Tenant.CreateMerchant("Himal Traders", "MER-002", "987654321", "9800000001", "owner@himal.test");
        _db.Tenants.AddRange(_kingsway, himal);
        _fintara = NewUser("root", UserType.SuperAdmin, null);
        _kingswayUser = NewUser("kingsway", UserType.Merchant, _kingsway.Id);
        _himalUser = NewUser("himal", UserType.Merchant, himal.Id);
        _db.Users.AddRange(_fintara, _kingswayUser, _himalUser);

        var mobiles = new ProductCategory("mobiles", "Mobile phones", needsImei: true);
        var tvs = new ProductCategory("tv", "Televisions", needsImei: false);
        _db.ProductCategories.AddRange(mobiles, tvs);
        _iphone = new Product(null, mobiles.Id, "IP-16", "Apple iPhone 16 (128 GB)", "Apple", 187_499m, "A3287", []);
        _samsung = new Product(null, mobiles.Id, "SM-A56", "Samsung Galaxy A56", "Samsung", 69_999m, null, []);
        _tv = new Product(null, tvs.Id, "LG-55UHD", "LG 55\" UHD Smart TV", "LG", 112_499m, null, []);
        _db.Products.AddRange(_iphone, _samsung, _tv);
        _db.SaveChanges();

        _protector = new AesGcmSecretProtector(Options.Create(new TwoFactorSettings
        {
            EncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            Issuer = "Fintara"
        }));
        _loans = Service(_gateway, new EfAuditLog(_db));
    }

    private readonly AesGcmSecretProtector _protector;

    private readonly VccSettings _vcc = new();

    private LoanApplicationService Service(IPlusGatewayClient gateway, IAuditLog audit) => new(
        new EfLoanStore(_db), gateway,
        new SaleMerchant(new EfTenantRepository(_db), new EfBranchRepository(_db)),
        new EfProductStore(_db), new EfUserRepository(_db), new EfTenantRepository(_db), _protector, audit,
        new EfTransactionRunner(_db), _files, _clock,
        new OrgScopeService(new EfOrgPlaceStore(_db)), Options.Create(_vcc));

    /// <summary>The same service, with an audit log that fails for one action.</summary>
    private LoanApplicationService WithAuditFailingOn(string action) => Service(_gateway, new FailingAuditLog(new EfAuditLog(_db), action));

    private sealed class FailingAuditLog(IAuditLog inner, string failOn) : IAuditLog
    {
        public Task WriteAsync(Guid actorUserId, string action, string entityType, Guid? entityId, object? details = null,
            CancellationToken cancellationToken = default) =>
            action == failOn
                ? throw new OperationCanceledException("The request was aborted while writing the audit row.")
                : inner.WriteAsync(actorUserId, action, entityType, entityId, details, cancellationToken);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private static User NewUser(string username, UserType type, Guid? organisationId) =>
        new(username, $"{username}@example.test", "hash", "Test", "User", "9800000009", type, organisationId);

    private static NewLoanApplicationRequest Request(Product product, string account = "00115161234", int tenure = 6, long? discount = null) =>
        new(product.Id, tenure, "BANK001", account, "Ram Bahadur Thapa", "9841234521", discount);

    private Task<LoanApplicationResponse> CreateAsync(Product product, User? by = null, string account = "00115161234") =>
        _loans.CreateAsync((by ?? _kingswayUser).Id, Request(product, account), Token);

    /// <summary>Verified: the bank's decision comes back with it</summary>
    private async Task<LoanApplicationResponse> DecidedAsync(Product product)
    {
        var created = await CreateAsync(product);
        return await _loans.VerifyOtpAsync(_kingswayUser.Id, created.Id, new VerifyOtpRequest("123456"), Token);
    }

    private Task<LoanApplication> RowAsync(Guid id) => _db.LoanApplications.AsNoTracking().SingleAsync(a => a.Id == id, Token);

    private Task<LoanApplicationResponse> PayByQrAsync(Guid id, string imei = "352099012345678") =>
        _loans.ChooseDownPaymentAsync(_kingswayUser.Id, id, new DownPaymentRequest("QR", null, new DeviceInput(imei), null), Token);

    // ── Creating ───────────────────────────────────────────────

    [Fact]
    public async Task A_new_application_is_saved_once_the_bank_has_texted_the_code()
    {
        var app = await CreateAsync(_samsung);

        Assert.Equal("OTP_SENT", app.Stage);
        Assert.Matches(@"^AP-\d{6}-0001$", app.Reference);
        // 80% of Rs 69,999 in whole rupees is Rs 55,999; 6 EMIs of Rs 9,333
        Assert.Equal((5_599_900L, 1_400_000L, 933_300L), (app.Plan.LoanPaisa, app.Plan.DownPaymentPaisa, app.Plan.EmiPaisa));
        Assert.Equal("98XXXXX4521", app.Otp!.SentTo);
        Assert.Equal(("•••• 1234", "98XXXXX521"), (app.Customer.AccountNoMasked, app.Customer.MobileMasked));
        Assert.Equal(("MER-001", "Kingsway Mobiles"), (app.Store.Code, app.Store.Name));
        Assert.Equal("GW0000000001", (await RowAsync(app.Id)).GatewayReference);
        // The bank gets the real numbers; only they are stored encrypted
        Assert.Equal(("00115161234", "9841234521"), (_gateway.LastOtp!.Value.Account, _gateway.LastOtp.Value.Mobile));
    }

    [Fact]
    public async Task When_the_gateway_cant_send_the_code_nothing_is_saved()
    {
        _gateway.Failures["otp"] = new PlusGatewayUnavailableException("down");

        await Assert.ThrowsAsync<PlusGatewayUnavailableException>(() => CreateAsync(_samsung));

        Assert.False(await _db.LoanApplications.AnyAsync(Token));
    }

    [Fact]
    public async Task The_account_number_and_mobile_are_stored_encrypted()
    {
        var app = await CreateAsync(_samsung);

        var row = await _db.LoanApplications.AsNoTracking().SingleAsync(a => a.Id == app.Id, Token);
        Assert.DoesNotContain("00115161234", row.AccountNumberEnc);
        Assert.DoesNotContain("9841234521", row.MobileEnc);
    }

    [Fact]
    public async Task A_discount_comes_off_the_price_before_the_plan_is_worked_out()
    {
        var app = await _loans.CreateAsync(_kingswayUser.Id, Request(_samsung, discount: 999_900), Token);

        // Rs 69,999 less Rs 9,999 is Rs 60,000, of which 80% is financed
        Assert.Equal((4_800_000L, 1_200_000L, 999_900L), (app.Plan.LoanPaisa, app.Plan.DownPaymentPaisa, app.Plan.DiscountPaisa));
    }

    [Fact]
    public async Task An_inactive_product_and_an_unknown_bank_are_refused()
    {
        _samsung.SetActive(false);
        await _db.SaveChangesAsync(Token);

        var inactive = await Assert.ThrowsAsync<ConflictException>(() => CreateAsync(_samsung));
        var bank = await Assert.ThrowsAsync<ConflictException>(() =>
            _loans.CreateAsync(_kingswayUser.Id, Request(_iphone) with { BankId = "BANK999" }, Token));

        Assert.Contains("productId", inactive.FieldErrors.Keys);
        Assert.Contains("bankId", bank.FieldErrors.Keys);
    }

    // ── The bank's decision ────────────────────────────────────

    [Fact]
    public async Task The_bank_answers_as_soon_as_the_code_is_verified()
    {
        var created = await CreateAsync(_samsung);
        var decided = await _loans.VerifyOtpAsync(_kingswayUser.Id, created.Id, new VerifyOtpRequest("654321"), Token);

        Assert.Equal("PRE_APPROVED", decided.Stage);
        Assert.Matches(@"^LA-\d+$", decided.EligibilityNo!);
        Assert.Matches(@"^PA-\d{6}-\d{4}$", decided.Offer!.PreApprovalNo!);
        Assert.Null(decided.Offer.EligibleLoanPaisa);
    }

    [Fact]
    public async Task A_declined_application_is_rejected_with_the_banks_reason_or_ours()
    {
        _gateway.Decision = new BankDecision(false, null, "The customer’s credit limit is used up.");
        var withReason = await DecidedAsync(_samsung);
        _gateway.Decision = new BankDecision(false, null, null);
        var withoutReason = await DecidedAsync(_samsung);

        Assert.Equal(("REJECTED", "BANK_REJECTED"), (withReason.Stage, withReason.CloseReason));
        Assert.Equal("The customer’s credit limit is used up.", withReason.CloseReasonText);
        Assert.Equal(LoanRules.NotEligible, withoutReason.CloseReasonText);
    }

    [Fact]
    public async Task A_wrong_code_leaves_the_application_waiting_for_the_code()
    {
        var created = await CreateAsync(_samsung);

        var wrong = await Assert.ThrowsAsync<PlusGatewayRejectedException>(() =>
            _loans.VerifyOtpAsync(_kingswayUser.Id, created.Id, new VerifyOtpRequest(FakePlusGateway.WrongCode), Token));

        Assert.Equal(GatewayRejection.WrongCode, wrong.Reason);
        var row = await RowAsync(created.Id);
        Assert.Equal((LoanStage.OtpSent, null), (row.Stage, row.EligibilityNo));
    }

    [Fact]
    public async Task Verifying_twice_is_refused()
    {
        var created = await CreateAsync(_samsung);
        await _loans.VerifyOtpAsync(_kingswayUser.Id, created.Id, new VerifyOtpRequest("123456"), Token);

        await Assert.ThrowsAsync<ConflictException>(() =>
            _loans.VerifyOtpAsync(_kingswayUser.Id, created.Id, new VerifyOtpRequest("123456"), Token));
    }

    // ── Partial approval ───────────────────────────────────────

    [Fact]
    public async Task A_partial_approval_raises_the_down_payment_when_accepted()
    {
        // The TV is Rs 1,12,499; the bank lends Rs 50,000 of the Rs 89,999 asked for
        _gateway.Decision = new BankDecision(true, 5_000_000, null);
        var offered = await DecidedAsync(_tv);
        Assert.Equal(("PRE_APPROVED", 5_000_000L), (offered.Stage, offered.Offer!.EligibleLoanPaisa!.Value));

        await Assert.ThrowsAsync<ConflictException>(() => PayByQrAsync(offered.Id));
        var accepted = await _loans.AcceptRevisedOfferAsync(_kingswayUser.Id, offered.Id, Token);

        Assert.Equal((5_000_000L, 11_249_900L - 5_000_000L), (accepted.Plan.LoanPaisa, accepted.Plan.DownPaymentPaisa));
        Assert.NotNull(accepted.Offer!.RevisedAcceptedAt);
        Assert.Equal(8_999_900L, (await RowAsync(offered.Id)).RequestedLoanPaisa);

        await Assert.ThrowsAsync<ConflictException>(() => _loans.AcceptRevisedOfferAsync(_kingswayUser.Id, offered.Id, Token));
        Assert.Equal("DOWN_PAYMENT_PENDING", (await PayByQrAsync(offered.Id)).Stage);
        Assert.Equal(accepted.Plan.DownPaymentPaisa, _gateway.LastQr!.Value.AmountPaisa);
    }

    // ── Down payment and booking ───────────────────────────────

    [Fact]
    public async Task Paying_the_qr_books_the_loan_with_its_numbers_and_schedule()
    {
        var approved = await DecidedAsync(_samsung);
        var pending = await PayByQrAsync(approved.Id);
        var booked = await _loans.CompletePaymentAsync(_kingswayUser.Id, approved.Id, new CompletePaymentRequest(null), Token);

        Assert.Equal(("DOWN_PAYMENT_PENDING", "WAITING"), (pending.Stage, pending.Qr!.Status));
        Assert.Equal("BOOKED", booked.Stage);
        Assert.Matches(@"^DOI-\d{6}-\d{4}$", booked.Booking!.DeliveryInvoiceNo!);
        Assert.Matches(@"^LN-\d{6}-0001$", booked.Booking.LoanAccountNo);
        Assert.Equal("PAY-GW0000000001", booked.Qr!.QrRef);
        Assert.Equal(("352099012345678", "PAID"), (booked.Device!.Imei, booked.Qr!.Status));
        Assert.Equal(pending.Plan.DownPaymentPaisa, _gateway.LastQr!.Value.AmountPaisa);
        Assert.Equal(6, booked.Instalments.Count);
        Assert.Equal(booked.Plan.LoanPaisa, booked.Instalments.Sum(i => i.AmountPaisa));
    }

    [Fact]
    public async Task An_unpaid_qr_isnt_booked_and_a_failed_one_says_so()
    {
        var approved = await DecidedAsync(_samsung);
        await PayByQrAsync(approved.Id);

        _gateway.Payment = PaymentState.Pending;
        var pending = await Assert.ThrowsAsync<ConflictException>(() =>
            _loans.CompletePaymentAsync(_kingswayUser.Id, approved.Id, new CompletePaymentRequest(null), Token));
        _gateway.Payment = PaymentState.Failed;
        var failed = await Assert.ThrowsAsync<ConflictException>(() =>
            _loans.CompletePaymentAsync(_kingswayUser.Id, approved.Id, new CompletePaymentRequest(null), Token));

        Assert.Equal((LoanRules.NotPaidYet, LoanRules.PaymentFailed), (pending.Message, failed.Message));
        Assert.Equal(LoanStage.DownPaymentPending, (await RowAsync(approved.Id)).Stage);
    }

    [Fact]
    public async Task Opening_the_application_books_it_once_the_customer_has_paid()
    {
        var approved = await DecidedAsync(_samsung);
        _gateway.Payment = PaymentState.Pending;
        await PayByQrAsync(approved.Id);
        var waiting = await _loans.GetAsync(_kingswayUser.Id, approved.Id, Token);

        _gateway.Payment = PaymentState.Paid;
        var booked = await _loans.GetAsync(_kingswayUser.Id, approved.Id, Token);

        Assert.Equal(("DOWN_PAYMENT_PENDING", "WAITING"), (waiting.Stage, waiting.Qr!.Status));
        Assert.Equal(("BOOKED", "PAID"), (booked.Stage, booked.Qr!.Status));
        // Booked by the system, not by whoever had the page open
        Assert.True(await _db.AuditLogs.AnyAsync(l => l.Action == "loan.booked" && l.ActorUserId == Guid.Empty, Token));
    }

    [Fact]
    public async Task The_application_still_opens_when_the_gateway_is_down()
    {
        var approved = await DecidedAsync(_samsung);
        await PayByQrAsync(approved.Id);
        _gateway.Failures["payment"] = new PlusGatewayUnavailableException("down");

        var opened = await _loans.GetAsync(_kingswayUser.Id, approved.Id, Token);

        Assert.Equal(("DOWN_PAYMENT_PENDING", "WAITING"), (opened.Stage, opened.Qr!.Status));
    }

    [Fact]
    public async Task An_application_from_before_the_bank_connection_cant_continue_and_is_left_as_it_was()
    {
        var created = await CreateAsync(_samsung);
        await _db.Database.ExecuteSqlRawAsync("UPDATE \"LoanApplications\" SET \"GatewayReference\" = NULL", Token);
        _db.ChangeTracker.Clear();
        var before = await RowAsync(created.Id);

        var refused = await Assert.ThrowsAsync<ConflictException>(() =>
            _loans.VerifyOtpAsync(_kingswayUser.Id, created.Id, new VerifyOtpRequest("123456"), Token));
        var opened = await _loans.GetAsync(_kingswayUser.Id, created.Id, Token);

        Assert.Equal(LoanRules.StartedBeforeGateway, refused.Message);
        Assert.DoesNotContain("verify", _gateway.Calls);
        Assert.Equal("OTP_SENT", opened.Stage);
        var after = await RowAsync(created.Id);
        Assert.Equal((before.Stage, before.Version, before.UpdatedAt), (after.Stage, after.Version, after.UpdatedAt));
    }

    [Fact]
    public async Task With_loans_off_the_rest_works_and_only_new_sales_are_refused()
    {
        var made = await CreateAsync(_samsung);
        var off = Service(new GatewayOff(), new EfAuditLog(_db));

        var list = await off.ListAsync(_kingswayUser.Id, new LoanListQuery(null, null, null, null, null, null, null, null, null, null, null, null), Token);
        var summary = await off.SummaryAsync(_kingswayUser.Id, Token);
        var opened = await off.GetAsync(_kingswayUser.Id, made.Id, Token);

        Assert.Single(list.Items);
        Assert.Single(summary.Recent);
        Assert.Equal("OTP_SENT", opened.Stage);
        await Assert.ThrowsAsync<PlusGatewayUnavailableException>(() =>
            off.CreateAsync(_kingswayUser.Id, Request(_samsung), Token));
        await Assert.ThrowsAsync<PlusGatewayUnavailableException>(() =>
            off.VerifyOtpAsync(_kingswayUser.Id, made.Id, new VerifyOtpRequest("123456"), Token));
    }

    [Fact]
    public async Task With_cash_to_take_the_qr_first_then_the_receipt_books_the_loan()
    {
        var approved = await DecidedAsync(_samsung);
        await _loans.ChooseDownPaymentAsync(_kingswayUser.Id, approved.Id,
            new DownPaymentRequest("CASH_AND_QR", 1_000_000, new DeviceInput("352099012345678"), null), Token);

        var cashPending = await _loans.CompletePaymentAsync(_kingswayUser.Id, approved.Id, new CompletePaymentRequest(null), Token);
        var noReceipt = await Assert.ThrowsAsync<ConflictException>(() =>
            _loans.CompletePaymentAsync(_kingswayUser.Id, approved.Id, new CompletePaymentRequest(" "), Token));
        var booked = await _loans.CompletePaymentAsync(_kingswayUser.Id, approved.Id, new CompletePaymentRequest("R-1204"), Token);

        Assert.Equal("CASH_PENDING", cashPending.Stage);
        Assert.Contains("receiptNo", noReceipt.FieldErrors.Keys);
        Assert.Equal(("BOOKED", "R-1204", 400_000L), (booked.Stage, booked.DownPayment!.CashReceiptNo, booked.DownPayment.QrPaisa));
    }

    [Fact]
    public async Task A_phone_needs_its_imei_or_the_stores_agreement_to_go_without()
    {
        var approved = await DecidedAsync(_samsung);

        var missing = await Assert.ThrowsAsync<ConflictException>(() =>
            _loans.ChooseDownPaymentAsync(_kingswayUser.Id, approved.Id, new DownPaymentRequest("QR", null, null, null), Token));
        var badImei = await Assert.ThrowsAsync<ConflictException>(() => PayByQrAsync(approved.Id, imei: "1234"));
        var waived = await _loans.ChooseDownPaymentAsync(_kingswayUser.Id, approved.Id,
            new DownPaymentRequest("QR", null, null, new WaiverInput("I agree to sell this product without its IMEI number.")), Token);

        Assert.Contains("imei", missing.FieldErrors.Keys);
        Assert.Contains("imei", badImei.FieldErrors.Keys);
        Assert.Null(waived.Device);
        Assert.Equal("Test User (kingsway)", waived.DeviceWaiver!.AgreedBy);
    }

    [Fact]
    public async Task A_tv_can_go_without_its_serial_number()
    {
        var approved = await DecidedAsync(_tv);

        var chosen = await _loans.ChooseDownPaymentAsync(_kingswayUser.Id, approved.Id, new DownPaymentRequest("QR", null, null, null), Token);

        Assert.Equal(("DOWN_PAYMENT_PENDING", "Serial Number"), (chosen.Stage, chosen.Product.DeviceLabel));
    }

    // ── Cancelling and scope ───────────────────────────────────

    [Fact]
    public async Task Cancelling_keeps_the_application_and_a_booked_loan_cant_be_cancelled()
    {
        var first = await CreateAsync(_samsung);
        var cancelled = await _loans.CancelAsync(_kingswayUser.Id, first.Id, new CancelLoanRequest("EDITED_BY_STORE"), Token);

        Assert.Equal(("CANCELLED", "EDITED_BY_STORE"), (cancelled.Stage, cancelled.CloseReason));
        Assert.True(await _db.LoanApplications.AnyAsync(a => a.Id == first.Id, Token));

        var approved = await DecidedAsync(_samsung);
        await PayByQrAsync(approved.Id);
        await _loans.CompletePaymentAsync(_kingswayUser.Id, approved.Id, new CompletePaymentRequest(null), Token);
        await Assert.ThrowsAsync<ConflictException>(() =>
            _loans.CancelAsync(_kingswayUser.Id, approved.Id, new CancelLoanRequest(null), Token));
    }

    [Fact]
    public async Task A_merchant_sees_only_its_own_applications_and_fintara_sees_all()
    {
        var kingsway = await CreateAsync(_samsung);
        var himal = await CreateAsync(_samsung, by: _himalUser);

        await Assert.ThrowsAsync<NotFoundException>(() => _loans.GetAsync(_himalUser.Id, kingsway.Id, Token));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            _loans.CancelAsync(_himalUser.Id, kingsway.Id, new CancelLoanRequest(null), Token));

        var mine = await _loans.ListAsync(_kingswayUser.Id, new LoanListQuery(null, null, null, null, null, null, null, null, null, null, null, null), Token);
        var all = await _loans.ListAsync(_fintara.Id, new LoanListQuery(null, null, null, null, null, null, null, null, null, null, null, null), Token);
        Assert.Equal([kingsway.Id], mine.Items.Select(i => i.Id));
        Assert.Equal(new[] { kingsway.Id, himal.Id }.Order(), all.Items.Select(i => i.Id).Order());
        Assert.NotEqual(kingsway.Reference, himal.Reference);
    }

    // ── Lists, settlements and the summary ─────────────────────

    [Fact]
    public async Task Lists_count_by_status_and_leave_out_closed_applications()
    {
        await CreateAsync(_samsung);
        await DecidedAsync(_samsung);
        _gateway.Decision = new BankDecision(false, null, null);
        await DecidedAsync(_samsung); // not eligible

        var list = await _loans.ListAsync(_kingswayUser.Id, new LoanListQuery(null, "PRE_APPROVED", null, null, null, null, null, null, null, null, null, null), Token);

        Assert.Equal(new LoanStatusCounts(2, 1, 1, 0), list.Counts);
        Assert.Single(list.Items);
        Assert.Equal("Mobile phones", list.Items[0].CategoryName);
    }

    [Fact]
    public async Task Booked_loans_are_due_for_settlement_with_the_service_fee_and_vat()
    {
        var approved = await DecidedAsync(_samsung);
        await PayByQrAsync(approved.Id);
        await _loans.CompletePaymentAsync(_kingswayUser.Id, approved.Id, new CompletePaymentRequest(null), Token);

        var settlements = await _loans.SettlementsAsync(_kingswayUser.Id, new LoanSettlementQuery("today", null, null, null, null), Token);
        var settled = await _loans.SettlementsAsync(_kingswayUser.Id, new LoanSettlementQuery("today", null, "SETTLED", null, null), Token);
        var summary = await _loans.SummaryAsync(_kingswayUser.Id, Token);

        var row = Assert.Single(settlements.Items);
        // Loan Rs 55,999 + QR Rs 14,000 − 10% fee Rs 5,599.90 − 13% VAT on it Rs 727.99
        Assert.Equal((559_990L, 72_799L, 5_599_900L + 1_400_000L - 559_990L - 72_799L), (row.ServiceFeePaisa, row.VatPaisa, row.SettlementPaisa));
        Assert.Empty(settled.Items);
        Assert.Equal((1, 5_599_900L), (summary.SettlementDue.Count, summary.SettlementDue.LoanPaisa));
        Assert.Equal((1, 1), (summary.Today.Booked, summary.EmiSales.Single(s => s.Range == "today").Count));
    }

    [Theory]
    [InlineData("9841234521", true)]
    [InlineData("9741234521", true)]
    [InlineData("9641234521", false)]
    [InlineData("984123452", false)]
    public void The_mobile_must_be_a_10_digit_98_or_97_number(string mobile, bool valid)
    {
        var request = new NewLoanApplicationRequest(Guid.NewGuid(), 6, "BANK001", "00115161234", "Ram Thapa", mobile, null);
        Assert.Equal(valid, new NewLoanApplicationValidator().Validate(request).IsValid);
    }

    // ── Settling ───────────────────────────────────────────────

    private static readonly byte[] Pdf = "%PDF-1.7\n test document"u8.ToArray();
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    private static LoanDocumentUpload Upload(byte[] bytes, string name) => new(new MemoryStream(bytes), bytes.Length, name);

    private async Task<LoanApplicationResponse> BookedAsync()
    {
        var approved = await DecidedAsync(_samsung);
        await PayByQrAsync(approved.Id);
        return await _loans.CompletePaymentAsync(_kingswayUser.Id, approved.Id, new CompletePaymentRequest(null), Token);
    }

    private Task<LoanApplicationResponse> SettleAsync(Guid id, User? by = null) =>
        _loans.SettleAsync((by ?? _kingswayUser).Id, id, Upload(Pdf, "DOI signed.pdf"), Upload(Png, "vat-bill.png"), Token);

    [Fact]
    public async Task A_booked_loan_is_settled_once_with_both_documents_kept_privately()
    {
        var booked = await BookedAsync();

        var settled = await SettleAsync(booked.Id);
        var again = await Assert.ThrowsAsync<ConflictException>(() => SettleAsync(booked.Id));

        Assert.Equal(("DOI signed.pdf", "vat-bill.png", "Test User (kingsway)"),
            (settled.Settlement!.DoiFileName, settled.Settlement.BillFileName, settled.Settlement.SettledBy));
        Assert.Contains("already settled", again.Message);
        Assert.Equal(2, _files.Keys.Count);
        Assert.All(_files.Keys, key => Assert.StartsWith($"loan-documents/{booked.Id:N}/", key));

        var doi = await _loans.DocumentAsync(_kingswayUser.Id, booked.Id, "doi", Token);
        using var bytes = new MemoryStream();
        await doi.Content.CopyToAsync(bytes, Token);
        Assert.Equal(Pdf, bytes.ToArray());
        Assert.Equal(("application/pdf", "DOI signed.pdf"), (doi.ContentType, doi.FileName));
        Assert.Equal("image/png", (await _loans.DocumentAsync(_fintara.Id, booked.Id, "vat-bill", Token)).ContentType);
    }

    [Fact]
    public async Task Settled_loans_move_from_to_settle_to_settled()
    {
        var booked = await BookedAsync();
        await SettleAsync(booked.Id);

        var pending = await _loans.SettlementsAsync(_kingswayUser.Id, new LoanSettlementQuery("today", null, "PENDING", null, null), Token);
        var settled = await _loans.SettlementsAsync(_kingswayUser.Id, new LoanSettlementQuery("today", null, "SETTLED", null, null), Token);
        var summary = await _loans.SummaryAsync(_kingswayUser.Id, Token);
        var reports = await _loans.ListAsync(_kingswayUser.Id, new LoanListQuery(null, null, null, null, null, null, null, null, null, null, null, null), Token);

        Assert.Empty(pending.Items);
        var row = Assert.Single(settled.Items);
        Assert.Equal(("SETTLED", "DOI signed.pdf", "vat-bill.png"), (row.SettlementState, row.DoiFileName, row.BillFileName));
        Assert.NotNull(row.Loan.SettledAt);
        Assert.Equal(0, summary.SettlementDue.Count);
        Assert.Equal(1, summary.EmiSales.Single(s => s.Range == "today").Count);
        Assert.Equal(booked.Id, Assert.Single(reports.Items).Id);
    }

    /// <summary>First, last and user names at their 100-character column limits: about 304 characters together</summary>
    private User LongNamedKingswayUser()
    {
        var user = new User(new string('u', 100), "long@example.test", "hash", new string('F', 100), new string('L', 100),
            "9800000010", UserType.Merchant, _kingsway.Id);
        _db.Users.Add(user);
        _db.SaveChanges();
        return user;
    }

    /// <summary>Once the loan is saved as settled, its documents must stay, whatever fails afterwards.</summary>
    [Fact]
    public async Task A_failure_after_the_settlement_is_saved_keeps_both_documents()
    {
        var booked = await BookedAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WithAuditFailingOn("loan.settled").SettleAsync(
            _kingswayUser.Id, booked.Id, Upload(Pdf, "DOI signed.pdf"), Upload(Png, "vat-bill.png"), Token));

        _db.ChangeTracker.Clear();
        var stored = await _db.LoanApplications.AsNoTracking().SingleAsync(a => a.Id == booked.Id, Token);
        Assert.NotNull(stored.SettledAt);
        Assert.Equal(2, _files.Keys.Count);
        Assert.Equal("application/pdf", (await _loans.DocumentAsync(_kingswayUser.Id, booked.Id, "doi", Token)).ContentType);
        Assert.Equal("image/png", (await _loans.DocumentAsync(_kingswayUser.Id, booked.Id, "vat-bill", Token)).ContentType);
    }

    [Fact]
    public async Task A_failed_save_still_leaves_no_stray_documents()
    {
        var booked = await BookedAsync();
        // Another tab settled it first: this save is the one that fails
        await _db.Database.ExecuteSqlRawAsync(
            "UPDATE LoanApplications SET Version = Version + 1 WHERE Id = {0}", [booked.Id], Token);

        await Assert.ThrowsAnyAsync<Exception>(() => SettleAsync(booked.Id));

        Assert.Empty(_files.Keys);
    }

    /// <summary>Keeping the last 255 characters must not start halfway through an emoji.</summary>
    [Fact]
    public async Task A_long_file_name_is_never_cut_through_the_middle_of_a_character()
    {
        var booked = await BookedAsync();
        // 260 units: the cut at 260 - 255 = 5 lands on the emoji's second half
        var name = "xxxx" + "😀" + new string('a', 250) + ".pdf";

        var settled = await _loans.SettleAsync(_kingswayUser.Id, booked.Id, Upload(Pdf, name), Upload(Png, "vat-bill.png"), Token);

        Assert.Equal(new string('a', 250) + ".pdf", settled.Settlement!.DoiFileName);
    }

    [Fact]
    public async Task Settling_with_a_very_long_name_stores_200_characters()
    {
        var booked = await BookedAsync();

        var settled = await SettleAsync(booked.Id, by: LongNamedKingswayUser());

        Assert.Equal(200, settled.Settlement!.SettledBy.Length);
        Assert.StartsWith(new string('F', 100) + " " + new string('L', 99), settled.Settlement.SettledBy);
        var stored = await _db.LoanApplications.AsNoTracking().SingleAsync(a => a.Id == booked.Id, Token);
        Assert.Equal(200, stored.SettledBy!.Length);
    }

    /// <summary>The cut must not split an emoji (two UTF-16 units) and leave half of it.</summary>
    [Fact]
    public void A_long_name_is_never_cut_through_the_middle_of_a_character()
    {
        // "F"×100, a space, then "L"×98: the emoji takes units 199 and 200, right on the limit
        var user = new User("someone", "someone@example.test", "hash", new string('F', 100), new string('L', 98) + "😀",
            "9800000011", UserType.Merchant, _kingsway.Id);

        var label = LoanRules.PersonLabel(user);

        Assert.True(label.Length <= LoanRules.MaxPersonLabelLength);
        Assert.False(char.IsHighSurrogate(label[^1]), "the label ends in half an emoji");
        Assert.Equal(new string('F', 100) + " " + new string('L', 98), label);
    }

    [Fact]
    public async Task Agreeing_to_the_imei_waiver_with_a_very_long_name_stores_200_characters()
    {
        var approved = await DecidedAsync(_samsung);

        var waived = await _loans.ChooseDownPaymentAsync(LongNamedKingswayUser().Id, approved.Id,
            new DownPaymentRequest("QR", null, null, new WaiverInput("I agree to sell this product without its IMEI number.")), Token);

        Assert.Equal(200, waived.DeviceWaiver!.AgreedBy.Length);
    }

    [Fact]
    public async Task A_settled_loan_stays_in_applications_and_counts_as_approved()
    {
        var booked = await BookedAsync();
        var all = new LoanListQuery(null, null, null, null, null, null, null, null, null, null, null, null);
        var before = await _loans.ListAsync(_kingswayUser.Id, all, Token);

        await SettleAsync(booked.Id);
        var after = await _loans.ListAsync(_kingswayUser.Id, all, Token);
        var approvedOnly = await _loans.ListAsync(_kingswayUser.Id, all with { Status = "APPROVED" }, Token);
        var summary = await _loans.SummaryAsync(_kingswayUser.Id, Token);

        Assert.Equal(1, before.Counts.Approved);
        Assert.Equal(before.Counts.Approved, after.Counts.Approved);
        Assert.Equal(before.Counts.All, after.Counts.All);
        var row = Assert.Single(after.Items, i => i.Id == booked.Id);
        Assert.NotNull(row.SettledAt);
        Assert.Contains(approvedOnly.Items, i => i.Id == booked.Id);
        Assert.Contains(summary.Recent, i => i.Id == booked.Id);
    }

    [Fact]
    public async Task Only_a_booked_loan_can_be_settled_and_only_with_a_pdf_jpg_or_png()
    {
        var approved = await DecidedAsync(_samsung);
        await Assert.ThrowsAsync<ConflictException>(() => SettleAsync(approved.Id));

        var booked = await BookedAsync();
        var missing = await Assert.ThrowsAsync<ConflictException>(() =>
            _loans.SettleAsync(_kingswayUser.Id, booked.Id, Upload(Pdf, "doi.pdf"), null, Token));
        var wrongType = await Assert.ThrowsAsync<ConflictException>(() =>
            _loans.SettleAsync(_kingswayUser.Id, booked.Id, Upload("hello"u8.ToArray(), "doi.pdf"), Upload(Png, "bill.png"), Token));
        var tooBig = await Assert.ThrowsAsync<ConflictException>(() =>
            _loans.SettleAsync(_kingswayUser.Id, booked.Id, Upload(Pdf, "doi.pdf"),
                new LoanDocumentUpload(new MemoryStream(Png), LoanRules.MaxDocumentBytes + 1, "bill.png"), Token));

        Assert.Contains("bill", missing.FieldErrors.Keys);
        Assert.Equal("Upload a PDF, JPG or PNG file.", wrongType.FieldErrors["doi"]);
        Assert.Contains("bill", tooBig.FieldErrors.Keys);
        Assert.Empty(_files.Keys);
        Assert.Null((await _loans.GetAsync(_kingswayUser.Id, booked.Id, Token)).Settlement);
    }

    [Fact]
    public async Task Another_merchant_cant_settle_or_open_the_documents()
    {
        var booked = await BookedAsync();
        await SettleAsync(booked.Id);

        await Assert.ThrowsAsync<NotFoundException>(() => SettleAsync(booked.Id, by: _himalUser));
        await Assert.ThrowsAsync<NotFoundException>(() => _loans.DocumentAsync(_himalUser.Id, booked.Id, "doi", Token));
        await Assert.ThrowsAsync<NotFoundException>(() => _loans.DocumentAsync(_kingswayUser.Id, booked.Id, "other", Token));
    }

    [Fact]
    public void Loan_documents_are_kept_outside_the_public_folder()
    {
        var key = PermissionApp.Application.Common.Storage.StorageKeys.LoanDocument(Guid.NewGuid(), "doi", "pdf");
        Assert.False(key.StartsWith(PermissionApp.Application.Common.Storage.StorageKeys.PublicFolder + "/"));
    }

    // ── Paid by VCC ────────────────────────────────────────────

    private Task<LoanApplicationResponse> VccAsync(Product product, long? discount = null, string bankId = "BANK001", int tenure = 6) =>
        _loans.StartVccAsync(_kingswayUser.Id, new NewVccSaleRequest(product.Id, tenure, bankId, discount), Token);

    private Task<LoanApplicationResponse> CompleteAsync(Guid id) =>
        _loans.CompletePaymentAsync(_kingswayUser.Id, id, new CompletePaymentRequest(null), Token);

    [Fact]
    public async Task A_vcc_sale_asks_the_chosen_bank_for_a_qr_of_the_down_payment_on_its_plan()
    {
        _gateway.Banks.Add(new GatewayBank("BANK-A", "MOCK_BANK_A", "Mock Bank A"));
        var plan = LoanRules.PlanFor(6_999_900, 99_900, 9);

        var sale = await VccAsync(_samsung, discount: 99_900, bankId: "BANK-A", tenure: 9);
        var row = await RowAsync(sale.Id);

        Assert.Equal(["banks", "qr"], _gateway.Calls);
        Assert.Equal(plan.DownPaymentPaisa, _gateway.LastQr!.Value.AmountPaisa);
        Assert.Equal(("VCC", "DOWN_PAYMENT_PENDING", "DOWN_PAYMENT", plan.DownPaymentPaisa),
            (sale.PaymentMethod, sale.Stage, sale.Qr!.Purpose, sale.Qr.AmountPaisa));
        Assert.Equal(("MOCK_BANK_A", "Mock Bank A", row.Reference), (row.BankCode, row.BankName, row.GatewayReference));
        Assert.Equal((plan.LoanPaisa, 9, plan.EmiPaisa, "", ""), (row.LoanPaisa, row.Tenure, row.EmiPaisa, row.AccountNumberMasked, row.MobileMasked));
        Assert.Null(sale.Otp);
        Assert.Equal(9, sale.Instalments.Count);
    }

    [Fact]
    public async Task A_vcc_sale_needs_a_known_bank_and_a_plan()
    {
        await Assert.ThrowsAsync<ConflictException>(() => VccAsync(_samsung, bankId: "BANK999"));
        await Assert.ThrowsAsync<ConflictException>(() => VccAsync(_samsung, bankId: ""));
        await Assert.ThrowsAsync<ConflictException>(() => VccAsync(_samsung, tenure: 7));

        Assert.Empty(await _db.LoanApplications.ToListAsync(Token));
    }

    [Fact]
    public async Task When_the_qr_cant_be_made_no_vcc_sale_is_saved()
    {
        _gateway.Failures["qr"] = new PlusGatewayUnavailableException("down");

        await Assert.ThrowsAsync<PlusGatewayUnavailableException>(() => VccAsync(_samsung));

        Assert.Empty(await _db.LoanApplications.ToListAsync(Token));
    }

    [Fact]
    public async Task A_paid_vcc_sale_is_booked_with_a_doi_and_its_emis_but_no_loan_account()
    {
        var sale = await VccAsync(_samsung);
        _gateway.Payment = PaymentState.Pending;
        await Assert.ThrowsAsync<ConflictException>(() => CompleteAsync(sale.Id));

        _gateway.Payment = PaymentState.Paid;
        var booked = await CompleteAsync(sale.Id);
        var row = await _db.LoanApplications.Include(a => a.Instalments).AsNoTracking().SingleAsync(a => a.Id == sale.Id, Token);

        Assert.Equal(("BOOKED", "PAID"), (booked.Stage, booked.Qr!.Status));
        Assert.StartsWith("DOI-", booked.Booking!.DeliveryInvoiceNo);
        Assert.Null(booked.Booking.LoanAccountNo);
        Assert.Equal(6, row.Instalments.Count);
    }

    [Fact]
    public async Task The_loan_steps_are_refused_for_a_vcc_sale()
    {
        var sale = await VccAsync(_samsung);

        await Assert.ThrowsAsync<ConflictException>(() =>
            _loans.VerifyOtpAsync(_kingswayUser.Id, sale.Id, new VerifyOtpRequest("123456"), Token));
        await Assert.ThrowsAsync<ConflictException>(() => PayByQrAsync(sale.Id));
        var cancelled = await _loans.CancelAsync(_kingswayUser.Id, sale.Id, new CancelLoanRequest(null), Token);

        Assert.Equal("CANCELLED", cancelled.Stage);
    }

    [Fact]
    public async Task Vcc_sales_are_settled_like_loans_with_their_mode_and_filtered_in_the_figures()
    {
        var vcc = await VccAsync(_samsung);
        await CompleteAsync(vcc.Id);
        await BookedAsync();

        var all = await _loans.SettlementsAsync(_kingswayUser.Id, new LoanSettlementQuery("today", null, null, null, null), Token);
        var onlyVcc = await _loans.SettlementsAsync(_kingswayUser.Id, new LoanSettlementQuery("today", null, null, null, null, Method: "VCC"), Token);
        var list = await _loans.ListAsync(_kingswayUser.Id,
            new LoanListQuery(null, null, null, null, null, null, null, null, null, null, null, null, Method: "VCC"), Token);
        var summary = await _loans.SummaryAsync(_kingswayUser.Id, Token);
        var vccSummary = await _loans.SummaryAsync(_kingswayUser.Id, new LoanPlaceQuery(null, null, "VCC"), Token);
        var loanSummary = await _loans.SummaryAsync(_kingswayUser.Id, new LoanPlaceQuery(null, null, "LOAN"), Token);

        Assert.Equal(2, all.Total);
        var row = Assert.Single(onlyVcc.Items);
        // The same fee as a loan
        var (fee, vat, settlement) = LoanRules.Settlement(vcc.Plan.LoanPaisa, vcc.Plan.DownPaymentPaisa);
        Assert.True(fee > 0);
        Assert.Equal(("VCC", fee, vat, settlement), (row.Loan.PaymentMethod, row.ServiceFeePaisa, row.VatPaisa, row.SettlementPaisa));
        Assert.Equal(vcc.Id, Assert.Single(list.Items).Id);
        Assert.Equal(2, summary.SettlementDue.Count);
        Assert.Equal((2, 2), (summary.Today.Booked, summary.EmiSales.Single(s => s.Range == "today").Count));
        Assert.Equal((1, 1), (vccSummary.Today.Booked, vccSummary.EmiSales.Single(s => s.Range == "today").Count));
        Assert.Equal((1, 1), (loanSummary.Today.Booked, loanSummary.SettlementDue.Count));

        var settled = await SettleAsync(vcc.Id);
        Assert.NotNull(settled.Settlement);
    }

    [Fact]
    public async Task With_vcc_out_of_settlements_they_are_hidden_and_cant_be_settled_but_kept()
    {
        var vcc = await VccAsync(_samsung);
        await CompleteAsync(vcc.Id);
        _vcc.InSettlements = false;

        var settlements = await _loans.SettlementsAsync(_kingswayUser.Id, new LoanSettlementQuery("today", null, null, null, null), Token);
        var summary = await _loans.SummaryAsync(_kingswayUser.Id, Token);

        Assert.Empty(settlements.Items);
        Assert.Equal(0, summary.SettlementDue.Count);
        await Assert.ThrowsAsync<ConflictException>(() => SettleAsync(vcc.Id));
        Assert.Equal(LoanStage.Booked, (await RowAsync(vcc.Id)).Stage);

        _vcc.InSettlements = true;
        Assert.Single((await _loans.SettlementsAsync(_kingswayUser.Id, new LoanSettlementQuery("today", null, null, null, null), Token)).Items);
    }
}
