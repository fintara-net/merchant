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
    private readonly IValidator<CreateMerchantRequest> _createValidator;
    private readonly IValidator<MerchantRequest> _updateValidator;

    public MerchantsController(
        OrganisationService organisations,
        IValidator<CreateMerchantRequest> createValidator,
        IValidator<MerchantRequest> updateValidator)
    {
        _organisations = organisations;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
    }

    [HttpGet]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Read)]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await _organisations.ListMerchantsAsync(cancellationToken));

    /// <summary>Creates the merchant and its first login. Also needs permission to create users.</summary>
    [HttpPost]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Create)]
    [RequirePermission(DashboardResources.Users, PermissionAction.Create)]
    public async Task<IActionResult> Create(CreateMerchantRequest request, CancellationToken cancellationToken)
    {
        request = request with { MerchantCode = (request.MerchantCode ?? "").Trim().ToUpperInvariant() };
        if (await ValidateAsync(_createValidator, request, cancellationToken) is { } invalid) return invalid;
        var created = await _organisations.CreateMerchantAsync(CallerId, request, cancellationToken);
        return Created($"/api/v1/merchants/{created.Merchant.Id}", created);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Update)]
    public async Task<IActionResult> Update(Guid id, MerchantRequest request, CancellationToken cancellationToken)
    {
        request = request with { MerchantCode = (request.MerchantCode ?? "").Trim().ToUpperInvariant() };
        if (await ValidateAsync(_updateValidator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await _organisations.UpdateMerchantAsync(CallerId, id, request, cancellationToken));
    }
}
