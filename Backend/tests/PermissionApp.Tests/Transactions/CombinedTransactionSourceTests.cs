using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Transactions;
using PermissionApp.Infrastructure.Transactions;
using PermissionApp.Tests.Support;
using Microsoft.Extensions.Logging;

namespace PermissionApp.Tests.Transactions;

public sealed class CombinedTransactionSourceTests
{
    private static readonly DateTime Noon = new(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc);

    private readonly FakeSales _sales = new();
    private readonly FakeGateway _gateway = new();
    private readonly CapturingLoggerProvider _log = new();
    private readonly CombinedTransactionSource _source;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public CombinedTransactionSourceTests() =>
        _source = new CombinedTransactionSource(_sales, _gateway, _log.Factory().CreateLogger<CombinedTransactionSource>());

    private static TransactionSearch Search(int page = 1, int pageSize = 10, string? mode = null) =>
        new(Noon.AddDays(-7), null, null, mode, null, null, null, null, null, page, pageSize);

    private static TransactionRecord Row(string id, DateTime at) =>
        new(id, "MER-001", null, null, id, null, null, null, at, 10m, "NPR", "Card", "success");

    /// <summary>Rows at these minutes before noon, newest first.</summary>
    private static List<TransactionRecord> Rows(string prefix, IEnumerable<int> minutesAgo) =>
        minutesAgo.Order().Select((m, i) => Row($"{prefix}{i}", Noon.AddMinutes(-m))).ToList();

    [Theory]
    [InlineData(0, 0)]
    [InlineData(7, 0)]
    [InlineData(0, 7)]
    [InlineData(1, 40)]
    [InlineData(40, 1)]
    [InlineData(23, 29)]
    [InlineData(40, 40)]
    public async Task Every_page_is_that_slice_of_both_lists_merged(int sales, int online)
    {
        // Several orders of arrival, with repeated times: a few rows share a minute across the lists
        for (var seed = 1; seed <= 20; seed++)
        {
            var random = new Random(seed);
            _sales.Rows = Rows("s", Enumerable.Range(0, sales).Select(_ => random.Next(60)));
            _gateway.Rows = Rows("g", Enumerable.Range(0, online).Select(_ => random.Next(60)));
            var expected = _sales.Rows.Concat(_gateway.Rows).OrderByDescending(r => r.ReceivedAtUtc).Select(r => r.Id).ToList();

            foreach (var size in new[] { 1, 3, 10, 100 })
            {
                var seen = new List<string>();
                for (var page = 1; page <= (sales + online) / size + 2; page++)
                {
                    var result = await _source.SearchAsync(Search(page, size), Token);
                    Assert.Equal(sales + online, result.Total);
                    Assert.Equal(expected.Skip((page - 1) * size).Take(size), result.Items.Select(i => i.Id));
                    seen.AddRange(result.Items.Select(i => i.Id));
                }
                Assert.Equal(expected, seen);
            }
        }
    }

    [Fact]
    public async Task A_page_far_down_a_long_list_reads_only_the_rows_near_it()
    {
        _sales.Rows = Rows("s", Enumerable.Range(0, 5000));
        _gateway.Rows = Rows("g", Enumerable.Range(0, 20));

        await _source.SearchAsync(Search(page: 300), Token);

        Assert.True(_sales.LastTake <= 30, $"read {_sales.LastTake} sales for a page of 10");
    }

    [Fact]
    public async Task A_page_number_beyond_any_list_is_empty_rather_than_an_error()
    {
        _sales.Rows = Rows("s", [1]);

        var page = await _source.SearchAsync(Search(page: int.MaxValue, pageSize: 100), Token);

        Assert.Empty(page.Items);
        Assert.Equal(1, page.Total);
    }

    [Fact]
    public async Task With_the_gateway_down_the_sales_still_show_and_the_page_says_so()
    {
        _sales.Rows = Rows("s", Enumerable.Range(0, 15));
        _gateway.Rows = Rows("g", Enumerable.Range(0, 15));
        _gateway.FailCount = true;

        var page = await _source.SearchAsync(Search(page: 2), Token);

        Assert.Equal(OnlinePaymentsStatus.Unavailable, page.OnlinePayments);
        Assert.Equal(15, page.Total);
        Assert.Equal(["s10", "s11", "s12", "s13", "s14"], page.Items.Select(i => i.Id));
    }

    [Fact]
    public async Task A_gateway_that_fails_halfway_through_leaves_a_correct_page_of_sales()
    {
        _sales.Rows = Rows("s", Enumerable.Range(0, 15));
        _gateway.Rows = Rows("g", Enumerable.Range(0, 15));
        _gateway.FailRead = true; // counted, then lost before the rows were read

        var page = await _source.SearchAsync(Search(page: 2), Token);

        Assert.Equal((OnlinePaymentsStatus.Unavailable, 15, 5), (page.OnlinePayments, page.Total, page.Items.Count));
    }

    [Fact]
    public async Task Trouble_is_logged_once_and_so_is_recovery()
    {
        _gateway.FailCount = true;
        await _source.SearchAsync(Search(), Token);
        await _source.SearchAsync(Search(), Token);
        Assert.Single(_log.Lines, l => l.StartsWith("Error"));

        _gateway.FailCount = false;
        var page = await _source.SearchAsync(Search(), Token);
        await _source.SearchAsync(Search(), Token);
        Assert.Equal(OnlinePaymentsStatus.Available, page.OnlinePayments);
        Assert.Single(_log.Lines, l => l.Contains("available again"));
    }

