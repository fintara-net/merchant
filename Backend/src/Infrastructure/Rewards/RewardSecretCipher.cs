using System.Security.Cryptography;
using System.Text;

namespace PermissionApp.Infrastructure.Rewards;

/// <summary>
/// Settings for the encrypted reward-secret store (section <c>RewardEngine</c>). The key is held
/// outside the database, like <c>TwoFactor:EncryptionKey</c>: in the deployment's protected
/// environment (<c>RewardEngine__SecretEncryptionKey</c>), or .NET user secrets locally.
/// </summary>
public sealed class RewardSecretEncryptionOptions
{
    /// <summary>
    /// 32 random bytes, base64 (<c>openssl rand -base64 32</c>). Encrypts new secrets. Empty:
    /// secrets can't be saved from the dashboard on this server. Must be its own key, not the
    /// 2FA or JWT key. Back it up: without it no saved bank secret can be read.
    /// </summary>
    public string SecretEncryptionKey { get; set; } = "";

    /// <summary>
    /// Older keys, still accepted for reading while secrets saved under them are replaced. Used
    /// when the encryption key itself is rotated (see HANDOFF.md).
    /// </summary>
    public string[] PreviousSecretEncryptionKeys { get; set; } = [];
}

/// <summary>
/// AES-256-GCM for bank engine secrets. Each value is bound (as associated data) to its bank and
/// reference, so a ciphertext copied onto another bank's row, or another reference, won't
/// decrypt. Each ciphertext records which key made it, so the key can be rotated.
/// </summary>
public sealed class RewardSecretCipher
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const string Purpose = "fintara/reward-engine-secret/v1";

    private readonly (string Id, byte[] Key)? _active;
    private readonly Dictionary<string, byte[]> _keys = new(StringComparer.Ordinal);

    public RewardSecretCipher(RewardSecretEncryptionOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.SecretEncryptionKey))
        {
            var key = ParseKey(options.SecretEncryptionKey, "RewardEngine:SecretEncryptionKey");
            _active = (KeyId(key), key);
            _keys[_active.Value.Id] = key;
        }

        foreach (var previous in options.PreviousSecretEncryptionKeys.Where(k => !string.IsNullOrWhiteSpace(k)))
        {
            var key = ParseKey(previous, "RewardEngine:PreviousSecretEncryptionKeys");
            _keys.TryAdd(KeyId(key), key);
        }
    }

    /// <summary>Whether new secrets can be encrypted (an active key is configured).</summary>
    public bool CanEncrypt => _active is not null;

    /// <summary>Throws unless the value is base64 for exactly 32 bytes. The message never includes the value.</summary>
    public static byte[] ParseKey(string base64Key, string setting)
    {
        byte[] key;
        try
        {
            key = Convert.FromBase64String(base64Key.Trim());
        }
        catch (FormatException)
        {
            key = [];
        }

        if (key.Length != 32)
        {
            throw new InvalidOperationException(
                $"{setting} must be 32 random bytes in base64 (for example from `openssl rand -base64 32`).");
        }

        return key;
    }

    /// <summary>A short, non-secret id for a key: the first 8 bytes of a hash, in hex.</summary>
    public static string KeyId(byte[] key) =>
        Convert.ToHexStringLower(SHA256.HashData([.. Encoding.ASCII.GetBytes("reward-secret-key-id:"), .. key]))[..16];

    public (string KeyId, byte[] Ciphertext) Encrypt(string secret, Guid tenantId, string reference)
    {
        if (_active is not { } active)
        {
            throw new InvalidOperationException("No reward secret encryption key is configured.");
        }

        var plaintext = Encoding.UTF8.GetBytes(secret);
        try
        {
            var output = new byte[NonceSize + plaintext.Length + TagSize];
            var nonce = output.AsSpan(0, NonceSize);
            RandomNumberGenerator.Fill(nonce);

            using var aes = new AesGcm(active.Key, TagSize);
            aes.Encrypt(nonce, plaintext, output.AsSpan(NonceSize, plaintext.Length),
                output.AsSpan(NonceSize + plaintext.Length), AssociatedData(tenantId, reference));
            return (active.Id, output);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <summary>The secret, or null when the key is unknown or the value doesn't belong to this bank and reference.</summary>
    public string? Decrypt(string keyId, byte[] ciphertext, Guid tenantId, string reference)
    {
        if (!_keys.TryGetValue(keyId, out var key) || ciphertext.Length <= NonceSize + TagSize)
        {
            return null;
        }

        var length = ciphertext.Length - NonceSize - TagSize;
        var plaintext = new byte[length];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(ciphertext.AsSpan(0, NonceSize), ciphertext.AsSpan(NonceSize, length),
                ciphertext.AsSpan(NonceSize + length), plaintext, AssociatedData(tenantId, reference));
            return Encoding.UTF8.GetString(plaintext);
        }
        catch (CryptographicException)
        {
            return null; // tampered, moved to another bank or reference, or the wrong key
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static byte[] AssociatedData(Guid tenantId, string reference) =>
        Encoding.UTF8.GetBytes($"{Purpose}|{tenantId:N}|{reference}");
}
