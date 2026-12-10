namespace PermissionApp.Application.Features.Users;

/// <summary>A user as the dashboard's Users page shows it.</summary>
/// <param name="IsProtected">The seeded super admin: can't be locked, deactivated or deleted.</param>
public sealed record DashboardUserResponse(
    Guid Id,
    string Username,
    string FirstName,
    string? MiddleName,
    string LastName,
    string PhoneNumber,
    string Email,
    string UserType,
    Guid? BankId,
    Guid? MerchantId,
    string Status,
    bool Locked,
    bool IsProtected,
    /// <summary>The user has set up an authenticator app.</summary>
    bool TwoFactorEnabled,
    string? RoleCode,
    string? RoleName,
    /// <summary>Where a merchant user works ("Works at"); both null: the whole merchant.</summary>
    Guid? BranchId = null,
    string? BranchName = null,
    Guid? OutletId = null,
    string? OutletName = null,
    /// <summary>Whether the temporary password was emailed: not-emailed, pending, delivered or not-delivered.</summary>
    string CredentialDelivery = CredentialDeliveryNames.NotEmailed);

/// <summary>How <see cref="Domain.Enums.CredentialDelivery"/> is written in the API.</summary>
public static class CredentialDeliveryNames
{
    public const string NotEmailed = "not-emailed";
    public const string Pending = "pending";
    public const string Delivered = "delivered";
    public const string NotDelivered = "not-delivered";

    public static string Of(Domain.Enums.CredentialDelivery delivery) => delivery switch
    {
        Domain.Enums.CredentialDelivery.Pending => Pending,
        Domain.Enums.CredentialDelivery.Delivered => Delivered,
        Domain.Enums.CredentialDelivery.NotDelivered => NotDelivered,
        _ => NotEmailed
    };
}

/// <summary>A role that can be chosen for a merchant user.</summary>
public sealed record DashboardRoleOption(string Code, string Name, string Description);

/// <summary>A new role only: where the user works stays as it is.</summary>
public sealed record ChangeUserRoleRequest(string RoleCode);

/// <summary>A merchant on User Management, with its users counted (they load when it's opened).</summary>
/// <param name="Status">"active" or "inactive".</param>
/// <param name="Active">Users who can sign in now: active and not locked.</param>
public sealed record MerchantUserGroup(Guid MerchantId, string Name, string Code, string Status, int Users, int Active);

public sealed record DashboardUserPage(
    IReadOnlyList<DashboardUserResponse> Items,
    int Page,
    int PageSize,
    int Total,
    int ActiveCount);

/// <summary>Details that can change after creation. Type and organisation never can.</summary>
public interface IUserDetailFields
{
    string Username { get; }
    string FirstName { get; }
    string? MiddleName { get; }
    string LastName { get; }
    string PhoneNumber { get; }
    string Email { get; }
    string Status { get; }
}

/// <param name="UserType">"bank" or "merchant". There are no new super admins.</param>
/// <param name="MerchantId">The merchant a merchant user joins. A Merchant Admin can only use their own.</param>
/// <param name="RoleCode">The role of a merchant user.</param>
/// <param name="EmailCredentials">Email the temporary password to the user instead of showing it to the creator.</param>
public sealed record CreateDashboardUserRequest(
    string Username,
    string FirstName,
    string? MiddleName,
    string LastName,
    string PhoneNumber,
    string Email,
    string Status,
    string UserType,
    Guid? BankId,
    Guid? MerchantId = null,
    string? RoleCode = null,
    Guid? BranchId = null,
    Guid? OutletId = null,
    bool EmailCredentials = false) : IUserDetailFields;

/// <param name="BranchId">Where a merchant user works: a branch, or the outlet's branch. Neither: the whole merchant.</param>
/// <param name="OutletId">An outlet of that branch, when they work at one outlet.</param>
public sealed record UpdateDashboardUserRequest(
    string Username,
    string FirstName,
    string? MiddleName,
    string LastName,
    string PhoneNumber,
    string Email,
    string Status,
    Guid? BranchId = null,
    Guid? OutletId = null) : IUserDetailFields;

/// <param name="TemporaryPassword">
/// Shown once so the admin can pass it on. Null when it is emailed to the user instead: then
/// nobody but the user ever sees it.
/// </param>
public sealed record CreatedDashboardUserResponse(DashboardUserResponse User, string? TemporaryPassword);
