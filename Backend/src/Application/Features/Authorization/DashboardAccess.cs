using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Authorization;

/// <summary>Resource codes checked by [RequirePermission] on the dashboard endpoints.</summary>
public static class DashboardResources
{
    public const string Dashboard = "dashboard";
    public const string Transactions = "transactions";
    public const string IssuingBanks = "issuing_banks";
    public const string Merchants = "merchants";
    public const string Users = "users";

    public static readonly (string Code, string Name)[] All =
    [
        (Dashboard, "Overview"),
        (Transactions, "Transactions"),
        (IssuingBanks, "Issuing banks"),
        (Merchants, "Merchants"),
        (Users, "Users")
    ];
}

/// <summary>The three fixed roles, one per user type.</summary>
public static class DashboardRoles
{
    public const string SuperAdmin = "super-admin";
    public const string Bank = "bank";
    public const string Merchant = "merchant";

    public static string ForUserType(UserType type) => type switch
    {
        UserType.SuperAdmin => SuperAdmin,
        UserType.Bank => Bank,
        UserType.Merchant => Merchant,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    /// <summary>
    /// What bank and merchant users may do: see their own transactions (and export them), and
    /// see their own organisation's users. Only the super admin can change anything.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, PermissionAction> OrganisationGrants =
        new Dictionary<string, PermissionAction>
        {
            [DashboardResources.Transactions] = PermissionAction.Read | PermissionAction.Export,
            [DashboardResources.Users] = PermissionAction.Read
        };
}
