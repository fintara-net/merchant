namespace PermissionApp.Application.Features.Users;

/// <summary>Shared field rules; they match Frontend/src/lib/schemas.ts.</summary>
public static class UserFieldRules
{
    public const string UsernamePattern = "^[A-Za-z0-9._-]+$";
    public const string UsernameMessage = "Letters, numbers, dot, dash and underscore only";

    /// <summary>Nepal mobile number: 10 digits starting with 9.</summary>
    public const string PhonePattern = @"^9\d{9}$";
    public const string PhoneMessage = "Enter a 10-digit mobile number starting with 9";

    public const string EmailMessage = "Enter a valid email address, like name@example.com";

    /// <summary>
    /// One plain address (no name, no list) whose domain has a dot and no empty parts, so a typo
    /// like "name@gmail" is caught before a password is emailed to it. Any provider is accepted.
    /// </summary>
    public static bool IsEmailAddress(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Any(char.IsWhiteSpace)) return false;
        if (!System.Net.Mail.MailAddress.TryCreate(trimmed, out var address)) return false;
        var domain = address.Host;
        return address.Address == trimmed
            && address.DisplayName.Length == 0
            && domain.Contains('.')
            && domain.Split('.').All(part => part.Length > 0);
    }
}
