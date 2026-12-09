using PermissionApp.Application.Features.Authorization;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Me;

/// <summary>
/// Permission names the dashboard checks. They must match Frontend/src/features/permissions/permissions.ts.
/// </summary>
public static class DashboardPermissions
{
    public const string DashboardView = "dashboard:view";
    public const string TransactionsRead = "transactions:read";
    public const string TransactionsExport = "transactions:export";
    public const string IssuingBanksRead = "issuing_banks:read";
    public const string IssuingBanksManage = "issuing_banks:manage";
    public const string MerchantsRead = "merchants:read";
    public const string MerchantsManage = "merchants:manage";
    public const string UsersRead = "users:read";
    public const string UsersManage = "users:manage";
    public const string UsersCreate = "users:create";
    public const string UsersUpdate = "users:update";
    public const string UsersDeactivate = "users:deactivate";
    public const string UsersLock = "users:lock";
    public const string UsersResetPassword = "users:reset_password";
    public const string UsersResetTwoFactor = "users:reset_two_factor";
    public const string RolesRead = "roles:read";
    public const string RolesCreate = "roles:create";
    public const string RolesUpdate = "roles:update";
    public const string RolesDelete = "roles:delete";
    public const string LendingRead = "lending:read";
    public const string LendingCreate = "lending:create";
    public const string ProductsRead = "products:read";
    public const string ProductsCreate = "products:create";
    public const string ProductsUpdate = "products:update";
    public const string ProductsDelete = "products:delete";
    public const string CategoriesRead = "product_categories:read";
    public const string CategoriesCreate = "product_categories:create";
    public const string CategoriesUpdate = "product_categories:update";
    public const string CategoriesDelete = "product_categories:delete";
    public const string BrandsRead = "product_brands:read";
    public const string BrandsCreate = "product_brands:create";
    public const string BrandsUpdate = "product_brands:update";
    public const string BrandsDelete = "product_brands:delete";

    public static readonly IReadOnlyList<string> All =
    [
        DashboardView,
        TransactionsRead,
        TransactionsExport,
        IssuingBanksRead,
        IssuingBanksManage,
        MerchantsRead,
        MerchantsManage,
        UsersRead,
        UsersManage,
        UsersCreate,
        UsersUpdate,
        UsersDeactivate,
        UsersLock,
        UsersResetPassword,
        UsersResetTwoFactor,
        RolesRead,
        RolesCreate,
        RolesUpdate,
        RolesDelete,
        LendingRead,
        LendingCreate,
        ProductsRead,
        ProductsCreate,
        ProductsUpdate,
        ProductsDelete,
        CategoriesRead,
        CategoriesCreate,
        CategoriesUpdate,
        CategoriesDelete,
        BrandsRead,
        BrandsCreate,
        BrandsUpdate,
        BrandsDelete
    ];

    private const PermissionAction AnyChange = PermissionAction.Create | PermissionAction.Update | PermissionAction.Delete
        | PermissionAction.Lock | PermissionAction.ResetPassword | PermissionAction.ResetTwoFactor;

    /// <summary>
    /// Turns resource bitmasks ({ "merchants": Read|Update }) into the names the dashboard
    /// checks ("merchants:read", "merchants:manage"). Any change bit means "manage".
    /// </summary>
    public static IReadOnlyList<string> FromGrants(IReadOnlyDictionary<string, PermissionAction> grants)
    {
        var names = new List<string>();
        bool Has(string resource, PermissionAction action) =>
            grants.TryGetValue(resource, out var mask) && (mask & action) != 0;

        if (Has(DashboardResources.Dashboard, PermissionAction.Read)) names.Add(DashboardView);
        if (Has(DashboardResources.Transactions, PermissionAction.Read)) names.Add(TransactionsRead);
        if (Has(DashboardResources.Transactions, PermissionAction.Export)) names.Add(TransactionsExport);
        if (Has(DashboardResources.IssuingBanks, PermissionAction.Read)) names.Add(IssuingBanksRead);
        if (Has(DashboardResources.IssuingBanks, AnyChange)) names.Add(IssuingBanksManage);
        if (Has(DashboardResources.Merchants, PermissionAction.Read)) names.Add(MerchantsRead);
        if (Has(DashboardResources.Merchants, AnyChange)) names.Add(MerchantsManage);
        if (Has(DashboardResources.Users, PermissionAction.Read)) names.Add(UsersRead);
        if (Has(DashboardResources.Users, AnyChange)) names.Add(UsersManage);
        if (Has(DashboardResources.Users, PermissionAction.Create)) names.Add(UsersCreate);
        if (Has(DashboardResources.Users, PermissionAction.Update)) names.Add(UsersUpdate);
        if (Has(DashboardResources.Users, PermissionAction.Delete)) names.Add(UsersDeactivate);
        if (Has(DashboardResources.Users, PermissionAction.Lock)) names.Add(UsersLock);
        if (Has(DashboardResources.Users, PermissionAction.ResetPassword)) names.Add(UsersResetPassword);
        if (Has(DashboardResources.Users, PermissionAction.ResetTwoFactor)) names.Add(UsersResetTwoFactor);
        if (Has(DashboardResources.Roles, PermissionAction.Read)) names.Add(RolesRead);
        if (Has(DashboardResources.Roles, PermissionAction.Create)) names.Add(RolesCreate);
        if (Has(DashboardResources.Roles, PermissionAction.Update)) names.Add(RolesUpdate);
        if (Has(DashboardResources.Roles, PermissionAction.Delete)) names.Add(RolesDelete);
        if (Has(DashboardResources.Lending, PermissionAction.Read)) names.Add(LendingRead);
        if (Has(DashboardResources.Lending, PermissionAction.Create)) names.Add(LendingCreate);
        if (Has(DashboardResources.Products, PermissionAction.Read)) names.Add(ProductsRead);
        if (Has(DashboardResources.Products, PermissionAction.Create)) names.Add(ProductsCreate);
        if (Has(DashboardResources.Products, PermissionAction.Update)) names.Add(ProductsUpdate);
        if (Has(DashboardResources.Products, PermissionAction.Delete)) names.Add(ProductsDelete);
        if (Has(DashboardResources.ProductCategories, PermissionAction.Read)) names.Add(CategoriesRead);
        if (Has(DashboardResources.ProductCategories, PermissionAction.Create)) names.Add(CategoriesCreate);
        if (Has(DashboardResources.ProductCategories, PermissionAction.Update)) names.Add(CategoriesUpdate);
        if (Has(DashboardResources.ProductCategories, PermissionAction.Delete)) names.Add(CategoriesDelete);
        if (Has(DashboardResources.ProductBrands, PermissionAction.Read)) names.Add(BrandsRead);
        if (Has(DashboardResources.ProductBrands, PermissionAction.Create)) names.Add(BrandsCreate);
        if (Has(DashboardResources.ProductBrands, PermissionAction.Update)) names.Add(BrandsUpdate);
        if (Has(DashboardResources.ProductBrands, PermissionAction.Delete)) names.Add(BrandsDelete);
        return names;
    }
}
