using MediatR;

namespace PermissionApp.Application.Features.Users;

public sealed record GetUserBranchesQuery(Guid UserId, Guid? CallerTenantId) : IRequest<IReadOnlyList<Guid>>;
