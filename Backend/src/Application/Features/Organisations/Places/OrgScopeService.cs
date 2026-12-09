using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Organisations.Places;

/// <summary>
/// What part of the organisation a caller may see. <see cref="OutletIds"/> null means no narrowing
/// below the merchant; an empty set means nothing.
/// </summary>
/// <param name="All">Fintara staff: every merchant.</param>
/// <param name="MerchantId">The caller's merchant, when not <paramref name="All"/>.</param>
/// <param name="Level">The level of the caller's role.</param>
/// <param name="PlaceId">The caller's branch or outlet, for branch- and outlet-level roles.</param>
/// <param name="OutletIds">The outlets the caller may see, or null for all of the merchant's.</param>
public sealed record OrgScope(bool All, Guid? MerchantId, RoleLevel Level, Guid? PlaceId, IReadOnlySet<Guid>? OutletIds)
{
    public static readonly OrgScope Everything = new(true, null, RoleLevel.Merchant, null, null);
    public static readonly OrgScope Nothing = new(false, null, RoleLevel.Merchant, null, new HashSet<Guid>());

    /// <summary>A branch- or outlet-level caller: limited to some of the merchant's outlets.</summary>
    public bool IsNarrowed => OutletIds is not null;
}

/// <summary>A user's place as the Users page shows it: the branch, and the outlet for outlet-level users.</summary>
public sealed record PlaceDetails(Guid? BranchId, string? BranchName, Guid? OutletId, string? OutletName);

/// <summary>An outlet's name and its branch's.</summary>
public sealed record OutletName(Guid Id, string Name, Guid? BranchId, string? BranchName);

/// <summary>
/// The one place that turns a caller into what they may see, below their merchant: merchant-level
/// roles see every outlet, a branch-level role the outlets of their branch, an outlet-level role
/// their outlet. A branch- or outlet-level user without a place sees nothing. Loans, transactions,
/// users and the place pickers all ask here.
/// </summary>
public sealed class OrgScopeService(IOrgPlaceStore places)
{
    public async Task<OrgScope> OfAsync(User caller, CancellationToken cancellationToken)
    {
        if (caller.Type == UserType.SuperAdmin) return OrgScope.Everything;
        if (caller.Type != UserType.Merchant || caller.OrganisationId is not { } merchantId) return OrgScope.Nothing;

        var placement = await places.PlacementOfAsync(caller.Id, merchantId, cancellationToken);
        if (placement.Level == RoleLevel.Merchant) return new OrgScope(false, merchantId, RoleLevel.Merchant, null, null);

        var own = await places.PlacesOfAsync(merchantId, cancellationToken);
        var place = own.FirstOrDefault(p => p.Id == placement.PlaceId);
        HashSet<Guid> outlets = placement.Level switch
        {
            RoleLevel.Branch when place is { IsOutlet: false } => [.. own.Where(p => p.BranchId == place.Id).Select(p => p.Id)],
            RoleLevel.Outlet when place is { IsOutlet: true } => [place.Id],
            _ => []
        };
        return new OrgScope(false, merchantId, placement.Level, place?.Id, outlets);
    }

    /// <summary>
    /// The outlets a list shows: the caller's, narrowed by the branch or outlet they filter on.
    /// Null when nothing narrows it; empty when the filter is outside what they may see.
    /// </summary>
    public async Task<IReadOnlySet<Guid>?> OutletsForAsync(OrgScope scope, Guid? branchId, Guid? outletId, CancellationToken cancellationToken)
    {
        if (branchId is null && outletId is null) return scope.OutletIds;

        var asked = await places.FindAsync([.. new[] { branchId, outletId }.OfType<Guid>()], cancellationToken);
        var branch = branchId is { } b ? asked.FirstOrDefault(p => p.Id == b && !p.IsOutlet) : null;
        var outlet = outletId is { } o ? asked.FirstOrDefault(p => p.Id == o && p.IsOutlet) : null;
        if ((branchId is not null && branch is null) || (outletId is not null && outlet is null)) return new HashSet<Guid>();
        if (branch is not null && outlet is not null && outlet.BranchId != branch.Id) return new HashSet<Guid>();

        var merchantId = (outlet ?? branch)!.MerchantId;
        if (!scope.All && merchantId != scope.MerchantId) return new HashSet<Guid>();

        IEnumerable<Guid> requested = outlet is not null
            ? [outlet.Id]
            : (await places.PlacesOfAsync(merchantId, cancellationToken)).Where(p => p.BranchId == branch!.Id).Select(p => p.Id);
        return scope.OutletIds is null ? requested.ToHashSet() : requested.Where(scope.OutletIds.Contains).ToHashSet();
    }

