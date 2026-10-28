using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record GetUserTenantsQuery(Guid UserId, Guid? CallerTenantId) : IRequest<IReadOnlyList<Guid>>;
