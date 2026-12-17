using System.Text;
using System.Text.Json;
using PermissionApp.Domain.Entities;
using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Infrastructure.PlusGateway.Wire;

namespace PermissionApp.Tests.PlusGateway;

/// <summary>The JSON samples follow the gateway's own response classes (spec v0.3).</summary>
public sealed class WireTests
{
    private static readonly DateTime Now = new(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);

    private static Envelope<T> Read<T>(string json) => Envelope.TryRead<T>(Encoding.UTF8.GetBytes(json))!;

    private static Dictionary<string, JsonElement> Fields(object body) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(GatewayJson.Write(body))!;

    [Fact]
    public void The_bank_list_keeps_active_banks_with_an_id_code_and_name()
    {
        var envelope = Read<BanksWire.Data>("""
            {"success":true,"code":"SUCCESS","message":"Request processed successfully","correlationId":"c1","timestamp":"2026-12-14T09:00:00Z",
             "data":{"status":"00","banks":[
               {"bankId":"3f2a6c1e-8b7d-4e5f-9a0b-1c2d3e4f5a6b","bankCode":"MOCK_BANK_A","bankName":"Mock Bank A","isActive":true,"countryCode":"NP","services":["LOAN_ELIGIBILITY","PAYMENT_QR"]},
               {"bankId":"9b1f…","bankCode":"MOCK_BANK_B","bankName":"Mock Bank B","isActive":false,"services":[]},
               {"bankId":"","bankCode":"NO_ID","bankName":"No Id","isActive":true}]}}
            """);

        var banks = BanksWire.ToBanks(envelope.Data);

        Assert.True(envelope.Success);
        Assert.Equal([new GatewayBank("3f2a6c1e-8b7d-4e5f-9a0b-1c2d3e4f5a6b", "MOCK_BANK_A", "Mock Bank A")], banks);
    }

