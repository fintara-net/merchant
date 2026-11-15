using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace PermissionApp.Application.Features.Authentication.TwoFactor;

/// <summary>
/// Time-based one-time codes (RFC 6238), the 6-digit codes authenticator apps show.
/// The app and the server each work the code out from the shared secret and the clock:
/// HMAC-SHA1 of the current 30-second window number, cut down to 6 digits.
/// </summary>
public static class Totp
{
    public const int Digits = 6;
    public const int PeriodSeconds = 30;
    public const int SecretBytes = 20;

    /// <summary>Accept codes from one window either side, for clock drift and slow typing.</summary>
    public const int AllowedDriftSteps = 1;

    public static byte[] GenerateSecret() => RandomNumberGenerator.GetBytes(SecretBytes);

    public static long StepAt(DateTimeOffset time) => time.ToUnixTimeSeconds() / PeriodSeconds;

    /// <summary>The code for one 30-second window, as 6 digits with leading zeros.</summary>
    public static string Compute(byte[] secret, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);

        Span<byte> hash = stackalloc byte[20];
        HMACSHA1.HashData(secret, counter, hash);

        // Dynamic truncation: the last 4 bits choose where to read 31 bits from
        var offset = hash[^1] & 0x0F;
        var value = (BinaryPrimitives.ReadInt32BigEndian(hash[offset..]) & 0x7FFFFFFF) % 1_000_000;
        return value.ToString("D6");
    }

    /// <summary>
    /// Checks a code against the windows around <paramref name="now"/>. Returns the window it
    /// matched, or null. Every window is compared in constant time, so timing reveals nothing.
    /// </summary>
    public static long? Verify(byte[] secret, string? code, DateTimeOffset now)
    {
        var normalized = Normalize(code);
        if (normalized is null)
        {
            return null;
        }

        var current = StepAt(now);
        long? matched = null;
        for (var step = current - AllowedDriftSteps; step <= current + AllowedDriftSteps; step++)
        {
            var expected = Encoding.ASCII.GetBytes(Compute(secret, step));
            if (CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(normalized)) && matched is null)
            {
                matched = step;
            }
        }
        return matched;
    }

    /// <summary>Digits only, so "123 456" and "123-456" work; null if it isn't 6 digits.</summary>
    private static string? Normalize(string? code)
    {
        if (code is null)
        {
            return null;
        }
        var digits = new string(code.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
        return digits.Length == Digits && digits.All(char.IsAsciiDigit) ? digits : null;
    }

    /// <summary>
    /// The link inside the setup QR code. Apps read the secret, the label they show
    /// ("Fintara (username)") and the code settings from it.
    /// </summary>
    public static string OtpAuthUri(string issuer, string accountName, byte[] secret)
    {
        var label = $"{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(accountName)}";
        return $"otpauth://totp/{label}?secret={Base32.Encode(secret)}&issuer={Uri.EscapeDataString(issuer)}"
            + $"&algorithm=SHA1&digits={Digits}&period={PeriodSeconds}";
    }
}

/// <summary>RFC 4648 base32, without padding: the format authenticator apps expect for secrets.</summary>
public static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Encode(ReadOnlySpan<byte> data)
    {
        var result = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                result.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }
        if (bits > 0)
        {
            result.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        }
        return result.ToString();
    }
}
