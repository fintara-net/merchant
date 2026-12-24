using Microsoft.Extensions.Logging;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Transactions;

namespace PermissionApp.Infrastructure.Transactions;

/// <summary>
/// Sales and online payments as one list, newest first. Used only when ConnectionStrings:GatewayReadOnly
/// is set. Settlements and the Overview's totals stay the sales' own.
///
/// Trouble with the gateway never costs the user the rest of the list: the page then holds the sales
/// alone and says online payments are unavailable.
/// </summary>
public sealed class CombinedTransactionSource(
    ISalesSource sales, IGatewayTransactions gateway, ILogger<CombinedTransactionSource> logger) : ITransactionSource
{
    private int _gatewayDown;

    public bool ReadsOnlinePayments => true;

    public async Task<TransactionRecordPage> SearchAsync(TransactionSearch search, CancellationToken cancellationToken = default)
    {
        if (!gateway.CanMatch(search))
        {
            var page = await sales.SearchAsync(search, cancellationToken);
            return page with { OnlinePayments = OnlinePaymentsStatus.Available };
        }

        var counting = sales.CountAsync(search, cancellationToken);
        var countingOnline = FromGatewayAsync(() => gateway.CountAsync(search, cancellationToken), cancellationToken);
        await Task.WhenAll(counting, countingOnline);
        var salesCount = await counting;
        if (await countingOnline is not (true, var onlineCount))
        {
            return await SalesOnlyAsync(search, salesCount, cancellationToken);
        }

        var total = salesCount + onlineCount;
        var start = search.Offset;
        if (start >= total)
        {
            return new TransactionRecordPage([], total, OnlinePaymentsStatus.Available);
        }

        // The page is somewhere in both lists merged. At most every online payment comes before a given
        // sale, so sales numbered below (start - onlineCount) are certainly on earlier pages, and the
        // other way round. Skipping them keeps pages far down the list cheap.
        var end = (int)Math.Min((long)start + search.PageSize, total);
        var skipSales = Math.Max(0, start - onlineCount);
        var skipOnline = Math.Max(0, start - salesCount);
        var takeSales = Math.Min(end, salesCount) - skipSales;
        var takeOnline = Math.Min(end, onlineCount) - skipOnline;

        var readingOnline = FromGatewayAsync(
            () => takeOnline > 0 ? gateway.ReadAsync(search, skipOnline, takeOnline, cancellationToken) : NoRows, cancellationToken);
        var reading = takeSales > 0 ? sales.ReadAsync(search, skipSales, takeSales, cancellationToken) : NoRows;
        await Task.WhenAll(reading, readingOnline);
        if (await readingOnline is not (true, { } onlineRows))
        {
            return await SalesOnlyAsync(search, salesCount, cancellationToken);
        }

        var items = Merge(await reading, onlineRows).Skip(start - skipSales - skipOnline).Take(search.PageSize).ToList();
        return new TransactionRecordPage(items, total, OnlinePaymentsStatus.Available);
    }

    public Task<SettlementRecordPage> SearchSettlementsAsync(SettlementSearch search, CancellationToken cancellationToken = default) =>
        sales.SearchSettlementsAsync(search, cancellationToken);

    public Task<OverviewSummary> SummariseAsync(TransactionSearch search, string bucket, CancellationToken cancellationToken = default) =>
        sales.SummariseAsync(search, bucket, cancellationToken);

    /// <summary>
    /// Refuses rather than guesses when the gateway can't be read: a wrong "no" would let the
    /// merchant's code change and cut them off from their online payments.
    /// </summary>
    public async Task<bool> HasMerchantActivityAsync(string merchantCode, CancellationToken cancellationToken = default)
    {
        if (await sales.HasMerchantActivityAsync(merchantCode, cancellationToken))
        {
            return true;
        }
        return await FromGatewayAsync(() => gateway.HasMerchantAsync(merchantCode, cancellationToken), cancellationToken) is (true, var found)
            ? found
            : throw new ConflictException(
                "The merchant code can't be changed right now, because the merchant's online payments can't be checked. Try again later.");
    }

    private static readonly Task<IReadOnlyList<TransactionRecord>> NoRows = Task.FromResult<IReadOnlyList<TransactionRecord>>([]);

    private async Task<TransactionRecordPage> SalesOnlyAsync(TransactionSearch search, int total, CancellationToken cancellationToken)
    {
        var items = search.Offset < total ? await sales.ReadAsync(search, search.Offset, search.PageSize, cancellationToken) : [];
        return new TransactionRecordPage(items, total, OnlinePaymentsStatus.Unavailable);
    }

    /// <summary>Two lists that are each newest first, as one. Rows from the same instant: sales first.</summary>
    private static IEnumerable<TransactionRecord> Merge(IReadOnlyList<TransactionRecord> a, IReadOnlyList<TransactionRecord> b)
    {
        int i = 0, j = 0;
        while (i < a.Count || j < b.Count)
        {
            yield return j >= b.Count || (i < a.Count && a[i].ReceivedAtUtc >= b[j].ReceivedAtUtc) ? a[i++] : b[j++];
        }
    }

    /// <summary>
    /// Asks the gateway; any failure (down, slow, login refused, table changed) comes back as Ok false.
    /// Logged when it goes down and when it's back, not on every refresh in between.
    /// </summary>
    private async Task<(bool Ok, T? Value)> FromGatewayAsync<T>(Func<Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var value = await read();
            if (Interlocked.Exchange(ref _gatewayDown, 0) == 1)
            {
                logger.LogInformation("Online payments are available again");
            }
            return (true, value);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            if (Interlocked.Exchange(ref _gatewayDown, 1) == 0)
            {
                logger.LogError(e, "Online payments are unavailable: the gateway's database couldn't be read");
            }
            return (false, default);
        }
    }
}
