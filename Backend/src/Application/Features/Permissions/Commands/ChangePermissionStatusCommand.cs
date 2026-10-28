using MediatR;

namespace PermissionApp.Application.Features.Permissions;

public sealed record ChangePermissionStatusCommand(Guid Id, bool IsActive) : IRequest<bool>;
