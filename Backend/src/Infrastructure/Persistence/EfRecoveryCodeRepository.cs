using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfRecoveryCodeRepository : IRecoveryCodeRepository
{
    private readonly AppDbContext _dbContext;

    public EfRecoveryCodeRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task ReplaceAllAsync(Guid userId, IReadOnlyList<RecoveryCode> codes, CancellationToken cancellationToken = default)
    {
        var existing = await _dbContext.RecoveryCodes.Where(c => c.UserId == userId).ToListAsync(cancellationToken);
        _dbContext.RecoveryCodes.RemoveRange(existing);
        _dbContext.RecoveryCodes.AddRange(codes);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<RecoveryCode?> GetUnusedAsync(Guid userId, string codeHash, CancellationToken cancellationToken = default) =>
        _dbContext.RecoveryCodes.FirstOrDefaultAsync(
            c => c.UserId == userId && c.CodeHash == codeHash && c.UsedAt == null, cancellationToken);

    public Task<int> CountUnusedAsync(Guid userId, CancellationToken cancellationToken = default) =>
        _dbContext.RecoveryCodes.CountAsync(c => c.UserId == userId && c.UsedAt == null, cancellationToken);

    public async Task DeleteAllAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var existing = await _dbContext.RecoveryCodes.Where(c => c.UserId == userId).ToListAsync(cancellationToken);
        _dbContext.RecoveryCodes.RemoveRange(existing);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task SaveAsync(CancellationToken cancellationToken = default) => _dbContext.SaveChangesAsync(cancellationToken);
}
