namespace PermissionApp.Domain.Enums;

/// <summary>The three people a merchant names during onboarding.</summary>
public enum MerchantContactRole
{
    Sales = 0,
    Operations = 1,
    Finance = 2
}

/// <summary>Company papers asked for during onboarding.</summary>
public enum MerchantDocumentKind
{
    CompanyRegistration = 0,
    PanVat = 1
}
