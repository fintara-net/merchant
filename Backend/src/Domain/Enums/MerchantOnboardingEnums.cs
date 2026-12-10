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

/// <summary>What an onboarding upload is for: one of the company papers, or a cheque copy.</summary>
public enum MerchantFileKind
{
    CompanyRegistration = 0,
    PanVat = 1,
    Cheque = 2
}
