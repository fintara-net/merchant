namespace PermissionApp.Application.Features.Roles;

public sealed record RoleResponse(
    Guid Id,
    Guid? TenantId,
    string Name,
    string Code,
    string? Description,
    bool IsSystemRole,
    bool IsActive,
    DateTime CreatedAt);
