using PermissionApp.Application.Features.Transactions;

namespace PermissionApp.Infrastructure.Transactions;

/// <summary>
/// One store's transactions, newest first, read in slices so two stores can be merged into one list
/// (<see cref="CombinedTransactionSource"/>). The search's own page is ignored.
/// </summary>
public interface ITransactionRows
{
    Task<int> CountAsync(TransactionSearch search, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TransactionRecord>> ReadAsync(TransactionSearch search, int skip, int take, CancellationToken cancellationToken = default);
}

/// <summary>Sales from the transactions API, which also has the settlements and totals.</summary>
public interface ISalesSource : ITransactionSource, ITransactionRows;

/// <summary>Online payments from the payment gateway.</summary>
public interface IGatewayTransactions : ITransactionRows
{
    /// <summary>
    /// False when no online payment can match, whatever is stored: the gateway has no card numbers,
    /// voids or refunds. The list is then complete without reading the gateway.
    /// </summary>
    bool CanMatch(TransactionSearch search);

    Task<bool> HasMerchantAsync(string merchantCode, CancellationToken cancellationToken = default);
}
