using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Products;
using PermissionApp.Domain.Enums;
using PermissionApp.WebApi.Authorization;

namespace PermissionApp.WebApi.Controllers;

/// <summary>
/// Product categories: one list shared by every merchant, under the "Categories" permission.
/// Merchant roles start with View only; a category is addressed by its slug.
/// </summary>
[Route("api/v1/product-categories")]
public sealed class ProductCategoriesController(ProductCategoryService categories, IValidator<CategoryRequest> validator)
    : DashboardControllerBase
{
    [HttpGet]
    [RequirePermission(DashboardResources.ProductCategories, PermissionAction.Read)]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await categories.ListAsync(cancellationToken));

    [HttpPost]
    [RequirePermission(DashboardResources.ProductCategories, PermissionAction.Create)]
    public async Task<IActionResult> Create(CategoryRequest request, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(validator, request, cancellationToken) is { } invalid) return invalid;
        var created = await categories.CreateAsync(CallerId, request, cancellationToken);
        return Created($"/api/v1/product-categories/{created.Slug}", created);
    }

    [HttpPut("{slug}")]
    [RequirePermission(DashboardResources.ProductCategories, PermissionAction.Update)]
    public async Task<IActionResult> Update(string slug, CategoryRequest request, CancellationToken cancellationToken)
    {
        if (await ValidateAsync(validator, request, cancellationToken) is { } invalid) return invalid;
        return Ok(await categories.UpdateAsync(CallerId, slug, request, cancellationToken));
    }

    /// <summary>Archives the category; refused while products use it</summary>
    [HttpDelete("{slug}")]
    [RequirePermission(DashboardResources.ProductCategories, PermissionAction.Delete)]
    public async Task<IActionResult> Delete(string slug, CancellationToken cancellationToken)
    {
        await categories.ArchiveAsync(CallerId, slug, cancellationToken);
        return NoContent();
    }
}
