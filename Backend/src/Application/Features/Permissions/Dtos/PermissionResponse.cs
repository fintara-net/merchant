namespace PermissionApp.Application.Features.Permissions;

public sealed record PermissionResponse(
    Guid Id,
    string Code,
    string Name,
    string Module,
    string? Description,
    bool IsSystemPermission,
    bool IsActive,
    DateTime CreatedAt);
