using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Users;

/// <summary>User types as the dashboard spells them.</summary>
public static class UserTypeNames
{
    public const string SuperAdmin = "super-admin";
    public const string Bank = "bank";
    public const string Merchant = "merchant";

    public static string Of(UserType type) => type switch
    {
        UserType.SuperAdmin => SuperAdmin,
        UserType.Bank => Bank,
        UserType.Merchant => Merchant,
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    public static UserType? Parse(string? name) => name switch
    {
        SuperAdmin => UserType.SuperAdmin,
        Bank => UserType.Bank,
        Merchant => UserType.Merchant,
        _ => null
    };
}
