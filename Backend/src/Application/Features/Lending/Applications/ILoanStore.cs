using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Lending.Applications;

/// <summary>
/// Which applications a caller sees: every one (Fintara), or one merchant's; and, when
/// <paramref name="OutletIds"/> is set, only those sold at these outlets (empty: none).
/// </summary>
public sealed record LoanScope(bool All, Guid? MerchantId, IReadOnlySet<Guid>? OutletIds = null)
{
    public static readonly LoanScope Everything = new(true, null);
}

/// <summary>What a list is narrowed by in the database; statuses and paging are applied after.</summary>
public sealed record LoanFilter(
    LoanScope Scope,
    string? Text = null,
    string? CategorySlug = null,
    string? Brand = null,
    Guid? ProductId = null,
    int? Tenure = null,
    string? BankId = null,
    string? BankCode = null,
    DateTime? CreatedFrom = null,
    DateTime? CreatedBefore = null,
    bool WithoutImei = false,
    bool BookedOnly = false,
    DateTime? BookedFrom = null,
    DateTime? BookedBefore = null);

public interface ILoanStore
{
    Task AddAsync(LoanApplication application, CancellationToken cancellationToken = default);

    /// <summary>With its instalments; null when it doesn't exist.</summary>
    Task<LoanApplication?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LoanApplication>> ListAsync(LoanFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Applications in the scope still waiting for the bank, sent to it before the given time.</summary>
    Task<IReadOnlyList<LoanApplication>> AwaitingDecisionAsync(LoanScope scope, DateTime sentBefore, CancellationToken cancellationToken = default);

    /// <summary>The next running number of a kind ("application", "eligibility", "pre_approval", "delivery_invoice").</summary>
    Task<long> NextNumberAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>Saves; another change to the same application first is a ConflictException.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