    /// <summary>
    /// The outlet a merchant user's sale belongs to, or an error for the outlet field. An outlet
    /// manager sells at their outlet; others pick one of the outlets they may see. A merchant with
    /// no outlets sells without one. Fintara staff sell for Fintara, without an outlet.
    /// </summary>
    public async Task<(Guid? OutletId, string? Error)> OutletForSaleAsync(OrgScope scope, Guid? requested, CancellationToken cancellationToken)
    {
        if (scope.All || scope.MerchantId is not { } merchantId) return (null, null);

        if (scope.Level == RoleLevel.Outlet)
        {
            if (scope.PlaceId is not { } own || scope.OutletIds is not { Count: > 0 }) return (null, "Your account has no outlet yet. Ask your admin to set it.");
            return requested is null || requested == own ? (own, null) : (null, "You can only sell at your own outlet.");
        }

        var outlets = (await places.PlacesOfAsync(merchantId, cancellationToken)).Where(p => p.IsOutlet).Select(p => p.Id).ToHashSet();
        if (outlets.Count == 0 && scope.Level == RoleLevel.Merchant)
        {
            return requested is null ? (null, null) : (null, "Choose one of your outlets.");
        }
        var allowed = scope.OutletIds ?? outlets;
        if (requested is not { } chosen) return (null, "Choose the outlet the sale is made at.");
        return allowed.Contains(chosen) ? (chosen, null) : (null, "Choose one of your outlets.");
    }

    /// <summary>Outlet names with their branch, for showing where loans were sold.</summary>
    public async Task<IReadOnlyDictionary<Guid, OutletName>> OutletNamesAsync(IEnumerable<Guid> outletIds, CancellationToken cancellationToken)
    {
        var ids = outletIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, OutletName>();
        var outlets = await places.FindAsync(ids, cancellationToken);
        var branches = (await places.FindAsync([.. outlets.Select(o => o.BranchId).OfType<Guid>().Distinct()], cancellationToken))
            .ToDictionary(b => b.Id, b => b.Name);
        return outlets.ToDictionary(o => o.Id,
            o => new OutletName(o.Id, o.Name, o.BranchId, o.BranchId is { } b ? branches.GetValueOrDefault(b) : null));
    }

    /// <summary>The active place of each of these users that has one.</summary>
    public Task<IReadOnlyDictionary<Guid, Guid>> PlacementsOfUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        places.PlacesOfUsersAsync(userIds, cancellationToken);

    /// <summary>Moves a user to a place (null: none).</summary>
    public Task SetPlaceAsync(Guid userId, Guid merchantId, Guid? placeId, CancellationToken cancellationToken) =>
        places.SetPlaceAsync(userId, merchantId, placeId, cancellationToken);

    /// <summary>Where each place is: a branch, or an outlet with its branch.</summary>
    public async Task<IReadOnlyDictionary<Guid, PlaceDetails>> DetailsAsync(IEnumerable<Guid> placeIds, CancellationToken cancellationToken)
    {
        var ids = placeIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, PlaceDetails>();
        var found = await places.FindAsync(ids, cancellationToken);
        var parents = (await places.FindAsync([.. found.Select(p => p.BranchId).OfType<Guid>().Distinct()], cancellationToken))
            .ToDictionary(b => b.Id, b => b.Name);
        return found.ToDictionary(p => p.Id, p => p.IsOutlet
            ? new PlaceDetails(p.BranchId, p.BranchId is { } b ? parents.GetValueOrDefault(b) : null, p.Id, p.Name)
            : new PlaceDetails(p.Id, p.Name, null, null));
    }

