using MediatR;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Branches;

public sealed class ChangeBranchStatusHandler : IRequestHandler<ChangeBranchStatusCommand, bool>
{
    private readonly IBranchRepository _branchRepository;

    public ChangeBranchStatusHandler(IBranchRepository branchRepository)
    {
        _branchRepository = branchRepository;
    }

    public async Task<bool> Handle(ChangeBranchStatusCommand request, CancellationToken cancellationToken)
    {
        var branch = await _branchRepository.GetByIdAsync(request.Id, cancellationToken);
        if (branch is null)
        {
            return false;
        }

        switch (request.NewStatus)
        {
            case BranchStatus.Active:
                branch.Activate();
                break;
            case BranchStatus.Suspended:
                branch.Suspend();
                break;
            case BranchStatus.Deactivated:
                branch.Deactivate();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(request), request.NewStatus, "Unsupported branch status transition.");
        }

        await _branchRepository.UpdateAsync(branch, cancellationToken);
        return true;
    }
}
