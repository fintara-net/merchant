using MediatR;

namespace PermissionApp.Application.Features.Branches;

public sealed record ListBranchesQuery(Guid TenantId) : IRequest<IReadOnlyList<BranchResponse>>;
