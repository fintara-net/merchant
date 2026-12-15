using System.Net;
using System.Text;
using PermissionApp.Infrastructure.PlusGateway;
using PermissionApp.Infrastructure.PlusGateway.Signing;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.PlusGateway;

public sealed class SigningHandlerTests
{
    private const string Secret = "dev-only-los-hmac-secret-0123456789abcdef";
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_764_800_000);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Records what would go out to the gateway: the request and the exact body bytes.</summary>
    private sealed class Recorder : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, byte[] Body)> Sent { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            Sent.Add((request, body));
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private static (HttpClient Client, Recorder Recorder) Client()
    {
        var recorder = new Recorder();
        var options = new PlusGatewayOptions { Mode = "Live", BaseUrl = "http://localhost:5080", ApiKey = "los_dev_key", HmacSecret = Secret };
        var handler = new SigningHandler(options, new FakeTimeProvider(Now)) { InnerHandler = recorder };
        return (new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5080/") }, recorder);
    }

    private static string Header(HttpRequestMessage request, string name) => Assert.Single(request.Headers.GetValues(name));

    private static string Recompute(HttpRequestMessage request, byte[] body) =>
        HmacSigner.Sign(Secret, HmacSigner.StringToSign(
            Header(request, SigningHandler.ApiKeyHeader), request.Method.Method, request.RequestUri!.PathAndQuery,
            Header(request, SigningHandler.TimestampHeader), Header(request, SigningHandler.NonceHeader), HmacSigner.BodyHash(body)));

    [Fact]
    public async Task A_post_is_signed_over_exactly_what_is_sent()
    {
        var (client, recorder) = Client();
        const string json = "{\"requestId\":\"abc\",\"amount\":1500.50}";

        await client.PostAsync("api/v1/loan/request", new StringContent(json, Encoding.UTF8, "application/json"), Token);

        var (request, body) = Assert.Single(recorder.Sent);
        Assert.Equal(json, Encoding.UTF8.GetString(body));
        Assert.Equal("application/json; charset=utf-8", request.Content!.Headers.ContentType!.ToString());
        Assert.Equal("los_dev_key", Header(request, SigningHandler.ApiKeyHeader));
        Assert.Equal("1764800000", Header(request, SigningHandler.TimestampHeader));
        Assert.Equal(Recompute(request, body), Header(request, SigningHandler.SignatureHeader));
    }

    [Fact]
    public async Task A_get_with_a_query_is_signed_with_the_empty_body_hash()
    {
        var (client, recorder) = Client();

        await client.GetAsync("api/v1/payment/status?referenceNumber=R1&paymentReference=P1", Token);

        var (request, body) = Assert.Single(recorder.Sent);
        Assert.Empty(body);
        Assert.Equal("/api/v1/payment/status?referenceNumber=R1&paymentReference=P1", request.RequestUri!.PathAndQuery);
        Assert.Equal(Recompute(request, body), Header(request, SigningHandler.SignatureHeader));
    }

    [Fact]
    public async Task Every_request_gets_its_own_nonce()
    {
        var (client, recorder) = Client();

        await client.GetAsync("api/v1/banks", Token);
        await client.GetAsync("api/v1/banks", Token);

        var nonces = recorder.Sent.Select(s => Header(s.Request, SigningHandler.NonceHeader)).ToList();
        Assert.All(nonces, n => Assert.Matches("^[0-9a-f]{32}$", n));
        Assert.NotEqual(nonces[0], nonces[1]);
    }

    [Fact]
    public async Task Headers_already_set_are_replaced_not_doubled()
    {
        var (client, recorder) = Client();
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/banks");
        request.Headers.TryAddWithoutValidation(SigningHandler.SignatureHeader, "stale");
        request.Headers.TryAddWithoutValidation(SigningHandler.NonceHeader, "stale-nonce-0123456789");

        await client.SendAsync(request, Token);

        var (sent, body) = Assert.Single(recorder.Sent);
        Assert.Equal(Recompute(sent, body), Header(sent, SigningHandler.SignatureHeader));
        Assert.NotEqual("stale-nonce-0123456789", Header(sent, SigningHandler.NonceHeader));
    }

    [Fact]
    public async Task The_secret_is_never_sent()
    {
        var (client, recorder) = Client();

        await client.PostAsync("api/v1/payment", new StringContent("{}", Encoding.UTF8, "application/json"), Token);

        var (request, body) = Assert.Single(recorder.Sent);
        var everything = string.Join("\n", request.Headers.Concat(request.Content!.Headers).SelectMany(h => h.Value))
            + request.RequestUri + Encoding.UTF8.GetString(body);
        Assert.DoesNotContain(Secret, everything);
    }
}