    /// <summary>
    /// Where a merchant user works, from User Management: an outlet (which must be under the chosen
    /// branch), a branch (all its outlets), or neither (the whole merchant). Both must be the
    /// merchant's and inside what the caller reaches; a branch or outlet manager can't place anyone
    /// wider than themselves. Errors are by field.
    /// </summary>
    public async Task<(Guid? PlaceId, IReadOnlyDictionary<string, string>? Errors)> PlaceForAsync(
        OrgScope caller, Guid merchantId, Guid? branchId, Guid? outletId, CancellationToken cancellationToken)
    {
        static IReadOnlyDictionary<string, string> Error(string field, string message) => new Dictionary<string, string> { [field] = message };
        var reach = caller.IsNarrowed ? UserPlacesOf(caller) : null;

        if (branchId is null && outletId is null)
        {
            return reach is null ? (null, null) : (null, Error("branchId", "Choose a branch you look after."));
        }

        var visible = await VisiblePlacesAsync(caller, merchantId, cancellationToken);
        var branch = branchId is { } b ? visible.FirstOrDefault(p => p.Id == b && !p.IsOutlet) : null;
        if (branch is null)
        {
            return (null, Error("branchId", branchId is null ? "Choose the outlet's branch first." : "Choose one of this merchant's branches."));
        }
        if (outletId is null)
        {
            return reach is null || reach.Contains(branch.Id)
                ? (branch.Id, null)
                : (null, Error("branchId", "Choose a branch you look after."));
        }

        var outlet = visible.FirstOrDefault(p => p.Id == outletId && p.IsOutlet);
        if (outlet is null || outlet.BranchId != branch.Id)
        {
            return (null, Error("outletId", "Choose an outlet of the chosen branch."));
        }
        return reach is null || reach.Contains(outlet.Id)
            ? (outlet.Id, null)
            : (null, Error("outletId", "Choose an outlet you look after."));
    }

    /// <summary>
    /// The places whose users a branch or outlet manager reaches: their outlets, and a branch
    /// manager's own branch. Not the branch above an outlet manager (its manager isn't theirs).
    /// </summary>
    public static IReadOnlySet<Guid> UserPlacesOf(OrgScope scope)
    {
        var ids = new HashSet<Guid>(scope.OutletIds ?? new HashSet<Guid>());
        if (scope.Level == RoleLevel.Branch && scope.PlaceId is { } own) ids.Add(own);
        return ids;
    }

    /// <summary>
    /// The places whose users a Users-page filter shows: the outlets asked for (within the caller's
    /// scope), and the branch itself (its manager) unless the caller is an outlet manager. Null
    /// when nothing is asked for; empty when what's asked is outside the scope.
    /// </summary>
    public async Task<IReadOnlySet<Guid>?> UserPlacesForFilterAsync(OrgScope scope, Guid? branchId, Guid? outletId, CancellationToken cancellationToken)
    {
        if (branchId is null && outletId is null) return null;
        var outlets = await OutletsForAsync(scope, branchId, outletId, cancellationToken) ?? new HashSet<Guid>();
        if (outlets.Count == 0) return outlets;
        var ids = new HashSet<Guid>(outlets);
        if (outletId is null && branchId is { } branch && scope.Level != RoleLevel.Outlet) ids.Add(branch);
        return ids;
    }

    /// <summary>The branches and outlets the caller may see at one merchant (their own, for merchant users).</summary>
    public async Task<IReadOnlyList<OrgPlace>> VisiblePlacesAsync(OrgScope scope, Guid merchantId, CancellationToken cancellationToken)
    {
        if (!scope.All && merchantId != scope.MerchantId) return [];
        var all = await places.PlacesOfAsync(merchantId, cancellationToken);
        if (scope.OutletIds is null) return all;
        // An outlet they see, and the branch it belongs to
        var outlets = all.Where(p => p.IsOutlet && scope.OutletIds.Contains(p.Id)).ToList();
        var branches = outlets.Select(o => o.BranchId).ToHashSet();
        if (scope.Level == RoleLevel.Branch && scope.PlaceId is { } own) branches.Add(own);
        return [.. all.Where(p => !p.IsOutlet && branches.Contains(p.Id)), .. outlets];
    }
}
