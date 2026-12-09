using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Products;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;

namespace PermissionApp.WebApi.Controllers;

/// <summary>
/// Product brands: one list shared by every merchant, under the "Brands" permission. Merchant roles
/// start with View only; a brand is addressed by its slug.
/// </summary>
[Route("api/v1/brands")]
public sealed class BrandsController(BrandService brands, IValidator<BrandRequest> validator) : DashboardControllerBase
{
    [HttpGet]
    [RequirePermission(DashboardResources.ProductBrands, PermissionAction.Read)]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await brands.ListAsync(cancellationToken));

    [HttpPost]
    [RequirePermission(DashboardResources.ProductBrands, PermissionAction.Create)]
    public async Task<IActionResult> Create(BrandRequest request, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(validator, request, cancellationToken) is { } invalid) return invalid;
        var created = await brands.CreateAsync(CallerId, request, cancellationToken);
        return Created($"/api/v1/brands/{created.Slug}", created);
    }

    [HttpPut("{slug}")]
    [RequirePermission(DashboardResources.ProductBrands, PermissionAction.Update)]
    public async Task<IActionResult> Update(string slug, BrandRequest request, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(validator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await brands.UpdateAsync(CallerId, slug, request, cancellationToken));
    }

    /// <summary>Archives the brand; refused while products use it</summary>
    [HttpDelete("{slug}")]
    [RequirePermission(DashboardResources.ProductBrands, PermissionAction.Delete)]
    public async Task<IActionResult> Delete(string slug, CancellationToken cancellationToken)
    {
        await brands.ArchiveAsync(CallerId, slug, cancellationToken);
        return NoContent();
    }
}
