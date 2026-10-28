using MediatR;

namespace PermissionApp.Application.Features.Roles;

public sealed record CreateRoleCommand(Guid? TenantId, string Name, string Code, string? Description, bool IsSystemRole) : IRequest<Guid>;
