using MediatR;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Users;

public sealed record ChangeUserStatusCommand(Guid Id, UserStatus NewStatus, Guid CallerId) : IRequest<bool>;
