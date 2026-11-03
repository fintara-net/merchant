using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Users;

/// <param name="OrganisationId">Only users of this bank or merchant; null for all.</param>
public sealed record UserSearch(UserType? Type, Guid? OrganisationId, int Page, int PageSize);

/// <param name="ActiveCount">Active, unlocked users among all matches (not just this page).</param>
public sealed record UserSearchResult(IReadOnlyList<User> Items, int Total, int ActiveCount);
