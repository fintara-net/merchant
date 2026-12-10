namespace PermissionApp.Application.Features.Organisations;

// Merchant onboarding requests and responses. Field names match the dashboard's onboarding
// forms, so validation errors land on the right input.

// ── Requests, one per step ────────────────────────────────────

/// <summary>Step 1: the company.</summary>
public sealed record MerchantCompanyRequest(
    string Name,
    string MerchantCode,
    string PanNumber,
    string RegistrationNumber,
    DateOnly? RegistrationDate,
    string PhoneNumber,
    string Email);

/// <summary>
/// A document slot in a step. <paramref name="UploadId"/> is a file uploaded for it (POST
/// onboarding/files); without one the slot keeps the file saved before. Other fields the
/// dashboard sends (name, size) are ignored: the upload is the source of truth.
/// </summary>
public sealed record DocumentInput(Guid? UploadId);

public sealed record ShareholderInput(string Name, decimal? SharePercent, string PhoneNumber, string Email);

/// <summary>Step 2: who owns the company, and its registration and PAN/VAT certificates.</summary>
public sealed record ShareholdersRequest(
    IReadOnlyList<ShareholderInput>? Shareholders,
    DocumentInput? RegistrationCertificate,
    DocumentInput? PanVatCertificate);

public sealed record ContactInput(string Name, string PhoneNumber, string Email);

/// <summary>Step 3: the merchant's sales, operations and finance people.</summary>
public sealed record ContactsRequest(ContactInput? Sales, ContactInput? Operations, ContactInput? Finance);

/// <param name="Id">Set when the outlet was saved before, so it keeps its identity.</param>
public sealed record OutletInput(Guid? Id, string Name, string ContactNumber, IReadOnlyList<string>? Terminals);

/// <param name="Id">Set when the branch was saved before, so it keeps its identity.</param>
public sealed record BranchInput(Guid? Id, string Name, string ContactNumber, IReadOnlyList<OutletInput>? Outlets);

/// <summary>Step 4: branches, their outlets, and the outlets' terminals.</summary>
public sealed record OutletsRequest(IReadOnlyList<BranchInput>? Branches);

/// <summary>Step 5: legal form and what the merchant sells.</summary>
public sealed record BusinessRequest(string BusinessType, string BusinessNature);

/// <param name="OutletId">Null for the company account.</param>
public sealed record AccountInput(
    Guid? OutletId,
    string BankName,
    string AccountName,
    string AccountNumber,
    string BankBranch,
    DocumentInput? Cheque);

/// <summary>Step 6: the company's settlement account, plus any outlet's own account.</summary>
public sealed record SettlementRequest(AccountInput? Company, IReadOnlyList<AccountInput>? OutletAccounts);

// ── Response: everything saved so far ─────────────────────────

/// <param name="Stored">The file is in storage and can be downloaded. False only for documents saved
/// before files were stored: they count as missing until a file is uploaded again.</param>
public sealed record DocumentDetails(string FileName, string ContentType, long SizeBytes, bool Stored);

/// <summary>A file just uploaded; its id goes in the step's document slot when the step is saved.</summary>
public sealed record MerchantUploadResponse(Guid Id, string FileName, string ContentType, long SizeBytes);

/// <summary>A file as it arrives in a request.</summary>
public sealed record IncomingFile(Stream Content, long Length, string FileName);

/// <summary>A stored file, opened for download.</summary>
public sealed record StoredFile(Stream Content, string ContentType, string FileName);

public sealed record MerchantCompanyDetails(
    string Name,
    string MerchantCode,
    string PanNumber,
    string RegistrationNumber,
    DateOnly? RegistrationDate,
    string PhoneNumber,
    string Email);

public sealed record ShareholderDetails(string Name, decimal SharePercent, string PhoneNumber, string Email);

public sealed record ShareholdersDetails(
    IReadOnlyList<ShareholderDetails> Shareholders,
    DocumentDetails? RegistrationCertificate,
    DocumentDetails? PanVatCertificate);

public sealed record ContactDetails(string Name, string PhoneNumber, string Email);

public sealed record ContactsDetails(ContactDetails? Sales, ContactDetails? Operations, ContactDetails? Finance);

public sealed record OutletDetails(Guid Id, string Name, string ContactNumber, IReadOnlyList<string> Terminals);

public sealed record BranchDetails(Guid Id, string Name, string ContactNumber, IReadOnlyList<OutletDetails> Outlets);

public sealed record BusinessDetails(string BusinessType, string BusinessNature);

public sealed record AccountDetails(
    Guid? OutletId,
    string BankName,
    string AccountName,
    string AccountNumber,
    string BankBranch,
    DocumentDetails Cheque);

public sealed record SettlementDetails(AccountDetails? Company, IReadOnlyList<AccountDetails> OutletAccounts);

/// <param name="Status">draft, submitted or active.</param>
/// <param name="CompletedSteps">Step keys that have everything they need: company, shareholders, contacts, outlets, business, settlement.</param>
public sealed record MerchantOnboardingResponse(
    Guid Id,
    string Status,
    IReadOnlyList<string> CompletedSteps,
    MerchantCompanyDetails Company,
    ShareholdersDetails Shareholders,
    ContactsDetails Contacts,
    IReadOnlyList<BranchDetails> Branches,
    BusinessDetails? Business,
    SettlementDetails Settlement);

public static class OnboardingSteps
{
    public const string Company = "company";
    public const string Shareholders = "shareholders";
    public const string Contacts = "contacts";
    public const string Outlets = "outlets";
    public const string Business = "business";
    public const string Settlement = "settlement";

    /// <summary>Every step that must be complete before submitting, in order.</summary>
    public static readonly string[] Required = [Company, Shareholders, Contacts, Outlets, Business, Settlement];
}

/// <summary>The choices for step 5. Codes are stored; labels live in the dashboard.</summary>
public static class BusinessOptions
{
    public static readonly string[] Types =
    [
        "sole-proprietorship", "partnership", "private-limited", "public-limited", "cooperative", "ngo", "government"
    ];

    public static readonly string[] Natures =
    [
        "retail", "grocery", "restaurant", "hotel-travel", "electronics", "fashion", "health-pharmacy",
        "education", "fuel", "services", "e-commerce", "other"
    ];
}
