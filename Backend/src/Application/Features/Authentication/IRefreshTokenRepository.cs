using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Authentication;

public interface IRefreshTokenRepository
{
    Task AddAsync(RefreshToken refreshToken, CancellationToken cancellationToken = default);
    Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);
    Task UpdateAsync(RefreshToken refreshToken, CancellationToken cancellationToken = default);

    /// <summary>Signs the user out everywhere by revoking every session that is still active.</summary>
    Task RevokeAllActiveForUserAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>The token behind an access token's "session_id"</summary>
    Task<RefreshToken?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Whether the sign-in still has a token that isn't revoked or expired (not signed out)</summary>
    Task<bool> IsFamilyActiveAsync(Guid familyId, DateTime utcNow, CancellationToken cancellationToken = default);

    /// <summary>Records a 2FA check on every token of the sign-in, so all its tabs share it</summary>
    Task MarkFamilyTwoFactorVerifiedAsync(Guid familyId, DateTime utcAt, CancellationToken cancellationToken = default);
}