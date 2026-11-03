namespace PermissionApp.Application.Features.Organisations;

// Field names match the dashboard's forms, so duplicate errors land on the right input.

public sealed record IssuingBankResponse(Guid Id, string Name, string SwiftCode, string Status);

public sealed record IssuingBankRequest(string Name, string SwiftCode, string Status);

/// <param name="LoginUsername">The merchant's first login, if it has one.</param>
public sealed record MerchantResponse(
    Guid Id,
    string Name,
    string MerchantCode,
    string PanNumber,
    string PhoneNumber,
    string Email,
    string Status,
    string? LoginUsername);

/// <summary>The merchant's business details, shared by create and update.</summary>
public interface IMerchantFields
{
    string Name { get; }
    string MerchantCode { get; }
    string PanNumber { get; }
    string PhoneNumber { get; }
    string Email { get; }
    string Status { get; }
}

public sealed record MerchantRequest(
    string Name,
    string MerchantCode,
    string PanNumber,
    string PhoneNumber,
    string Email,
    string Status) : IMerchantFields;

public sealed record MerchantLoginRequest(string Username, string FirstName, string LastName);

/// <summary>Adding a merchant also creates its first login.</summary>
public sealed record CreateMerchantRequest(
    string Name,
    string MerchantCode,
    string PanNumber,
    string PhoneNumber,
    string Email,
    string Status,
    MerchantLoginRequest Login) : IMerchantFields;

/// <param name="TemporaryPassword">Shown once so the admin can pass it on; never stored in plain text.</param>
public sealed record CreatedMerchantResponse(MerchantResponse Merchant, string LoginUsername, string TemporaryPassword);

public sealed record OrganisationOption(Guid Id, string Name);

/// <summary>Names for filter dropdowns, e.g. on the transactions page.</summary>
public sealed record OrganisationOptions(IReadOnlyList<OrganisationOption> Banks, IReadOnlyList<OrganisationOption> Merchants);
