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

    Task SaveShareholdersAsync(
        Guid merchantId, IReadOnlyList<MerchantShareholder> shareholders, IReadOnlyList<MerchantDocument> documents,
        CancellationToken cancellationToken = default);

    Task SaveContactsAsync(Guid merchantId, IReadOnlyList<MerchantContact> contacts, CancellationToken cancellationToken = default);

    /// <summary>
    /// Branches and outlets that come back with their id keep it (and any account linked to
    /// them); those left out are removed with their terminals and accounts.
    /// </summary>
    Task SaveOutletsAsync(Guid merchantId, IReadOnlyList<BranchInput> branches, CancellationToken cancellationToken = default);

    Task SaveSettlementAccountsAsync(Guid merchantId, IReadOnlyList<SettlementAccount> accounts, CancellationToken cancellationToken = default);

    /// <summary>The TIDs from the list that another merchant's outlets already use.</summary>
    Task<IReadOnlyList<string>> FindTerminalsUsedElsewhereAsync(
        Guid merchantId, IReadOnlyCollection<string> tids, CancellationToken cancellationToken = default);
}
