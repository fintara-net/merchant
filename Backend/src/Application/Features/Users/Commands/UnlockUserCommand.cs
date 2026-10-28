using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record UnlockUserCommand(Guid Id) : IRequest<bool>;
