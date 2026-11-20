namespace PermissionApp.Application.Features.Transactions;

// ── Settlements ───────────────────────────────────────────────

public static class SettlementFilterValues
{
    public static readonly string[] Statuses = ["approved", "declined", "failed"];
}

/// <summary>Settlements to read, after the signed-in user's scope has been applied.</summary>
/// <param name="Status">approved, declined or failed; null for all.</param>
public sealed record SettlementSearch(
    DateTime FromUtc,
    DateTime? ToUtc,
    string? Status,
    IReadOnlyList<string>? MerchantCodes,
    IReadOnlyList<string>? TerminalIds,
    int Page,
    int PageSize);

/// <summary>One settlement (a terminal batch closing) as stored.</summary>
public sealed record SettlementRecord(
    Guid Id,
    string MerchantCode,
    string TerminalId,
    string BatchNumber,
    string? Rrn,
    string CurrencyCode,
    decimal Amount,
    int TransactionCount,
    string Status,
    string? StatusCode,
    string? Message,
    DateTime SettledAtUtc);

public sealed record SettlementRecordPage(IReadOnlyList<SettlementRecord> Items, int Total);

/// <param name="Amount">Minor units (paisa).</param>
/// <param name="Status">approved, declined or failed.</param>
public sealed record SettlementResponse(
    string Id,
    string StoreName,
    string TerminalId,
    string BatchNumber,
    string Rrn,
    long Amount,
    string Currency,
    int TransactionCount,
    string Status,
    string Message,
    DateTime SettledAt,
    string? OutletName,
    string? BranchName);

public sealed record SettlementPage(IReadOnlyList<SettlementResponse> Items, int Page, int PageSize, int Total);

// ── Overview ──────────────────────────────────────────────────

public sealed record StatusTotal(string Status, int Count, decimal Amount);

public sealed record ModeTotal(string Mode, int Count, decimal Amount);

/// <param name="Start">Start of the hour or day in Nepal Time.</param>
public sealed record SeriesTotal(DateTime Start, int Count, decimal Amount);

public sealed record TerminalTotal(string TerminalId, string? MerchantCode, int Count, decimal Amount);

/// <summary>Totals for a period, worked out by the store from each sale's final status.</summary>
/// <param name="Series">Successful sales per bucket; empty buckets are left out.</param>
/// <param name="TopTerminals">Terminals with the most successful sales, highest first.</param>
public sealed record OverviewSummary(
    IReadOnlyList<StatusTotal> ByStatus,
    IReadOnlyList<ModeTotal> SuccessByMode,
    IReadOnlyList<SeriesTotal> Series,
    IReadOnlyList<TerminalTotal> TopTerminals);

/// <summary>Amounts are in minor units (paisa).</summary>
public sealed record OverviewAmount(int Count, long Amount);

/// <param name="Start">YYYY-MM-DDTHH:mm in Nepal Time.</param>
public sealed record OverviewPoint(string Start, int Count, long Amount);

public sealed record OverviewOutlet(
    string TerminalId,
    string StoreName,
    string? OutletName,
    string? BranchName,
    int Count,
    long Amount);

/// <param name="Bucket">"hour" for a single day, otherwise "day".</param>
/// <param name="Statuses">Count and amount of sales by final status.</param>
/// <param name="Modes">Successful sales by payment mode (card, qr).</param>
public sealed record OverviewResponse(
    string Range,
    string Bucket,
    string Currency,
    OverviewAmount Successful,
    IReadOnlyDictionary<string, OverviewAmount> Statuses,
    IReadOnlyDictionary<string, OverviewAmount> Modes,
    IReadOnlyList<OverviewPoint> Series,
    IReadOnlyList<OverviewOutlet> TopOutlets);
