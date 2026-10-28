using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record AssignRoleToUserCommand(Guid UserId, Guid? TenantId, Guid RoleId) : IRequest;
