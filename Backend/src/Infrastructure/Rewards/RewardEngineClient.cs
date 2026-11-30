using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using PermissionApp.Application.Features.Rewards;

namespace PermissionApp.Infrastructure.Rewards;

public sealed class RewardEngineOptions
{
    public const string Section = "RewardEngine";

    /// <summary>The engine's origin, e.g. https://redeem.example.com. Empty: rewards are off.</summary>
    public string BaseUrl { get; set; } = "";

    public int TimeoutSeconds { get; set; } = 20;
}

/// <summary>
/// The redemption engine's partner API (POST /api/v1/redeem), signed per request with the
/// calling bank's own HMAC credentials. Logs the client id, status and engine request id; never
/// the secret, the signature, the auth headers or the customer's number.
/// </summary>
public sealed class RewardEngineClient(HttpClient http, TimeProvider clock, ILogger<RewardEngineClient> logger) : IRewardEngineClient
{
    private const string RedeemPath = "api/v1/redeem";
    private const string ResolvePath = "api/v1/redeem/resolve/";
    private const string SuccessStatus = "STAT0000";

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<EngineRedeemResult> RedeemAsync(EngineCredentials credentials, EngineRedeemRequest request)
    {
        // The exact bytes sent are the bytes signed
        var body = JsonSerializer.SerializeToUtf8Bytes(new EngineBody(
            request.ProductCode, request.DeliveryChannel, request.CustomerRef, request.RecipientNumber), Json);
        using var message = Signed(credentials, HttpMethod.Post, RedeemPath, body);

        HttpResponseMessage response;
        try
        {
            // Not cancelled when the user leaves: once sent, the reward may be issued anyway
            response = await http.SendAsync(message, CancellationToken.None);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(e, "Engine redeem as client {ClientId} for {ProductCode} got no answer", credentials.ClientId, request.ProductCode);
            throw new RewardEngineNoAnswerException("The redemption engine didn't answer.", e);
        }

        using (response)
        {
            var status = (int)response.StatusCode;
            if (response.StatusCode == HttpStatusCode.Created)
            {
                var reply = await ReadAsync<EngineReply>(response);
                if (reply is null || string.IsNullOrEmpty(reply.Status))
                {
                    // Processed, but we can't tell how: the customer may have been paid
                    logger.LogWarning("Engine redeem as client {ClientId}: 201 with an unreadable body", credentials.ClientId);
                    throw new RewardEngineNoAnswerException("The redemption engine's answer couldn't be read.");
                }

                logger.LogInformation(
                    "Engine redeem as client {ClientId} for {ProductCode}: HTTP 201, {EngineStatus}, request {EngineRequestId}",
                    credentials.ClientId, request.ProductCode, reply.Status, reply.RequestId);

                return new EngineRedeemResult(
                    reply.Status == SuccessStatus,
                    reply.Status,
                    reply.RequestId,
                    reply.Code,
                    reply.ExpiresAt?.UtcDateTime,
                    reply.Transaction?.Id,
                    reply.Transaction?.Amount,
                    reply.Reason,
                    reply.Warning);
            }

            var error = await ReadAsync<EngineError>(response);
            logger.LogWarning(
                "Engine redeem as client {ClientId} for {ProductCode}: HTTP {Status} {EngineCode}",
                credentials.ClientId, request.ProductCode, status, error?.Code);

            // 4xx: refused before processing, nothing issued. 5xx and anything else: the engine
            // may have failed after paying out, so the outcome is unknown.
            if (status is >= 400 and < 500)
            {
                throw new RewardEngineRejectedException(status, error?.Code, error?.Message ?? $"Engine answered {status}.");
            }

            throw new RewardEngineNoAnswerException($"The redemption engine answered {status}.");
        }
    }

    public async Task<EngineProductInfo> ResolveAsync(EngineCredentials credentials, string productCode, CancellationToken cancellationToken)
    {
        // The engine signs the decoded path it sees (Go's URL.Path), so sign the code as-is and
        // send it escaped
        using var message = Signed(credentials, HttpMethod.Get, ResolvePath + productCode, [],
            ResolvePath + Uri.EscapeDataString(productCode));

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(message, cancellationToken);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(e, "Engine resolve as client {ClientId} for {ProductCode} got no answer", credentials.ClientId, productCode);
            throw new RewardEngineNoAnswerException("The redemption engine didn't answer.", e);
        }

