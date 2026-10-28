using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Roles;

public sealed record RolePermissionGrant(Guid PermissionId, PermissionAction AllowedActions);
