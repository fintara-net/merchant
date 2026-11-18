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

/// <summary>A role the dashboard seeds, with what it allows.</summary>
public sealed record DashboardRoleDefinition(
    string Code,
    string Name,
    string Description,
    IReadOnlyDictionary<string, PermissionAction> Grants);

/// <summary>The fixed roles: super admin, bank, and the roles a merchant user can hold.</summary>
public static class DashboardRoles
{
    public const string SuperAdmin = "super-admin";
    public const string Bank = "bank";

    /// <summary>
    /// Merchant Admin. Keeps the original "merchant" code so every existing merchant login
    /// becomes a Merchant Admin without moving any data.
    /// </summary>
    public const string Merchant = "merchant";
    public const string MerchantManager = "merchant-manager";
    public const string MerchantViewer = "merchant-viewer";

    public static string ForUserType(UserType type) => type switch
    {
        UserType.SuperAdmin => SuperAdmin,
        UserType.Bank => Bank,
        UserType.Merchant => Merchant,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    /// <summary>
    /// What bank users may do: see their own transactions (and export them), and see their own
    /// organisation's users. Only the super admin can change anything.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, PermissionAction> OrganisationGrants =
        new Dictionary<string, PermissionAction>
        {
            [DashboardResources.Transactions] = PermissionAction.Read | PermissionAction.Export,
            [DashboardResources.Users] = PermissionAction.Read
        };

    /// <summary>
    /// The roles a merchant user can hold, strongest first. DashboardUserService keeps a
    /// Merchant Admin's user management inside their own merchant.
    /// </summary>
    public static readonly IReadOnlyList<DashboardRoleDefinition> MerchantRoles =
    [
        new(Merchant, "Merchant Admin", "Sees and exports transactions, and manages this merchant's users.", new Dictionary<string, PermissionAction>
        {
            [DashboardResources.Transactions] = PermissionAction.Read | PermissionAction.Export,
            [DashboardResources.Users] = PermissionAction.Read | PermissionAction.Create | PermissionAction.Update | PermissionAction.Delete
        }),
        new(MerchantManager, "Manager", "Sees and exports transactions, and sees this merchant's users.", OrganisationGrants),
        new(MerchantViewer, "Viewer", "Sees transactions only.", new Dictionary<string, PermissionAction>
        {
            [DashboardResources.Transactions] = PermissionAction.Read
        })
    ];
}
