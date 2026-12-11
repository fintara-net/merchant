namespace PermissionApp.Domain.Enums;

public enum TenantType
{
    /// <summary>Rows created before organisations had a type.</summary>
    Unspecified = 0,
    Bank = 1,
    Merchant = 2
}
