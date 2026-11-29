using System.Text;
using PermissionApp.Application.Features.Rewards;

namespace PermissionApp.Tests.Rewards;

/// <summary>
/// The signature must match the redemption engine's HMACAuth byte for byte. The expected values
/// were computed independently (Python hmac/hashlib) from the engine's documented format.
/// </summary>
public sealed class EngineSignatureTests
{
    private static readonly byte[] Body = Encoding.UTF8.GetBytes("""{"product_code":"TOPUP-100"}""");

    [Fact]
    public void Canonical_string_is_the_six_fields_with_no_separators()
    {
        var canonical = EngineSignature.Canonical("bank-a-client", "1767225600", "nonce-1", "post", "/api/v1/redeem", Body);

        Assert.Equal(
            "bank-a-client1767225600nonce-1POST/api/v1/redeem" +
            "b8db3618119fac97bbae30c43911f1ed97b3f8ac1fe7d80d332c3250d1f718fa",
            canonical);
    }

    [Fact]
    public void Signature_is_lowercase_hex_hmac_sha256_of_the_canonical_string()
    {
        var headers = EngineSignature.Create(
            "bank-a-client", "s3cret-a", "POST", "/api/v1/redeem", Body,
            DateTimeOffset.FromUnixTimeSeconds(1767225600), "nonce-1");

        Assert.Equal("bank-a-client", headers.ClientId);
        Assert.Equal("1767225600", headers.Timestamp); // seconds, not milliseconds
        Assert.Equal("nonce-1", headers.Nonce);
        Assert.Equal("6242c10fe0b421cce62e603cd67cc5f2222faa3f7d637f6c06e1d0a1ae2bdfcf", headers.Signature);
    }

    [Fact]
    public void An_empty_body_hashes_the_empty_string()
    {
        var canonical = EngineSignature.Canonical("c", "1", "n", "GET", "/p", ReadOnlySpan<byte>.Empty);

        Assert.EndsWith("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", canonical);
    }

    [Fact]
    public void A_different_secret_gives_a_different_signature()
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(1767225600);
        var a = EngineSignature.Create("bank-a-client", "s3cret-a", "POST", "/api/v1/redeem", Body, at, "nonce-1");
        var b = EngineSignature.Create("bank-a-client", "s3cret-b", "POST", "/api/v1/redeem", Body, at, "nonce-1");

        Assert.NotEqual(a.Signature, b.Signature);
    }

    [Fact]
    public void Printing_credentials_or_headers_never_shows_the_secret_or_signature()
    {
        var credentials = new EngineCredentials("bank-a-client", "s3cret-a");
        var headers = EngineSignature.Create("bank-a-client", "s3cret-a", "POST", "/api/v1/redeem", Body,
            DateTimeOffset.FromUnixTimeSeconds(1767225600), "nonce-1");

        Assert.DoesNotContain("s3cret-a", credentials.ToString());
        Assert.DoesNotContain(headers.Signature, headers.ToString());
    }
}
