using MediatR;

namespace PermissionApp.Application.Features.Roles;

public sealed record GetRoleByIdQuery(Guid Id) : IRequest<RoleResponse?>;
