using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Organisations;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;

namespace PermissionApp.WebApi.Controllers;

[Route("api/v1/merchants")]
public sealed class MerchantsController : DashboardControllerBase
{
    private readonly OrganisationService _organisations;
    private readonly MerchantOnboardingService _onboarding;
    private readonly IValidator<MerchantCompanyRequest> _companyValidator;

    public MerchantsController(
        OrganisationService organisations,
        MerchantOnboardingService onboarding,
        IValidator<MerchantCompanyRequest> companyValidator)
    {
        _organisations = organisations;
        _onboarding = onboarding;
        _companyValidator = companyValidator;
    }

    [HttpGet]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Read)]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await _organisations.ListMerchantsAsync(CallerId, cancellationToken));

    /// <summary>Switches an onboarded merchant back on.</summary>
    [HttpPost("{id:guid}/activate")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Update)]
    public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken) =>
        Ok(await _organisations.SetMerchantActiveAsync(CallerId, id, active: true, cancellationToken));

    /// <summary>Switches an onboarded merchant off; its users can no longer use it.</summary>
    [HttpPost("{id:guid}/deactivate")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Update)]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken) =>
        Ok(await _organisations.SetMerchantActiveAsync(CallerId, id, active: false, cancellationToken));

    // ── Onboarding: each step is saved when "Save and continue" is clicked ──

    /// <summary>Step 1 (company): creates the merchant as a draft.</summary>
    [HttpPost("onboarding")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Create)]
    public async Task<IActionResult> StartOnboarding(MerchantCompanyRequest request, CancellationToken cancellationToken)
    {
        request = WithCleanCode(request);
        if (await ValidateAsync(_companyValidator, request, cancellationToken) is { } invalid) return invalid;

        var started = await _onboarding.StartAsync(CallerId, request, cancellationToken);
        return Created($"/api/v1/merchants/{started.Id}/onboarding", started);
    }

    [HttpGet("{id:guid}/onboarding")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Read)]
    public async Task<IActionResult> GetOnboarding(Guid id, CancellationToken cancellationToken) =>
        Ok(await _onboarding.GetAsync(CallerId, id, cancellationToken));

    [HttpPut("{id:guid}/onboarding/company")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Update)]
    public async Task<IActionResult> SaveCompany(Guid id, MerchantCompanyRequest request, CancellationToken cancellationToken)
    {
        request = WithCleanCode(request);
        if (await ValidateAsync(_companyValidator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await _onboarding.SaveCompanyAsync(CallerId, id, request, cancellationToken));
    }

    [HttpPut("{id:guid}/onboarding/shareholders")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Update)]
    public async Task<IActionResult> SaveShareholders(
        Guid id, ShareholdersRequest request, [FromServices] IValidator<ShareholdersRequest> validator, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(validator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await _onboarding.SaveShareholdersAsync(CallerId, id, request, cancellationToken));
    }

    [HttpPut("{id:guid}/onboarding/contacts")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Update)]
    public async Task<IActionResult> SaveContacts(
        Guid id, ContactsRequest request, [FromServices] IValidator<ContactsRequest> validator, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(validator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await _onboarding.SaveContactsAsync(CallerId, id, request, cancellationToken));
    }

    [HttpPut("{id:guid}/onboarding/outlets")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Update)]
    public async Task<IActionResult> SaveOutlets(
        Guid id, OutletsRequest request, [FromServices] IValidator<OutletsRequest> validator, CancellationToken cancellationToken)
    {
        // Terminal IDs are matched exactly against transactions, so store them in one form
        request = request with
        {
            Branches = request.Branches?.Select(b => b with
            {
                Outlets = b.Outlets?.Select(o => o with
                {
                    Terminals = o.Terminals?
                        .Select(t => (t ?? "").Trim().ToUpperInvariant())
                        .Where(t => t.Length > 0)
                        .ToList()
                }).ToList()
            }).ToList()
        };
        if (await ValidateAsync(validator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await _onboarding.SaveOutletsAsync(CallerId, id, request, cancellationToken));
    }

    [HttpPut("{id:guid}/onboarding/business")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Update)]
    public async Task<IActionResult> SaveBusiness(
        Guid id, BusinessRequest request, [FromServices] IValidator<BusinessRequest> validator, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(validator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await _onboarding.SaveBusinessAsync(CallerId, id, request, cancellationToken));
    }

    [HttpPut("{id:guid}/onboarding/settlement")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Update)]
    public async Task<IActionResult> SaveSettlement(
        Guid id, SettlementRequest request, [FromServices] IValidator<SettlementRequest> validator, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(validator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await _onboarding.SaveSettlementAsync(CallerId, id, request, cancellationToken));
    }

    /// <summary>
    /// A file picked in an onboarding step: form upload with "kind" (registration, pan-vat or
    /// cheque) and "file" (PDF, JPG or PNG, up to 5 MB). Returns the upload's id, which the step
    /// sends in that document's slot when it's saved.
    /// </summary>
    [HttpPost("{id:guid}/onboarding/files")]
    [RequestSizeLimit(MaxDocumentRequestBytes)]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Update)]
    public async Task<IActionResult> UploadFile(Guid id, [FromForm] string? kind, IFormFile? file, CancellationToken cancellationToken)
    {
        await using var content = file?.OpenReadStream();
        return Ok(await _onboarding.UploadAsync(CallerId, id, kind,
            file is null ? null : new IncomingFile(content!, file.Length, file.FileName), cancellationToken));
    }

    /// <summary>A saved company paper or the company account's cheque copy: registration, pan-vat or cheque (signed in, never public)</summary>
    [HttpGet("{id:guid}/onboarding/documents/{document}")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Read)]
    public Task<IActionResult> Document(Guid id, string document, CancellationToken cancellationToken) =>
        SendDocumentAsync(id, document, outletId: null, cancellationToken);

    /// <summary>An outlet account's cheque copy (signed in, never public)</summary>
    [HttpGet("{id:guid}/onboarding/documents/cheque/{outletId:guid}")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Read)]
    public Task<IActionResult> OutletCheque(Guid id, Guid outletId, CancellationToken cancellationToken) =>
        SendDocumentAsync(id, "cheque", outletId, cancellationToken);

    /// <summary>All steps done: the merchant waits for approval.</summary>
    [HttpPost("{id:guid}/onboarding/submit")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Update)]
    public async Task<IActionResult> SubmitOnboarding(Guid id, CancellationToken cancellationToken) =>
        Ok(await _onboarding.SubmitAsync(CallerId, id, cancellationToken));

    /// <summary>Approves a submitted merchant, making it active so it can have users.</summary>
    [HttpPost("{id:guid}/approve")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Update)]
    public async Task<IActionResult> Approve(Guid id, CancellationToken cancellationToken) =>
        Ok(await _onboarding.ApproveAsync(CallerId, id, cancellationToken));

    /// <summary>The 5 MB file plus room for the form around it</summary>
    private const long MaxDocumentRequestBytes = 5 * 1024 * 1024 + 64 * 1024;

    private async Task<IActionResult> SendDocumentAsync(Guid id, string document, Guid? outletId, CancellationToken cancellationToken)
    {
        var file = await _onboarding.DownloadAsync(CallerId, id, document, outletId, cancellationToken);
        Response.Headers.CacheControl = "private, no-store";
        return File(file.Content, file.ContentType, file.FileName);
    }

    private static MerchantCompanyRequest WithCleanCode(MerchantCompanyRequest request) =>
        request with { MerchantCode = (request.MerchantCode ?? "").Trim().ToUpperInvariant() };
}
