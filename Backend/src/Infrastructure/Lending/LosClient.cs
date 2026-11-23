using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using PermissionApp.Application.Features.Lending;

namespace PermissionApp.Infrastructure.Lending;

public sealed class LosOptions
{
    public const string Section = "Los";
    public string BaseUrl { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 10;
}

/// <summary>
/// The lending system's API (spec v1.0): "Get Bank List", "Loan Request" and "Loan Confirmation".
/// Never logs customer data: at most the last 3 digits of the account and the LOS reference.
/// </summary>
public sealed class LosClient(HttpClient http, ILogger<LosClient> logger) : ILosClient
{
    public async Task<IReadOnlyList<LendingBank>> GetBanksAsync(CancellationToken cancellationToken)
    {
        if (http.BaseAddress is null)
        {
            throw new LosUnavailableException("Lending isn't set up on this server yet (Los:BaseUrl).");
        }

        LosEnvelope<BankListData>? body;
        try
        {
            body = await http.GetFromJsonAsync<LosEnvelope<BankListData>>("api/v1/banks", cancellationToken);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            if (cancellationToken.IsCancellationRequested) throw; // the user left the page
            logger.LogWarning(e, "LOS bank list request failed");
            throw new LosUnavailableException("The lending system didn't respond. Try again in a moment.", e);
        }

        if (body is not { Success: true })
        {
            logger.LogWarning("LOS bank list answered with code {Code}", body?.Code);
            throw new LosUnavailableException("The lending system couldn't list the banks. Try again in a moment.");
        }

        // The spec: show only active banks
        return (body.Data?.Banks ?? [])
            .Where(b => b.IsActive && !string.IsNullOrWhiteSpace(b.BankId))
            .Select(b => new LendingBank(b.BankId!, b.BankCode ?? "", b.BankName ?? b.BankId!))
            .OrderBy(b => b.Name)
            .ToList();
    }

    public async Task<LoanRequestResult> RequestLoanAsync(LoanRequest request, string bankCode)
    {
        if (http.BaseAddress is null)
        {
            throw new LosUnavailableException("Lending isn't set up on this server yet (Los:BaseUrl).");
        }

        var body = new LosLoanRequest(
            request.AccountNumber,
            bankCode,
            request.Mrp,
            request.DownPayment,
            request.LoanAmount,
            request.ProductName,
            request.AccountName.Trim(),
            "+977" + request.Mobile,
            request.Tenure);
        var account = "***" + request.AccountNumber[^3..];

        HttpResponseMessage response;
        LosLoanReply? reply = null;
        try
        {
            // Not cancelled when the user leaves: once sent, the SMS may go out anyway
            response = await http.PostAsJsonAsync("api/v1/loan/request", body, CancellationToken.None);
            reply = await ReadReplyAsync(response);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(e, "LOS loan request for account {Account} at {Bank} got no answer", account, bankCode);
            throw new LosUnavailableException(
                "The lending system didn't answer in time. The code may still reach the customer, so wait a minute before trying again.", e);
        }

        var status = response.StatusCode;
        // LOS's message explains a refusal; it carries no customer data
        logger.LogInformation("LOS loan request for account {Account} at {Bank}: HTTP {Status}, LOS {LosStatus} {LosCode} \"{LosMessage}\", reference {Reference}",
            account, bankCode, (int)status, reply?.StatusText, reply?.Code, reply?.Message, reply?.ReferenceNumber);

        if (response.IsSuccessStatusCode && reply?.StatusText == "00")
        {
            return string.IsNullOrWhiteSpace(reply.ReferenceNumber)
                ? throw new LosUnavailableException("The lending system accepted the request but sent no reference number. Contact support before trying again.")
                : new LoanRequestResult(reply.ReferenceNumber);
        }

        throw status switch
        {
            HttpStatusCode.BadRequest =>
                new LosRejectedException(400, reply?.Message ?? "The lending system refused the request. Check the details."),
            HttpStatusCode.TooManyRequests =>
                new LosRejectedException(429, reply?.Message ?? "Please wait before requesting another code.",
                    reply?.Data?.RetryAfterSeconds ?? RetryAfter(response)),
            _ => new LosUnavailableException(reply?.Message ?? "The lending system couldn't take the request. Try again in a moment.")
        };
    }

