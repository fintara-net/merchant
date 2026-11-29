using PermissionApp.Domain.Common;

namespace PermissionApp.Domain.Entities;

/// <summary>
/// How one bank issues rewards through the redemption engine: the engine HMAC client it signs
/// as, and the <em>name</em> of the secret in server-side configuration. The secret itself is
/// never stored here or in any other table.
/// </summary>
public sealed class RewardIntegration : BaseEntity
{
    public const int MaxClientIdLength = 64;
    public const int MaxSecretReferenceLength = 64;

    // For EF Core
    private RewardIntegration() { }

    public RewardIntegration(Guid tenantId, string engineClientId, string secretReference)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        }

        TenantId = tenantId;
        SetCredentials(engineClientId, secretReference);
        IsActive = true;
    }

    /// <summary>The bank (tenant) this integration belongs to. One integration per bank.</summary>
    public Guid TenantId { get; private set; }

    /// <summary>The engine's client_id (X-Client-ID). Distinct for every bank.</summary>
    public string EngineClientId { get; private set; } = null!;

    /// <summary>
    /// Name of the secret in server configuration (RewardEngine:Secrets:&lt;reference&gt;), e.g.
    /// "nabil-2026-11". Changing it is how a secret is rotated without downtime.
    /// </summary>
    public string SecretReference { get; private set; } = null!;

    /// <summary>Off: the bank can't issue rewards; its history stays visible.</summary>
    public bool IsActive { get; private set; }

    public void SetCredentials(string engineClientId, string secretReference)
    {
        if (string.IsNullOrWhiteSpace(engineClientId) || engineClientId.Length > MaxClientIdLength)
        {
            throw new ArgumentException("Engine client id is required.", nameof(engineClientId));
        }

        if (!IsValidSecretReference(secretReference))
        {
            throw new ArgumentException("Secret reference may only use letters, digits, '-' and '_'.", nameof(secretReference));
        }

        EngineClientId = engineClientId;
        SecretReference = secretReference;
    }

    public void SetActive(bool active) => IsActive = active;

    /// <summary>
    /// Letters, digits, '-' and '_' only, so a reference can never reach outside its own
    /// configuration key (no ':' or '.' path tricks).
    /// </summary>
    public static bool IsValidSecretReference(string? reference) =>
        !string.IsNullOrEmpty(reference)
        && reference.Length <= MaxSecretReferenceLength
        && reference.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
