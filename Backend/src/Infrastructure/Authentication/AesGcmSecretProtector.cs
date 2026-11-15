using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Authentication.TwoFactor;

namespace PermissionApp.Infrastructure.Authentication;

/// <summary>
/// AES-256-GCM with the key from TwoFactor:EncryptionKey. Stored as
/// "v1:" + base64(nonce | ciphertext | tag). The user id is bound in as associated data.
/// </summary>
public sealed class AesGcmSecretProtector : ISecretProtector
{
    private const string Prefix = "v1:";
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] _key;

    public AesGcmSecretProtector(IOptions<TwoFactorSettings> options)
    {
        _key = ParseKey(options.Value.EncryptionKey);
    }

    /// <summary>Throws unless the value is base64 for exactly 32 bytes.</summary>
    public static byte[] ParseKey(string? base64Key)
    {
        byte[] key;
        try
        {
            key = Convert.FromBase64String(base64Key ?? "");
        }
        catch (FormatException)
        {
            key = [];
        }
        if (key.Length != 32)
        {
            throw new InvalidOperationException(
                "TwoFactor:EncryptionKey must be 32 random bytes in base64 (for example from `openssl rand -base64 32`).");
        }
        return key;
    }

    public string Protect(byte[] secret, Guid userId)
    {
        var output = new byte[NonceSize + secret.Length + TagSize];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, secret, output.AsSpan(NonceSize, secret.Length), output.AsSpan(NonceSize + secret.Length), userId.ToByteArray());
        return Prefix + Convert.ToBase64String(output);
    }

    public byte[] Unprotect(string protectedSecret, Guid userId)
    {
        if (!protectedSecret.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new CryptographicException("Unknown secret format.");
        }
        var input = Convert.FromBase64String(protectedSecret[Prefix.Length..]);
        if (input.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("Secret is too short.");
        }

        var secretLength = input.Length - NonceSize - TagSize;
        var secret = new byte[secretLength];
        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(input.AsSpan(0, NonceSize), input.AsSpan(NonceSize, secretLength), input.AsSpan(NonceSize + secretLength), secret, userId.ToByteArray());
        return secret;
    }
}
