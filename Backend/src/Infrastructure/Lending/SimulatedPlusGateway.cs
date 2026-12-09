using System.Security.Cryptography;
using PermissionApp.Application.Features.Lending.Applications;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Lending;

/// <summary>Settings "PlusGateway": only "Simulated" until the gateway can take applications.</summary>
public sealed class PlusGatewayOptions
{
    public const string Section = "PlusGateway";
    public string Mode { get; set; } = "Simulated";
}

/// <summary>
/// Stands in for the Plus Gateway and the bank behind it, with the dashboard's demo rules: the
/// code is a dummy shown on screen and any 6 digits are accepted; the bank answers a few seconds
/// after the code is verified, and only the product decides the answer (<see cref="DemoProducts"/>):
/// "Demo Product - Failed" is rejected, "Demo Product - Partial" gets half the loan, everything
/// else is approved in full. The QR is pretend and is paid from the screen.
/// </summary>
public sealed class SimulatedPlusGateway : IPlusGatewayClient
{
    public bool IsSimulated => true;

    public TimeSpan ReviewTime { get; } = TimeSpan.FromSeconds(3);

    public Task<OtpSent> SendOtpAsync(LoanApplication application, DateTime now, CancellationToken cancellationToken) =>
        Task.FromResult(new OtpSent(RandomNumberGenerator.GetInt32(100_000, 1_000_000).ToString(), now + LoanRules.OtpValidFor));

    public Task<bool> VerifyOtpAsync(LoanApplication application, string code, CancellationToken cancellationToken) =>
        Task.FromResult(code.Length == LoanRules.OtpLength && code.All(char.IsAsciiDigit));

    public Task<BankDecision> DecideAsync(LoanApplication application, string accountNumber, CancellationToken cancellationToken)
    {
        if (application.Sku.Equals(DemoProducts.FailedSku, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(new BankDecision(false, null, LoanRules.NotEligible));
        }
        var partial = application.Sku.Equals(DemoProducts.PartialSku, StringComparison.OrdinalIgnoreCase);
        return Task.FromResult(new BankDecision(true, partial ? application.LoanPaisa / 2 : null, null));
    }

    public Task<QrCode> CreateQrAsync(LoanApplication application, long amountPaisa, DateTime now, CancellationToken cancellationToken) =>
        Task.FromResult(new QrCode(
            $"QR-{application.Reference[3..]}-{now:HHmmss}",
            $"ONEBNPLPLUS|{application.Reference}|{application.BankCode}|{amountPaisa}",
            now.AddSeconds(LoanRules.QrExpirySeconds)));

    public Task<string> BookAsync(LoanApplication application, CancellationToken cancellationToken) =>
        Task.FromResult($"{application.BankCode}-LN-{application.Reference[3..]}");
}
