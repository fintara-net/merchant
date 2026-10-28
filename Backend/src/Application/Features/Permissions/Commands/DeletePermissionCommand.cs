using MediatR;

namespace PermissionApp.Application.Features.Permissions;

public sealed record DeletePermissionCommand(Guid Id) : IRequest<bool>;
