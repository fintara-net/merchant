using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Products;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;

namespace PermissionApp.WebApi.Controllers;

/// <summary>
/// Products: needs the "Products" permission. Merchants see global products and their own, and
/// change only their own (ProductService checks which).
/// </summary>
[Route("api/v1/products")]
public sealed class ProductsController(ProductService products, IValidator<ProductRequest> validator) : DashboardControllerBase
{
    /// <summary>The categories and the products the caller can see</summary>
    [HttpGet("catalog")]
    [RequirePermission(DashboardResources.Products, PermissionAction.Read)]
    public async Task<IActionResult> Catalog(CancellationToken cancellationToken) =>
        Ok(await products.CatalogAsync(CallerId, cancellationToken));

    [HttpPost]
    [RequirePermission(DashboardResources.Products, PermissionAction.Create)]
    public async Task<IActionResult> Create(ProductRequest request, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(validator, request, cancellationToken) is { } invalid) return invalid;
        var created = await products.CreateAsync(CallerId, request, cancellationToken);
        return Created($"/api/v1/products/{created.Id}", created);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(DashboardResources.Products, PermissionAction.Update)]
    public async Task<IActionResult> Update(Guid id, ProductRequest request, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(validator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await products.UpdateAsync(CallerId, id, request, cancellationToken));
    }

    [HttpPost("{id:guid}/activate")]
    [RequirePermission(DashboardResources.Products, PermissionAction.Update)]
    public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken) =>
        Ok(await products.SetActiveAsync(CallerId, id, active: true, cancellationToken));

    [HttpPost("{id:guid}/deactivate")]
    [RequirePermission(DashboardResources.Products, PermissionAction.Update)]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken) =>
        Ok(await products.SetActiveAsync(CallerId, id, active: false, cancellationToken));

    /// <summary>Archives the product: hidden everywhere but kept</summary>
    [HttpDelete("{id:guid}")]
    [RequirePermission(DashboardResources.Products, PermissionAction.Delete)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await products.ArchiveAsync(CallerId, id, cancellationToken);
        return NoContent();
    }

    /// <summary>The product's photo, as a form upload named "file" (JPG, PNG or WebP, up to 1 MB)</summary>
    [HttpPut("{id:guid}/image")]
    [RequestSizeLimit(ProductService.MaxImageBytes + 64 * 1024)]
    [RequirePermission(DashboardResources.Products, PermissionAction.Update)]
    public async Task<IActionResult> SetImage(Guid id, IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null) return BadRequest(new { message = "Some fields are not valid.", errors = new { imageUrl = "Choose an image." } });
        await using var content = file.OpenReadStream();
        return Ok(await products.SetImageAsync(CallerId, id, content, file.Length, cancellationToken));
    }

    [HttpDelete("{id:guid}/image")]
    [RequirePermission(DashboardResources.Products, PermissionAction.Update)]
    public async Task<IActionResult> RemoveImage(Guid id, CancellationToken cancellationToken) =>
        Ok(await products.RemoveImageAsync(CallerId, id, cancellationToken));
}
