using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Authentication.TwoFactor;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Authentication;

namespace PermissionApp.Tests.Authentication;

public sealed class TotpTests
{
    // The SHA-1 secret from RFC 6238, appendix B
    private static readonly byte[] RfcSecret = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory]
    // RFC 6238 gives 8-digit codes; the 6-digit code is the last six of them
    [InlineData(59L, "287082")]
    [InlineData(1111111109L, "081804")]
    [InlineData(1111111111L, "050471")]
    [InlineData(1234567890L, "005924")]
    [InlineData(2000000000L, "279037")]
    [InlineData(20000000000L, "353130")]
    public void Matches_the_RFC_6238_test_values(long unixSeconds, string expected)
    {
        var step = Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(unixSeconds));
        Assert.Equal(expected, Totp.Compute(RfcSecret, step));
    }

    [Fact]
    public void Encodes_secrets_as_base32_for_authenticator_apps()
    {
        Assert.Equal("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", Base32.Encode(RfcSecret));
    }

    [Fact]
    public void Accepts_the_current_code_and_one_window_either_side()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var step = Totp.StepAt(now);

        Assert.Equal(step, Totp.Verify(RfcSecret, Totp.Compute(RfcSecret, step), now));
        Assert.Equal(step - 1, Totp.Verify(RfcSecret, Totp.Compute(RfcSecret, step - 1), now));
        Assert.Equal(step + 1, Totp.Verify(RfcSecret, Totp.Compute(RfcSecret, step + 1), now));
        Assert.Null(Totp.Verify(RfcSecret, Totp.Compute(RfcSecret, step - 2), now));
        Assert.Null(Totp.Verify(RfcSecret, Totp.Compute(RfcSecret, step + 2), now));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    public void Refuses_anything_that_is_not_six_digits(string? code)
    {
        Assert.Null(Totp.Verify(RfcSecret, code, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Allows_spaces_and_dashes_in_a_typed_code()
    {
        var now = DateTimeOffset.UtcNow;
        var code = Totp.Compute(RfcSecret, Totp.StepAt(now));
        Assert.NotNull(Totp.Verify(RfcSecret, $"{code[..3]} {code[3..]}", now));
        Assert.NotNull(Totp.Verify(RfcSecret, $"{code[..3]}-{code[3..]}", now));
    }

    [Fact]
    public void Builds_the_setup_link_apps_understand()
    {
        var uri = Totp.OtpAuthUri("Fintara", "bharat", RfcSecret);
        Assert.Equal(
            "otpauth://totp/Fintara:bharat?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&issuer=Fintara&algorithm=SHA1&digits=6&period=30",
            uri);
    }

    [Fact]
    public void Recovery_codes_are_readable_and_match_however_they_are_typed()
    {
        var code = RecoveryCodes.Generate();
        Assert.Matches("^[A-HJKMNP-TV-Z2-9]{5}-[A-HJKMNP-TV-Z2-9]{5}$", code);
        Assert.Equal(RecoveryCodes.Hash(code), RecoveryCodes.Hash($" {code.ToLowerInvariant().Replace("-", " ")} "));

        var (codes, rows) = RecoveryCodes.CreateSet(Guid.NewGuid(), DateTime.UtcNow);
        Assert.Equal(RecoveryCodes.Count, codes.Count);
        Assert.Equal(RecoveryCodes.Count, codes.Distinct().Count());
        Assert.All(rows, r => Assert.DoesNotContain(r.CodeHash, codes));
    }
}

public sealed class SecretProtectorTests
{
    private static AesGcmSecretProtector Protector(byte[]? key = null) =>
        new(Options.Create(new TwoFactorSettings { EncryptionKey = Convert.ToBase64String(key ?? RandomNumberGenerator.GetBytes(32)) }));

    [Fact]
    public void Decrypts_what_it_encrypted_for_the_same_user()
    {
        var protector = Protector();
        var userId = Guid.NewGuid();
        var secret = Totp.GenerateSecret();

        var stored = protector.Protect(secret, userId);

        Assert.DoesNotContain(Base32.Encode(secret), stored);
        Assert.Equal(secret, protector.Unprotect(stored, userId));
    }

    [Fact]
    public void A_secret_copied_to_another_user_does_not_decrypt()
    {
        var protector = Protector();
        var stored = protector.Protect(Totp.GenerateSecret(), Guid.NewGuid());

        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(stored, Guid.NewGuid()));
    }

    [Fact]
    public void A_different_key_or_changed_value_does_not_decrypt()
    {
        var userId = Guid.NewGuid();
        var stored = Protector().Protect(Totp.GenerateSecret(), userId);

        Assert.ThrowsAny<CryptographicException>(() => Protector().Unprotect(stored, userId));

        var bytes = Convert.FromBase64String(stored[3..]);
        bytes[^1] ^= 1;
        var tampered = "v1:" + Convert.ToBase64String(bytes);
        var key = RandomNumberGenerator.GetBytes(32);
        Assert.ThrowsAny<CryptographicException>(() => Protector(key).Unprotect(tampered, userId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64!")]
    [InlineData("c2hvcnQ=")]
    public void Refuses_a_missing_or_short_key(string? key)
    {
        Assert.Throws<InvalidOperationException>(() => AesGcmSecretProtector.ParseKey(key));
    }
}

public sealed class UserTwoFactorTests
{
    private static User NewUser() => new("bharat", "bharat@fintara.test", "hash", "Bharat", "K", null, UserType.SuperAdmin, null);

    [Fact]
    public void Setup_only_takes_effect_after_a_confirmed_code()
    {
        var user = NewUser();
        user.BeginTwoFactorSetup("v1:pending");
        Assert.False(user.TwoFactorEnabled);

        user.EnableTwoFactor(DateTime.UtcNow, usedStep: 100);

        Assert.True(user.TwoFactorEnabled);
        Assert.Equal("v1:pending", user.TwoFactorSecret);
        Assert.Null(user.TwoFactorPendingSecret);
        Assert.Throws<InvalidOperationException>(() => user.BeginTwoFactorSetup("v1:other"));
    }

    [Fact]
    public void A_code_window_can_only_be_used_once()
    {
        var user = NewUser();
        user.BeginTwoFactorSetup("v1:pending");
        user.EnableTwoFactor(DateTime.UtcNow, usedStep: 100);

        Assert.False(user.TryUseTwoFactorStep(100));
        Assert.False(user.TryUseTwoFactorStep(99));
        Assert.True(user.TryUseTwoFactorStep(101));
        Assert.False(user.TryUseTwoFactorStep(101));
    }

    [Fact]
    public void Reset_removes_the_authenticator()
    {
        var user = NewUser();
        user.BeginTwoFactorSetup("v1:pending");
        user.EnableTwoFactor(DateTime.UtcNow, usedStep: 100);

        user.ResetTwoFactor();

        Assert.False(user.TwoFactorEnabled);
        Assert.Null(user.TwoFactorSecret);
        Assert.Null(user.TwoFactorLastUsedStep);
    }
}
