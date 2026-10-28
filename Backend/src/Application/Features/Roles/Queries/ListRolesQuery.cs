using MediatR;

namespace PermissionApp.Application.Features.Roles;

public sealed record ListRolesQuery(Guid? TenantId) : IRequest<IReadOnlyList<RoleResponse>>;
