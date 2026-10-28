using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfUserBranchRepository : IUserBranchRepository
{
    private readonly AppDbContext _dbContext;

    public EfUserBranchRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(UserBranch userBranch, CancellationToken cancellationToken = default)
    {
        await _dbContext.UserBranches.AddAsync(userBranch, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<UserBranch?> GetAsync(Guid userId, Guid branchId, CancellationToken cancellationToken = default)
    {
        return await _dbContext.UserBranches.FirstOrDefaultAsync(
            ub => ub.UserId == userId && ub.BranchId == branchId, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetBranchIdsAsync(Guid userId, Guid? tenantId = null, CancellationToken cancellationToken = default)
    {
        var query = _dbContext.UserBranches.Where(ub => ub.UserId == userId);

        if (tenantId is not null)
        {
            query = query.Where(ub => ub.TenantId == tenantId);
        }

        return await query.Select(ub => ub.BranchId).ToListAsync(cancellationToken);
    }

    public async Task RemoveAsync(UserBranch userBranch, CancellationToken cancellationToken = default)
    {
        _dbContext.UserBranches.Remove(userBranch);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
