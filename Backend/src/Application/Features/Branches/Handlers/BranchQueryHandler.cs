using MediatR;

namespace PermissionApp.Application.Features.Branches;

public sealed class BranchQueryHandler :
    IRequestHandler<GetBranchByIdQuery, BranchResponse?>,
    IRequestHandler<ListBranchesQuery, IReadOnlyList<BranchResponse>>
{
    private readonly IBranchRepository _branchRepository;

    public BranchQueryHandler(IBranchRepository branchRepository)
    {
        _branchRepository = branchRepository;
    }

    public async Task<BranchResponse?> Handle(GetBranchByIdQuery request, CancellationToken cancellationToken)
    {
        var branch = await _branchRepository.GetByIdAsync(request.Id, cancellationToken);
        return branch is null ? null : BranchMapper.ToResponse(branch);
    }

    public async Task<IReadOnlyList<BranchResponse>> Handle(ListBranchesQuery request, CancellationToken cancellationToken)
    {
        var branches = await _branchRepository.GetByTenantIdAsync(request.TenantId, cancellationToken);
        return branches.Select(BranchMapper.ToResponse).ToList();
    }
}
