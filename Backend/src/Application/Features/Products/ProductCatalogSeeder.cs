using Microsoft.Extensions.Options;
using PermissionApp.Application.Common.Storage;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Lending.Applications;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Products;

/// <summary>
/// Starts an empty catalog: the three categories and the sample brands on any server. Where the
/// demo merchant is set up (dev, UAT) it also adds the two demo products that decide the demo
/// bank's answer (<see cref="DemoProducts"/>) and their pictures, saved through storage once.
/// Every other product is added by people. Never changes anything else.
/// </summary>
public sealed class ProductCatalogSeeder(IProductStore store, IFileStorage files, IOptions<DemoAccountSettings> demo)
{
    /// <summary>The brand of the demo products, only on demo servers.</summary>
    public const string DemoBrand = "Demo";

    private static readonly string[] Brands = ["Apple", "Daikin", "LG", "Samsung", "Whirlpool", "Xiaomi"];

    private static readonly (string Sku, string Name, string Category, decimal Mrp, string[] Specs)[] Demos =
    [
        (DemoProducts.FailedSku, "Demo Product - Failed", "appliances", 100_000, ["The demo bank always rejects it"]),
        (DemoProducts.PartialSku, "Demo Product - Partial", "appliances", 100_000, ["The demo bank always approves half the loan"])
    ];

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

        if (!demo.Value.Merchant.Enabled)
        {
            return;
        }

        // The demo products, by SKU: also on a demo server that already has products
        var categories = (await store.GetCategoriesAsync(includeArchived: false, cancellationToken)).ToDictionary(c => c.Slug);
        if (await store.FindBrandByNameAsync(DemoBrand, cancellationToken) is null
            && !await store.IsBrandSlugTakenAsync(ProductCategoryService.BaseSlug(DemoBrand), cancellationToken))
        {
            await store.AddBrandAsync(new Brand(ProductCategoryService.BaseSlug(DemoBrand), DemoBrand), cancellationToken);
        }
        foreach (var d in Demos)
        {
            if (await store.GetProductBySkuAsync(d.Sku, cancellationToken) is null && categories.TryGetValue(d.Category, out var category))
            {
                await store.AddProductAsync(new Product(null, category.Id, d.Sku, d.Name, DemoBrand, d.Mrp, null, d.Specs), cancellationToken);
            }
        }
        await store.SaveChangesAsync(cancellationToken);

        await SeedImagesAsync(cancellationToken);
    }

    /// <summary>
    /// Gives each demo product its picture (embedded in this assembly, under SampleImages) through
    /// storage, so it's served like an uploaded one. Once per product: a picture someone removed or
    /// replaced is left as it is.
    /// </summary>
    private async Task SeedImagesAsync(CancellationToken cancellationToken)
    {
        foreach (var sku in Demos.Select(d => d.Sku))
        {
            var product = await store.GetProductBySkuAsync(sku, cancellationToken);
            if (product is null || !product.IsGlobal || product.SampleImageApplied) continue;
            if (product.ImageKey is not null)
            {
                // Someone already chose a picture: keep it, and never seed one later
                product.SkipSampleImage();
                continue;
            }

            await using var image = typeof(ProductCatalogSeeder).Assembly.GetManifestResourceStream($"SampleImages.{sku}.png");
            if (image is null) continue;
            var key = StorageKeys.ProductImage(product.Id, "png");
            await files.SaveAsync(key, image, "image/png", cancellationToken);
            product.ApplySampleImage(key);
        }
        await store.SaveChangesAsync(cancellationToken);
    }
}
