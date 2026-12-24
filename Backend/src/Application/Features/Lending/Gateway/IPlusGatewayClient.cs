using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Lending.Gateway;

//merchant identifiers for the gateway and the bank behind it
public sealed record GatewayMerchant(string Mid, string StoreId, string MerchantName, string? Terminal);

public interface IPlusGatewayClient
{
    /// <summary>False while loans are off, or calls are paused after repeated failures: a call now would fail at once.</summary>
    bool IsAvailable { get; }

    Task<IReadOnlyList<GatewayBank>> GetBanksAsync(CancellationToken cancellationToken);

    /// <param name="accountNumber">The customer's account, decrypted for the bank.</param>
    /// <param name="mobile">The customer's mobile, decrypted for the bank.</param>
    Task<OtpSent> SendOtpAsync(LoanApplication application, GatewayMerchant merchant, string accountNumber, string mobile,
        DateTime now, CancellationToken cancellationToken);

    Task<BankDecision> VerifyOtpAsync(LoanApplication application, string code, CancellationToken cancellationToken);

    Task<QrCode> CreateQrAsync(LoanApplication application, GatewayMerchant merchant, long amountPaisa, DateTime now,
        CancellationToken cancellationToken);

    Task<PaymentCheck> CheckPaymentAsync(LoanApplication application, CancellationToken cancellationToken);
}
