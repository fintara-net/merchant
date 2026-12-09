using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Lending;
using PermissionApp.Application.Features.Lending.Applications;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;
using PermissionApp.WebApi.RateLimiting;

namespace PermissionApp.WebApi.Controllers;

/// <summary>Digital Lending: needs the "Digital Lending" permission (View to see, Add to run applications)</summary>
[Route("api/v1/lending")]
public sealed class LendingController(
    LendingService lending,
    LoanApplicationService applications,
    IValidator<NewLoanApplicationRequest> newApplicationValidator,
    IValidator<VerifyOtpRequest> otpValidator,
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

    // ── Applications: saved here; the Plus Gateway's steps are simulated for now ──

    /// <summary>Starts an application; the customer is sent a code (a dummy, shown on screen)</summary>
    [HttpPost("applications")]
    [RequirePermission(DashboardResources.Lending, PermissionAction.Create)]
    public async Task<IActionResult> CreateApplication(NewLoanApplicationRequest request, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(newApplicationValidator, request, cancellationToken) is { } invalid) return invalid;
        var created = await applications.CreateAsync(CallerId, request, cancellationToken);
        return Created($"/api/v1/lending/applications/{created.Id}", created);
    }

    /// <summary>Applications in progress or approved, with filters and paging</summary>
    [HttpGet("applications")]
    [RequirePermission(DashboardResources.Lending, PermissionAction.Read)]
    public async Task<IActionResult> ListApplications([FromQuery] LoanListQuery query, CancellationToken cancellationToken) =>
        Ok(await applications.ListAsync(CallerId, query, cancellationToken));

    /// <summary>Today's figures, loans still to settle, the latest applications and EMI sales by period</summary>
    [HttpGet("applications/summary")]
    [RequirePermission(DashboardResources.Lending, PermissionAction.Read)]
    public async Task<IActionResult> Summary([FromQuery] LoanPlaceQuery place, CancellationToken cancellationToken) =>
        Ok(await applications.SummaryAsync(CallerId, place, cancellationToken));

    /// <summary>Booked loans in a period, with what the bank pays the store (read from the applications)</summary>
    [HttpGet("applications/settlements")]
    [RequirePermission(DashboardResources.Lending, PermissionAction.Read)]
    public async Task<IActionResult> Settlements([FromQuery] LoanSettlementQuery query, CancellationToken cancellationToken) =>
        Ok(await applications.SettlementsAsync(CallerId, query, cancellationToken));

    [HttpGet("applications/{id:guid}")]
    [RequirePermission(DashboardResources.Lending, PermissionAction.Read)]
    public async Task<IActionResult> GetApplication(Guid id, CancellationToken cancellationToken) =>
        Ok(await applications.GetAsync(CallerId, id, cancellationToken));

    /// <summary>The customer's code (any 6 digits while simulated); the bank answers shortly after</summary>
    [HttpPost("applications/{id:guid}/otp/verify")]
    [RequirePermission(DashboardResources.Lending, PermissionAction.Create)]
    public async Task<IActionResult> VerifyOtp(Guid id, VerifyOtpRequest request, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(otpValidator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await applications.VerifyOtpAsync(CallerId, id, request, cancellationToken));
    }

    /// <summary>Takes a partial approval's lower loan; the down payment grows by the difference</summary>
    [HttpPost("applications/{id:guid}/revised-offer/accept")]
    [RequirePermission(DashboardResources.Lending, PermissionAction.Create)]
    public async Task<IActionResult> AcceptRevisedOffer(Guid id, CancellationToken cancellationToken) =>
        Ok(await applications.AcceptRevisedOfferAsync(CallerId, id, cancellationToken));

    /// <summary>How the down payment is paid, with the IMEI or serial number (or the agreement to go without)</summary>
    [HttpPost("applications/{id:guid}/down-payment")]
    [RequirePermission(DashboardResources.Lending, PermissionAction.Create)]
    public async Task<IActionResult> ChooseDownPayment(Guid id, DownPaymentRequest request, CancellationToken cancellationToken) =>
        Ok(await applications.ChooseDownPaymentAsync(CallerId, id, request, cancellationToken));

    /// <summary>The dummy payment: pays the QR, or with a receipt confirms the cash; then the loan is booked</summary>
    [HttpPost("applications/{id:guid}/complete")]
    [RequirePermission(DashboardResources.Lending, PermissionAction.Create)]
    public async Task<IActionResult> CompletePayment(Guid id, CompletePaymentRequest request, CancellationToken cancellationToken) =>
        Ok(await applications.CompletePaymentAsync(CallerId, id, request, cancellationToken));

    /// <summary>Closes the application (it is kept)</summary>
    [HttpPost("applications/{id:guid}/cancel")]
    [RequirePermission(DashboardResources.Lending, PermissionAction.Create)]
    public async Task<IActionResult> Cancel(Guid id, CancelLoanRequest request, CancellationToken cancellationToken) =>
        Ok(await applications.CancelAsync(CallerId, id, request, cancellationToken));

    /// <summary>
    /// Settles a booked loan: form upload with "doi" (the signed Delivery Order Invoice) and
    /// "bill" (the VAT bill), each a PDF, JPG or PNG up to 5 MB
    /// </summary>
    [HttpPost("applications/{id:guid}/settle")]
    [RequestSizeLimit(2 * LoanRules.MaxDocumentBytes + 64 * 1024)]
    [RequirePermission(DashboardResources.Lending, PermissionAction.Create)]
    public async Task<IActionResult> Settle(Guid id, IFormFile? doi, IFormFile? bill, CancellationToken cancellationToken)
    {
        await using var doiContent = doi?.OpenReadStream();
        await using var billContent = bill?.OpenReadStream();
        return Ok(await applications.SettleAsync(CallerId, id,
            doi is null ? null : new LoanDocumentUpload(doiContent!, doi.Length, doi.FileName),
            bill is null ? null : new LoanDocumentUpload(billContent!, bill.Length, bill.FileName),
            cancellationToken));
    }

    /// <summary>A settled loan's document, "doi" or "vat-bill" (signed in, never public)</summary>
    [HttpGet("applications/{id:guid}/documents/{kind}")]
    [RequirePermission(DashboardResources.Lending, PermissionAction.Read)]
    public async Task<IActionResult> Document(Guid id, string kind, CancellationToken cancellationToken)
    {
        var file = await applications.DocumentAsync(CallerId, id, kind, cancellationToken);
        Response.Headers.CacheControl = "private, no-store";
        return File(file.Content, file.ContentType, file.FileName);
    }
}
