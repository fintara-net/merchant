using PermissionApp.Application.Common;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Products;

/// <summary>
/// Global categories, managed by Fintara (the Categories permission can't be given to merchant
/// roles). The slug is made from the name once and never changes; delete archives.
/// </summary>
public sealed class ProductCategoryService(IProductStore store, IAuditLog audit)
{
    /// <summary>The categories in use, by name.</summary>
    public async Task<IReadOnlyList<CategoryResponse>> ListAsync(CancellationToken cancellationToken) =>
        (await store.GetCategoriesAsync(includeArchived: false, cancellationToken)).OrderBy(c => c.Name).Select(ToResponse).ToList();

    public async Task<CategoryResponse> CreateAsync(Guid actorId, CategoryRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        await CheckNameAsync(name, exceptId: null, cancellationToken);

        var category = new ProductCategory(await SlugForAsync(name, cancellationToken), name, request.NeedsImei!.Value);
        await store.AddCategoryAsync(category, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(actorId, "product_category.created", "ProductCategory", category.Id,
            new { category.Slug, category.Name, category.NeedsImei }, cancellationToken);
        return ToResponse(category);
    }

    public async Task<CategoryResponse> UpdateAsync(Guid actorId, string slug, CategoryRequest request, CancellationToken cancellationToken)
    {
        var category = await GetAsync(slug, cancellationToken);
        var name = request.Name.Trim();
        await CheckNameAsync(name, category.Id, cancellationToken);

        category.Update(name, request.NeedsImei!.Value);
        await store.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(actorId, "product_category.updated", "ProductCategory", category.Id,
            new { category.Slug, category.Name, category.NeedsImei }, cancellationToken);
        return ToResponse(category);
    }

    /// <summary>Our delete: refused while products use the category, then hidden but kept.</summary>
    public async Task ArchiveAsync(Guid actorId, string slug, CancellationToken cancellationToken)
    {
        var category = await GetAsync(slug, cancellationToken);
        if (await store.CategoryHasProductsAsync(category.Id, cancellationToken))
        {
            throw new ConflictException("This category has products, so it can’t be deleted. Move or delete its products first.");
        }

        category.Archive();
        await store.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(actorId, "product_category.archived", "ProductCategory", category.Id,
            new { category.Slug, category.Name }, cancellationToken);
    }

    public static CategoryResponse ToResponse(ProductCategory c) => new(c.Slug, c.Name, c.NeedsImei);

    /// <summary>"Home Appliances" → "home-appliances"; "-2", "-3"… when taken</summary>
    public static string BaseSlug(string name)
    {
        var slug = System.Text.RegularExpressions.Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        if (slug.Length > 50) slug = slug[..50].TrimEnd('-');
        return slug.Length > 0 ? slug : "category";
    }

    private async Task<string> SlugForAsync(string name, CancellationToken cancellationToken)
    {
        var baseSlug = BaseSlug(name);
        var slug = baseSlug;
        for (var n = 2; await store.IsSlugTakenAsync(slug, cancellationToken); n++)
        {
            slug = $"{baseSlug}-{n}";
        }
        return slug;
    }

    private async Task CheckNameAsync(string name, Guid? exceptId, CancellationToken cancellationToken)
    {
        if (await store.IsCategoryNameTakenAsync(name, exceptId, cancellationToken))
        {
            throw new ConflictException(new Dictionary<string, string> { ["name"] = "A category with this name already exists." });
        }
    }

    private async Task<ProductCategory> GetAsync(string slug, CancellationToken cancellationToken) =>
        await store.GetCategoryAsync(slug, cancellationToken) ?? throw new NotFoundException("This category doesn’t exist.");
}
