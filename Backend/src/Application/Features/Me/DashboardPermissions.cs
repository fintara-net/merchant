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
        UsersManage
    ];
}
