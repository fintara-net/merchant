using PermissionApp.Application.Features.Organisations.Places;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Tenants;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Transactions;

/// <summary>
/// Transactions, settlements and their totals for the signed-in user. Bank and merchant users
/// only ever get their own organisation's: the scope comes from their account, never from the
/// request.
///
/// Transactions are matched to dashboard organisations by code: a transaction's merchantId is
/// the merchant's code, and its swiftCode is the bank's SWIFT code. Its terminal ID ties it to
/// an outlet recorded during onboarding. Online payments follow the same rules.
/// </summary>
public sealed class TransactionService
{
    private const int MaxPageSize = 100;

    /// <summary>The most rows one Excel export may hold.</summary>
    public const int MaxExportRows = 50_000;

    /// <summary>Nepal Time has no daylight saving, so a fixed offset is exact.</summary>
    private static readonly TimeSpan NepalOffset = new(5, 45, 0);

    private readonly IUserRepository _users;
    private readonly ITenantRepository _tenants;
    private readonly ITransactionSource _source;
    private readonly ITerminalDirectory _terminals;
    private readonly IAuditLog _audit;
    private readonly TimeProvider _time;
    private readonly OrgScopeService _scopes;

    public TransactionService(
        IUserRepository users,
        ITenantRepository tenants,
        ITransactionSource source,
        ITerminalDirectory terminals,
        IAuditLog audit,
        TimeProvider time,
        OrgScopeService scopes)
    {
        _scopes = scopes;
        _users = users;
        _tenants = tenants;
        _source = source;
        _terminals = terminals;
        _audit = audit;
        _time = time;
    }

    // ── Transactions ───────────────────────────────────────────

    public async Task<TransactionPage> SearchAsync(Guid callerId, TransactionQuery query, CancellationToken cancellationToken)
    {
        var q = Normalise(query);
        var scope = await ScopeAsync(callerId, q, cancellationToken);
        if (scope.Nothing)
        {
            return new TransactionPage([], q.Page, q.PageSize, 0,
                _source.ReadsOnlinePayments ? OnlinePaymentsStatus.Available : OnlinePaymentsStatus.Off);
        }

        var page = await _source.SearchAsync(SearchFor(q, scope, q.Page, q.PageSize), cancellationToken);
        return new TransactionPage(
            await ResponsesAsync(page.Items, scope, cancellationToken), q.Page, q.PageSize, page.Total, page.OnlinePayments);
    }

    /// <summary>
    /// Every transaction matching the filters, for an Excel export. Refuses more than
    /// <see cref="MaxExportRows"/> so one export can't overload the server, and refuses while online
    /// payments can't be read: a saved file has no warning on it that some are missing.
    /// </summary>
    public async Task<IReadOnlyList<TransactionResponse>> ExportAsync(Guid callerId, TransactionQuery query, CancellationToken cancellationToken)
    {
        var q = Normalise(query);
        var scope = await ScopeAsync(callerId, q, cancellationToken);
        var rows = new List<TransactionResponse>();
        if (!scope.Nothing)
        {
            var page = await _source.SearchAsync(SearchFor(q, scope, page: 1, pageSize: MaxExportRows), cancellationToken);
            if (page.OnlinePayments == OnlinePaymentsStatus.Unavailable)
            {
                throw new ConflictException(
                    "Online payments are unavailable right now, so this export would leave them out. "
                    + "Try again later, or choose Card or QR as the payment mode to export those.");
            }
            if (page.Total > MaxExportRows)
            {
                throw new ConflictException(
                    $"{page.Total:N0} transactions match. An export can hold up to {MaxExportRows:N0}; choose a shorter period or add a filter.");
            }
            rows.AddRange(await ResponsesAsync(page.Items, scope, cancellationToken));
        }

        await _audit.WriteAsync(callerId, "transactions.exported", "Transaction", null,
            new { q.Range, q.Status, q.Mode, q.MerchantId, q.BankId, q.BranchId, q.OutletId, q.SearchBy, Rows = rows.Count }, cancellationToken);
        return rows;
    }

    // ── Settlements ────────────────────────────────────────────

