using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Authentication.TwoFactor;

public enum StepUpOutcome
{
    /// <summary>The change can go ahead</summary>
    Allowed,

    /// <summary>The user has no 2FA yet: set it up first (that counts as the check)</summary>
    NotEnrolled,

    /// <summary>No 2FA check in this sign-in for the last few minutes: type a code</summary>
    VerificationNeeded
}

/// <summary>Whether a change may go ahead without asking for a 2FA code first.</summary>
public interface IStepUpCheck
{
    /// <param name="sessionId">The access token's "session_id": the refresh token it came with.</param>
    Task<StepUpOutcome> CheckAsync(Guid userId, Guid? sessionId, CancellationToken cancellationToken);
}

/// <summary>
/// Looks at the sign-in the access token belongs to: changes are allowed for
/// <see cref="TwoFactorPolicy.StepUpWindow"/> after the user last proved 2FA in it, while it
/// hasn't been signed out.
/// </summary>
public sealed class StepUpCheck(
    IUserRepository users,
    IRefreshTokenRepository sessions,
    TwoFactorPolicy policy,
    TimeProvider time) : IStepUpCheck
{
    public async Task<StepUpOutcome> CheckAsync(Guid userId, Guid? sessionId, CancellationToken cancellationToken)
    {
        if (!policy.Enabled)
        {
            return StepUpOutcome.Allowed;
        }

        var user = await users.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return StepUpOutcome.VerificationNeeded;
        }
        if (policy.IsExemptFromStepUp(user))
        {
            return StepUpOutcome.Allowed;
        }
        if (!user.TwoFactorEnabled)
        {
            return StepUpOutcome.NotEnrolled;
        }

        var session = sessionId is null ? null : await sessions.GetByIdAsync(sessionId.Value, cancellationToken);
        var now = time.GetUtcNow().UtcDateTime;
        if (session is null || session.UserId != user.Id
            || session.TwoFactorVerifiedAt is not { } verifiedAt
            || now >= verifiedAt + policy.StepUpWindow
            || !await sessions.IsFamilyActiveAsync(session.FamilyId, now, cancellationToken))
        {
            return StepUpOutcome.VerificationNeeded;
        }
        return StepUpOutcome.Allowed;
    }
}
