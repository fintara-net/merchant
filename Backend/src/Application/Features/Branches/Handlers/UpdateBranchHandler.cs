using MediatR;

namespace PermissionApp.Application.Features.Branches;

public sealed class UpdateBranchHandler : IRequestHandler<UpdateBranchCommand, bool>
{
    private readonly IBranchRepository _branchRepository;

    public UpdateBranchHandler(IBranchRepository branchRepository)
    {
        _branchRepository = branchRepository;
    }

    public async Task<bool> Handle(UpdateBranchCommand request, CancellationToken cancellationToken)
    {
        var branch = await _branchRepository.GetByIdAsync(request.Id, cancellationToken);
        if (branch is null)
        {
            return false;
        }

        branch.UpdateDetails(request.Name, request.Code);
        await _branchRepository.UpdateAsync(branch, cancellationToken);
        return true;
    }
}
