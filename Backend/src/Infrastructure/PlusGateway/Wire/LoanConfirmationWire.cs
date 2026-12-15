using System.Text.Json.Serialization;
using PermissionApp.Application.Features.Lending.Gateway;

namespace PermissionApp.Infrastructure.PlusGateway.Wire;

/// <summary>
/// POST api/v1/loan/confirmation: the customer's code, and the bank's answer. "00" is approved in
/// full, "03" in part. A decline comes back as an error (422 LOAN_NOT_ELIGIBLE), not here.
/// </summary>
internal static class LoanConfirmationWire
{
    public const string Path = "api/v1/loan/confirmation";
    public const string NotEligibleCode = "LOAN_NOT_ELIGIBLE";

    internal sealed record Body(
        [property: JsonPropertyName("referenceNumber")] string ReferenceNumber,
        [property: JsonPropertyName("confirmationCode")] string ConfirmationCode);

    internal sealed record Data(
        [property: JsonPropertyName("status")] string? Status,
        [property: JsonPropertyName("requested_amount")] decimal RequestedAmount,
        [property: JsonPropertyName("eligible_amount")] decimal EligibleAmount);

    /// <summary>Null when the answer isn't one we understand.</summary>
    public static BankDecision? ToDecision(Data? data) => data?.Status?.Trim() switch
    {
        "00" => new BankDecision(true, null, null),
        "03" when Money.ToPaisa(data.EligibleAmount) is { } eligible and > 0 => new BankDecision(true, eligible, null),
        _ => null
    };
}
