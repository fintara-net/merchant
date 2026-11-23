using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Lending;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;
using PermissionApp.WebApi.RateLimiting;

namespace PermissionApp.WebApi.Controllers;

/// <summary>Digital Lending: needs the "Digital Lending" permission (View to see, Add to run applications)</summary>
[Route("api/v1/lending")]
public sealed class LendingController(
    LendingService lending,
    IValidator<LoanRequest> loanRequestValidator,
    IValidator<LoanConfirmationRequest> confirmationValidator)
    : DashboardControllerBase
{
    [HttpGet("banks")]
    [RequirePermission(DashboardResources.Lending, PermissionAction.Read)]
    public async Task<IActionResult> Banks(CancellationToken cancellationToken)
    {
        return Ok(await lending.BanksAsync(cancellationToken));
    }

    /// <summary>Sends a loan request to LOS, which texts the customer a code</summary>
    [HttpPost("loan-requests")]
    [EnableRateLimiting(RateLimitPolicies.LoanRequest)]
    [RequirePermission(DashboardResources.Lending, PermissionAction.Create)]
    public async Task<IActionResult> RequestLoan(LoanRequest request, CancellationToken cancellationToken)
    {
        request = request with
        {
            BankId = (request.BankId ?? "").Trim(),
            AccountNumber = (request.AccountNumber ?? "").Trim(),
            AccountName = (request.AccountName ?? "").Trim(),
            Mobile = (request.Mobile ?? "").Trim(),
            ProductName = (request.ProductName ?? "").Trim(),
        };
        if (await ValidateAsync(loanRequestValidator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await lending.RequestLoanAsync(CallerId, request, cancellationToken));
    }

    /// <summary>Confirms a loan request with the customer's code; the answer carries the down payment QR</summary>
    [HttpPost("loan-requests/{referenceNumber}/confirmation")]
    [EnableRateLimiting(RateLimitPolicies.LoanConfirmation)]
    [RequirePermission(DashboardResources.Lending, PermissionAction.Create)]
    public async Task<IActionResult> ConfirmLoan(string referenceNumber, LoanConfirmationRequest request, CancellationToken cancellationToken)
    {
        request = request with { Code = (request.Code ?? "").Trim() };
        if (await ValidateAsync(confirmationValidator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await lending.ConfirmLoanAsync(CallerId, referenceNumber.Trim(), request.Code, cancellationToken));
    }
}
