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
    public const string Products = "products";
    public const string ProductCategories = "product_categories";
    public const string ProductBrands = "product_brands";

    public static readonly (string Code, string Name)[] All =
    [
        (Dashboard, "Overview"),
        (Transactions, "Transactions"),
        (IssuingBanks, "Issuing banks"),
        (Merchants, "Merchants"),
        (Users, "Users"),
        (Lending, "Digital Lending"),
        (Products, "Products"),
        (ProductCategories, "Categories"),
        (ProductBrands, "Brands")
    ];
}

/// <summary>One permission that can be ticked on a role, e.g. "Export" on Transactions.</summary>
public sealed record PermissionActionDefinition(string Key, string Label, PermissionAction Action);

/// <param name="AllowedForMerchants">
/// False for areas that show every organisation's data. Their endpoints aren't limited to one
/// merchant, so a merchant role must never hold them.
/// </param>
/// <param name="BankActions">
/// The actions the Bank role may hold here, by key; null when bank users can't use the area at
/// all. Bank endpoints only serve the bank's own transactions, and its users read-only.
/// </param>
public sealed record PermissionAreaDefinition(
    string Code,
    string Name,
    bool AllowedForMerchants,
    IReadOnlyList<PermissionActionDefinition> Actions,
    IReadOnlyList<string>? BankActions = null);

/// <summary>Every permission the Roles page can control.</summary>
public static class PermissionCatalogue
{
    private static readonly PermissionActionDefinition View = new("read", "View", PermissionAction.Read);
    private static readonly PermissionActionDefinition Add = new("create", "Add", PermissionAction.Create);
    private static readonly PermissionActionDefinition Edit = new("update", "Edit", PermissionAction.Update);
    private static readonly PermissionActionDefinition Delete = new("delete", "Delete", PermissionAction.Delete);

    public static readonly IReadOnlyList<PermissionAreaDefinition> Areas =
    [
        new(DashboardResources.Dashboard, "Overview", true, [View]),
        new(DashboardResources.Transactions, "Transactions", true,
            [View, new("export", "Export", PermissionAction.Export)], BankActions: ["read", "export"]),
        new(DashboardResources.Lending, "Digital Lending", true, [View, Add]),
        new(DashboardResources.Products, "Products", true, [View, Add, Edit, Delete]),
        // Products, categories and brands are one catalogue shared by every merchant. Merchant roles
        // start with View only; a merchant role the super admin gives Add, Edit or Delete changes
        // the shared lists for everyone (a merchant's added product is its own)
        new(DashboardResources.ProductCategories, "Categories", true, [View, Add, Edit, Delete]),
        new(DashboardResources.ProductBrands, "Brands", true, [View, Add, Edit, Delete]),
        new(DashboardResources.Users, "Users", true,
        [
            View, Add, Edit,
            new("lock", "Lock and unlock", PermissionAction.Lock),
            new("reset_password", "Reset password", PermissionAction.ResetPassword),
            new("reset_two_factor", "Reset two-factor", PermissionAction.ResetTwoFactor),
            new("delete", "Activate and deactivate", PermissionAction.Delete)
        ], BankActions: ["read"]),
        // Merchant users see only the merchants they onboarded (MerchantScope)
        new(DashboardResources.Merchants, "Merchants", true, [View, Add, Edit]),
        new(DashboardResources.IssuingBanks, "Issuing banks", false, [View, Add, Edit]),
        new(DashboardResources.Roles, "Roles", false, [View, Add, Edit, Delete])
    ];
}

/// <summary>
/// A role the dashboard seeds, with what it allows. Roles only say what a user may do; where they
/// work (a branch, an outlet, or the whole merchant) is chosen per user.
/// </summary>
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

    /// <summary>
    /// Built-in roles can't be deleted, because seeding, onboarding and sign-in look them up by
    /// code. That is all it means: the super admin edits every role's permissions, these included,
    /// and the seeded grants are only a starting point that restarts keep.
    /// </summary>
    public static bool IsBuiltIn(string code) =>
        code is SuperAdmin or Bank or Merchant or MerchantManager or MerchantViewer;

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
        new(Merchant, "Merchant Admin", "Sees and exports transactions, runs Digital Lending, sees the product catalogue, and manages this merchant's users.", new Dictionary<string, PermissionAction>
        {
            [DashboardResources.Transactions] = PermissionAction.Read | PermissionAction.Export,
            [DashboardResources.Lending] = PermissionAction.Read | PermissionAction.Create,
            [DashboardResources.Products] = PermissionAction.Read,
            [DashboardResources.ProductCategories] = PermissionAction.Read,
            [DashboardResources.ProductBrands] = PermissionAction.Read,
            [DashboardResources.Users] = PermissionAction.Read | PermissionAction.Create | PermissionAction.Update | PermissionAction.Delete
                | PermissionAction.Lock | PermissionAction.ResetPassword | PermissionAction.ResetTwoFactor
        }),
        // Not OrganisationGrants: that is also the bank role's, and banks don't run Digital Lending
        new(MerchantManager, "Manager", "Sees and exports transactions, runs Digital Lending, sees the product catalogue and this merchant's users.", new Dictionary<string, PermissionAction>
        {
            [DashboardResources.Transactions] = PermissionAction.Read | PermissionAction.Export,
            [DashboardResources.Users] = PermissionAction.Read,
            [DashboardResources.Lending] = PermissionAction.Read | PermissionAction.Create,
            [DashboardResources.Products] = PermissionAction.Read,
            [DashboardResources.ProductCategories] = PermissionAction.Read,
            [DashboardResources.ProductBrands] = PermissionAction.Read
        }),
        new(MerchantViewer, "Viewer", "Sees transactions, Digital Lending and products.", new Dictionary<string, PermissionAction>
        {
            [DashboardResources.Transactions] = PermissionAction.Read,
            [DashboardResources.Lending] = PermissionAction.Read,
            [DashboardResources.Products] = PermissionAction.Read,
            [DashboardResources.ProductCategories] = PermissionAction.Read,
            [DashboardResources.ProductBrands] = PermissionAction.Read
        })
    ];
}