    public async Task<SettlementPage> SearchSettlementsAsync(Guid callerId, TransactionQuery query, CancellationToken cancellationToken)
    {
        var q = Normalise(query) with { Status = Known(query.Status, SettlementFilterValues.Statuses) };
        var scope = await ScopeAsync(callerId, q, cancellationToken);
        var empty = new SettlementPage([], q.Page, q.PageSize, 0);

        // Settlements carry no bank, so a bank's scope can't be applied to them: show none
        if (scope.Nothing || scope.SwiftCode is not null)
        {
            return empty;
        }

        var (fromUtc, toUtc) = PeriodOf(q.Range!);
        var page = await _source.SearchSettlementsAsync(
            new SettlementSearch(fromUtc, toUtc, q.Status, scope.MerchantCodes, scope.TerminalIds, q.Page, q.PageSize),
            cancellationToken);

        var locations = await LocateAsync(page.Items.Select(s => s.TerminalId), cancellationToken);
        var items = page.Items.Select(s =>
        {
            locations.TryGetValue((s.TerminalId, s.MerchantCode), out var at);
            return new SettlementResponse(
                s.Id.ToString(), scope.MerchantName(s.MerchantCode), s.TerminalId, s.BatchNumber, s.Rrn ?? "",
                Paisa(s.Amount), s.CurrencyCode, s.TransactionCount, s.Status.ToLowerInvariant(), s.Message ?? "",
                DateTime.SpecifyKind(s.SettledAtUtc, DateTimeKind.Utc), at?.OutletName, at?.BranchName);
        }).ToList();
        return new SettlementPage(items, q.Page, q.PageSize, page.Total);
    }

    // ── Overview ───────────────────────────────────────────────

    /// <summary>Totals for the Overview page: successful sales, statuses, card vs QR, a trend and top outlets.</summary>
    public async Task<OverviewResponse> OverviewAsync(Guid callerId, TransactionQuery query, CancellationToken cancellationToken)
    {
        var q = Normalise(query) with { Status = null, Mode = null, SearchBy = null, Q = null };
        var scope = await ScopeAsync(callerId, q, cancellationToken);
        var oneDay = q.Range is "today" or "yesterday";
        var bucket = oneDay ? "hour" : "day";

        var summary = scope.Nothing
            ? new OverviewSummary([], [], [], [])
            : await _source.SummariseAsync(SearchFor(q, scope, page: 1, pageSize: 1), bucket, cancellationToken);

        var statuses = TransactionFilterValues.Statuses.ToDictionary(
            s => s,
            s => summary.ByStatus.FirstOrDefault(t => t.Status == s) is { } t ? new OverviewAmount(t.Count, Paisa(t.Amount)) : new OverviewAmount(0, 0));
        var modes = TransactionFilterValues.OverviewModes.ToDictionary(
            m => m,
            m => summary.SuccessByMode.FirstOrDefault(t => t.Mode == m) is { } t ? new OverviewAmount(t.Count, Paisa(t.Amount)) : new OverviewAmount(0, 0));

        // Every hour or day of the period, including the quiet ones
        var (fromUtc, toUtc) = PeriodOf(q.Range!);
        var start = new DateTimeOffset(fromUtc, TimeSpan.Zero).ToOffset(NepalOffset).DateTime;
        var end = new DateTimeOffset(toUtc ?? _time.GetUtcNow().UtcDateTime, TimeSpan.Zero).ToOffset(NepalOffset).DateTime;
        var step = oneDay ? TimeSpan.FromHours(1) : TimeSpan.FromDays(1);
        if (oneDay && toUtc is null)
        {
            end = start.AddDays(1); // today: show the whole day, the rest still to come
        }
        var byStart = summary.Series.ToDictionary(p => p.Start);
        var series = new List<OverviewPoint>();
        for (var at = start; at < end; at += step)
        {
            byStart.TryGetValue(at, out var point);
            series.Add(new OverviewPoint(at.ToString("yyyy-MM-dd'T'HH:mm"), point?.Count ?? 0, Paisa(point?.Amount ?? 0)));
        }

        var locations = await LocateAsync(summary.TopTerminals.Select(t => t.TerminalId), cancellationToken);
        var topOutlets = summary.TopTerminals.Select(t =>
        {
            locations.TryGetValue((t.TerminalId, t.MerchantCode ?? ""), out var at);
            return new OverviewOutlet(t.TerminalId, scope.MerchantName(t.MerchantCode), at?.OutletName, at?.BranchName, t.Count, Paisa(t.Amount));
        }).ToList();

        return new OverviewResponse(q.Range!, bucket, "NPR", statuses["success"], statuses, modes, series, topOutlets);
    }

