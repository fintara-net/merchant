using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PermissionApp.Application.Features.Rewards;
using PermissionApp.Infrastructure.Rewards;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Rewards;

public sealed class RewardEngineClientTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1767225600);
    private static readonly EngineCredentials BankA = new("bank-a-client", "s3cret-a");
    private static readonly EngineRedeemRequest Topup = new("TOPUP-100", "9801234567", "merchant-dashboard", "issuance-1");

    [Fact]
    public async Task Signs_the_exact_body_it_sends_with_the_banks_own_credentials()
    {
        var (client, handler, _) = Client(HttpStatusCode.Created, """{"request_id":"r1","status":"STAT0000"}""");

        await client.RedeemAsync(BankA, Topup);

        var sent = handler.Last!;
        Assert.Equal("http://engine.test/api/v1/redeem", sent.Uri.ToString());
        Assert.Equal("bank-a-client", sent.Headers["X-Client-ID"]);
        Assert.Equal("1767225600", sent.Headers["X-Timestamp"]);
        Assert.Matches("^[0-9a-f]{32}$", sent.Headers["X-Nonce"]);

        // Recompute from what actually went over the wire, as the engine does
        var expected = EngineSignature.Sign("s3cret-a", EngineSignature.Canonical(
            "bank-a-client", sent.Headers["X-Timestamp"], sent.Headers["X-Nonce"], "POST", "/api/v1/redeem", sent.Body));
        Assert.Equal(expected, sent.Headers["X-Signature"]);
    }

    [Fact]
    public async Task Sends_the_engines_field_names()
    {
        var (client, handler, _) = Client(HttpStatusCode.Created, """{"request_id":"r1","status":"STAT0000"}""");

        await client.RedeemAsync(BankA, Topup);

        using var json = JsonDocument.Parse(handler.Last!.Body);
        var root = json.RootElement;
        Assert.Equal("TOPUP-100", root.GetProperty("product_code").GetString());
        Assert.Equal("9801234567", root.GetProperty("recipient_number").GetString());
        Assert.Equal("merchant-dashboard", root.GetProperty("delivery_channel").GetString());
        Assert.Equal("issuance-1", root.GetProperty("customer_ref").GetString());
    }

    [Fact]
    public async Task A_new_nonce_every_request()
    {
        var (client, handler, _) = Client(HttpStatusCode.Created, """{"request_id":"r1","status":"STAT0000"}""");

        await client.RedeemAsync(BankA, Topup);
        var first = handler.Last!.Headers["X-Nonce"];
        await client.RedeemAsync(BankA, Topup);

        Assert.NotEqual(first, handler.Last!.Headers["X-Nonce"]);
    }

    [Fact]
    public async Task STAT0000_is_a_success_with_the_voucher_and_transaction()
    {
        var (client, _, _) = Client(HttpStatusCode.Created, """
            {"request_id":"r1","status":"STAT0000","code":"FMD-7KQ2","expires_at":"2026-12-31T00:00:00Z",
             "transaction":{"id":"tx-1","amount":100,"type":"CREDIT","status":"SUCCESS"}}
            """);

        var result = await client.RedeemAsync(BankA, Topup);

        Assert.True(result.Succeeded);
        Assert.Equal("r1", result.RequestId);
        Assert.Equal("FMD-7KQ2", result.Code);
        Assert.Equal(new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc), result.ExpiresAt);
        Assert.Equal("tx-1", result.TransactionId);
        Assert.Equal(100m, result.Amount);
    }

    [Fact]
    public async Task HTTP_201_with_STAT0002_is_a_failure_not_a_success()
    {
        var (client, _, _) = Client(HttpStatusCode.Created, """{"request_id":"r2","status":"STAT0002","reason":"product pool exhausted"}""");

        var result = await client.RedeemAsync(BankA, Topup);

        Assert.False(result.Succeeded);
        Assert.Equal("STAT0002", result.Status);
        Assert.Equal("product pool exhausted", result.Reason);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, """{"code":"INVALID_SIGNATURE","message":"invalid signature"}""")]
    [InlineData(HttpStatusCode.BadRequest, """{"code":"INVALID_REQUEST","message":"product_code is required"}""")]
    [InlineData(HttpStatusCode.TooManyRequests, """{"error":"rate limit exceeded"}""")]
    public async Task A_4xx_is_a_refusal_nothing_was_issued(HttpStatusCode status, string body)
    {
        var (client, _, _) = Client(status, body);

        var error = await Assert.ThrowsAsync<RewardEngineRejectedException>(() => client.RedeemAsync(BankA, Topup));
        Assert.Equal((int)status, error.StatusCode);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, """{"code":"INTERNAL_ERROR","message":"boom"}""")]
    [InlineData(HttpStatusCode.BadGateway, "<html>bad gateway</html>")]
    [InlineData(HttpStatusCode.Created, "<html>not json</html>")]
    public async Task A_5xx_or_unreadable_answer_means_the_outcome_is_unknown(HttpStatusCode status, string body)
    {
        var (client, _, _) = Client(status, body);

        await Assert.ThrowsAsync<RewardEngineNoAnswerException>(() => client.RedeemAsync(BankA, Topup));
    }

    [Fact]
    public async Task A_timeout_means_the_outcome_is_unknown()
    {
        var handler = new FakeHandler(_ => throw new TaskCanceledException("timed out"));
        var client = new RewardEngineClient(new HttpClient(handler) { BaseAddress = new Uri("http://engine.test/") },
            new FakeTimeProvider(Now), new ListLogger<RewardEngineClient>());

        await Assert.ThrowsAsync<RewardEngineNoAnswerException>(() => client.RedeemAsync(BankA, Topup));
    }

    [Fact]
    public async Task Without_an_address_rewards_are_unavailable_and_nothing_is_sent()
    {
        var handler = new FakeHandler(_ => throw new InvalidOperationException("must not be called"));
        var client = new RewardEngineClient(new HttpClient(handler), new FakeTimeProvider(Now), new ListLogger<RewardEngineClient>());

        var error = await Assert.ThrowsAsync<RewardsUnavailableException>(() => client.RedeemAsync(BankA, Topup));
        Assert.Contains("RewardEngine:BaseUrl", error.Message);
    }

    [Fact]
    public async Task Never_logs_the_secret_signature_or_mobile_number()
    {
        var (client, handler, logger) = Client(HttpStatusCode.Unauthorized, """{"code":"INVALID_SIGNATURE","message":"invalid signature"}""");

        await Assert.ThrowsAsync<RewardEngineRejectedException>(() => client.RedeemAsync(BankA, Topup));

        var logs = string.Join('\n', logger.Messages);
        Assert.Contains("bank-a-client", logs);
        Assert.DoesNotContain("s3cret-a", logs);
        Assert.DoesNotContain(handler.Last!.Headers["X-Signature"], logs);
        Assert.DoesNotContain("9801234567", logs);
    }

    // ── Resolve (GET /api/v1/redeem/resolve/:code) ─────────────────────

    [Fact]
    public async Task Resolve_signs_a_GET_with_an_empty_body_over_the_unescaped_path()
    {
        var (client, handler, _) = Client(HttpStatusCode.OK, """{"kind":"product","code":"TOP UP/1","is_active":true,"requires_payout":true,"actual_value":100}""");

        var info = await client.ResolveAsync(BankA, "TOP UP/1", default);

        var sent = handler.Last!;
        Assert.Equal("/api/v1/redeem/resolve/TOP%20UP%2F1", sent.Uri.AbsolutePath);
        Assert.Empty(sent.Body);
        // The engine checks the decoded path it sees (Go's URL.Path)
        var expected = EngineSignature.Sign("s3cret-a", EngineSignature.Canonical(
            "bank-a-client", sent.Headers["X-Timestamp"], sent.Headers["X-Nonce"], "GET", "/api/v1/redeem/resolve/TOP UP/1", []));
        Assert.Equal(expected, sent.Headers["X-Signature"]);
        Assert.Equal(new EngineProductInfo("product", true, true, null), info);
        Assert.True(info.NeedsMobileNumber);
    }

    [Theory]
    [InlineData("""{"kind":"pool","code":"FOOD","available_count":3}""", "pool", false)]
    [InlineData("""{"kind":"product","code":"V1","is_active":true}""", "product", false)]
    [InlineData("""{"kind":"none"}""", "none", false)]
    public async Task Resolve_reads_each_kind(string body, string kind, bool needsMobile)
    {
        var (client, _, _) = Client(HttpStatusCode.OK, body);

        var info = await client.ResolveAsync(BankA, "X", default);

        Assert.Equal(kind, info.Kind);
        Assert.Equal(needsMobile, info.NeedsMobileNumber);
    }

    [Fact]
    public async Task Resolve_reports_rejected_credentials_and_an_unreachable_engine_separately()
    {
        var (rejected, _, _) = Client(HttpStatusCode.Unauthorized, """{"code":"INVALID_SIGNATURE","message":"invalid signature"}""");
        var (broken, _, _) = Client(HttpStatusCode.BadGateway, "<html>bad gateway</html>");

        var e = await Assert.ThrowsAsync<RewardEngineRejectedException>(() => rejected.ResolveAsync(BankA, "X", default));
        Assert.Equal(401, e.StatusCode);
        await Assert.ThrowsAsync<RewardEngineNoAnswerException>(() => broken.ResolveAsync(BankA, "X", default));
    }

    private static (RewardEngineClient, FakeHandler, ListLogger<RewardEngineClient>) Client(HttpStatusCode status, string body)
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, body.StartsWith('{') ? "application/json" : "text/html")
        });
        var logger = new ListLogger<RewardEngineClient>();
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://engine.test/") };
        return (new RewardEngineClient(http, new FakeTimeProvider(Now), logger), handler, logger);
    }

    private sealed record Sent(Uri Uri, Dictionary<string, string> Headers, byte[] Body);

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public Sent? Last { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            Last = new Sent(request.RequestUri!, request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value)), body);
            return respond(request);
        }
    }
}

/// <summary>Collects formatted log messages (and exception text) so a test can check what was logged.</summary>
public sealed class ListLogger<T> : ILogger<T>
{
    public List<string> Messages { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        Messages.Add(formatter(state, exception) + (exception is null ? "" : " " + exception));
    }
}
