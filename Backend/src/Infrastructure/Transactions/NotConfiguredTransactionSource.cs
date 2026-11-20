using PermissionApp.Application.Features.Transactions;

namespace PermissionApp.Infrastructure.Transactions;

/// <summary>
/// Used when ConnectionStrings:TransactionsReadOnly isn't set: the list is always empty and no
/// merchant counts as having transactions.
/// </summary>
public sealed class NotConfiguredTransactionSource : ITransactionSource
{
    public Task<TransactionRecordPage> SearchAsync(TransactionSearch search, CancellationToken cancellationToken = default) =>
        Task.FromResult(new TransactionRecordPage([], 0));

    public Task<SettlementRecordPage> SearchSettlementsAsync(SettlementSearch search, CancellationToken cancellationToken = default) =>
        Task.FromResult(new SettlementRecordPage([], 0));

    public Task<OverviewSummary> SummariseAsync(TransactionSearch search, string bucket, CancellationToken cancellationToken = default) =>
        Task.FromResult(new OverviewSummary([], [], [], []));

    public Task<bool> HasMerchantActivityAsync(string merchantCode, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}
