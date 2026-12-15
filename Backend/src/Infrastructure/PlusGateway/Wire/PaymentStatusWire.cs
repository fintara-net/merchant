using System.Text.Json.Serialization;
using PermissionApp.Application.Features.Lending.Gateway;

namespace PermissionApp.Infrastructure.PlusGateway.Wire;

/// <summary>GET api/v1/payment/status: "00" paid, "09" pending, "99" failed.</summary>
internal static class PaymentStatusWire
{
    internal sealed record Data([property: JsonPropertyName("status")] string? Status);

    public static string PathFor(string referenceNumber, string paymentReference) =>
        $"api/v1/payment/status?referenceNumber={Uri.EscapeDataString(referenceNumber)}&paymentReference={Uri.EscapeDataString(paymentReference)}";

    public static PaymentCheck? ToCheck(Data? data) => data?.Status?.Trim() switch
    {
        "00" => new PaymentCheck(PaymentState.Paid),
        "09" => new PaymentCheck(PaymentState.Pending),
        "99" => new PaymentCheck(PaymentState.Failed),
        _ => null
    };
}
