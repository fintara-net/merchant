namespace PermissionApp.Domain.Enums;

public static class PermissionActionExtensions
{
    public static bool Has(this PermissionAction mask, PermissionAction required) =>
        (mask & required) == required;
}
