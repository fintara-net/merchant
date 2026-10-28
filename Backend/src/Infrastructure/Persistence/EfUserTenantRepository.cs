using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfUserTenantRepository : IUserTenantRepository
{
    private readonly AppDbContext _dbContext;

    public EfUserTenantRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(UserTenant userTenant, CancellationToken cancellationToken = default)
    {
        await _dbContext.UserTenants.AddAsync(userTenant, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<UserTenant?> GetAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.UserTenants.FirstOrDefaultAsync(
            ut => ut.UserId == userId && ut.TenantId == tenantId, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetTenantIdsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.UserTenants
            .Where(ut => ut.UserId == userId)
            .Select(ut => ut.TenantId)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetUserIdsAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.UserTenants
            .Where(ut => ut.TenantId == tenantId)
            .Select(ut => ut.UserId)
            .ToListAsync(cancellationToken);
    }

    public async Task<Guid?> GetDefaultTenantIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var userTenant = await _dbContext.UserTenants
            .FirstOrDefaultAsync(ut => ut.UserId == userId && ut.IsDefault, cancellationToken);

        return userTenant?.TenantId;
    }

    public async Task<UserTenant?> GetDefaultAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.UserTenants
            .FirstOrDefaultAsync(ut => ut.UserId == userId && ut.IsDefault, cancellationToken);
    }

    public async Task RemoveAsync(UserTenant userTenant, CancellationToken cancellationToken = default)
    {
        _dbContext.UserTenants.Remove(userTenant);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(UserTenant userTenant, CancellationToken cancellationToken = default)
    {
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
