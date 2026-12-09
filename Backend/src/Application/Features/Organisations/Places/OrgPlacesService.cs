using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Organisations.Places;

/// <param name="Level">"merchant", "branch" or "outlet": how much of the merchant the caller sees.</param>
/// <param name="BranchId">A branch or outlet manager's branch.</param>
/// <param name="OutletId">An outlet manager's outlet.</param>
/// <param name="Branches">The branches and outlets the caller may see and filter on, in order.</param>
public sealed record OrgPlacesResponse(string Level, Guid? BranchId, Guid? OutletId, IReadOnlyList<OrgBranchResponse> Branches);

public sealed record OrgBranchResponse(Guid Id, string Name, IReadOnlyList<OrgOutletResponse> Outlets);

public sealed record OrgOutletResponse(Guid Id, string Name);

/// <summary>
/// The branch and outlet tree for pickers and filters: a merchant user gets their own merchant's,
/// cut to what they see; Fintara names the merchant (the user form, filters on a merchant).
/// Banks and Fintara without a merchant get none.
/// </summary>
public sealed class OrgPlacesService(IUserRepository users, OrgScopeService scopes)
{
    public async Task<OrgPlacesResponse> ForAsync(Guid callerId, Guid? merchantId, CancellationToken cancellationToken)
    {
        var caller = await users.GetByIdAsync(callerId, cancellationToken);
        if (caller is null) return Empty(RoleLevel.Merchant, null, null);

        var scope = await scopes.OfAsync(caller, cancellationToken);
        var merchant = caller.Type == UserType.SuperAdmin ? merchantId : scope.MerchantId;
        var (branchId, outletId) = (scope.Level, scope.PlaceId) switch
        {
            (RoleLevel.Branch, { } b) => (b, (Guid?)null),
            (RoleLevel.Outlet, { } o) => ((await scopes.DetailsAsync([o], cancellationToken)).GetValueOrDefault(o)?.BranchId, o),
            _ => ((Guid?)null, (Guid?)null)
        };
        if (merchant is not { } id) return Empty(scope.Level, branchId, outletId);

        var visible = await scopes.VisiblePlacesAsync(scope, id, cancellationToken);
        var branches = visible.Where(p => !p.IsOutlet).OrderBy(p => p.Position).ThenBy(p => p.Name)
            .Select(b => new OrgBranchResponse(b.Id, b.Name, visible
                .Where(o => o.BranchId == b.Id).OrderBy(o => o.Position).ThenBy(o => o.Name)
                .Select(o => new OrgOutletResponse(o.Id, o.Name)).ToList()))
            .ToList();
        return new OrgPlacesResponse(LevelName(scope.Level), branchId, outletId, branches);
    }

    private static OrgPlacesResponse Empty(RoleLevel level, Guid? branchId, Guid? outletId) =>
        new(LevelName(level), branchId, outletId, []);

    public static string LevelName(RoleLevel level) => level switch
    {
        RoleLevel.Branch => "branch",
        RoleLevel.Outlet => "outlet",
        _ => "merchant"
    };
}
