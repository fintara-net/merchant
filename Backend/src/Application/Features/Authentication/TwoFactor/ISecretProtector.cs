namespace PermissionApp.Application.Features.Authentication.TwoFactor;

/// <summary>
/// Encrypts authenticator secrets before they are stored. Each one is tied to its user, so a
/// stored value copied onto another user's row won't decrypt.
/// </summary>
public interface ISecretProtector
{
    string Protect(byte[] secret, Guid userId);

    byte[] Unprotect(string protectedSecret, Guid userId);
}

public sealed class TwoFactorSettings
{
    public const string SectionName = "TwoFactor";

    /// <summary>
    /// 32 random bytes, base64. Keep it secret and back it up: without it no stored secret
    /// can be read, and every user would have to set up 2FA again.
    /// </summary>
    public string EncryptionKey { get; set; } = null!;

    /// <summary>The name authenticator apps show next to the code.</summary>
    public string Issuer { get; set; } = "Fintara";
}
