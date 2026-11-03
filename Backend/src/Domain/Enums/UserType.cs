namespace PermissionApp.Domain.Enums;

/// <summary>Decides whose data a user sees. Fixed when the user is created.</summary>
public enum UserType
{
    /// <summary>Fintara staff: sees everything, belongs to no organisation.</summary>
    SuperAdmin = 0,
    /// <summary>Belongs to one issuing bank and sees only that bank's data.</summary>
    Bank = 1,
    /// <summary>Belongs to one merchant and sees only that merchant's data.</summary>
    Merchant = 2
}
