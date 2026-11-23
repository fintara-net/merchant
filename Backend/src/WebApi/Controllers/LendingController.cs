using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Lending;
using PermissionApp.WebApi.Extensions;
using PermissionApp.WebApi.RateLimiting;

namespace PermissionApp.WebApi.Controllers;

/// <summary>Digital Lending: Fintara staff (super-admin) only until lending has a permission of its own</summary>
[Route("api/v1/lending")]
public sealed class LendingController(LendingService lending, IValidator<LoanRequest> loanRequestValidator)
    : DashboardControllerBase
{
    private bool IsSuperAdmin => User.GetRoles().Contains(DashboardRoles.SuperAdmin);

    [HttpGet("banks")]
    public async Task<IActionResult> Banks(CancellationToken cancellationToken)
    {
        if (!IsSuperAdmin) return Forbid();
        return Ok(await lending.BanksAsync(cancellationToken));
    }

    /// <summary>Sends a loan request to LOS, which texts the customer a code</summary>
    [HttpPost("loan-requests")]
    [EnableRateLimiting(RateLimitPolicies.LoanRequest)]
    public async Task<IActionResult> RequestLoan(LoanRequest request, CancellationToken cancellationToken)
    {
        if (!IsSuperAdmin) return Forbid();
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
}
