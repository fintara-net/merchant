using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Products;

/// <summary>Starts an empty catalog: the three categories and the sample brands. Never changes anything else.</summary>
public sealed class ProductCatalogSeeder(IProductStore store)
{
    private static readonly string[] Brands = ["Apple", "Daikin", "LG", "Samsung", "Whirlpool", "Xiaomi"];

    private static readonly (string Slug, string Name, bool NeedsImei)[] Categories =
    [
        ("mobiles", "Mobile phones", true),
        ("tv", "Televisions", false),
        ("appliances", "Home appliances", false)
    ];

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        if ((await store.GetCategoriesAsync(includeArchived: true, cancellationToken)).Count == 0)
        {
            foreach (var (slug, name, needsImei) in Categories)
            {
                await store.AddCategoryAsync(new ProductCategory(slug, name, needsImei), cancellationToken);
            }
            await store.SaveChangesAsync(cancellationToken);
        }

        if ((await store.GetBrandsAsync(includeArchived: true, cancellationToken)).Count == 0)
        {
            foreach (var name in Brands)
            {
                await store.AddBrandAsync(new Brand(ProductCategoryService.BaseSlug(name), name), cancellationToken);
            }
            await store.SaveChangesAsync(cancellationToken);
        }
    }
}