        using (response)
        {
            var status = (int)response.StatusCode;
            if (response.StatusCode == HttpStatusCode.OK && await ReadAsync<EngineResolve>(response) is { Kind: { Length: > 0 } kind } reply)
            {
                return new EngineProductInfo(kind, reply.IsActive, reply.RequiresPayout, reply.AvailableCount);
            }

            var error = response.StatusCode == HttpStatusCode.OK ? null : await ReadAsync<EngineError>(response);
            logger.LogWarning("Engine resolve as client {ClientId} for {ProductCode}: HTTP {Status} {EngineCode}",
                credentials.ClientId, productCode, status, error?.Code);
            if (status is >= 400 and < 500)
            {
                throw new RewardEngineRejectedException(status, error?.Code, error?.Message ?? $"Engine answered {status}.");
            }

            throw new RewardEngineNoAnswerException($"The redemption engine answered {status}.");
        }
    }

    /// <summary>
    /// A request carrying the engine's four auth headers. <paramref name="signedPath"/> (relative,
    /// unescaped) is what is signed; <paramref name="sentPath"/> is what is sent, if different.
    /// </summary>
    private HttpRequestMessage Signed(EngineCredentials credentials, HttpMethod method, string signedPath, byte[] body, string? sentPath = null)
    {
        if (http.BaseAddress is null)
        {
            throw new RewardsUnavailableException("Rewards aren't set up on this server yet (RewardEngine:BaseUrl).");
        }

        var url = new Uri(http.BaseAddress, sentPath ?? signedPath);
        var path = new Uri(http.BaseAddress, signedPath).AbsolutePath;
        var headers = EngineSignature.Create(
            credentials.ClientId, credentials.Secret, method.Method, Uri.UnescapeDataString(path), body, clock.GetUtcNow(), Guid.NewGuid().ToString("N"));

        var message = new HttpRequestMessage(method, url);
        if (method != HttpMethod.Get)
        {
            message.Content = new ByteArrayContent(body);
            message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }
        message.Headers.Add("X-Client-ID", headers.ClientId);
        message.Headers.Add("X-Timestamp", headers.Timestamp);
        message.Headers.Add("X-Nonce", headers.Nonce);
        message.Headers.Add("X-Signature", headers.Signature);
        return message;
    }

    private static async Task<T?> ReadAsync<T>(HttpResponseMessage response) where T : class
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(CancellationToken.None);
        }
        catch (JsonException)
        {
            return null; // not JSON, e.g. a proxy's error page
        }
        catch (NotSupportedException)
        {
            return null; // not application/json
        }
    }

    // The engine's field names, exactly (dto.RedeemRequest / dto.RedeemResponse)
    private sealed record EngineBody(
        [property: JsonPropertyName("product_code")] string ProductCode,
        [property: JsonPropertyName("delivery_channel")] string DeliveryChannel,
        [property: JsonPropertyName("customer_ref")] string CustomerRef,
        [property: JsonPropertyName("recipient_number")] string? RecipientNumber);

    private sealed record EngineReply(
        [property: JsonPropertyName("request_id")] string? RequestId,
        [property: JsonPropertyName("status")] string? Status,
        [property: JsonPropertyName("reason")] string? Reason,
        [property: JsonPropertyName("code")] string? Code,
        [property: JsonPropertyName("warning")] string? Warning,
        [property: JsonPropertyName("expires_at")] DateTimeOffset? ExpiresAt,
        [property: JsonPropertyName("transaction")] EngineTransaction? Transaction);

    private sealed record EngineTransaction(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("amount")] decimal? Amount);

    private sealed record EngineResolve(
        [property: JsonPropertyName("kind")] string? Kind,
        [property: JsonPropertyName("is_active")] bool IsActive,
        [property: JsonPropertyName("requires_payout")] bool RequiresPayout,
        [property: JsonPropertyName("available_count")] int? AvailableCount);

    private sealed record EngineError(
        [property: JsonPropertyName("code")] string? Code,
        [property: JsonPropertyName("message")] string? Message);
}