    [Fact]
    public void The_loan_request_is_sent_with_the_gateways_field_names_and_rupees()
    {
        var application = GatewayTestData.Application();

        var fields = Fields(LoanRequestWire.From(application, GatewayTestData.Merchant, "00115161234", "9841234521"));

        Assert.Equal(
            ["accountNumber", "bank", "customerName", "downPayment", "loanAmount", "merchant_name", "mid", "mrp", "phoneNumber",
             "product", "requestId", "store_id", "tenure"],
            fields.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(application.Id.ToString("N"), fields["requestId"].GetString());
        Assert.Equal("MOCK_BANK_A", fields["bank"].GetString());
        Assert.Equal((69999.00m, 14000.00m, 55999.00m),
            (fields["mrp"].GetDecimal(), fields["downPayment"].GetDecimal(), fields["loanAmount"].GetDecimal()));
        Assert.Equal(("MER-001", "BR-0A1B2C3D", "Kingsway Mobiles"),
            (fields["mid"].GetString(), fields["store_id"].GetString(), fields["merchant_name"].GetString()));
        Assert.Equal(6, fields["tenure"].GetInt32());
    }

    [Fact]
    public void The_loan_request_answer_gives_the_reference_the_masked_number_and_the_expiry()
    {
        var envelope = Read<LoanRequestWire.Data>("""
            {"success":true,"code":"SUCCESS","message":"OTP sent to the registered mobile number.",
             "data":{"status":"00","mobile_number":"98XXXXX4521","referenceNumber":"LR1A2B3C4D5E6F","requestId":"abc","bankCode":"MOCK_BANK_A",
                     "transactionId":"0b4f2d7e-1111-2222-3333-444455556666","expiresInSeconds":300,"resendAvailableInSeconds":60,"deliveryChannel":"SMS"}}
            """);

        Assert.Equal(new OtpSent("LR1A2B3C4D5E6F", Now.AddSeconds(300), "98XXXXX4521"), LoanRequestWire.ToOtpSent(envelope.Data, Now));
        Assert.Null(LoanRequestWire.ToOtpSent(new LoanRequestWire.Data(null, "98XXXXX4521", 300), Now));
        Assert.Null(LoanRequestWire.ToOtpSent(new LoanRequestWire.Data("LR1", "", 300), Now));
    }

    [Fact]
    public void A_confirmation_is_approved_in_full_or_in_part()
    {
        var full = Read<LoanConfirmationWire.Data>("""
            {"success":true,"code":"SUCCESS","data":{"status":"00","referenceNumber":"LR1","requested_amount":55999.00,"eligible_amount":55999.00,
             "bankCode":"MOCK_BANK_A","eligibilityStatus":"APPROVED","verifiedAt":"2026-12-14T09:00:00Z"}}
            """);
        var partial = Read<LoanConfirmationWire.Data>("""
            {"success":true,"code":"LIMIT_PARTIAL_APPROVED","data":{"status":"03","referenceNumber":"LR1","requested_amount":55999.00,"eligible_amount":27999.50,
             "bankCode":"MOCK_BANK_A","eligibilityStatus":"PARTIAL_APPROVED","verifiedAt":"2026-12-14T09:00:00Z"}}
            """);

        Assert.Equal(new BankDecision(true, null, null), LoanConfirmationWire.ToDecision(full.Data));
        Assert.Equal(new BankDecision(true, 2_799_950, null), LoanConfirmationWire.ToDecision(partial.Data));
        Assert.Null(LoanConfirmationWire.ToDecision(new LoanConfirmationWire.Data("07", 1, 1)));
        Assert.Null(LoanConfirmationWire.ToDecision(new LoanConfirmationWire.Data("03", 1, 0)));
    }

    [Fact]
    public void The_confirmation_is_sent_as_reference_and_code()
    {
        Assert.Equal(["confirmationCode", "referenceNumber"],
            Fields(new LoanConfirmationWire.Body("LR1", "123456")).Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_qr_request_and_answer()
    {
        var application = GatewayTestData.Application();

        var fields = Fields(PaymentQrWire.From(application, GatewayTestData.Merchant, 1_400_000));
        var envelope = Read<PaymentQrWire.Data>("""
            {"success":true,"code":"SUCCESS","data":{"status":"00","qr_data":"000201010212…6304ABCD","referenceNumber":"LR1A2B3C4D5E6F",
             "paymentReference":"PAY7F3A9C2B1D4E","bankCode":"MOCK_BANK_A","amount":14000.00,"generatedAt":"2026-12-14T09:00:00Z"}}
            """);

        Assert.Equal(["amount", "merchant", "referenceNumber", "remarks", "terminal"], fields.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(("LR1A2B3C4D5E6F", 14000.00m, "TID-0001"),
            (fields["referenceNumber"].GetString(), fields["amount"].GetDecimal(), fields["terminal"].GetString()));
        Assert.Equal(new QrCode("PAY7F3A9C2B1D4E", "000201010212…6304ABCD", Now.AddMinutes(5)), PaymentQrWire.ToQr(envelope.Data, Now));
        Assert.Null(PaymentQrWire.ToQr(new PaymentQrWire.Data(null, "qr"), Now));
    }

    [Fact]
    public void A_qr_request_without_a_terminal_leaves_the_field_out()
    {
        var merchant = GatewayTestData.Merchant with { Terminal = null };

        var fields = Fields(PaymentQrWire.From(GatewayTestData.Application(), merchant, 1_400_000));

        Assert.Equal(["amount", "merchant", "referenceNumber", "remarks"], fields.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_vcc_qr_names_the_bank_and_uses_our_own_reference()
    {
        var sale = LoanApplication.StartVcc("AP-261217-0001", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Samsung Galaxy A56",
            "SM-A56", "Samsung", "mobiles", "Mobile phones", "IMEI Number",
            new LoanPlan(6_999_900, 0, 6, 8000, 5_599_900, 1_400_000, 933_300, 933_400), "BANK-A", "MOCK_BANK_A", "Mock Bank A");

        var body = PaymentQrWire.From(sale, GatewayTestData.Merchant with { Terminal = null }, sale.QrPaisa);
        var fields = Fields(body);

        Assert.Equal(["amount", "bank", "merchant", "referenceNumber", "remarks"], fields.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(("AP-261217-0001", 14_000m, "MOCK_BANK_A"), (body.ReferenceNumber, body.Amount, body.Bank));
        Assert.Equal("AP-261217-0001 down payment (VCC)", body.Remarks);
    }

    [Theory]
    [InlineData("00", PaymentState.Paid)]
    [InlineData("09", PaymentState.Pending)]
    [InlineData("99", PaymentState.Failed)]
    public void Payment_status_codes(string code, PaymentState state)
    {
        var envelope = Read<PaymentStatusWire.Data>($$$"""
            {"success":true,"code":"SUCCESS","data":{"status":"{{{code}}}","merchant":"Kingsway Mobiles","amount":14000.00,
             "paymentReference":"PAY1","referenceNumber":"LR1","bankCode":"MOCK_BANK_A","paymentStatus":"COMPLETED"}}
            """);

        Assert.Equal(new PaymentCheck(state), PaymentStatusWire.ToCheck(envelope.Data));
    }

    [Fact]
    public void An_unknown_payment_status_is_not_guessed() =>
        Assert.Null(PaymentStatusWire.ToCheck(new PaymentStatusWire.Data("01")));

    [Fact]
    public void The_status_path_escapes_its_values() =>
        Assert.Equal("api/v1/payment/status?referenceNumber=LR%201&paymentReference=P%26Q",
            PaymentStatusWire.PathFor("LR 1", "P&Q"));

    [Theory]
    [InlineData(1L, "0.01")]
    [InlineData(5_599_900L, "55999.00")]
    [InlineData(0L, "0")]
    public void Paisa_and_rupees_round_trip(long paisa, string rupees)
    {
        Assert.Equal(decimal.Parse(rupees), Money.ToRupees(paisa));
        Assert.Equal(paisa, Money.ToPaisa(decimal.Parse(rupees)));
    }

    [Theory]
    [InlineData("12.345")]
    [InlineData("-1")]
    [InlineData("1000000000")]
    public void A_rupee_amount_we_cant_trust_is_refused(string rupees) => Assert.Null(Money.ToPaisa(decimal.Parse(rupees)));

    [Theory]
    [InlineData("")]
    [InlineData("<html><body>502 Bad Gateway</body></html>")]
    [InlineData("{}")]
    [InlineData("{\"success\":true,")]
    public void Something_that_isnt_the_gateways_answer_reads_as_nothing(string body) =>
        Assert.Null(Envelope.TryRead<BanksWire.Data>(Encoding.UTF8.GetBytes(body)));

    [Fact]
    public void An_error_answer_keeps_its_code_and_message()
    {
        var envelope = Read<LoanConfirmationWire.Data>("""
            {"success":false,"code":"LOAN_NOT_ELIGIBLE","message":"Applicant is not eligible for the requested loan.","correlationId":"c9","errors":null}
            """);

        Assert.Equal((false, "LOAN_NOT_ELIGIBLE", "c9"), (envelope.Success, envelope.Code, envelope.CorrelationId));
        Assert.Null(envelope.Data);
    }
}
