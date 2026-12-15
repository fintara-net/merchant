using System.Text;
using PermissionApp.Infrastructure.PlusGateway.Signing;

namespace PermissionApp.Tests.PlusGateway;

/// <summary>Expected values come from openssl, signed the way the gateway's scripts/gateway-call.sh does.</summary>
public sealed class HmacSignerTests
{
    private const string DevKey = "los_dev_key";
    private const string DevSecret = "dev-only-los-hmac-secret-0123456789abcdef";
    private const string EmptyBodyHash = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    [Fact]
    public void A_post_is_signed_like_the_gateway_expects()
    {
        var bodyHash = HmacSigner.BodyHash("{\"a\":1}"u8);
        var stringToSign = HmacSigner.StringToSign(DevKey, "post", "/api/v1/loan/request", "1764800000", "nonce-0123456789ab", bodyHash);

        Assert.Equal("015abd7f5cc57a2dd94b7590f04ad8084273905ee33ec5cebeae62276a97f862", bodyHash);
        Assert.Equal($"los_dev_key\nPOST\n/api/v1/loan/request\n1764800000\nnonce-0123456789ab\n{bodyHash}", stringToSign);
        Assert.Equal("F2Fe+tP1qy7LYlBi2g7OWsy/W9MA9B1M614bJOvzzMM=", HmacSigner.Sign(DevSecret, stringToSign));
    }

    [Fact]
    public void A_get_with_a_query_and_no_body_is_signed_like_the_gateway_expects()
    {
        var stringToSign = HmacSigner.StringToSign(DevKey, "GET", "/api/v1/payment/status?referenceNumber=R1&paymentReference=P1",
            "1764800000", "nonce-0123456789ab", HmacSigner.BodyHash([]));

        Assert.Equal("E+vG1AOZBbBK9KMpBnXwOIohyUTQENg6N4SHZ9Vp9QI=", HmacSigner.Sign(DevSecret, stringToSign));
    }

    [Fact]
    public void An_empty_body_hashes_the_empty_string() => Assert.Equal(EmptyBodyHash, HmacSigner.BodyHash([]));

    [Fact]
    public void A_nonce_is_32_hex_characters_and_never_repeats()
    {
        var nonces = Enumerable.Range(0, 100).Select(_ => HmacSigner.NewNonce()).ToList();

        Assert.All(nonces, n => Assert.Matches("^[0-9a-f]{32}$", n));
        Assert.Equal(nonces.Count, nonces.Distinct().Count());
    }

    [Fact]
    public void A_different_secret_or_byte_gives_a_different_signature()
    {
        var stringToSign = HmacSigner.StringToSign(DevKey, "POST", "/api/v1/loan/request", "1764800000", "nonce-0123456789ab",
            HmacSigner.BodyHash(Encoding.UTF8.GetBytes("{\"a\":2}")));

        Assert.NotEqual("F2Fe+tP1qy7LYlBi2g7OWsy/W9MA9B1M614bJOvzzMM=", HmacSigner.Sign(DevSecret, stringToSign));
        Assert.NotEqual(HmacSigner.Sign(DevSecret, stringToSign), HmacSigner.Sign(DevSecret + "x", stringToSign));
    }
}
