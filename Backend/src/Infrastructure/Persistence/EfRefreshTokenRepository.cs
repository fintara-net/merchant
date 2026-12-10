using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfRefreshTokenRepository : IRefreshTokenRepository
{
    private readonly AppDbContext _dbContext;

    public EfRefreshTokenRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(RefreshToken refreshToken, CancellationToken cancellationToken = default)
    {
        await _dbContext.RefreshTokens.AddAsync(refreshToken, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
    {
        return await _dbContext.RefreshTokens.FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash, cancellationToken);
    }

    public async Task RevokeAllActiveForUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var tokens = await _dbContext.RefreshTokens
            .Where(rt => rt.UserId == userId && rt.RevokedAt == null && rt.ExpiresAt > now)
            .ToListAsync(cancellationToken);

        foreach (var token in tokens)
        {
            token.Revoke();
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(RefreshToken refreshToken, CancellationToken cancellationToken = default)
    {
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<RefreshToken?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        await _dbContext.RefreshTokens.FirstOrDefaultAsync(rt => rt.Id == id, cancellationToken);

    public Task<bool> IsFamilyActiveAsync(Guid familyId, DateTime utcNow, CancellationToken cancellationToken = default) =>
        _dbContext.RefreshTokens.AnyAsync(rt => rt.FamilyId == familyId && rt.RevokedAt == null && rt.ExpiresAt > utcNow, cancellationToken);

    public async Task MarkFamilyTwoFactorVerifiedAsync(Guid familyId, DateTime utcAt, CancellationToken cancellationToken = default)
    {
        // A sign-in refreshed every 15 minutes for days has many tokens: one update for all
        await _dbContext.RefreshTokens
            .Where(rt => rt.FamilyId == familyId)
            .ExecuteUpdateAsync(set => set.SetProperty(rt => rt.TwoFactorVerifiedAt, utcAt), cancellationToken);

        // ...which bypasses the copies this context already holds: bring them up to date
        foreach (var entry in _dbContext.ChangeTracker.Entries<RefreshToken>().Where(e => e.Entity.FamilyId == familyId))
        {
            var property = entry.Property(rt => rt.TwoFactorVerifiedAt);
            property.CurrentValue = utcAt;
            property.OriginalValue = utcAt;
        }
    }
}