using System.Text.Json.Serialization;
using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.PlusGateway.Wire;

/// <summary>POST api/v1/loan/request: the bank checks the account and texts the customer a code.</summary>
internal static class LoanRequestWire
{
    public const string Path = "api/v1/loan/request";

    internal sealed record Body(
        [property: JsonPropertyName("requestId")] string RequestId,
        [property: JsonPropertyName("accountNumber")] string AccountNumber,
        [property: JsonPropertyName("bank")] string Bank,
        [property: JsonPropertyName("mrp")] decimal Mrp,
        [property: JsonPropertyName("downPayment")] decimal DownPayment,
        [property: JsonPropertyName("loanAmount")] decimal LoanAmount,
        [property: JsonPropertyName("product")] string Product,
        [property: JsonPropertyName("customerName")] string CustomerName,
        [property: JsonPropertyName("phoneNumber")] string PhoneNumber,
        [property: JsonPropertyName("tenure")] int Tenure,
        [property: JsonPropertyName("mid")] string Mid,
        [property: JsonPropertyName("store_id")] string StoreId,
        [property: JsonPropertyName("merchant_name")] string MerchantName);

    internal sealed record Data(
        [property: JsonPropertyName("referenceNumber")] string? ReferenceNumber,
        [property: JsonPropertyName("mobile_number")] string? MobileNumber,
        [property: JsonPropertyName("expiresInSeconds")] int ExpiresInSeconds);

    /// <summary>The application's id is the request id, so a request sent twice is the same request.</summary>
    public static Body From(LoanApplication application, GatewayMerchant merchant, string accountNumber, string mobile) => new(
        application.Id.ToString("N"),
        accountNumber,
        application.BankCode,
        Money.ToRupees(application.MrpPaisa),
        Money.ToRupees(application.DownPaymentPaisa),
        Money.ToRupees(application.LoanPaisa),
        application.ProductName,
        application.AccountName,
        mobile,
        application.Tenure,
        merchant.Mid,
        merchant.StoreId,
        merchant.MerchantName);

    /// <summary>Null when the answer lacks what the next step needs.</summary>
    public static OtpSent? ToOtpSent(Data? data, DateTime now) =>
        data is { ReferenceNumber: { Length: > 0 } reference, MobileNumber: { Length: > 0 } masked, ExpiresInSeconds: > 0 }
            ? new OtpSent(reference.Trim(), now.AddSeconds(data.ExpiresInSeconds), masked.Trim())
            : null;
}
