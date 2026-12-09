using PermissionApp.Application.Common;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Products;

/// <summary>
/// Global brands, managed like categories: one list shared by every merchant, changed with the
/// Brands permission (merchant roles start with View only). Products keep the brand's name, so a
/// rename reaches every product of the brand; delete archives, and is refused while products use it.
/// </summary>
public sealed class BrandService(IProductStore store, IAuditLog audit)
{
    /// <summary>The brands in use, by name.</summary>
    public async Task<IReadOnlyList<BrandResponse>> ListAsync(CancellationToken cancellationToken) =>
        (await store.GetBrandsAsync(includeArchived: false, cancellationToken)).OrderBy(b => b.Name).Select(ToResponse).ToList();

    public async Task<BrandResponse> CreateAsync(Guid actorId, BrandRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        await CheckNameAsync(name, exceptId: null, cancellationToken);

        var brand = new Brand(await SlugForAsync(name, cancellationToken), name);
        await store.AddBrandAsync(brand, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(actorId, "brand.created", "Brand", brand.Id, new { brand.Slug, brand.Name }, cancellationToken);
        return ToResponse(brand);
    }

    public async Task<BrandResponse> UpdateAsync(Guid actorId, string slug, BrandRequest request, CancellationToken cancellationToken)
    {
        var brand = await GetAsync(slug, cancellationToken);
        var name = request.Name.Trim();
        await CheckNameAsync(name, brand.Id, cancellationToken);

        var oldName = brand.Name;
        if (name != oldName)
        {
            foreach (var product in await store.GetProductsOfBrandAsync(oldName, cancellationToken))
            {
                product.RenameBrand(name);
            }
            brand.Rename(name);
        }
        await store.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(actorId, "brand.updated", "Brand", brand.Id, new { brand.Slug, brand.Name, OldName = oldName }, cancellationToken);
        return ToResponse(brand);
    }

    /// <summary>Our delete: refused while products use the brand, then hidden but kept.</summary>
    public async Task ArchiveAsync(Guid actorId, string slug, CancellationToken cancellationToken)
    {
        var brand = await GetAsync(slug, cancellationToken);
        if (await store.BrandHasProductsAsync(brand.Name, cancellationToken))
        {
            throw new ConflictException("This brand has products, so it can’t be deleted. Change or delete its products first.");
        }

        brand.Archive();
        await store.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(actorId, "brand.archived", "Brand", brand.Id, new { brand.Slug, brand.Name }, cancellationToken);
    }

    public static BrandResponse ToResponse(Brand b) => new(b.Slug, b.Name);

    private async Task<string> SlugForAsync(string name, CancellationToken cancellationToken)
    {
        var baseSlug = ProductCategoryService.BaseSlug(name);
        if (baseSlug == "category") baseSlug = "brand";
        var slug = baseSlug;
        for (var n = 2; await store.IsBrandSlugTakenAsync(slug, cancellationToken); n++)
        {
            slug = $"{baseSlug}-{n}";
        }
        return slug;
    }

    private async Task CheckNameAsync(string name, Guid? exceptId, CancellationToken cancellationToken)
    {
        if (await store.IsBrandNameTakenAsync(name, exceptId, cancellationToken))
        {
            throw new ConflictException(new Dictionary<string, string> { ["name"] = "A brand with this name already exists." });
        }
    }

    private async Task<Brand> GetAsync(string slug, CancellationToken cancellationToken) =>
        await store.GetBrandAsync(slug, cancellationToken) ?? throw new NotFoundException("This brand doesn’t exist.");
}
