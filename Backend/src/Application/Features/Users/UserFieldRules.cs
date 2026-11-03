namespace PermissionApp.Application.Features.Users;

/// <summary>Shared field rules; they match Frontend/src/lib/schemas.ts.</summary>
public static class UserFieldRules
{
    public const string UsernamePattern = "^[A-Za-z0-9._-]+$";
    public const string UsernameMessage = "Letters, numbers, dot, dash and underscore only";

    /// <summary>Nepal mobile number: 10 digits starting with 9.</summary>
    public const string PhonePattern = @"^9\d{9}$";
    public const string PhoneMessage = "Enter a 10-digit mobile number starting with 9";
}
