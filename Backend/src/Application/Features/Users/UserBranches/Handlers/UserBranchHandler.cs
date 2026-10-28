using MediatR;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Users;

public sealed class UserBranchHandler :
    IRequestHandler<AssignBranchToUserCommand>,
    IRequestHandler<RemoveBranchFromUserCommand, bool>,
    IRequestHandler<GetUserBranchesQuery, IReadOnlyList<Guid>>
{
    private readonly IUserBranchRepository _userBranchRepository;

    public UserBranchHandler(IUserBranchRepository userBranchRepository)
    {
        _userBranchRepository = userBranchRepository;
    }

    public async Task Handle(AssignBranchToUserCommand request, CancellationToken cancellationToken)
    {
        var existing = await _userBranchRepository.GetAsync(request.UserId, request.BranchId, cancellationToken);
        if (existing is not null)
        {
            throw new InvalidOperationException("This branch is already assigned to the user.");
        }

        var userBranch = new UserBranch(request.UserId, request.TenantId, request.BranchId, isActive: true);
        await _userBranchRepository.AddAsync(userBranch, cancellationToken);
    }

    public async Task<bool> Handle(RemoveBranchFromUserCommand request, CancellationToken cancellationToken)
    {
        var existing = await _userBranchRepository.GetAsync(request.UserId, request.BranchId, cancellationToken);
        if (existing is null)
        {
            return false;
        }

        if (request.CallerTenantId is not null && existing.TenantId != request.CallerTenantId)
        {
            throw new ForbiddenAccessException("You do not have access to this tenant's data.");
        }

        await _userBranchRepository.RemoveAsync(existing, cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<Guid>> Handle(GetUserBranchesQuery request, CancellationToken cancellationToken)
    {
        return await _userBranchRepository.GetBranchIdsAsync(request.UserId, request.CallerTenantId, cancellationToken);
    }
}
