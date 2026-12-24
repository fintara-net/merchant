using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Common;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Transactions;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;

namespace PermissionApp.WebApi.Controllers;

/// <summary>Filters shared by the transactions list, its export, settlements and the overview.</summary>
public sealed class TransactionFilters
{
    [FromQuery] public string? Range { get; init; }
    [FromQuery] public string? Status { get; init; }
    [FromQuery] public string? Mode { get; init; }
    [FromQuery] public Guid? Bank { get; init; }
    [FromQuery] public Guid? Merchant { get; init; }
    [FromQuery] public Guid? Branch { get; init; }
    [FromQuery] public Guid? Outlet { get; init; }
    [FromQuery] public string? SearchBy { get; init; }
    [FromQuery] public string? Q { get; init; }
    [FromQuery] public int Page { get; init; } = 1;
    [FromQuery] public int PageSize { get; init; } = 10;

    public TransactionQuery ToQuery() =>
        new(Range, Status, Mode, Bank, Merchant, SearchBy, Q, Page, PageSize, Branch, Outlet);
}

[Route("api/v1/transactions")]
public sealed class TransactionsController : DashboardControllerBase
{
    private readonly TransactionService _transactions;

    public TransactionsController(TransactionService transactions)
    {
        _transactions = transactions;
    }

    /// <summary>
    /// Lists transactions. Bank and merchant users always get only their own organisation's,
    /// whatever bank or merchant filter they send.
    /// </summary>
    [HttpGet]
    [RequirePermission(DashboardResources.Transactions, PermissionAction.Read)]
    public async Task<IActionResult> List([FromQuery] TransactionFilters filters, CancellationToken cancellationToken) =>
        Ok(await _transactions.SearchAsync(CallerId, filters.ToQuery(), cancellationToken));

    /// <summary>The same transactions as the list, as an Excel workbook.</summary>
    [HttpGet("export")]
    [RequirePermission(DashboardResources.Transactions, PermissionAction.Read)]
    [RequirePermission(DashboardResources.Transactions, PermissionAction.Export)]
    public async Task<IActionResult> Export(
        [FromQuery] TransactionFilters filters, [FromServices] ISpreadsheetWriter spreadsheet, CancellationToken cancellationToken)
    {
        var rows = await _transactions.ExportAsync(CallerId, filters.ToQuery(), cancellationToken);
        var nepal = TimeSpan.FromMinutes(5 * 60 + 45);

        string[] headers =
        [
            "S.N", "Store Name", "Branch", "Outlet", "TID", "RRN/Ref ID", "Bank Name", "Card Number", "APPR Code",
            "Date & Time (NPT)", "Amount", "Currency", "Payment Mode", "Status"
        ];
        // Only online payments have these, so a file without any keeps the columns above
        var online = rows.Any(t => t.PaymentMode == TransactionFilterValues.Online);
        if (online)
        {
            headers = [.. headers, "Order ID", "Gateway Transaction ID", "EMI Months"];
        }
        var cells = rows.Select((t, i) => (IReadOnlyList<object?>)
        [
            i + 1, t.StoreName, t.BranchName, t.OutletName, t.TerminalId, t.Rrn, t.BankName, t.CardNumber, t.ApprovalCode,
            DateTime.SpecifyKind(t.CreatedAt, DateTimeKind.Utc).Add(nepal), t.Amount / 100m, t.Currency,
            t.PaymentMode switch { "qr" => "QR", TransactionFilterValues.Online => "Online", _ => "Card" }, Capitalise(t.Status),
            .. online ? [t.OrderId, t.GatewayTransactionId, t.TenureMonths > 0 ? t.TenureMonths : null] : (object?[])[]
        ]);

        var nepalToday = DateTime.UtcNow.Add(nepal).ToString("yyyy-MM-dd");
        return File(
            spreadsheet.Write("Transactions", headers, cells),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"transactions-{nepalToday}.xlsx");
    }

    private static string Capitalise(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}

[Route("api/v1/settlements")]
public sealed class SettlementsController : DashboardControllerBase
{
    private readonly TransactionService _transactions;

    public SettlementsController(TransactionService transactions)
    {
        _transactions = transactions;
    }

    /// <summary>Terminal batches closed in the period, limited like transactions to the user's merchant.</summary>
    [HttpGet]
    [RequirePermission(DashboardResources.Transactions, PermissionAction.Read)]
    public async Task<IActionResult> List([FromQuery] TransactionFilters filters, CancellationToken cancellationToken) =>
        Ok(await _transactions.SearchSettlementsAsync(CallerId, filters.ToQuery(), cancellationToken));
}

[Route("api/v1/overview")]
public sealed class OverviewController : DashboardControllerBase
{
    private readonly TransactionService _transactions;

    public OverviewController(TransactionService transactions)
    {
        _transactions = transactions;
    }

    /// <summary>Totals for the Overview page.</summary>
    [HttpGet]
    [RequirePermission(DashboardResources.Dashboard, PermissionAction.Read)]
    public async Task<IActionResult> Get([FromQuery] TransactionFilters filters, CancellationToken cancellationToken) =>
        Ok(await _transactions.OverviewAsync(CallerId, filters.ToQuery(), cancellationToken));
}
