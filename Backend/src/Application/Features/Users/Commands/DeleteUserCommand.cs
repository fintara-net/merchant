using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record DeleteUserCommand(Guid Id, Guid CallerId) : IRequest<bool>;
