using MediatR;

namespace PermissionApp.Application.Features.Roles;

public sealed record GetRolePermissionsQuery(Guid RoleId) : IRequest<IReadOnlyList<RolePermissionGrant>>;
