using MediatR;

namespace PermissionApp.Application.Features.Me;

public sealed record GetMyBranchesQuery(Guid UserId, Guid? TenantId) : IRequest<IReadOnlyList<MeBranchInfo>>;