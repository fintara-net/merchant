using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Users;

public interface IUserBranchRepository
{
    Task AddAsync(UserBranch userBranch, CancellationToken cancellationToken = default);
    Task<UserBranch?> GetAsync(Guid userId, Guid branchId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> GetBranchIdsAsync(Guid userId, Guid? tenantId = null, CancellationToken cancellationToken = default);
    Task RemoveAsync(UserBranch userBranch, CancellationToken cancellationToken = default);
}
