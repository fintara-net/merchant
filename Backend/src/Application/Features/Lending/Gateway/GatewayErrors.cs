namespace PermissionApp.Application.Features.Lending.Gateway;

public enum GatewayRejection
{
    InvalidRequest,
    AccountNotFound,
    AccountInactive,
    MobileNotRegistered,
    WrongCode,
    CodeExpired,
    TooManyAttempts,
    AlreadyVerified,
    SlowDown
}

public sealed class PlusGatewayRejectedException(GatewayRejection reason, int? retryAfterSeconds = null)
    : Exception($"The Plus Gateway refused the request: {reason}.")
{
    public GatewayRejection Reason { get; } = reason;
    public int? RetryAfterSeconds { get; } = retryAfterSeconds;
}

public sealed class PlusGatewayUnavailableException(string message, Exception? inner = null)
    : Exception(message, inner);
