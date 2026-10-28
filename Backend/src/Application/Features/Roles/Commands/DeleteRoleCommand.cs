using MediatR;

namespace PermissionApp.Application.Features.Roles;

public sealed record DeleteRoleCommand(Guid Id) : IRequest<bool>;
