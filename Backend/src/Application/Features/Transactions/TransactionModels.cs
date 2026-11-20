namespace PermissionApp.Application.Features.Transactions;

/// <summary>
/// Filters for the transactions list. Values match the dashboard's URL parameters
/// (Frontend/src/features/transactions/schemas.ts).
/// </summary>
public sealed record TransactionQuery(
    string? Range,
    string? Status,
    string? Mode,
    Guid? BankId,
    Guid? MerchantId,
    string? SearchBy,
    string? Q,
    int Page,
    int PageSize,
    Guid? BranchId = null,
    Guid? OutletId = null);

/// <summary>One sale in the list. Card numbers arrive already masked.</summary>
/// <param name="Amount">Minor units (paisa), never a float.</param>
/// <param name="Status">The sale's final status, after any void, reversal or refund.</param>
/// <param name="OutletName">The outlet whose terminal took the payment; null when the transaction
/// has no terminal ID or its terminal isn't recorded for this merchant.</param>
public sealed record TransactionResponse(
    string Id,
    string StoreName,
    string StoreAddress,
    string TerminalId,
    string Rrn,
    string BankName,
    string CardNumber,
    string ApprovalCode,
    DateTime CreatedAt,
    long Amount,
    string Currency,
    int TenureMonths,
    string PaymentMode,
    string Status,
    string? OutletId = null,
    string? OutletName = null,
    string? BranchId = null,
    string? BranchName = null);

public sealed record TransactionPage(IReadOnlyList<TransactionResponse> Items, int Page, int PageSize, int Total);

public static class TransactionFilterValues
{
    public static readonly string[] Ranges = ["today", "yesterday", "7d", "30d", "month"];

    /// <summary>A sale's final status. Only "success" moved money to the merchant.</summary>
    public static readonly string[] Statuses = ["success", "failed", "pending", "voided", "reversed", "refunded"];

    public static readonly string[] Modes = ["card", "qr"];
    public static readonly string[] SearchFields = ["tid", "rrn", "card", "store"];
}

/// <summary>
/// What the transaction store is asked for, after the signed-in user's scope has been applied.
/// A null list means "don't filter on this"; an empty list never happens (the service returns
/// an empty page instead).
/// </summary>
/// <param name="FromUtc">Inclusive.</param>
/// <param name="ToUtc">Exclusive; null means up to now.</param>
/// <param name="MerchantCodes">Matches the transaction's merchantId exactly.</param>
/// <param name="SwiftCode">Matches the transaction's swiftCode exactly.</param>
/// <param name="CardNumber">Four digits match the card's last four; anything else must match the masked number exactly.</param>
/// <param name="TerminalIds">Limits to these TIDs, e.g. the terminals of one branch or outlet.</param>
public sealed record TransactionSearch(
    DateTime FromUtc,
    DateTime? ToUtc,
    string? Status,
    string? Mode,
    IReadOnlyList<string>? MerchantCodes,
    string? SwiftCode,
    string? TerminalId,
    string? Rrn,
    string? CardNumber,
    int Page,
    int PageSize,
    IReadOnlyList<string>? TerminalIds = null);

/// <summary>One sale as stored, with its final status worked out by the store.</summary>
/// <param name="Channel">Card, Switch, Fonepay or Nepalpay.</param>
public sealed record TransactionRecord(
    Guid Id,
    string? MerchantCode,
    string? OutletId,
    string? TerminalId,
    string Rrn,
    string? SwiftCode,
    string? CardNumber,
    string? AuthCode,
    DateTime ReceivedAtUtc,
    decimal TotalAmount,
    string CurrencyCode,
    string Channel,
    string Status);

public sealed record TransactionRecordPage(IReadOnlyList<TransactionRecord> Items, int Total);
