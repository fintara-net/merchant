using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PermissionApp.Application.Features.Rewards;
using PermissionApp.Domain.Entities;
using PermissionApp.Infrastructure.Persistence;

namespace PermissionApp.Infrastructure.Rewards;

/// <summary>
/// Bank engine secrets saved from the dashboard: AES-256-GCM encrypted
/// (<see cref="RewardSecretCipher"/>) in their own table, with the key held outside the
/// database. Every query filters on the bank, and the ciphertext is bound to the bank and
/// reference, so one bank's secret can't be read, used or deleted through another bank.
/// </summary>
public sealed class EncryptedRewardSecretStore(AppDbContext db, RewardSecretCipher cipher, ILogger<EncryptedRewardSecretStore> logger)
{
    public const string ReferencePrefix = "rs-";

    public bool CanSave => cipher.CanEncrypt;

    public static bool IsStoredReference(string reference) => reference.StartsWith(ReferencePrefix, StringComparison.Ordinal);

    public async Task<string> SaveAsync(Guid tenantId, string secret, CancellationToken cancellationToken)
    {
        if (!cipher.CanEncrypt)
        {
            throw new RewardSecretStorageUnavailableException(
                "This server can't save engine secrets yet: its secret encryption key isn't set (RewardEngine:SecretEncryptionKey). Nothing was changed.");
        }

        // Always a new reference: an existing secret is never overwritten in place
        var reference = ReferencePrefix + Guid.NewGuid().ToString("N");
        var (keyId, ciphertext) = cipher.Encrypt(secret, tenantId, reference);
        var row = new StoredRewardSecret(tenantId, reference, keyId, ciphertext);

        db.StoredRewardSecrets.Add(row);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception e) when (e is DbUpdateException or OperationCanceledException)
        {
            db.Entry(row).State = EntityState.Detached;
            // The database error can't contain the secret (only ciphertext was sent); log it, but
            // give the caller a fixed message
            logger.LogError(e, "Saving an engine secret for bank {BankId} failed", tenantId);
            throw new RewardSecretStorageUnavailableException("The secret couldn't be saved. Nothing was changed. Try again.");
        }

        return reference;
    }

    public async Task<string?> GetAsync(Guid tenantId, string reference, CancellationToken cancellationToken)
    {
        var row = await db.StoredRewardSecrets.AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Reference == reference, cancellationToken);
        if (row is null)
        {
            return null;
        }

        var secret = cipher.Decrypt(row.KeyId, row.Ciphertext, tenantId, reference);
        if (secret is null)
        {
            logger.LogError(
                "Engine secret {SecretReference} of bank {BankId} can't be decrypted (key {KeyId} not configured, or the value was altered)",
                reference, tenantId, row.KeyId);
        }

        return secret;
    }

    public Task DeleteAsync(Guid tenantId, string reference, CancellationToken cancellationToken) =>
        // Straight to the database, so it works even after a failed save left tracked changes
        db.StoredRewardSecrets
            .Where(s => s.TenantId == tenantId && s.Reference == reference)
            .ExecuteDeleteAsync(cancellationToken);
}

/// <summary>
/// The secret store the application uses. A reference made by the encrypted store
/// (<c>rs-…</c>) is looked up there and nowhere else. Any other reference is a legacy name in
/// server configuration (<c>RewardEngine:Secrets:&lt;reference&gt;</c>), kept so integrations set
/// up before the dashboard could save secrets keep working until their secret is replaced.
/// A reference never falls back from one source to the other.
/// </summary>
public sealed class RewardSecretStore(EncryptedRewardSecretStore stored, ConfigurationRewardSecretStore configuration) : IRewardSecretStore
{
    public bool CanSave => stored.CanSave;

    public Task<string> SaveAsync(Guid tenantId, string secret, CancellationToken cancellationToken)
    {
        if (tenantId == Guid.Empty || string.IsNullOrEmpty(secret))
        {
            throw new ArgumentException("A bank and a secret are required.");
        }

        return stored.SaveAsync(tenantId, secret, cancellationToken);
    }

    public Task<string?> GetAsync(Guid tenantId, string reference, CancellationToken cancellationToken)
    {
        if (!RewardIntegration.IsValidSecretReference(reference))
        {
            return Task.FromResult<string?>(null);
        }

        return EncryptedRewardSecretStore.IsStoredReference(reference)
            ? stored.GetAsync(tenantId, reference, cancellationToken)
            : Task.FromResult(configuration.GetSecret(reference));
    }

    public Task DeleteAsync(Guid tenantId, string reference, CancellationToken cancellationToken) =>
        // Configuration values are removed by whoever runs the server, never from here
        EncryptedRewardSecretStore.IsStoredReference(reference)
            ? stored.DeleteAsync(tenantId, reference, cancellationToken)
            : Task.CompletedTask;

    public RewardSecretSource SourceOf(string reference) =>
        EncryptedRewardSecretStore.IsStoredReference(reference) ? RewardSecretSource.Stored : RewardSecretSource.Configuration;
}
