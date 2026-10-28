using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record AssignTenantToUserCommand(Guid UserId, Guid TenantId, bool IsDefault) : IRequest;
