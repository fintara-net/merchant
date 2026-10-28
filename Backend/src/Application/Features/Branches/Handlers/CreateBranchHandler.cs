using MediatR;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Branches;

public sealed class CreateBranchHandler : IRequestHandler<CreateBranchCommand, Guid>
{
    private readonly IBranchRepository _branchRepository;

    public CreateBranchHandler(IBranchRepository branchRepository)
    {
        _branchRepository = branchRepository;
    }

    public async Task<Guid> Handle(CreateBranchCommand request, CancellationToken cancellationToken)
    {
        var branch = new Branch(request.TenantId, request.Name, request.Code);
        await _branchRepository.AddAsync(branch, cancellationToken);
        return branch.Id;
    }
}
