using System.Globalization;
using System.Net.Http.Headers;

namespace PermissionApp.Infrastructure.PlusGateway.Signing;

/// <summary>Signs every request to the gateway. Sends exactly the body bytes it hashed; logs nothing.</summary>
public sealed class SigningHandler(PlusGatewayOptions options, TimeProvider time) : DelegatingHandler
{
    public const string ApiKeyHeader = "X-Api-Key";
    public const string TimestampHeader = "X-Timestamp";
    public const string NonceHeader = "X-Nonce";
    public const string SignatureHeader = "X-Signature";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = Array.Empty<byte>();
        if (request.Content is { } content)
        {
            body = await content.ReadAsByteArrayAsync(cancellationToken);
            var exact = new ByteArrayContent(body);
            foreach (var header in content.Headers) exact.Headers.TryAddWithoutValidation(header.Key, header.Value);
            request.Content = exact;
        }

        var uri = request.RequestUri ?? throw new InvalidOperationException("A gateway request needs an address.");
        var apiKey = options.ApiKey.Trim();
        var timestamp = time.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var nonce = HmacSigner.NewNonce();
        var signature = HmacSigner.Sign(options.HmacSecret,
            HmacSigner.StringToSign(apiKey, request.Method.Method, uri.PathAndQuery, timestamp, nonce, HmacSigner.BodyHash(body)));

        Set(request.Headers, ApiKeyHeader, apiKey);
        Set(request.Headers, TimestampHeader, timestamp);
        Set(request.Headers, NonceHeader, nonce);
        Set(request.Headers, SignatureHeader, signature);
        return await base.SendAsync(request, cancellationToken);
    }

    private static void Set(HttpRequestHeaders headers, string name, string value)
    {
        headers.Remove(name);
        headers.TryAddWithoutValidation(name, value);
    }
}
