using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Products;

/// <summary>
/// Starts an empty catalog: the three categories on any server, and the sample products only
/// where the demo merchant is set up (UAT). Only ever adds to an empty table; never changes data.
/// </summary>
public sealed class ProductCatalogSeeder(IProductStore store, IOptions<DemoAccountSettings> demo)
{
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

        if (!demo.Value.Merchant.Enabled || (await store.GetProductsAsync(owners: null, cancellationToken)).Count > 0)
        {
            return;
        }

        var categories = (await store.GetCategoriesAsync(includeArchived: false, cancellationToken)).ToDictionary(c => c.Slug);
        foreach (var s in Samples)
        {
            if (categories.TryGetValue(s.Category, out var category))
            {
                await store.AddProductAsync(new Product(null, category.Id, s.Sku, s.Name, s.Brand, s.Mrp, s.Model, s.Specs), cancellationToken);
            }
        }
        await store.SaveChangesAsync(cancellationToken);
    }
}
