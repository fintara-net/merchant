namespace PermissionApp.Application.Features.Me;

/// <summary>The signed-in user, in the shape the dashboard uses.</summary>
public sealed record MeResponse(
    Guid Id,
    string Name,
    string Email,
    string Username,
    string Role,
    /// <summary>"super-admin", "bank" or "merchant": decides whose data the user sees.</summary>
    string UserType,
    /// <summary>The bank or merchant the user belongs to; null for the super admin.</summary>
    MeOrganisation? Organisation,
    IReadOnlyList<string> Permissions,
    /// <summary>True while the user still has a temporary password and must choose their own.</summary>
    bool MustChangePassword,
    /// <summary>False until the user has set up an authenticator app.</summary>
    bool TwoFactorEnabled,
    /// <summary>True for everyone except demo accounts, who may sign in with a password alone.</summary>
    bool TwoFactorRequired,
    /// <summary>A demo account (settings "Demo:Usernames"): the dashboard labels it.</summary>
    bool IsDemo
);

public sealed record MeOrganisation(Guid Id, string Name);

public sealed record MeTenantInfo(Guid Id, string Name);

public sealed record MeBranchInfo(Guid Id, string Name);
