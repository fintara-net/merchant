namespace PermissionApp.Application.Features.Transactions;

/// <summary>
/// Where transactions are read from: the txn schema written by the transactions API
/// (MinimalapiTxn) and, when it's set up, the payment gateway's database for online payments.
/// Reading uses read-only logins; nothing here may write.
///
/// The search passed in is already limited to what the signed-in user may see. The store must
/// apply every filter that is set.
/// </summary>
public interface ITransactionSource
{
    /// <summary>True when this server is set up to read online payments, reachable or not.</summary>
    bool ReadsOnlinePayments => false;

    /// <summary>
    /// Sales and online payments, newest first. When online payments can't be read, the page holds
    /// everything else and says so in <see cref="TransactionRecordPage.OnlinePayments"/>.
    /// </summary>
    Task<TransactionRecordPage> SearchAsync(TransactionSearch search, CancellationToken cancellationToken = default);

    Task<SettlementRecordPage> SearchSettlementsAsync(SettlementSearch search, CancellationToken cancellationToken = default);

    /// <summary>
    /// Totals for the period and scope in <paramref name="search"/> (its status, mode and paging
    /// are ignored). <paramref name="bucket"/> is "hour" or "day", in Nepal Time. Online payments
    /// are left out: see <see cref="TransactionFilterValues.OverviewModes"/>.
    /// </summary>
    Task<OverviewSummary> SummariseAsync(TransactionSearch search, string bucket, CancellationToken cancellationToken = default);

    /// <summary>True when any transaction, settlement or online payment belongs to this merchant code.</summary>
    Task<bool> HasMerchantActivityAsync(string merchantCode, CancellationToken cancellationToken = default);
}
