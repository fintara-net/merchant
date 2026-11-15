using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Authentication;

public interface IRefreshTokenRepository
{
    Task AddAsync(RefreshToken refreshToken, CancellationToken cancellationToken = default);
    Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);
    Task UpdateAsync(RefreshToken refreshToken, CancellationToken cancellationToken = default);

    /// <summary>Signs the user out everywhere by revoking every session that is still active.</summary>
    Task RevokeAllActiveForUserAsync(Guid userId, CancellationToken cancellationToken = default);
}