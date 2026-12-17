using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Tests.Lending;

public sealed class VccSaleTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 6, 0, 0, DateTimeKind.Utc);

    private static LoanApplication Sale() => LoanApplication.StartVcc(
        "AP-261217-0001", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Samsung Galaxy A56", "SM-A56", "Samsung",
        "mobiles", "Mobile phones", "IMEI Number", Plan, "BANK-A", "MOCK_BANK_A", "Mock Bank A");

    private static readonly LoanPlan Plan = new(6_999_900, 99_900, 6, 8000, 5_520_000, 1_380_000, 920_000, 920_000);

    private static LoanApplication Loan() => new(
        "AP-261217-0002", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Samsung Galaxy A56", "SM-A56", "Samsung",
        "mobiles", "Mobile phones", "IMEI Number", false,
        new LoanPlan(6_999_900, 0, 6, 0, 5_599_900, 1_400_000, 933_317, 933_315),
        "BANK-A", "MOCK_BANK_A", "Mock Bank A", "Ram", "•••• 1234", "98XXXXX521", "consent");

    [Fact]
    public void A_vcc_sale_starts_at_the_qr_for_the_down_payment_of_its_plan()
    {
        var sale = Sale();

        Assert.Equal((LoanPaymentMethod.Vcc, LoanStage.DownPaymentPending, LoanPaymentMode.Qr), (sale.PaymentMethod, sale.Stage, sale.PaymentMode));
        Assert.Equal((1_380_000L, 1_380_000L, 5_520_000L, 6), (sale.QrPaisa, sale.DownPaymentPaisa, sale.LoanPaisa, sale.Tenure));
        Assert.Equal(sale.Reference, sale.GatewayReference);
        Assert.Equal(("", "", ""), (sale.AccountName, sale.AccountNumberEnc, sale.MobileEnc));
    }

    [Fact]
    public void Once_paid_it_is_booked_with_a_doi_and_its_emis_and_can_be_settled()
    {
        var sale = Sale();
        sale.ShowVccQr("PAY-1", "000201qr", Now.AddMinutes(5));

        Assert.True(sale.PayQr(Now));
        sale.BookPaid("DOI-261217-0001", Now, [new LoanInstalment(1, DateOnly.FromDateTime(Now), 920_000)]);
        sale.Settle(new LoanDocument("doi", "doi.pdf"), new LoanDocument("bill", "bill.png"), Guid.NewGuid(), "Store", Now);

        Assert.Equal((LoanStage.Booked, "DOI-261217-0001"), (sale.Stage, sale.DeliveryInvoiceNo));
        Assert.Null(sale.LoanAccountNo);
        Assert.Single(sale.Instalments);
        Assert.NotNull(sale.SettledAt);
    }

    [Fact]
    public void The_loan_steps_are_refused_for_a_vcc_sale()
    {
        var sale = Sale();

        Assert.Throws<InvalidOperationException>(() => sale.VerifyOtp("LA-1", Now));
        Assert.Throws<InvalidOperationException>(() => sale.Approve("PA-1", "LO-1", null, Now, Now));
        Assert.Throws<InvalidOperationException>(() =>
            sale.ChooseDownPayment(LoanPaymentMode.Qr, 0, null, null, "PAY-1", "qr", Now));
        Assert.Throws<InvalidOperationException>(() => sale.BookPaid("DOI-1", Now, []));
        sale.PayQr(Now);
        Assert.Throws<InvalidOperationException>(() => sale.Book("LN-1", "DOI-1", Now, []));
    }

    [Fact]
    public void A_loan_cant_use_the_vcc_steps()
    {
        var loan = Loan();

        Assert.Equal(LoanPaymentMethod.Loan, loan.PaymentMethod);
        Assert.Throws<InvalidOperationException>(() => loan.ShowVccQr("PAY-1", "qr", Now));
        Assert.Throws<InvalidOperationException>(() => loan.BookPaid("DOI-1", Now, []));
    }

    [Fact]
    public void An_unpaid_vcc_sale_can_be_cancelled()
    {
        var sale = Sale();

        sale.Cancel(LoanCloseReason.CancelledByStore, "The store cancelled the application.");

        Assert.Equal(LoanStage.Cancelled, sale.Stage);
    }
}
