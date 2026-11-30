using PermissionApp.Domain.Common;

namespace PermissionApp.Infrastructure.Rewards;

/// <summary>
/// One bank engine secret, encrypted with a key that is not in the database
/// (<see cref="RewardSecretCipher"/>). Kept apart from <c>RewardIntegrations</c>, which holds only
/// the <see cref="Reference"/>. Rows are written once and never updated: a replaced secret gets a
/// new row and the old one is deleted.
/// </summary>
public sealed class StoredRewardSecret : BaseEntity
{
    public const int KeyIdLength = 16;

    // For EF Core
    private StoredRewardSecret() { }

    public StoredRewardSecret(Guid tenantId, string reference, string keyId, byte[] ciphertext)
    {
        TenantId = tenantId;
        Reference = reference;
        KeyId = keyId;
        Ciphertext = ciphertext;
    }

    /// <summary>The bank this secret belongs to. Lookups always filter on it.</summary>
    public Guid TenantId { get; private set; }

    public string Reference { get; private set; } = null!;

    /// <summary>Which encryption key made <see cref="Ciphertext"/> (a hash prefix, not the key).</summary>
    public string KeyId { get; private set; } = null!;

    /// <summary>nonce | AES-256-GCM ciphertext | tag. Bound to <see cref="TenantId"/> and <see cref="Reference"/>.</summary>
    public byte[] Ciphertext { get; private set; } = null!;

    // Keep the ciphertext out of anything that prints entities
    public override string ToString() => $"StoredRewardSecret {{ TenantId = {TenantId}, Reference = {Reference}, KeyId = {KeyId} }}";
}
