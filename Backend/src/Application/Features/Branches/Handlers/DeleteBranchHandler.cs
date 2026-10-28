using MediatR;

namespace PermissionApp.Application.Features.Branches;

public sealed class DeleteBranchHandler : IRequestHandler<DeleteBranchCommand, bool>
{
    private readonly IBranchRepository _branchRepository;

    public DeleteBranchHandler(IBranchRepository branchRepository)
    {
        _branchRepository = branchRepository;
    }

    public async Task<bool> Handle(DeleteBranchCommand request, CancellationToken cancellationToken)
    {
        var branch = await _branchRepository.GetByIdAsync(request.Id, cancellationToken);
        if (branch is null)
        {
            return false;
        }

        await _branchRepository.DeleteAsync(branch, cancellationToken);
        return true;
    }
}
