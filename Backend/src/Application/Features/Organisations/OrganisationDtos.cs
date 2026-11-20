namespace PermissionApp.Application.Features.Organisations;

// Field names match the dashboard's forms, so duplicate errors land on the right input.

public sealed record IssuingBankResponse(Guid Id, string Name, string SwiftCode, string Status);

public sealed record IssuingBankRequest(string Name, string SwiftCode, string Status);

/// <summary>A merchant is the top-level store. Its users are added on the Users page.</summary>
/// <param name="OnboardingStatus">draft, submitted or active.</param>
public sealed record MerchantResponse(
    Guid Id,
    string Name,
    string MerchantCode,
    string PanNumber,
    string PhoneNumber,
    string Email,
    string Status,
    string OnboardingStatus);

public sealed record OrganisationOption(Guid Id, string Name);

/// <summary>Names for filter dropdowns, e.g. on the transactions page.</summary>
public sealed record OrganisationOptions(IReadOnlyList<OrganisationOption> Banks, IReadOnlyList<OrganisationOption> Merchants);
