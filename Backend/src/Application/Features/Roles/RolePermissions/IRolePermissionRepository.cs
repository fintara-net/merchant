using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Roles;

public interface IRolePermissionRepository
{
    Task AddAsync(RolePermission rolePermission, CancellationToken cancellationToken = default);
    Task<RolePermission?> GetAsync(Guid roleId, Guid permissionId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RolePermission>> GetByRoleAsync(Guid roleId, CancellationToken cancellationToken = default);
    Task UpdateAsync(RolePermission rolePermission, CancellationToken cancellationToken = default);
    Task RemoveAsync(RolePermission rolePermission, CancellationToken cancellationToken = default);
}
