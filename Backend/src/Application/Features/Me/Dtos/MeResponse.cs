namespace PermissionApp.Application.Features.Me;

/// <summary>The signed-in user, in the shape the dashboard uses.</summary>
public sealed record MeResponse(
    Guid Id,
    string Name,
    string Email,
    string Username,
    string Role,
    // "super-admin", "bank" or "merchant": decides whose data the user sees.
    string UserType,
    // The bank or merchant the user belongs to; null for the super admin.
    MeOrganisation? Organisation,
    IReadOnlyList<string> Permissions,
    // True while the user still has a temporary password and must choose their own.
    bool MustChangePassword,
    bool TwoFactorEnabled,
    // 2FA is switched on for this server (TwoFactor:Enabled): show its pages and prompts.
    bool TwoFactorAvailable,
    // A demo account (settings "Demo:Usernames"): the dashboard labels it.
    bool IsDemo,
    // "Email credentials to user" can be used: email is set up on this server.
    bool CredentialEmailAvailable
);

/// <summary>
/// The user's bank or merchant. Code is the merchant id (e.g. MER00217); Address is shown on
/// receipts and only known for the demo merchant for now (merchants have no address field yet).
/// </summary>
public sealed record MeOrganisation(Guid Id, string Name, string Code, string? PhoneNumber, string? Address);

public sealed record MeTenantInfo(Guid Id, string Name);

public sealed record MeBranchInfo(Guid Id, string Name);
