using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Roles;

internal static class RoleMapper
{
    public static RoleResponse ToResponse(Role role) => new(
        role.Id, role.TenantId, role.Name, role.Code, role.Description, role.IsSystemRole, role.IsActive, role.CreatedAt);
}
