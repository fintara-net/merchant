using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Users;

/// <param name="OrganisationIds">Only users of these banks or merchants; null for all.</param>
/// <param name="PlaceIds">Only users placed at one of these branches or outlets (UserBranch).</param>
public sealed record UserSearch(UserType? Type, IReadOnlyCollection<Guid>? OrganisationIds, int Page, int PageSize,
    IReadOnlyCollection<Guid>? PlaceIds = null);

/// <param name="ActiveCount">Active, unlocked users among all matches (not just this page).</param>
public sealed record UserSearchResult(IReadOnlyList<User> Items, int Total, int ActiveCount);
