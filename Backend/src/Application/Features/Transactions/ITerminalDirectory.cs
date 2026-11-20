namespace PermissionApp.Application.Features.Transactions;

/// <summary>Where a terminal is: its outlet, that outlet's branch, and the merchant.</summary>
public sealed record TerminalLocation(
    string Tid,
    Guid MerchantId,
    string MerchantCode,
    Guid OutletId,
    string OutletName,
    Guid BranchId,
    string BranchName);

/// <summary>
/// Looks up terminals recorded during merchant onboarding. Transactions carry only a TID, so
/// this is how they're tied to an outlet and branch.
/// </summary>
public interface ITerminalDirectory
{
    /// <summary>Locations of the given TIDs; unknown ones are simply left out.</summary>
    Task<IReadOnlyList<TerminalLocation>> FindAsync(IReadOnlyCollection<string> tids, CancellationToken cancellationToken = default);

    /// <summary>The TIDs at one outlet, or at every outlet of one branch.</summary>
    Task<IReadOnlyList<string>> TidsAtAsync(Guid? branchId, Guid? outletId, CancellationToken cancellationToken = default);
}
