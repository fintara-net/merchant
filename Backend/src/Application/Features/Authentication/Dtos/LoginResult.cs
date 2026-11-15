namespace PermissionApp.Application.Features.Authentication;

public sealed record LoginResult(string AccessToken, string RefreshToken, DateTime AccessTokenExpiresAt, Guid UserId, Guid? TenantId);

/// <summary>
/// The password was right. Either the user is signed in (<see cref="Session"/>), or they
/// have 2FA and must send a code with this ticket next (<see cref="Challenge"/>).
/// </summary>
public sealed record LoginOutcome(LoginResult? Session, TwoFactorChallenge? Challenge)
{
    public static LoginOutcome SignedIn(LoginResult session) => new(session, null);
    public static LoginOutcome NeedsCode(TwoFactorChallenge challenge) => new(null, challenge);
}

/// <summary>A short-lived, signed ticket proving the password step passed.</summary>
public sealed record TwoFactorChallenge(string Ticket, DateTime ExpiresAt);

/// <summary>What a valid ticket says: who passed the password step, for which organisation.</summary>
public sealed record TwoFactorTicket(Guid UserId, Guid? TenantId);
