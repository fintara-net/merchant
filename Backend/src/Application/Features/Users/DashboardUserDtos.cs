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
    string? RoleName);

/// <summary>A role that can be chosen for a merchant user.</summary>
public sealed record DashboardRoleOption(string Code, string Name, string Description);

public sealed record ChangeUserRoleRequest(string RoleCode);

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

/// <param name="UserType">Only "bank" can be created here. Merchant logins come with their merchant; no new super admins.</param>
public sealed record CreateDashboardUserRequest(
    string Username,
    string FirstName,
    string? MiddleName,
    string LastName,
    string PhoneNumber,
    string Email,
    string Status,
    string UserType,
    Guid? BankId) : IUserDetailFields;

public sealed record UpdateDashboardUserRequest(
    string Username,
    string FirstName,
    string? MiddleName,
    string LastName,
    string PhoneNumber,
    string Email,
    string Status) : IUserDetailFields;

/// <param name="TemporaryPassword">Shown once so the admin can pass it on.</param>
public sealed record CreatedDashboardUserResponse(DashboardUserResponse User, string TemporaryPassword);
