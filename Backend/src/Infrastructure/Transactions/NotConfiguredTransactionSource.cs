using PermissionApp.Application.Features.Transactions;

namespace PermissionApp.Infrastructure.Transactions;

/// <summary>
/// Placeholder until the external transactions API is connected: always returns an empty
/// page. Replace with a client for the real API (see ITransactionSource).
/// </summary>
public sealed class NotConfiguredTransactionSource : ITransactionSource
{
    public Task<TransactionPage> SearchAsync(TransactionQuery query, CancellationToken cancellationToken = default) =>
        Task.FromResult(new TransactionPage([], query.Page, query.PageSize, 0));
}
