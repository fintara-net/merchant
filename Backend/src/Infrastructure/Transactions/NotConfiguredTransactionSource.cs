using PermissionApp.Application.Features.Transactions;

namespace PermissionApp.Infrastructure.Transactions;

/// <summary>
/// Used when ConnectionStrings:TransactionsReadOnly isn't set: the list is always empty and no
/// merchant counts as having transactions.
/// </summary>
public sealed class NotConfiguredTransactionSource : ISalesSource
{
    public Task<TransactionRecordPage> SearchAsync(TransactionSearch search, CancellationToken cancellationToken = default) =>
        Task.FromResult(new TransactionRecordPage([], 0));

    public Task<int> CountAsync(TransactionSearch search, CancellationToken cancellationToken = default) =>
        Task.FromResult(0);

    public Task<IReadOnlyList<TransactionRecord>> ReadAsync(
        TransactionSearch search, int skip, int take, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TransactionRecord>>([]);

    public Task<SettlementRecordPage> SearchSettlementsAsync(SettlementSearch search, CancellationToken cancellationToken = default) =>
        Task.FromResult(new SettlementRecordPage([], 0));

    public Task<OverviewSummary> SummariseAsync(TransactionSearch search, string bucket, CancellationToken cancellationToken = default) =>
        Task.FromResult(new OverviewSummary([], [], [], []));

    public Task<bool> HasMerchantActivityAsync(string merchantCode, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}
