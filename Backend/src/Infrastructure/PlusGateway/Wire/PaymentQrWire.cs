using System.Text.Json.Serialization;
using PermissionApp.Application.Features.Lending.Applications;
using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.PlusGateway.Wire;

/// <summary>
/// POST api/v1/payment: a QR for the down payment (or the account check in full cash). A VCC sale
/// has no loan session at the gateway, so it names the bank and uses our own reference.
/// </summary>
internal static class PaymentQrWire
{
    public const string Path = "api/v1/payment";

    /// <summary>The gateway gives no expiry; the screen counts down from the same 5 minutes.</summary>
    public static readonly TimeSpan ValidFor = TimeSpan.FromSeconds(LoanRules.QrExpirySeconds);

    internal sealed record Body(
        [property: JsonPropertyName("referenceNumber")] string ReferenceNumber,
        [property: JsonPropertyName("amount")] decimal Amount,
        [property: JsonPropertyName("terminal")] string? Terminal,
        [property: JsonPropertyName("merchant")] string Merchant,
        [property: JsonPropertyName("remarks")] string Remarks,
        [property: JsonPropertyName("bank")] string? Bank = null);

    internal sealed record Data(
        [property: JsonPropertyName("qr_data")] string? QrData,
        [property: JsonPropertyName("paymentReference")] string? PaymentReference);

    public static Body From(LoanApplication application, GatewayMerchant merchant, long amountPaisa) => new(
        application.GatewayReference ?? "",
        Money.ToRupees(amountPaisa),
        merchant.Terminal,
        merchant.MerchantName,
        application.IsVcc ? $"{application.Reference} down payment (VCC)" : $"{application.Reference} down payment",
        application.IsVcc ? application.BankCode : null);

    public static QrCode? ToQr(Data? data, DateTime now) =>
        data is { PaymentReference: { Length: > 0 } reference, QrData: { Length: > 0 } payload }
            ? new QrCode(reference.Trim(), payload, now + ValidFor)
            : null;
}