    public async Task<LoanConfirmation> ConfirmLoanAsync(string referenceNumber, string code)
    {
        if (http.BaseAddress is null)
        {
            throw new LosUnavailableException("Lending isn't set up on this server yet (Los:BaseUrl).");
        }

        HttpResponseMessage response;
        LosConfirmReply? reply;
        try
        {
            // Not cancelled when the user leaves: once sent, the code may be used up anyway
            response = await http.PostAsJsonAsync("api/v1/loan/confirmation",
                new LosConfirmRequest(referenceNumber, code), CancellationToken.None);
            reply = await ReadAsync<LosConfirmReply>(response);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(e, "LOS loan confirmation for reference {Reference} got no answer", referenceNumber);
            throw new LosUnavailableException(
                "The lending system didn't answer in time. Try Confirm again with the same code; don't ask for a new one yet.", e);
        }

        // Never the code or the QR string
        logger.LogInformation("LOS loan confirmation for reference {Reference}: HTTP {Status}, LOS {LosStatus} {LosCode} \"{LosMessage}\", amount {Amount}",
            referenceNumber, (int)response.StatusCode, reply?.StatusText, reply?.Code, reply?.Message, reply?.Amount);

        if (response.IsSuccessStatusCode && reply?.StatusText == "00")
        {
            if (string.IsNullOrWhiteSpace(reply.QrString) || reply.Amount is not > 0)
            {
                throw new LosUnavailableException("The lending system confirmed the code but sent no payment QR. Contact support before trying again.");
            }
            var reference = string.IsNullOrWhiteSpace(reply.ReferenceNumber) ? referenceNumber : reply.ReferenceNumber;
            return new LoanConfirmation(reference, reply.Amount.Value, reply.QrString);
        }

        throw response.StatusCode switch
        {
            HttpStatusCode.BadRequest =>
                new LosRejectedException(400, reply?.Message ?? "The code is wrong or has expired."),
            HttpStatusCode.TooManyRequests =>
                new LosRejectedException(429, reply?.Message ?? "Too many tries. Please wait before entering the code again.",
                    reply?.Data?.RetryAfterSeconds ?? RetryAfter(response)),
            _ => new LosUnavailableException(reply?.Message ?? "The lending system couldn't check the code. Try again in a moment.")
        };
    }

    private static Task<LosLoanReply?> ReadReplyAsync(HttpResponseMessage response) => ReadAsync<LosLoanReply>(response);

    private static async Task<T?> ReadAsync<T>(HttpResponseMessage response) where T : class
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(CancellationToken.None);
        }
        catch (JsonException)
        {
            return null; // not JSON, e.g. an nginx error page
        }
    }

    private sealed record LosConfirmRequest(
        [property: JsonPropertyName("referenceNumber")] string ReferenceNumber,
        [property: JsonPropertyName("confirmationCode")] string ConfirmationCode);

    // Success: { "status": "00", "referenceNumber", "amount", "QRString" }
    private sealed record LosConfirmReply(
        JsonElement Status,
        string? Code,
        string? Message,
        string? ReferenceNumber,
        decimal? Amount,
        [property: JsonPropertyName("QRString")] string? QrString,
        LosRetry? Data)
    {
        public string? StatusText => LosStatus.Text(Status);
    }

    private static int? RetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter?.Delta is { } delta ? (int)Math.Ceiling(delta.TotalSeconds) : null;

    // The spec's field names, exactly (note "MRP")
    private sealed record LosLoanRequest(
        [property: JsonPropertyName("accountNumber")] string AccountNumber,
        [property: JsonPropertyName("bank")] string Bank,
        [property: JsonPropertyName("MRP")] decimal Mrp,
        [property: JsonPropertyName("downPayment")] decimal DownPayment,
        [property: JsonPropertyName("loanAmount")] decimal LoanAmount,
        [property: JsonPropertyName("product")] string Product,
        [property: JsonPropertyName("customerName")] string CustomerName,
        [property: JsonPropertyName("phoneNumber")] string PhoneNumber,
        [property: JsonPropertyName("tenure")] int Tenure);

    // Success: { "status": "00", "referenceNumber": "…" }. Errors: { "status": false, "code", "message", "data" }
    private sealed record LosLoanReply(JsonElement Status, string? Code, string? Message, string? ReferenceNumber, LosRetry? Data)
    {
        public string? StatusText => LosStatus.Text(Status);
    }

    private sealed record LosRetry(int? RetryAfterSeconds);

    private sealed record LosEnvelope<T>(bool Success, string? Code, string? Message, T? Data);
    private sealed record BankListData(List<LosBank>? Banks);
    private sealed record LosBank(string? BankId, string? BankCode, string? BankName, bool IsActive);
}

/// <summary>LOS's "status": "00" means success; it may also come as a number or false</summary>
internal static class LosStatus
{
    public static string? Text(JsonElement status) => status.ValueKind switch
    {
        JsonValueKind.String => status.GetString(),
        JsonValueKind.Number => status.GetRawText().PadLeft(2, '0'),
        _ => null
    };
}
