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

    public async Task<IReadOnlyList<UserRole>> GetByUserAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.UserRoles
            .Where(ur => ur.UserId == userId && ur.TenantId == tenantId)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, AssignedRole>> GetAssignedRolesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default)
    {
        var rows = await (
            from userRole in _dbContext.UserRoles
            join role in _dbContext.Roles on userRole.RoleId equals role.Id
            where userIds.Contains(userRole.UserId)
            orderby role.Code
            select new { userRole.UserId, role.Code, role.Name })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => r.UserId)
            .ToDictionary(g => g.Key, g => new AssignedRole(g.First().Code, g.First().Name));
    }

    public async Task<IReadOnlyDictionary<Guid, int>> GetUserCountsByRoleAsync(CancellationToken cancellationToken = default)
    {
        return await _dbContext.UserRoles
            .GroupBy(ur => ur.RoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Select(ur => ur.UserId).Distinct().Count() })
            .ToDictionaryAsync(r => r.RoleId, r => r.Count, cancellationToken);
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
