using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Tests.Support;

/// <summary>Stands in for the Plus Gateway: each test sets the bank's answers and reads what was sent.</summary>
internal sealed class FakePlusGateway : IPlusGatewayClient
{
    public const string WrongCode = "000000";

    public List<GatewayBank> Banks { get; } = [new("BANK001", "SIDDNPKA", "Siddhartha Bank")];
    public BankDecision Decision { get; set; } = new(true, null, null);
    public PaymentState Payment { get; set; } = PaymentState.Paid;
    public bool IsAvailable { get; set; } = true;

    /// <summary>Runs while a payment is being asked about, e.g. to let someone else change the sale meanwhile.</summary>
    public Func<LoanApplication, Task>? DuringPaymentCheck { get; set; }

    /// <summary>The applications whose payment was asked about, in order.</summary>
    public List<string> PaymentChecks { get; } = [];

    /// <summary>Thrown by the named step ("banks", "otp", "verify", "qr", "payment") until removed.</summary>
    public Dictionary<string, Exception> Failures { get; } = [];

    public List<string> Calls { get; } = [];
    public (GatewayMerchant Merchant, string Account, string Mobile)? LastOtp { get; private set; }
    public (GatewayMerchant Merchant, long AmountPaisa)? LastQr { get; private set; }

    private int _sent;

    public Task<IReadOnlyList<GatewayBank>> GetBanksAsync(CancellationToken cancellationToken)
    {
        Step("banks");
        return Task.FromResult<IReadOnlyList<GatewayBank>>(Banks);
    }

    public Task<OtpSent> SendOtpAsync(LoanApplication application, GatewayMerchant merchant, string accountNumber, string mobile,
        DateTime now, CancellationToken cancellationToken)
    {
        Step("otp");
        LastOtp = (merchant, accountNumber, mobile);
        return Task.FromResult(new OtpSent($"GW{++_sent:D10}", now.AddMinutes(5), "98XXXXX4521"));
    }

    public Task<BankDecision> VerifyOtpAsync(LoanApplication application, string code, CancellationToken cancellationToken)
    {
        Step("verify");
        if (code == WrongCode) throw new PlusGatewayRejectedException(GatewayRejection.WrongCode);
        return Task.FromResult(Decision);
    }

    public Task<QrCode> CreateQrAsync(LoanApplication application, GatewayMerchant merchant, long amountPaisa, DateTime now,
        CancellationToken cancellationToken)
    {
        Step("qr");
        LastQr = (merchant, amountPaisa);
        return Task.FromResult(new QrCode($"PAY-{application.GatewayReference}", "000201qr-payload", now.AddMinutes(5)));
    }

    public async Task<PaymentCheck> CheckPaymentAsync(LoanApplication application, CancellationToken cancellationToken)
    {
        PaymentChecks.Add(application.Reference);
        if (DuringPaymentCheck is { } during) await during(application);
        Step("payment");
        return new PaymentCheck(Payment);
    }

    private void Step(string name)
    {
        Calls.Add(name);
        if (Failures.TryGetValue(name, out var failure)) throw failure;
    }
}