    // ── Scope ──────────────────────────────────────────────────

    /// <summary>What the signed-in user may see, narrowed by the filters they chose.</summary>
    private sealed record Scope(
        bool Nothing,
        List<string>? MerchantCodes,
        string? SwiftCode,
        List<string>? TerminalIds,
        IReadOnlyList<Tenant> Merchants,
        IReadOnlyList<Tenant> Banks)
    {
        public string MerchantName(string? code) =>
            code is null ? "Unknown merchant" : Merchants.FirstOrDefault(m => m.Code == code)?.Name ?? code;
    }

    private async Task<Scope> ScopeAsync(Guid callerId, TransactionQuery q, CancellationToken cancellationToken)
    {
        var caller = await _users.GetByIdAsync(callerId, cancellationToken)
            ?? throw new ForbiddenAccessException("Unknown user.");

        // Bank and merchant users must always be filtered; never fall through to everything
        if (caller.Type != UserType.SuperAdmin && caller.OrganisationId is null)
        {
            throw new ForbiddenAccessException("This account has no organisation.");
        }

        var merchants = await _tenants.GetByTypeAsync(TenantType.Merchant, cancellationToken);
        var banks = await _tenants.GetByTypeAsync(TenantType.Bank, cancellationToken);
        Scope Nothing() => new(true, null, null, null, merchants, banks);

        // The user's own organisation always wins over the bank or merchant they asked for
        var merchantId = caller.Type == UserType.Merchant ? caller.OrganisationId : q.MerchantId;
        var bankId = caller.Type == UserType.Bank ? caller.OrganisationId : q.BankId;

        List<string>? merchantCodes = null;
        if (merchantId is { } mid)
        {
            var merchant = merchants.FirstOrDefault(m => m.Id == mid);
            if (merchant is null)
            {
                return Nothing();
            }
            merchantCodes = [merchant.Code];
        }

        string? swiftCode = null;
        if (bankId is { } bid)
        {
            var bank = banks.FirstOrDefault(b => b.Id == bid);
            if (bank is null)
            {
                return Nothing();
            }
            swiftCode = bank.SwiftCode ?? bank.Code;
        }

        // Store search: merchants whose name contains the text, within the user's scope
        if (q.SearchBy == "store" && q.Q is { } storeText)
        {
            var named = merchants
                .Where(m => m.Name.Contains(storeText, StringComparison.OrdinalIgnoreCase))
                .Select(m => m.Code);
            merchantCodes = merchantCodes is null ? named.ToList() : merchantCodes.Intersect(named).ToList();
            if (merchantCodes.Count == 0)
            {
                return Nothing();
            }
        }

        // A branch or outlet is its terminals; one with none has nothing to show. Branch and outlet
        // managers are always limited to their own; a branch or outlet asked for must be theirs to see
        // (another merchant's never is). Banks are limited by their SWIFT code instead.
        var org = caller.Type == UserType.Merchant ? await _scopes.OfAsync(caller, cancellationToken) : OrgScope.Everything;
        var outlets = await _scopes.OutletsForAsync(org, q.BranchId, q.OutletId, cancellationToken);
        List<string>? terminalIds = null;
        if (outlets is not null)
        {
            terminalIds = outlets.Count == 0 ? [] : [.. await _terminals.TidsAtOutletsAsync(outlets, cancellationToken)];
            if (terminalIds.Count == 0)
            {
                return Nothing();
            }
        }

        return new Scope(false, merchantCodes, swiftCode, terminalIds, merchants, banks);
    }

    private TransactionSearch SearchFor(TransactionQuery q, Scope scope, int page, int pageSize)
    {
        var (fromUtc, toUtc) = PeriodOf(q.Range!);
        return new TransactionSearch(
            fromUtc, toUtc, q.Status, q.Mode, scope.MerchantCodes, scope.SwiftCode,
            TerminalId: q.SearchBy == "tid" ? q.Q : null,
            Rrn: q.SearchBy == "rrn" ? q.Q : null,
            CardNumber: q.SearchBy == "card" ? q.Q?.Replace(" ", "") : null,
            page, pageSize, scope.TerminalIds);
    }

    // ── Rows ───────────────────────────────────────────────────

