using MediatR;

namespace PermissionApp.Application.Features.Roles;

public sealed record UpdateRoleCommand(Guid Id, string Name, string? Description) : IRequest<bool>;
