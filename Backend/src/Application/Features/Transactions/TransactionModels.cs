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
    int PageSize);

/// <summary>One transaction row. Card numbers must arrive already masked.</summary>
/// <param name="Amount">Minor units (paisa), never a float.</param>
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
    string Status);

public sealed record TransactionPage(IReadOnlyList<TransactionResponse> Items, int Page, int PageSize, int Total);

public static class TransactionFilterValues
{
    public static readonly string[] Ranges = ["today", "yesterday", "7d", "30d", "month"];
    public static readonly string[] Statuses = ["success", "failed"];
    public static readonly string[] Modes = ["card", "qr"];
    public static readonly string[] SearchFields = ["tid", "rrn", "card", "store"];
}
