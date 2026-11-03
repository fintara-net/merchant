using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Transactions;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;

namespace PermissionApp.WebApi.Controllers;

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
    public async Task<IActionResult> List(
        [FromQuery] string? range,
        [FromQuery] string? status,
        [FromQuery] string? mode,
        [FromQuery] Guid? bank,
        [FromQuery] Guid? merchant,
        [FromQuery] string? searchBy,
        [FromQuery] string? q,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var query = new TransactionQuery(range, status, mode, bank, merchant, searchBy, q, page, pageSize);
        return Ok(await _transactions.SearchAsync(CallerId, query, cancellationToken));
    }
}
