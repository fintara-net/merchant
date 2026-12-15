namespace PermissionApp.Application.Features.Lending.Gateway;

public sealed record GatewayErrorMessage(string? Field, string Text);

public static class GatewayErrorMessages
{
    public const string Unavailable = "Loans are unavailable right now. Try again in a moment.";

    public static GatewayErrorMessage For(GatewayRejection reason) => reason switch
    {
        GatewayRejection.AccountNotFound => new("accountNumber", "The bank couldn’t find this account. Check the number."),
        GatewayRejection.AccountInactive => new("accountNumber", "This account can’t take loans. The customer should contact their bank."),
        GatewayRejection.MobileNotRegistered => new("mobile", "This mobile number isn’t registered with the account at the bank."),
        GatewayRejection.WrongCode => new("code", "That code isn’t right. Check it with the customer."),
        GatewayRejection.CodeExpired => new(null, "The code has expired. Start a new application."),
        GatewayRejection.TooManyAttempts => new(null, "Too many wrong codes. Start a new application."),
        GatewayRejection.AlreadyVerified => new(null, "This code was already used. Start a new application."),
        GatewayRejection.SlowDown => new(null, "Too many requests to the bank. Wait a moment and try again."),
        _ => new(null, "The bank couldn’t accept these details. Check them and try again.")
    };
}
