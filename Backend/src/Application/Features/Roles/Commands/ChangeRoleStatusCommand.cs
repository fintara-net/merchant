using MediatR;

namespace PermissionApp.Application.Features.Roles;

public sealed record ChangeRoleStatusCommand(Guid Id, bool IsActive) : IRequest<bool>;
