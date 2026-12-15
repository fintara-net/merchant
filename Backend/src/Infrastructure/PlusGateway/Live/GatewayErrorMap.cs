using PermissionApp.Application.Features.Lending.Gateway;

namespace PermissionApp.Infrastructure.PlusGateway.Live;

/// <summary>The gateway steps, named the same in logs and in the error map.</summary>
internal enum GatewayStep { Banks, LoanRequest, LoanConfirmation, PaymentQr, PaymentStatus }

/// <summary>Turns a refusal from the gateway into ours. Anything not about the customer's details reads as unavailable.</summary>
internal static class GatewayErrorMap
{
    public static Exception For(GatewayStep step, int status, string? code, int? retryAfterSeconds) => code switch
    {
        "ACCOUNT_NOT_FOUND" => Rejected(GatewayRejection.AccountNotFound),
        "ACCOUNT_INACTIVE" => Rejected(GatewayRejection.AccountInactive),
        "MOBILE_NOT_REGISTERED" => Rejected(GatewayRejection.MobileNotRegistered),
        "OTP_INVALID" => Rejected(GatewayRejection.WrongCode),
        "OTP_EXPIRED" or "OTP_NOT_FOUND" => Rejected(GatewayRejection.CodeExpired),
        "OTP_ALREADY_VERIFIED" => Rejected(GatewayRejection.AlreadyVerified),
        "OTP_MAX_ATTEMPTS_EXCEEDED" => Rejected(GatewayRejection.TooManyAttempts),
        // The same code means "wait before another code" when asking, and "locked" when checking one
        "OTP_RATE_LIMIT_EXCEEDED" when step == GatewayStep.LoanConfirmation => Rejected(GatewayRejection.TooManyAttempts),
        "OTP_RATE_LIMIT_EXCEEDED" or "RATE_LIMITED" => new PlusGatewayRejectedException(GatewayRejection.SlowDown, retryAfterSeconds),
        "INVALID_REQUEST" or "VALIDATION_FAILED" => Rejected(GatewayRejection.InvalidRequest),
        _ when status == 429 => new PlusGatewayRejectedException(GatewayRejection.SlowDown, retryAfterSeconds),
        _ => new PlusGatewayUnavailableException($"The Plus Gateway refused {step}: HTTP {status} {code ?? "(no code)"}.")
    };

    private static PlusGatewayRejectedException Rejected(GatewayRejection reason) => new(reason);
}
