using PermissionApp.Application.Common;
using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfMerchantOnboardingStore : IMerchantOnboardingStore
{
    private readonly AppDbContext _db;

    public EfMerchantOnboardingStore(AppDbContext db)
    {
        _db = db;
    }

    public async Task<OnboardingRecords> LoadAsync(Guid merchantId, CancellationToken cancellationToken = default)
    {
        var branches = await _db.Branches.Where(b => b.TenantId == merchantId).ToListAsync(cancellationToken);
        var outletIds = branches.Select(b => b.Id).ToList();
        return new OnboardingRecords(
            await _db.MerchantShareholders.Where(s => s.TenantId == merchantId).ToListAsync(cancellationToken),
            await _db.MerchantDocuments.Where(d => d.TenantId == merchantId).ToListAsync(cancellationToken),
            await _db.MerchantContacts.Where(c => c.TenantId == merchantId).ToListAsync(cancellationToken),
            branches,
            await _db.Terminals.Where(t => outletIds.Contains(t.OutletId)).ToListAsync(cancellationToken),
            await _db.SettlementAccounts.Where(a => a.TenantId == merchantId).ToListAsync(cancellationToken));
    }

    public Task SaveShareholdersAsync(
        Guid merchantId, IReadOnlyList<MerchantShareholder> shareholders, IReadOnlyList<MerchantDocument> documents,
        IReadOnlyList<MerchantUpload> usedUploads, CancellationToken cancellationToken = default)
    {
        var kinds = documents.Select(d => d.Kind).ToList();
        return ReplaceAsync(
            async () =>
            {
                _db.MerchantShareholders.RemoveRange(
                    await _db.MerchantShareholders.Where(s => s.TenantId == merchantId).ToListAsync(cancellationToken));
                _db.MerchantDocuments.RemoveRange(
                    await _db.MerchantDocuments.Where(d => d.TenantId == merchantId && kinds.Contains(d.Kind)).ToListAsync(cancellationToken));
                _db.MerchantUploads.RemoveRange(usedUploads);
            },
            () =>
            {
                _db.MerchantShareholders.AddRange(shareholders);
                _db.MerchantDocuments.AddRange(documents);
            },
            cancellationToken);
    }

    public Task SaveContactsAsync(Guid merchantId, IReadOnlyList<MerchantContact> contacts, CancellationToken cancellationToken = default) =>
        ReplaceAsync(
            async () => _db.MerchantContacts.RemoveRange(
                await _db.MerchantContacts.Where(c => c.TenantId == merchantId).ToListAsync(cancellationToken)),
            () => _db.MerchantContacts.AddRange(contacts),
            cancellationToken);

    public async Task<IReadOnlyList<string>> SaveOutletsAsync(Guid merchantId, IReadOnlyList<BranchInput> branches, CancellationToken cancellationToken = default)
    {
        // Built while the old rows are cleared, added once they're gone
        var newTerminals = new List<Terminal>();
        var droppedCheques = new List<string>();
        await ReplaceAsync(
            async () =>
            {
                var existing = await _db.Branches.Where(b => b.TenantId == merchantId).ToListAsync(cancellationToken);
                var byId = existing.ToDictionary(b => b.Id);
                var kept = new HashSet<Guid>();

                // Terminals are always rewritten: clear them first so a TID can move between outlets
                var existingIds = existing.Select(b => b.Id).ToList();
                _db.Terminals.RemoveRange(await _db.Terminals.Where(t => existingIds.Contains(t.OutletId)).ToListAsync(cancellationToken));

                for (var i = 0; i < branches.Count; i++)
                {
                    var input = branches[i];
                    Branch branch;
                    if (input.Id is { } id && byId.TryGetValue(id, out var found) && found.ParentBranchId is null)
                    {
                        branch = found;
                        branch.UpdateOnboardingDetails(i, input.Name, input.ContactNumber);
                    }
                    else
                    {
                        branch = Branch.CreateForOnboarding(merchantId, null, i, input.Name, input.ContactNumber);
                        _db.Branches.Add(branch);
                    }
                    kept.Add(branch.Id);

                    var outlets = input.Outlets ?? [];
                    for (var j = 0; j < outlets.Count; j++)
                    {
                        var o = outlets[j];
                        Branch outlet;
                        // An outlet keeps its id only while it stays under the same branch
                        if (o.Id is { } oid && byId.TryGetValue(oid, out var foundOutlet) && foundOutlet.ParentBranchId == branch.Id)
                        {
                            outlet = foundOutlet;
                            outlet.UpdateOnboardingDetails(j, o.Name, o.ContactNumber);
                        }
                        else
                        {
                            outlet = Branch.CreateForOnboarding(merchantId, branch.Id, j, o.Name, o.ContactNumber);
                            _db.Branches.Add(outlet);
                        }
                        kept.Add(outlet.Id);
                        newTerminals.AddRange((o.Terminals ?? []).Select(tid => new Terminal(outlet.Id, tid)));
                    }
                }

                // Outlets first, so a removed branch never goes before its outlets
                var removed = existing.Where(b => !kept.Contains(b.Id)).OrderByDescending(b => b.ParentBranchId is not null).ToList();
                var removedIds = removed.Select(b => b.Id).ToList();

                // Loans keep the outlet they were sold at: such an outlet stays (and can't move branch)
                var sold = await _db.LoanApplications.AsNoTracking()
                    .Where(a => a.OutletId != null && removedIds.Contains(a.OutletId.Value))
                    .Select(a => a.OutletId!.Value).Distinct().ToListAsync(cancellationToken);
                if (sold.Count > 0)
                {
                    var names = string.Join(", ", removed.Where(b => sold.Contains(b.Id)).Select(b => b.Name));
                    throw new ConflictException(new Dictionary<string, string>
                    {
                        ["branches"] = $"{names} has loan applications, so it can’t be removed or moved to another branch."
                    });
                }
                // Users who work there keep it too: removing it would drop their place and, with it,
                // the limit on what they see
                var staffed = await _db.UserBranches.AsNoTracking()
                    .Where(ub => ub.IsActive && removedIds.Contains(ub.BranchId))
                    .Select(ub => ub.BranchId).Distinct().ToListAsync(cancellationToken);
                if (staffed.Count > 0)
                {
                    var names = string.Join(", ", removed.Where(b => staffed.Contains(b.Id)).Select(b => b.Name));
                    throw new ConflictException(new Dictionary<string, string>
                    {
                        ["branches"] = $"{names} has users. Move them to another branch or outlet first."
                    });
                }
                var droppedAccounts = await _db.SettlementAccounts
                    .Where(a => a.OutletId != null && removedIds.Contains(a.OutletId.Value)).ToListAsync(cancellationToken);
                droppedCheques.AddRange(droppedAccounts.Select(a => a.ChequeStorageKey).OfType<string>());
                _db.SettlementAccounts.RemoveRange(droppedAccounts);
                _db.Branches.RemoveRange(removed);
            },
            () => _db.Terminals.AddRange(newTerminals),
            cancellationToken);
        return droppedCheques;
    }

    public Task SaveSettlementAccountsAsync(
        Guid merchantId, IReadOnlyList<SettlementAccount> accounts, IReadOnlyList<MerchantUpload> usedUploads,
        CancellationToken cancellationToken = default) =>
        ReplaceAsync(
            async () =>
            {
                _db.SettlementAccounts.RemoveRange(
                    await _db.SettlementAccounts.Where(a => a.TenantId == merchantId).ToListAsync(cancellationToken));
                _db.MerchantUploads.RemoveRange(usedUploads);
            },
            () => _db.SettlementAccounts.AddRange(accounts),
            cancellationToken);

    public async Task AddUploadAsync(MerchantUpload upload, CancellationToken cancellationToken = default)
    {
        _db.MerchantUploads.Add(upload);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MerchantUpload>> GetUploadsAsync(
        Guid merchantId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default) =>
        ids.Count == 0
            ? []
            : await _db.MerchantUploads.Where(u => u.TenantId == merchantId && ids.Contains(u.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<MerchantUpload>> GetUploadsOlderThanAsync(DateTime before, int limit, CancellationToken cancellationToken = default) =>
        await _db.MerchantUploads.Where(u => u.UploadedAt < before).OrderBy(u => u.UploadedAt).Take(limit).ToListAsync(cancellationToken);

    public async Task RemoveUploadAsync(MerchantUpload upload, CancellationToken cancellationToken = default)
    {
        _db.MerchantUploads.Remove(upload);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> FindTerminalsUsedElsewhereAsync(
        Guid merchantId, IReadOnlyCollection<string> tids, CancellationToken cancellationToken = default)
    {
        if (tids.Count == 0)
        {
            return [];
        }
        var mine = _db.Branches.Where(b => b.TenantId == merchantId).Select(b => b.Id);
        return await _db.Terminals
            .Where(t => tids.Contains(t.Tid) && !mine.Contains(t.OutletId))
            .Select(t => t.Tid)
            .OrderBy(t => t)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Removes the old rows, then adds the new ones, in one transaction. The two saves keep a
    /// re-entered value (the same TID, contact role or document kind) from tripping a unique
    /// index before its old row is gone.
    /// </summary>
    private async Task ReplaceAsync(Func<Task> removeOld, Action addNew, CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await removeOld();
        await _db.SaveChangesAsync(cancellationToken);
        addNew();
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
