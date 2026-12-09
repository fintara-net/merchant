using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Organisations.Places;

/// <summary>
/// A branch or outlet of a merchant. Merchant → branch → outlet: an outlet has the branch it
/// belongs to (<paramref name="BranchId"/>); a branch has none.
/// </summary>
public sealed record OrgPlace(Guid Id, Guid MerchantId, Guid? BranchId, string Name, int Position)
{
    public bool IsOutlet => BranchId is not null;
}

/// <summary>A user's place: the branch (branch level) or outlet (outlet level) they work at.</summary>
public sealed record OrgPlacement(RoleLevel Level, Guid? PlaceId);

public interface IOrgPlaceStore
{
    /// <summary>Every branch and outlet of one merchant.</summary>
    Task<IReadOnlyList<OrgPlace>> PlacesOfAsync(Guid merchantId, CancellationToken cancellationToken = default);

    /// <summary>Branches and outlets by id, of any merchant.</summary>
    Task<IReadOnlyList<OrgPlace>> FindAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);

    /// <summary>The level of the user's role at this merchant, and their active place.</summary>
    Task<OrgPlacement> PlacementOfAsync(Guid userId, Guid merchantId, CancellationToken cancellationToken = default);

    /// <summary>The active place of each of these users that has one.</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> PlacesOfUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);

    /// <summary>Moves the user to this place (null: none), and saves.</summary>
    Task SetPlaceAsync(Guid userId, Guid merchantId, Guid? placeId, CancellationToken cancellationToken = default);
}
