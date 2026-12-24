using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.PlusGateway.Off;

/// <summary>Loans are paused: every gateway step is unavailable. The rest of the dashboard is unaffected.</summary>
public sealed class GatewayOff : IPlusGatewayClient
{
    public bool IsAvailable => false;

    private static PlusGatewayUnavailableException Off() => new("The Plus Gateway is off.");

    public Task<IReadOnlyList<GatewayBank>> GetBanksAsync(CancellationToken cancellationToken) => throw Off();

    public Task<OtpSent> SendOtpAsync(LoanApplication application, GatewayMerchant merchant, string accountNumber, string mobile,
        DateTime now, CancellationToken cancellationToken) => throw Off();

    public Task<BankDecision> VerifyOtpAsync(LoanApplication application, string code, CancellationToken cancellationToken) => throw Off();

    public Task<QrCode> CreateQrAsync(LoanApplication application, GatewayMerchant merchant, long amountPaisa, DateTime now,
        CancellationToken cancellationToken) => throw Off();

    public Task<PaymentCheck> CheckPaymentAsync(LoanApplication application, CancellationToken cancellationToken) => throw Off();
}
