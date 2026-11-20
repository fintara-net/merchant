namespace PermissionApp.Domain.Enums;

/// <summary>Where a merchant is in onboarding. Only active merchants can have users.</summary>
public enum MerchantOnboardingStatus
{
    /// <summary>Being filled in; saved after every step.</summary>
    Draft = 0,

    /// <summary>All steps done and sent for approval.</summary>
    Submitted = 1,

    /// <summary>Approved, or added before onboarding existed.</summary>
    Active = 2
}