    private async Task<List<TransactionResponse>> ResponsesAsync(
        IReadOnlyList<TransactionRecord> records, Scope scope, CancellationToken cancellationToken)
    {
        var bankNames = scope.Banks.GroupBy(b => b.SwiftCode ?? b.Code).ToDictionary(g => g.Key, g => g.First().Name);
        var locations = await LocateAsync(records.Select(r => r.TerminalId), cancellationToken);
        return records.Select(r =>
        {
            var response = ToResponse(r, scope, bankNames);
            return r.TerminalId is not null && locations.TryGetValue((r.TerminalId, r.MerchantCode ?? ""), out var at)
                ? response with
                {
                    OutletId = at.OutletId.ToString(),
                    OutletName = at.OutletName,
                    BranchId = at.BranchId.ToString(),
                    BranchName = at.BranchName
                }
                : response;
        }).ToList();
    }

    /// <summary>
    /// The outlet behind each terminal, keyed by TID and merchant code. A TID only counts for
    /// the merchant it's recorded under, so one merchant's terminal never labels another's
    /// transaction. Missing or unrecorded TIDs simply have no outlet.
    /// </summary>
    private async Task<Dictionary<(string Tid, string MerchantCode), TerminalLocation>> LocateAsync(
        IEnumerable<string?> tids, CancellationToken cancellationToken)
    {
        var found = await _terminals.FindAsync(tids.OfType<string>().Distinct().ToList(), cancellationToken);
        return found.GroupBy(l => (l.Tid, l.MerchantCode)).ToDictionary(g => g.Key, g => g.First());
    }

    private static TransactionResponse ToResponse(TransactionRecord r, Scope scope, Dictionary<string, string> bankNames) =>
        new(
            Id: r.Id,
            StoreName: scope.MerchantName(r.MerchantCode),
            StoreAddress: "", // merchants have no address yet
            TerminalId: r.TerminalId ?? "",
            Rrn: r.Rrn,
            BankName: r.SwiftCode is not null && bankNames.TryGetValue(r.SwiftCode, out var bank) ? bank : r.BankName ?? r.SwiftCode ?? "",
            CardNumber: r.CardNumber ?? "",
            ApprovalCode: r.AuthCode ?? "",
            CreatedAt: DateTime.SpecifyKind(r.ReceivedAtUtc, DateTimeKind.Utc),
            Amount: Paisa(r.TotalAmount),
            Currency: r.CurrencyCode,
            TenureMonths: r.TenureMonths, // only online payments have it; not sent by the transactions API yet
            PaymentMode: r.Channel switch
            {
                TransactionRecord.OnlineChannel => TransactionFilterValues.Online,
                "Fonepay" or "Nepalpay" => "qr",
                _ => "card"
            },
            Status: r.Status,
            OrderId: r.OrderId,
            GatewayTransactionId: r.GatewayTransactionId);

    private static long Paisa(decimal rupees) => (long)decimal.Round(rupees * 100, MidpointRounding.AwayFromZero);

    /// <summary>The period as UTC instants, using calendar days in Nepal Time.</summary>
    private (DateTime FromUtc, DateTime? ToUtc) PeriodOf(string range)
    {
        var now = _time.GetUtcNow().ToOffset(NepalOffset);
        var today = new DateTimeOffset(now.Date, NepalOffset);
        return range switch
        {
            "today" => (today.UtcDateTime, null),
            "yesterday" => (today.AddDays(-1).UtcDateTime, today.UtcDateTime),
            "30d" => (today.AddDays(-29).UtcDateTime, null),
            "month" => (new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, NepalOffset).UtcDateTime, null),
            _ => (today.AddDays(-6).UtcDateTime, null), // "7d", including today
        };
    }

    /// <summary>Drops unknown filter values (like the dashboard does) and clamps paging.</summary>
    private static TransactionQuery Normalise(TransactionQuery q) => q with
    {
        Range = Known(q.Range, TransactionFilterValues.Ranges) ?? "7d",
        Status = Known(q.Status, TransactionFilterValues.Statuses),
        Mode = Known(q.Mode, TransactionFilterValues.Modes),
        SearchBy = Known(q.SearchBy, TransactionFilterValues.SearchFields),
        Q = string.IsNullOrWhiteSpace(q.Q) ? null : q.Q.Trim()[..Math.Min(q.Q.Trim().Length, 100)],
        Page = Math.Max(1, q.Page),
        PageSize = Math.Clamp(q.PageSize, 1, MaxPageSize)
    };

    private static string? Known(string? value, string[] allowed) =>
        value is not null && allowed.Contains(value) ? value : null;
}
