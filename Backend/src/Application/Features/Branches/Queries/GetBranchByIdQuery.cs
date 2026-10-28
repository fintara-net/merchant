using MediatR;

namespace PermissionApp.Application.Features.Branches;

public sealed record GetBranchByIdQuery(Guid Id) : IRequest<BranchResponse?>;
