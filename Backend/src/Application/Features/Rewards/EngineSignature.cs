using System.Security.Cryptography;
using System.Text;

namespace PermissionApp.Application.Features.Rewards;

/// <summary>
/// The redemption engine's HMAC request signature, exactly as its HMACAuth middleware checks it:
/// lowercase hex HMAC-SHA256, keyed with the client's secret, over
/// <c>client_id + timestamp + nonce + METHOD + path + hex(sha256(body))</c> with no separators.
/// <c>path</c> is the URL path the engine receives, without host or query string.
/// </summary>
public static class EngineSignature
{
    public static string Canonical(string clientId, string timestamp, string nonce, string method, string path, ReadOnlySpan<byte> body) =>
        clientId + timestamp + nonce + method.ToUpperInvariant() + path + Convert.ToHexStringLower(SHA256.HashData(body));

    public static string Sign(string secret, string canonical) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(canonical)));

    /// <summary>The four auth headers for one request. The nonce must never be reused.</summary>
    public static SignedHeaders Create(
        string clientId, string secret, string method, string path, ReadOnlySpan<byte> body,
        DateTimeOffset now, string nonce)
    {
        var timestamp = now.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var signature = Sign(secret, Canonical(clientId, timestamp, nonce, method, path, body));
        return new SignedHeaders(clientId, timestamp, nonce, signature);
    }
}

/// <summary>X-Client-ID, X-Timestamp (Unix seconds), X-Nonce and X-Signature.</summary>
public sealed record SignedHeaders(string ClientId, string Timestamp, string Nonce, string Signature)
{
    // The signature is a credential for the life of the request: keep it out of logs
    public override string ToString() => $"SignedHeaders {{ ClientId = {ClientId}, Timestamp = {Timestamp} }}";
}
