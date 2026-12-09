using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.Organisations.Places;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfOrgPlaceStore(AppDbContext db) : IOrgPlaceStore
{
    public async Task<IReadOnlyList<OrgPlace>> PlacesOfAsync(Guid merchantId, CancellationToken cancellationToken = default) =>
        await db.Branches.AsNoTracking()
            .Where(b => b.TenantId == merchantId)
            .OrderBy(b => b.Position)
            .Select(b => new OrgPlace(b.Id, b.TenantId, b.ParentBranchId, b.Name, b.Position))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<OrgPlace>> FindAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        var list = ids.ToList();
        return await db.Branches.AsNoTracking()
            .Where(b => list.Contains(b.Id))
            .Select(b => new OrgPlace(b.Id, b.TenantId, b.ParentBranchId, b.Name, b.Position))
            .ToListAsync(cancellationToken);
    }

    public async Task<OrgPlacement> PlacementOfAsync(Guid userId, Guid merchantId, CancellationToken cancellationToken = default)
    {
        // Where they work decides it, whatever their role: nowhere in particular is the whole
        // merchant, a branch is that branch, an outlet that outlet
        var place = await db.UserBranches.AsNoTracking()
            .Where(ub => ub.UserId == userId && ub.TenantId == merchantId && ub.IsActive)
            .Select(ub => (Guid?)ub.BranchId)
            .FirstOrDefaultAsync(cancellationToken);
        if (place is not { } id) return new OrgPlacement(RoleLevel.Merchant, null);

        var isBranch = await db.Branches.AsNoTracking()
            .Where(b => b.Id == id && b.TenantId == merchantId)
            .Select(b => (bool?)(b.ParentBranchId == null))
            .FirstOrDefaultAsync(cancellationToken);
        // A place that's gone (or another merchant's) narrows to nothing rather than widening
        return new OrgPlacement(isBranch == true ? RoleLevel.Branch : RoleLevel.Outlet, id);
    }

    public async Task<IReadOnlyDictionary<Guid, Guid>> PlacesOfUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default)
    {
        var list = userIds.ToList();
        return (await db.UserBranches.AsNoTracking()
                .Where(ub => list.Contains(ub.UserId) && ub.IsActive)
                .Select(ub => new { ub.UserId, ub.BranchId })
                .ToListAsync(cancellationToken))
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => g.First().BranchId);
    }

    public async Task SetPlaceAsync(Guid userId, Guid merchantId, Guid? placeId, CancellationToken cancellationToken = default)
    {
        var rows = await db.UserBranches.Where(ub => ub.UserId == userId && ub.TenantId == merchantId).ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            if (row.BranchId == placeId) row.Activate();
            else row.Deactivate();
        }
        if (placeId is { } id && rows.All(r => r.BranchId != id))
        {
            await db.UserBranches.AddAsync(new UserBranch(userId, merchantId, id, isActive: true), cancellationToken);
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}
