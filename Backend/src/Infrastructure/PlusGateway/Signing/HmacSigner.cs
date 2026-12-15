using System.Security.Cryptography;
using System.Text;

namespace PermissionApp.Infrastructure.PlusGateway.Signing;

/// <summary>
/// The gateway's request signature: base64(HMAC-SHA256(secret, stringToSign)), where stringToSign is
/// apiKey, METHOD, path and query as sent, Unix-seconds timestamp, nonce and the hex SHA-256 of the
/// raw body, joined with '\n'.
/// </summary>
public static class HmacSigner
{
    public static string BodyHash(ReadOnlySpan<byte> body) => Convert.ToHexStringLower(SHA256.HashData(body));

    public static string StringToSign(string apiKey, string method, string pathAndQuery, string timestamp, string nonce, string bodyHash) =>
        string.Join('\n', apiKey, method.ToUpperInvariant(), pathAndQuery, timestamp, nonce, bodyHash.ToLowerInvariant());

    public static string Sign(string secret, string stringToSign) =>
        Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(stringToSign)));

    /// <summary>32 random hex characters; the gateway accepts each nonce once.</summary>
    public static string NewNonce() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
}