    [Fact]
    public async Task A_list_no_online_payment_can_match_is_complete_without_the_gateway()
    {
        _sales.Rows = Rows("s", [1, 2]);
        _gateway.FailCount = true;
        _gateway.Matches = false;

        var page = await _source.SearchAsync(Search(mode: "card"), Token);

        Assert.Equal((OnlinePaymentsStatus.Available, 2), (page.OnlinePayments, page.Total));
    }

    [Fact]
    public async Task Trouble_with_the_sales_is_still_an_error()
    {
        _sales.Fail = true;

        await Assert.ThrowsAsync<IOException>(() => _source.SearchAsync(Search(), Token));
    }

    [Fact]
    public async Task A_cancelled_request_is_not_taken_for_a_gateway_that_is_down()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        _gateway.FailCount = true;

        await Assert.ThrowsAnyAsync<Exception>(() => _source.SearchAsync(Search(), cancelled.Token));

        Assert.Empty(_log.Lines);
    }

    [Fact]
    public async Task Overview_totals_and_settlements_come_from_the_sales_alone()
    {
        _gateway.Rows = Rows("g", [1, 2, 3]);
        _gateway.FailCount = _gateway.FailRead = true;

        Assert.Same(_sales.Summary, await _source.SummariseAsync(Search(), "day", Token));
        Assert.Same(_sales.Settlements, await _source.SearchSettlementsAsync(
            new SettlementSearch(Noon, null, null, null, null, 1, 10), Token));
    }

    [Fact]
    public async Task A_merchant_has_activity_when_either_store_knows_them()
    {
        Assert.False(await _source.HasMerchantActivityAsync("MER-001", Token));

        _gateway.Merchants.Add("MER-001");
        Assert.True(await _source.HasMerchantActivityAsync("MER-001", Token));

        _sales.Merchants.Add("MER-002");
        Assert.True(await _source.HasMerchantActivityAsync("MER-002", Token));
    }

    [Fact]
    public async Task Activity_that_cannot_be_checked_is_never_reported_as_none()
    {
        _gateway.FailCount = true;
        _sales.Merchants.Add("MER-002");

        await Assert.ThrowsAsync<ConflictException>(() => _source.HasMerchantActivityAsync("MER-001", Token));
        Assert.True(await _source.HasMerchantActivityAsync("MER-002", Token)); // known without the gateway
    }

    private sealed class FakeSales : ISalesSource
    {
        public List<TransactionRecord> Rows { get; set; } = [];
        public HashSet<string> Merchants { get; } = [];
        public OverviewSummary Summary { get; } = new([], [], [], []);
        public SettlementRecordPage Settlements { get; } = new([], 0);
        public bool Fail { get; set; }
        public int LastTake { get; private set; }

        public Task<int> CountAsync(TransactionSearch search, CancellationToken cancellationToken = default) =>
            Fail ? Task.FromException<int>(new IOException("sales down")) : Task.FromResult(Rows.Count);

        public Task<IReadOnlyList<TransactionRecord>> ReadAsync(TransactionSearch search, int skip, int take, CancellationToken cancellationToken = default)
        {
            LastTake = take;
            return Task.FromResult<IReadOnlyList<TransactionRecord>>(Rows.Skip(skip).Take(take).ToList());
        }

        public async Task<TransactionRecordPage> SearchAsync(TransactionSearch search, CancellationToken cancellationToken = default) =>
            new(await ReadAsync(search, search.Offset, search.PageSize, cancellationToken), Rows.Count);

        public Task<SettlementRecordPage> SearchSettlementsAsync(SettlementSearch search, CancellationToken cancellationToken = default) =>
            Task.FromResult(Settlements);

        public Task<OverviewSummary> SummariseAsync(TransactionSearch search, string bucket, CancellationToken cancellationToken = default) =>
            Task.FromResult(Summary);

        public Task<bool> HasMerchantActivityAsync(string merchantCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(Merchants.Contains(merchantCode));
    }

    private sealed class FakeGateway : IGatewayTransactions
    {
        public List<TransactionRecord> Rows { get; set; } = [];
        public HashSet<string> Merchants { get; } = [];
        public bool Matches { get; set; } = true;
        public bool FailCount { get; set; }
        public bool FailRead { get; set; }

        public bool CanMatch(TransactionSearch search) => Matches;

        public Task<int> CountAsync(TransactionSearch search, CancellationToken cancellationToken = default) =>
            FailCount ? Task.FromException<int>(new TimeoutException("gateway down")) : Task.FromResult(Rows.Count);

        public Task<IReadOnlyList<TransactionRecord>> ReadAsync(TransactionSearch search, int skip, int take, CancellationToken cancellationToken = default) =>
            FailRead
                ? Task.FromException<IReadOnlyList<TransactionRecord>>(new TimeoutException("gateway down"))
                : Task.FromResult<IReadOnlyList<TransactionRecord>>(Rows.Skip(skip).Take(take).ToList());

        public Task<bool> HasMerchantAsync(string merchantCode, CancellationToken cancellationToken = default) =>
            FailCount ? Task.FromException<bool>(new TimeoutException("gateway down")) : Task.FromResult(Merchants.Contains(merchantCode));
    }
}
