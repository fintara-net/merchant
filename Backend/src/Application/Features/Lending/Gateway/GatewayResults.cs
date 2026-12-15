namespace PermissionApp.Application.Features.Lending.Gateway;

public sealed record GatewayBank(string Id, string Code, string Name);

//otp
public sealed record OtpSent(string GatewayReference, DateTime ExpiresAt, string MaskedMobile);

//bank's response from credit scoring then the gateway
public sealed record BankDecision(bool Approved, long? EligibleLoanPaisa, string? Message);

//qrcode
public sealed record QrCode(string Ref, string Payload, DateTime ExpiresAt);

public enum PaymentState
{
    Pending,
    Paid,
    Failed
}

//payment status check
public sealed record PaymentCheck(PaymentState State, string? Message = null);
