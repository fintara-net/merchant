using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Permissions;

internal static class PermissionMapper
{
    public static PermissionResponse ToResponse(Permission permission) => new(
        permission.Id,
        permission.Code,
        permission.Name,
        permission.Module,
        permission.Description,
        permission.IsSystemPermission,
        permission.IsActive,
        permission.CreatedAt);
}
