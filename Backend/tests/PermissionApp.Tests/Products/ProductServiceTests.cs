using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common;
using PermissionApp.Application.Common.Storage;
using PermissionApp.Application.Features.Authentication;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Products;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Infrastructure.Storage;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Products;

public sealed class ProductServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly MemoryFileStorage _files = new();
    private readonly ProductService _products;
    private readonly ProductCategoryService _categories;
    private readonly BrandService _brands;
    private readonly Tenant _kingsway;
    private readonly Tenant _himal;
    private readonly User _fintara;
    private readonly User _kingswayUser;
    private readonly User _himalUser;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public ProductServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();

        var store = new EfProductStore(_db);
        _products = new ProductService(store, new EfUserRepository(_db), _files, new EfAuditLog(_db), NullLogger<ProductService>.Instance);
        _categories = new ProductCategoryService(store, new EfAuditLog(_db));
        _brands = new BrandService(store, new EfAuditLog(_db));

        _kingsway = Tenant.CreateMerchant("Kingsway Mobiles", "MER-001", "123456789", "9800000000", "owner@kingsway.test");
        _himal = Tenant.CreateMerchant("Himal Traders", "MER-002", "987654321", "9800000001", "owner@himal.test");
        _db.Tenants.AddRange(_kingsway, _himal);
        _fintara = NewUser("root", UserType.SuperAdmin, null);
        _kingswayUser = NewUser("kingsway", UserType.Merchant, _kingsway.Id);
        _himalUser = NewUser("himal", UserType.Merchant, _himal.Id);
        _db.Users.AddRange(_fintara, _kingswayUser, _himalUser);
        _db.SaveChanges();

        Seeder(demo: false).SeedAsync().GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private ProductCatalogSeeder Seeder(bool demo) => new(new EfProductStore(_db), _files,
        Options.Create(demo ? new DemoAccountSettings { Merchant = new() { Password = "a-demo-password" } } : new DemoAccountSettings()));

    private static User NewUser(string username, UserType type, Guid? organisationId) =>
        new(username, $"{username}@example.test", "hash", "Test", "User", "9800000009", type, organisationId);

    private static ProductRequest Phone(string name = "Apple iPhone 16 (128 GB)", long mrpPaisa = 187_499_00) =>
        new($" {name} ", " Apple ", "mobiles", mrpPaisa, " A3287 ", [" 6.1\" display ", " ", "A18 chip"]);

    // ── Catalog and ownership ──────────────────────────────────

    [Fact]
    public async Task An_empty_catalog_starts_with_the_three_categories_and_no_samples_off_uat()
    {
        var catalog = await _products.CatalogAsync(_fintara.Id, Token);

        Assert.Equal(["appliances", "mobiles", "tv"], catalog.Categories.Select(c => c.Slug).Order());
        Assert.True(catalog.Categories.Single(c => c.Slug == "mobiles").NeedsImei);
        Assert.Empty(catalog.Products);
    }

    [Fact]
    public async Task Fintara_adds_global_products_and_a_merchant_adds_its_own()
    {
        var global = await _products.CreateAsync(_fintara.Id, Phone(), Token);
        var own = await _products.CreateAsync(_kingswayUser.Id, Phone("Kingsway bundle"), Token);

        Assert.Null(global.OwnerMerchantId);
        Assert.Equal(_kingsway.Id, own.OwnerMerchantId);
        Assert.Equal(("Apple iPhone 16 (128 GB)", "Apple", "A3287", 187_499_00L), (global.Name, global.Brand, global.Model, global.MrpPaisa));
        Assert.Equal(["6.1\" display", "A18 chip"], global.Specs);
        Assert.Equal(("mobiles", "Mobile phones", true), (global.CategorySlug, global.CategoryName, global.Active));
        Assert.StartsWith("P-", global.Sku);
    }

    [Fact]
    public async Task A_merchant_sees_global_products_and_its_own_but_not_another_merchants()
    {
        var global = await _products.CreateAsync(_fintara.Id, Phone(), Token);
        var kingsway = await _products.CreateAsync(_kingswayUser.Id, Phone("Kingsway bundle"), Token);
        var himal = await _products.CreateAsync(_himalUser.Id, Phone("Himal bundle"), Token);

        var seen = (await _products.CatalogAsync(_kingswayUser.Id, Token)).Products.Select(p => p.Id);
        var everything = (await _products.CatalogAsync(_fintara.Id, Token)).Products.Select(p => p.Id);

        Assert.Equal(new[] { global.Id, kingsway.Id }.Order(), seen.Order());
        Assert.Equal(new[] { global.Id, kingsway.Id, himal.Id }.Order(), everything.Order());
    }

    [Fact]
    public async Task A_merchant_changes_only_its_own_products()
    {
        var global = await _products.CreateAsync(_fintara.Id, Phone(), Token);
        var himal = await _products.CreateAsync(_himalUser.Id, Phone("Himal bundle"), Token);
        var own = await _products.CreateAsync(_kingswayUser.Id, Phone("Kingsway bundle"), Token);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => _products.SetActiveAsync(_kingswayUser.Id, global.Id, false, Token));
        await Assert.ThrowsAsync<NotFoundException>(() => _products.SetActiveAsync(_kingswayUser.Id, himal.Id, false, Token));
        Assert.False((await _products.SetActiveAsync(_kingswayUser.Id, own.Id, false, Token)).Active);

        // Fintara can change any product
        Assert.False((await _products.SetActiveAsync(_fintara.Id, himal.Id, false, Token)).Active);
    }

    [Fact]
    public async Task Names_are_unique_per_owner_ignoring_case()
    {
        await _products.CreateAsync(_fintara.Id, Phone(), Token);

        var clash = await Assert.ThrowsAsync<ConflictException>(() =>
            _products.CreateAsync(_fintara.Id, Phone("APPLE IPHONE 16 (128 GB)"), Token));
        Assert.Contains("name", clash.FieldErrors.Keys);

        // A merchant's own product may share a global product's name
        await _products.CreateAsync(_kingswayUser.Id, Phone(), Token);
    }

    [Fact]
    public async Task Only_phones_can_have_device_lock_and_an_edit_without_it_keeps_it()
    {
        var phone = await _products.CreateAsync(_kingswayUser.Id, Phone() with { DeviceLockEnabled = true }, Token);
        var tv = await _products.CreateAsync(_fintara.Id,
            Phone("LG TV") with { CategorySlug = "tv", DeviceLockEnabled = true }, Token);

        var renamed = await _products.UpdateAsync(_kingswayUser.Id, phone.Id, Phone("iPhone 16 bundle"), Token);
        var movedToTv = await _products.UpdateAsync(_kingswayUser.Id, phone.Id,
            Phone("iPhone 16 bundle") with { CategorySlug = "tv" }, Token);

        Assert.True(phone.DeviceLockEnabled);
        Assert.False(tv.DeviceLockEnabled);
        Assert.True(renamed.DeviceLockEnabled);
        Assert.False(movedToTv.DeviceLockEnabled);
    }

    [Fact]
    public async Task An_unknown_category_is_a_field_error()
    {
        var error = await Assert.ThrowsAsync<ConflictException>(() =>
            _products.CreateAsync(_fintara.Id, Phone() with { CategorySlug = "laptops" }, Token));

        Assert.Contains("categorySlug", error.FieldErrors.Keys);
    }

    [Fact]
    public async Task Deleting_archives_the_product_and_frees_its_name()
    {
        var product = await _products.CreateAsync(_fintara.Id, Phone(), Token);

        await _products.ArchiveAsync(_fintara.Id, product.Id, Token);

        Assert.Empty((await _products.CatalogAsync(_fintara.Id, Token)).Products);
        var kept = await _db.Products.AsNoTracking().SingleAsync(p => p.Id == product.Id, Token);
        Assert.True(kept.IsArchived);
        Assert.False(kept.IsActive);
        await _products.CreateAsync(_fintara.Id, Phone(), Token);
    }

    [Theory]
    [InlineData(0L, false)]
    [InlineData(150L, false)]
    [InlineData(100L, true)]
    [InlineData(187_499_00L, true)]
    public void The_mrp_must_be_whole_rupees(long mrpPaisa, bool valid)
    {
        Assert.Equal(valid, new ProductRequestValidator().Validate(Phone(mrpPaisa: mrpPaisa)).IsValid);
    }

    // ── Images ─────────────────────────────────────────────────

    private static readonly byte[] Webp = [.. "RIFF"u8, 0x10, 0, 0, 0, .. "WEBPVP8 "u8, 1, 2, 3, 4];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    private Task<ProductResponse> UploadAsync(Guid actor, Guid id, byte[] bytes) =>
        _products.SetImageAsync(actor, id, new MemoryStream(bytes), bytes.Length, Token);

    [Fact]
    public async Task An_image_is_kept_by_key_and_replacing_it_removes_the_old_file()
    {
        var product = await _products.CreateAsync(_fintara.Id, Phone(), Token);

        var first = await UploadAsync(_fintara.Id, product.Id, Webp);
        var firstKey = _files.Keys.Single();
        Assert.Matches($"^products/{product.Id:N}/[0-9a-f]{{32}}\\.webp$", firstKey);
        Assert.Equal($"https://cdn.test/{firstKey}", first.ImageUrl);
        Assert.Equal(firstKey, (await _db.Products.AsNoTracking().SingleAsync(p => p.Id == product.Id, Token)).ImageKey);

        await UploadAsync(_fintara.Id, product.Id, Png);
        Assert.EndsWith(".png", _files.Keys.Single());

        var removed = await _products.RemoveImageAsync(_fintara.Id, product.Id, Token);
        Assert.Null(removed.ImageUrl);
        Assert.Empty(_files.Keys);
    }

    [Fact]
    public async Task Only_real_images_under_one_megabyte_are_accepted()
    {
        var product = await _products.CreateAsync(_fintara.Id, Phone(), Token);

        var notImage = await Assert.ThrowsAsync<FieldErrorsException>(() => UploadAsync(_fintara.Id, product.Id, "<svg>hello</svg>"u8.ToArray()));
        var tooBig = await Assert.ThrowsAsync<FieldErrorsException>(() =>
            _products.SetImageAsync(_fintara.Id, product.Id, new MemoryStream(Webp), ProductService.MaxImageBytes + 1, Token));

        Assert.Contains("imageUrl", notImage.FieldErrors.Keys);
        Assert.Contains("imageUrl", tooBig.FieldErrors.Keys);
        Assert.Empty(_files.Keys);
    }

    [Fact]
    public async Task A_merchant_cant_change_a_global_products_image()
    {
        var global = await _products.CreateAsync(_fintara.Id, Phone(), Token);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => UploadAsync(_kingswayUser.Id, global.Id, Webp));
        Assert.Empty(_files.Keys);
    }

    // ── Categories ─────────────────────────────────────────────

    [Fact]
    public async Task A_category_slug_is_made_from_the_name_once()
    {
        var laptops = await _categories.CreateAsync(_fintara.Id, new CategoryRequest(" Home Laptops ", false), Token);
        var renamed = await _categories.UpdateAsync(_fintara.Id, laptops.Slug, new CategoryRequest("Laptops", true), Token);

        Assert.Equal("home-laptops", laptops.Slug);
        Assert.Equal(("home-laptops", "Laptops", true), (renamed.Slug, renamed.Name, renamed.NeedsImei));
        Assert.Equal("category", ProductCategoryService.BaseSlug("!!!"));
    }

    [Fact]
    public async Task A_taken_slug_gets_a_number_and_names_stay_unique()
    {
        await _categories.CreateAsync(_fintara.Id, new CategoryRequest("TV", false), Token);

        var clash = await Assert.ThrowsAsync<ConflictException>(() =>
            _categories.CreateAsync(_fintara.Id, new CategoryRequest("televisions", false), Token));

        Assert.Equal("tv-2", (await _db.ProductCategories.SingleAsync(c => c.Name == "TV", Token)).Slug);
        Assert.Contains("name", clash.FieldErrors.Keys);
    }

    [Fact]
    public async Task A_category_with_products_cant_be_deleted()
    {
        await _products.CreateAsync(_fintara.Id, Phone(), Token);

        await Assert.ThrowsAsync<ConflictException>(() => _categories.ArchiveAsync(_fintara.Id, "mobiles", Token));
        await _categories.ArchiveAsync(_fintara.Id, "tv", Token);

        Assert.DoesNotContain("tv", (await _products.CatalogAsync(_fintara.Id, Token)).Categories.Select(c => c.Slug));
    }

    [Fact]
    public async Task The_demo_server_gets_only_the_demo_products_once()
    {
        await Seeder(demo: true).SeedAsync(Token);
        await Seeder(demo: true).SeedAsync(Token);

        var products = (await _products.CatalogAsync(_fintara.Id, Token)).Products;
        Assert.Equal(["DEMO-FAILED", "DEMO-PARTIAL"], products.Select(p => p.Sku).Order());
        Assert.All(products, p => Assert.Null(p.OwnerMerchantId));
    }

    // ── Demo products and seeded images ────────────────────────

    /// <summary>The products that decide the demo bank's answer exist on demo servers only.</summary>
    [Fact]
    public async Task Demo_products_are_seeded_on_a_demo_server_only()
    {
        await Seeder(demo: false).SeedAsync(Token);
        Assert.Empty((await _products.CatalogAsync(_fintara.Id, Token)).Products);

        // A demo server that already has products still gets them, once
        await _products.CreateAsync(_fintara.Id, Phone(), Token);
        await Seeder(demo: true).SeedAsync(Token);
        await Seeder(demo: true).SeedAsync(Token);

        var products = (await _products.CatalogAsync(_fintara.Id, Token)).Products;
        Assert.Equal(("Demo Product - Failed", "Demo"), products.Where(p => p.Sku == "DEMO-FAILED").Select(p => (p.Name, p.Brand)).Single());
        Assert.Equal(("Demo Product - Partial", "Demo"), products.Where(p => p.Sku == "DEMO-PARTIAL").Select(p => (p.Name, p.Brand)).Single());
    }

    [Fact]
    public async Task Seeded_products_get_their_image_through_storage_once()
    {
        await Seeder(demo: true).SeedAsync(Token);
        var first = (await _products.CatalogAsync(_fintara.Id, Token)).Products;
        Assert.Equal(2, first.Count);
        Assert.All(first, p => Assert.StartsWith("https://cdn.test/products/", p.ImageUrl));
        Assert.Equal(2, _files.Keys.Count);

        // Someone removes one image: a restart must not put it back, nor replace the other
        var failed = first.Single(p => p.Sku == "DEMO-FAILED");
        await _products.RemoveImageAsync(_fintara.Id, failed.Id, Token);
        await Seeder(demo: true).SeedAsync(Token);

        var again = (await _products.CatalogAsync(_fintara.Id, Token)).Products;
        Assert.Null(again.Single(p => p.Sku == "DEMO-FAILED").ImageUrl);
        Assert.Equal(first.Single(p => p.Sku == "DEMO-PARTIAL").ImageUrl, again.Single(p => p.Sku == "DEMO-PARTIAL").ImageUrl);
        Assert.Single(_files.Keys);
    }

    // ── Brands ─────────────────────────────────────────────────

    [Fact]
    public async Task Brands_and_categories_can_be_listed_on_their_own()
    {
        Assert.Equal(["Apple", "Daikin", "LG", "Samsung", "Whirlpool", "Xiaomi"],
            (await _brands.ListAsync(Token)).Select(b => b.Name));
        Assert.Equal(["appliances", "mobiles", "tv"], (await _categories.ListAsync(Token)).Select(c => c.Slug).Order());
    }

    [Fact]
    public async Task A_brand_slug_is_made_from_the_name_once_and_names_stay_unique()
    {
        var created = await _brands.CreateAsync(_fintara.Id, new BrandRequest(" Hisense Group "), Token);
        Assert.Equal(("hisense-group", "Hisense Group"), (created.Slug, created.Name));

        var taken = await Assert.ThrowsAsync<ConflictException>(() =>
            _brands.CreateAsync(_fintara.Id, new BrandRequest("hisense group"), Token));
        Assert.True(taken.FieldErrors.ContainsKey("name"));

        var renamed = await _brands.UpdateAsync(_fintara.Id, "hisense-group", new BrandRequest("Hisense"), Token);
        Assert.Equal(("hisense-group", "Hisense"), (renamed.Slug, renamed.Name));
    }

    [Fact]
    public async Task Renaming_a_brand_renames_it_on_its_products()
    {
        var phone = await _products.CreateAsync(_fintara.Id, Phone(), Token);

        await _brands.UpdateAsync(_fintara.Id, "apple", new BrandRequest("Apple Inc."), Token);

        Assert.Equal("Apple Inc.", (await _products.CatalogAsync(_fintara.Id, Token)).Products.Single(p => p.Id == phone.Id).Brand);
    }

    [Fact]
    public async Task A_brand_with_products_cant_be_deleted()
    {
        await _products.CreateAsync(_fintara.Id, Phone(), Token);

        await Assert.ThrowsAsync<ConflictException>(() => _brands.ArchiveAsync(_fintara.Id, "apple", Token));
        await _brands.ArchiveAsync(_fintara.Id, "daikin", Token);

        Assert.DoesNotContain("daikin", (await _brands.ListAsync(Token)).Select(b => b.Slug));
    }

    /// <summary>A product names a brand from the list; any spelling of it is saved as the list has it.</summary>
    [Fact]
    public async Task A_product_must_use_a_listed_brand()
    {
        var unknown = await Assert.ThrowsAsync<ConflictException>(() =>
            _products.CreateAsync(_fintara.Id, Phone() with { Brand = "Nokla" }, Token));
        Assert.True(unknown.FieldErrors.ContainsKey("brand"));

        var created = await _products.CreateAsync(_fintara.Id, Phone() with { Brand = " apple " }, Token);
        Assert.Equal("Apple", created.Brand);
    }

    // ── Local disk ─────────────────────────────────────────────

    [Fact]
    public async Task Local_storage_keeps_files_inside_its_folder()
    {
        var folder = Directory.CreateTempSubdirectory("fintara-storage-").FullName;
        try
        {
            var storage = new LocalFileStorage(
                Options.Create(new StorageOptions { PublicBaseUrl = "/merchant/files/" }), new LocalStorageRoot(folder));

            await storage.SaveAsync("products/a/b.webp", new MemoryStream(Webp), "image/webp", Token);
            Assert.True(File.Exists(Path.Combine(folder, "products", "a", "b.webp")));
            Assert.Equal("/merchant/files/products/a/b.webp", storage.PublicUrl("products/a/b.webp"));

            await Assert.ThrowsAsync<ArgumentException>(() => storage.SaveAsync("../escape.webp", new MemoryStream(Webp), "image/webp", Token));
            await Assert.ThrowsAsync<ArgumentException>(() => storage.SaveAsync("/etc/passwd", new MemoryStream(Webp), "image/webp", Token));

            await storage.DeleteAsync("products/a/b.webp", Token);
            await storage.DeleteAsync("products/a/b.webp", Token);
            Assert.False(File.Exists(Path.Combine(folder, "products", "a", "b.webp")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
