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
    public const string Roles = "role";
    public const string Lending = "lending";
    /// <summary>Issuing rewards through the redemption engine, and their history.</summary>
    public const string Rewards = "rewards";

    public static readonly (string Code, string Name)[] All =
    [
        (Dashboard, "Overview"),
        (Transactions, "Transactions"),
        (IssuingBanks, "Issuing banks"),
        (Merchants, "Merchants"),
        (Users, "Users"),
        (Lending, "Digital Lending"),
        (Rewards, "Rewards")
    ];
}

/// <summary>One permission that can be ticked on a role, e.g. "Export" on Transactions.</summary>
public sealed record PermissionActionDefinition(string Key, string Label, PermissionAction Action);

/// <param name="AllowedForMerchants">
/// False for areas that show every organisation's data. Their endpoints aren't limited to one
/// merchant, so a merchant role must never hold them.
/// </param>
public sealed record PermissionAreaDefinition(
    string Code,
    string Name,
    bool AllowedForMerchants,
    IReadOnlyList<PermissionActionDefinition> Actions);

/// <summary>Every permission the Roles page can control.</summary>
public static class PermissionCatalogue
{
    private static readonly PermissionActionDefinition View = new("read", "View", PermissionAction.Read);
    private static readonly PermissionActionDefinition Add = new("create", "Add", PermissionAction.Create);
    private static readonly PermissionActionDefinition Edit = new("update", "Edit", PermissionAction.Update);

    public static readonly IReadOnlyList<PermissionAreaDefinition> Areas =
    [
        new(DashboardResources.Dashboard, "Overview", true, [View]),
        new(DashboardResources.Transactions, "Transactions", true,
            [View, new("export", "Export", PermissionAction.Export)]),
        new(DashboardResources.Lending, "Digital Lending", true, [View, Add]),
        // Banks only: rewards are issued with a bank's engine credentials, so never a merchant role
        new(DashboardResources.Rewards, "Rewards", false, [View, new("create", "Issue", PermissionAction.Create)]),
        new(DashboardResources.Users, "Users", true,
        [
            View, Add, Edit,
            new("lock", "Lock and unlock", PermissionAction.Lock),
            new("reset_password", "Reset password", PermissionAction.ResetPassword),
            new("reset_two_factor", "Reset two-factor", PermissionAction.ResetTwoFactor),
            new("delete", "Activate and deactivate", PermissionAction.Delete)
        ]),
        new(DashboardResources.Merchants, "Merchants", false, [View, Add, Edit]),
        new(DashboardResources.IssuingBanks, "Issuing banks", false, [View, Add, Edit]),
        new(DashboardResources.Roles, "Roles", false,
            [View, Add, Edit, new("delete", "Delete", PermissionAction.Delete)])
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

    /// <summary>Locked roles can't be edited, so every merchant always has a role that can run its team.</summary>
    public static bool IsLocked(string code) => code is SuperAdmin or Bank or Merchant;

    /// <summary>Built-in roles can't be deleted. Manager and Viewer can still be edited.</summary>
    public static bool IsBuiltIn(string code) => IsLocked(code) || code is MerchantManager or MerchantViewer;

    /// <summary>Every role except the super admin and bank roles is for merchant users.</summary>
    public static bool IsForMerchants(string code) => code is not (SuperAdmin or Bank);

    public static string ForUserType(UserType type) => type switch
    {
        UserType.SuperAdmin => SuperAdmin,
        UserType.Bank => Bank,
        UserType.Merchant => Merchant,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    /// <summary>
    /// What bank users may do: see their own transactions (and export them), see their own
    /// organisation's users, and issue their own bank's rewards and see their history. Only the
    /// super admin can change anything else.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, PermissionAction> OrganisationGrants =
        new Dictionary<string, PermissionAction>
        {
            [DashboardResources.Transactions] = PermissionAction.Read | PermissionAction.Export,
            [DashboardResources.Users] = PermissionAction.Read,
            [DashboardResources.Rewards] = PermissionAction.Read | PermissionAction.Create
        };

    /// <summary>
    /// The roles a merchant user can hold, strongest first. DashboardUserService keeps a
    /// Merchant Admin's user management inside their own merchant.
    /// </summary>
    public static readonly IReadOnlyList<DashboardRoleDefinition> MerchantRoles =
    [
        new(Merchant, "Merchant Admin", "Sees and exports transactions, runs Digital Lending, and manages this merchant's users.", new Dictionary<string, PermissionAction>
        {
            [DashboardResources.Transactions] = PermissionAction.Read | PermissionAction.Export,
            [DashboardResources.Lending] = PermissionAction.Read | PermissionAction.Create,
            [DashboardResources.Users] = PermissionAction.Read | PermissionAction.Create | PermissionAction.Update | PermissionAction.Delete
                | PermissionAction.Lock | PermissionAction.ResetPassword | PermissionAction.ResetTwoFactor
        }),
        // Not OrganisationGrants: that is also the bank role's, and banks don't run Digital Lending
        new(MerchantManager, "Manager", "Sees and exports transactions, runs Digital Lending, and sees this merchant's users.", new Dictionary<string, PermissionAction>
        {
            [DashboardResources.Transactions] = PermissionAction.Read | PermissionAction.Export,
            [DashboardResources.Users] = PermissionAction.Read,
            [DashboardResources.Lending] = PermissionAction.Read | PermissionAction.Create
        }),
        new(MerchantViewer, "Viewer", "Sees transactions and Digital Lending.", new Dictionary<string, PermissionAction>
        {
            [DashboardResources.Transactions] = PermissionAction.Read,
            [DashboardResources.Lending] = PermissionAction.Read
        })
    ];
}
