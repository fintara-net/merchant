namespace PermissionApp.Domain.Enums;

/// <summary>
/// How much of a merchant a role covers. Merchant → branch → outlet: a branch-level user sees
/// their branch and its outlets, an outlet-level user only their outlet. Which branch or outlet
/// is the user's placement (UserBranch).
/// </summary>
public enum RoleLevel
{
    /// <summary>The whole merchant: every branch and outlet (the tenant).</summary>
    Merchant = 0,
    Branch = 1,
    Outlet = 2
}
