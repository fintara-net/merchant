using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.Transactions;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfTerminalDirectory : ITerminalDirectory
{
    private readonly AppDbContext _db;

    public EfTerminalDirectory(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<TerminalLocation>> FindAsync(IReadOnlyCollection<string> tids, CancellationToken cancellationToken = default)
    {
        if (tids.Count == 0)
        {
            return [];
        }

        return await (
            from terminal in _db.Terminals
            join outlet in _db.Branches on terminal.OutletId equals outlet.Id
            join branch in _db.Branches on outlet.ParentBranchId equals branch.Id
            join merchant in _db.Tenants on outlet.TenantId equals merchant.Id
            where tids.Contains(terminal.Tid)
            select new TerminalLocation(
                terminal.Tid, merchant.Id, merchant.Code, outlet.Id, outlet.Name, branch.Id, branch.Name))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> TidsAtOutletsAsync(IReadOnlyCollection<Guid> outletIds, CancellationToken cancellationToken = default)
    {
        var ids = outletIds.ToList();
        return await _db.Terminals
            .Where(t => ids.Contains(t.OutletId))
            .Select(t => t.Tid)
            .ToListAsync(cancellationToken);
    }
}
