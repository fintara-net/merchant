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
    private readonly IValidator<MerchantRequest> _validator;

    public MerchantsController(OrganisationService organisations, IValidator<MerchantRequest> validator)
    {
        _organisations = organisations;
        _validator = validator;
    }

    [HttpGet]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Read)]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await _organisations.ListMerchantsAsync(cancellationToken));

    /// <summary>Adds the merchant only. Its users are added on the Users page.</summary>
    [HttpPost]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Create)]
    public async Task<IActionResult> Create(MerchantRequest request, CancellationToken cancellationToken)
    {
        request = request with { MerchantCode = (request.MerchantCode ?? "").Trim().ToUpperInvariant() };
        if (await ValidateAsync(_validator, request, cancellationToken) is { } invalid) return invalid;
        var created = await _organisations.CreateMerchantAsync(CallerId, request, cancellationToken);
        return Created($"/api/v1/merchants/{created.Id}", created);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(DashboardResources.Merchants, PermissionAction.Update)]
    public async Task<IActionResult> Update(Guid id, MerchantRequest request, CancellationToken cancellationToken)
    {
        request = request with { MerchantCode = (request.MerchantCode ?? "").Trim().ToUpperInvariant() };
        if (await ValidateAsync(_validator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await _organisations.UpdateMerchantAsync(CallerId, id, request, cancellationToken));
    }
}
