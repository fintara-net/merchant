namespace PermissionApp.Application.Features.Transactions;

/// <summary>
/// Where transactions are read from: the txn schema written by the transactions API
/// (MinimalapiTxn). Reading uses a read-only login; nothing here may write.
///
/// The search passed in is already limited to what the signed-in user may see. The store must
/// apply every filter that is set.
/// </summary>
public interface ITransactionSource
{
    Task<TransactionRecordPage> SearchAsync(TransactionSearch search, CancellationToken cancellationToken = default);

    Task<SettlementRecordPage> SearchSettlementsAsync(SettlementSearch search, CancellationToken cancellationToken = default);

    /// <summary>
    /// Totals for the period and scope in <paramref name="search"/> (its status, mode and paging
    /// are ignored). <paramref name="bucket"/> is "hour" or "day", in Nepal Time.
    /// </summary>
    Task<OverviewSummary> SummariseAsync(TransactionSearch search, string bucket, CancellationToken cancellationToken = default);

    /// <summary>True when any transaction or settlement carries this merchant code.</summary>
    Task<bool> HasMerchantActivityAsync(string merchantCode, CancellationToken cancellationToken = default);
}
