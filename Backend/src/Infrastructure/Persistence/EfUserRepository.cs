using PermissionApp.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfUserRepository : IUserRepository
{
    private readonly AppDbContext _dbContext;

    public EfUserRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(User user, CancellationToken cancellationToken = default)
    {
        await _dbContext.Users.AddAsync(user, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _dbContext.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
    }

    public async Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
    {
        return await _dbContext.Users.FirstOrDefaultAsync(u => u.Username == username, cancellationToken);
    }

    public async Task<User?> GetByLoginAsync(string login, CancellationToken cancellationToken = default)
    {
        var value = login.Trim().ToLowerInvariant();
        return value.Contains('@')
            ? await _dbContext.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == value, cancellationToken)
            : await _dbContext.Users.FirstOrDefaultAsync(u => u.Username.ToLower() == value, cancellationToken);
    }

    public async Task<bool> IsUsernameTakenAsync(string username, Guid? exceptUserId = null, CancellationToken cancellationToken = default)
    {
        var value = username.Trim().ToLowerInvariant();
        return await _dbContext.Users.AnyAsync(u => u.Username.ToLower() == value && u.Id != exceptUserId, cancellationToken);
    }

    public async Task<bool> IsEmailTakenAsync(string email, Guid? exceptUserId = null, CancellationToken cancellationToken = default)
    {
        var value = email.Trim().ToLowerInvariant();
        return await _dbContext.Users.AnyAsync(u => u.Email.ToLower() == value && u.Id != exceptUserId, cancellationToken);
    }

    public async Task<UserSearchResult> SearchAsync(UserSearch search, CancellationToken cancellationToken = default)
    {
        var query = _dbContext.Users.AsQueryable();
        if (search.Type is { } type)
        {
            query = query.Where(u => u.Type == type);
        }
        if (search.OrganisationIds is { } organisationIds)
        {
            var ids = organisationIds.ToList();
            query = query.Where(u => u.OrganisationId != null && ids.Contains(u.OrganisationId.Value));
        }
        if (search.PlaceIds is { } placeIds)
        {
            var places = placeIds.ToList();
            query = query.Where(u => _dbContext.UserBranches.Any(ub => ub.UserId == u.Id && ub.IsActive && places.Contains(ub.BranchId)));
        }
        if (search.WithoutMerchants)
        {
            query = query.Where(u => u.Type != UserType.Merchant);
        }

        var now = DateTime.UtcNow;
        var total = await query.CountAsync(cancellationToken);
        var activeCount = await query.CountAsync(
            u => u.Status == UserStatus.Active && (u.LockedUntil == null || u.LockedUntil <= now), cancellationToken);
        var items = await query
            .OrderBy(u => u.CreatedAt).ThenBy(u => u.Username)
            .Skip((search.Page - 1) * search.PageSize)
            .Take(search.PageSize)
            .ToListAsync(cancellationToken);

        return new UserSearchResult(items, total, activeCount);
    }

    public async Task<IReadOnlyDictionary<Guid, UserCounts>> CountMerchantUsersAsync(
        IReadOnlyCollection<Guid>? merchantIds, IReadOnlyCollection<Guid>? placeIds, CancellationToken cancellationToken = default)
    {
        var query = _dbContext.Users.Where(u => u.Type == UserType.Merchant && u.OrganisationId != null);
        if (merchantIds is not null)
        {
            var ids = merchantIds.ToList();
            query = query.Where(u => ids.Contains(u.OrganisationId!.Value));
        }
        if (placeIds is not null)
        {
            var places = placeIds.ToList();
            query = query.Where(u => _dbContext.UserBranches.Any(ub => ub.UserId == u.Id && ub.IsActive && places.Contains(ub.BranchId)));
        }

        // Active as in SearchAsync: can sign in now (not deactivated, not locked)
        var now = DateTime.UtcNow;
        var counts = await query
            .GroupBy(u => u.OrganisationId!.Value)
            .Select(g => new
            {
                MerchantId = g.Key,
                Users = g.Count(),
                Active = g.Count(u => u.Status == UserStatus.Active && (u.LockedUntil == null || u.LockedUntil <= now))
            })
            .ToListAsync(cancellationToken);
        return counts.ToDictionary(c => c.MerchantId, c => new UserCounts(c.Users, c.Active));
    }

    public async Task<IReadOnlyList<User>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return await _dbContext.Users.ToListAsync(cancellationToken);
    }

    public async Task UpdateAsync(User user, CancellationToken cancellationToken = default)
    {
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(User user, CancellationToken cancellationToken = default)
    {
        _dbContext.Users.Remove(user);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
