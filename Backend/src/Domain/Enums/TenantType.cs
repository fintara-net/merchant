namespace PermissionApp.Domain.Enums;

/// <summary>What kind of organisation a tenant is.</summary>
public enum TenantType
{
    /// <summary>Rows created before organisations had a type.</summary>
    Unspecified = 0,
    Bank = 1,
    Merchant = 2
}
