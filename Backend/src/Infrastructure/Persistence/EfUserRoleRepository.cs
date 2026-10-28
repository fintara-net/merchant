using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfUserRoleRepository : IUserRoleRepository
{
    private readonly AppDbContext _dbContext;

    public EfUserRoleRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(UserRole userRole, CancellationToken cancellationToken = default)
    {
        await _dbContext.UserRoles.AddAsync(userRole, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<UserRole?> GetAsync(Guid userId, Guid? tenantId, Guid roleId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.UserRoles.FirstOrDefaultAsync(
            ur => ur.UserId == userId && ur.TenantId == tenantId && ur.RoleId == roleId, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetRoleIdsAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.UserRoles
            .Where(ur => ur.UserId == userId && ur.TenantId == tenantId)
            .Select(ur => ur.RoleId)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetSystemRoleIdsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.UserRoles
            .Where(ur => ur.UserId == userId && ur.TenantId == null)
            .Select(ur => ur.RoleId)
            .ToListAsync(cancellationToken);
    }

    public async Task RemoveAsync(UserRole userRole, CancellationToken cancellationToken = default)
    {
        _dbContext.UserRoles.Remove(userRole);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
