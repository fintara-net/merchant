using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record GetUserRolesQuery(Guid UserId, Guid TenantId) : IRequest<IReadOnlyList<Guid>>;
