using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Organisations;

/// <summary>Everything saved for a merchant's onboarding beyond the merchant record itself.</summary>
public sealed record OnboardingRecords(
    IReadOnlyList<MerchantShareholder> Shareholders,
    IReadOnlyList<MerchantDocument> Documents,
    IReadOnlyList<MerchantContact> Contacts,
    IReadOnlyList<Branch> Branches,
    IReadOnlyList<Terminal> Terminals,
    IReadOnlyList<SettlementAccount> Accounts);

/// <summary>
/// Saves onboarding steps. Each save replaces that step's details as a whole, in one
/// database transaction, so a step is never half saved.
/// </summary>
public interface IMerchantOnboardingStore
{
    Task<OnboardingRecords> LoadAsync(Guid merchantId, CancellationToken cancellationToken = default);

    /// <param name="usedUploads">Uploads the new documents were made from; removed in the same transaction.</param>
    Task SaveShareholdersAsync(
        Guid merchantId, IReadOnlyList<MerchantShareholder> shareholders, IReadOnlyList<MerchantDocument> documents,
        IReadOnlyList<MerchantUpload> usedUploads, CancellationToken cancellationToken = default);

    Task SaveContactsAsync(Guid merchantId, IReadOnlyList<MerchantContact> contacts, CancellationToken cancellationToken = default);

    /// <summary>
    /// Branches and outlets that come back with their id keep it (and any account linked to
    /// them); those left out are removed with their terminals and accounts.
    /// </summary>
    /// <returns>The stored cheque copies of the accounts that went with removed outlets.</returns>
    Task<IReadOnlyList<string>> SaveOutletsAsync(Guid merchantId, IReadOnlyList<BranchInput> branches, CancellationToken cancellationToken = default);

    /// <param name="usedUploads">Uploads the new cheque copies were made from; removed in the same transaction.</param>
    Task SaveSettlementAccountsAsync(
        Guid merchantId, IReadOnlyList<SettlementAccount> accounts, IReadOnlyList<MerchantUpload> usedUploads,
        CancellationToken cancellationToken = default);

    // ── Uploads waiting for their step to be saved ─────────────

    Task AddUploadAsync(MerchantUpload upload, CancellationToken cancellationToken = default);

    /// <summary>This merchant's uploads with these ids; others are left out.</summary>
    Task<IReadOnlyList<MerchantUpload>> GetUploadsAsync(
        Guid merchantId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);

    /// <summary>Uploads from before this time, oldest first (at most <paramref name="limit"/>).</summary>
    Task<IReadOnlyList<MerchantUpload>> GetUploadsOlderThanAsync(DateTime before, int limit, CancellationToken cancellationToken = default);

    Task RemoveUploadAsync(MerchantUpload upload, CancellationToken cancellationToken = default);

    /// <summary>The TIDs from the list that another merchant's outlets already use.</summary>
    Task<IReadOnlyList<string>> FindTerminalsUsedElsewhereAsync(
        Guid merchantId, IReadOnlyCollection<string> tids, CancellationToken cancellationToken = default);
}
