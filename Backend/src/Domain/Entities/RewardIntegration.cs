using PermissionApp.Domain.Common;

namespace PermissionApp.Domain.Entities;

/// <summary>
/// How one bank issues rewards through the redemption engine: the engine HMAC client it signs
/// as, and a <em>reference</em> to its secret in the server-side secret store. The secret itself
/// is never stored in this table, and no reversible copy of it is either.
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
    /// Where the secret lives. New secrets are saved from the dashboard and get a server-made
    /// reference ("rs-…") in the encrypted secret store. Older integrations may still hold a
    /// name in server configuration (RewardEngine:Secrets:&lt;reference&gt;) until their secret is
    /// replaced from the dashboard.
    /// </summary>
    public string SecretReference { get; private set; } = null!;

    /// <summary>When the secret was last saved or replaced from the dashboard (null: never, e.g. a configuration reference).</summary>
    public DateTime? SecretUpdatedAt { get; private set; }

    /// <summary>Off: the bank can't issue rewards; its history stays visible.</summary>
    public bool IsActive { get; private set; }

    public void SetCredentials(string engineClientId, string secretReference)
    {
        SetEngineClientId(engineClientId);
        SetSecretReference(secretReference);
    }

    public void SetEngineClientId(string engineClientId)
    {
        if (string.IsNullOrWhiteSpace(engineClientId) || engineClientId.Length > MaxClientIdLength)
        {
            throw new ArgumentException("Engine client id is required.", nameof(engineClientId));
        }

        EngineClientId = engineClientId;
    }

    /// <summary>Points the integration at a newly saved secret.</summary>
    public void UseSecret(string secretReference, DateTime savedAt)
    {
        SetSecretReference(secretReference);
        SecretUpdatedAt = savedAt;
    }

    private void SetSecretReference(string secretReference)
    {
        if (!IsValidSecretReference(secretReference))
        {
            throw new ArgumentException("Secret reference may only use letters, digits, '-' and '_'.", nameof(secretReference));
        }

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
