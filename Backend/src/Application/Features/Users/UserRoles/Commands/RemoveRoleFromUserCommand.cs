using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record RemoveRoleFromUserCommand(Guid UserId, Guid? TenantId, Guid RoleId) : IRequest<bool>;
