using Microsoft.Extensions.Options;
using PermissionApp.Application.Common.Storage;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Lending.Applications;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Products;

/// <summary>
/// Starts an empty catalog: the three categories and the sample brands on any server. Where the
/// demo merchant is set up (dev, UAT) it also adds the sample products to an empty table, the two
/// demo products that decide the demo bank's answer (<see cref="DemoProducts"/>), and each sample
/// product's picture, saved through storage once. Never changes anything else.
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

    private static readonly (string Sku, string Name, string Brand, string Category, decimal Mrp, string Model, string[] Specs)[] Samples =
    [
        ("SM-A56", "Samsung Galaxy A56 (8/256)", "Samsung", "mobiles", 69_999, "SM-A566E",
            ["6.7\" Super AMOLED, 120Hz", "Exynos 1580", "50MP OIS triple camera", "5,000 mAh, 45W charging", "IP67"]),
        ("IP-16", "Apple iPhone 16 (128 GB)", "Apple", "mobiles", 187_499, "A3287",
            ["6.1\" Super Retina XDR", "A18 chip", "48MP Fusion camera", "Camera Control", "USB-C"]),
        ("RM-N14", "Redmi Note 14 Pro (8/256)", "Xiaomi", "mobiles", 44_999, "24115RA8EG",
            ["6.67\" 1.5K AMOLED, 120Hz", "Dimensity 7300-Ultra", "200MP OIS camera", "5,110 mAh, 45W charging", "IP68"]),
        ("LG-55UHD", "LG 55\" UHD Smart TV", "LG", "tv", 112_499, "55UA8450PSA",
            ["4K UHD", "webOS 25", "α7 AI Processor Gen8", "HDR10 Pro", "AI Magic Remote"]),
        ("SM-43FHD", "Samsung 43\" Full HD Smart TV", "Samsung", "tv", 52_999, "UA43F5500FUXXL",
            ["Full HD (1920 × 1080)", "Smart TV", "HDR"]),
        ("WP-265", "Whirlpool 265 L Refrigerator", "Whirlpool", "appliances", 78_124, "IF INV CNV 278",
            ["265 litres", "Double door", "Inverter compressor"]),
        ("DK-15AC", "Daikin 1.5 Ton Inverter AC", "Daikin", "appliances", 118_749, "FTKL50UV16",
            ["1.5 Ton", "Inverter", "Copper condenser", "PM 2.5 filter"]),
        ("LG-8WM", "LG 8 kg Front Load Washer", "LG", "appliances", 89_999, "FHM1408BDL",
            ["8 kg", "Fully automatic", "Front load", "Steam wash"])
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

        var categories = (await store.GetCategoriesAsync(includeArchived: false, cancellationToken)).ToDictionary(c => c.Slug);
        if ((await store.GetProductsAsync(owners: null, cancellationToken)).Count == 0)
        {
            foreach (var s in Samples)
            {
                if (categories.TryGetValue(s.Category, out var category))
                {
                    await store.AddProductAsync(new Product(null, category.Id, s.Sku, s.Name, s.Brand, s.Mrp, s.Model, s.Specs), cancellationToken);
                }
            }
            await store.SaveChangesAsync(cancellationToken);
        }

        // The demo products, by SKU: also on a demo server that already has products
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
    /// Gives each sample product its picture (embedded in this assembly, under SampleImages) through
    /// storage, so it's served like an uploaded one. Once per product: a picture someone removed or
    /// replaced is left as it is.
    /// </summary>
    private async Task SeedImagesAsync(CancellationToken cancellationToken)
    {
        foreach (var sku in Samples.Select(s => s.Sku).Concat(Demos.Select(d => d.Sku)))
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
