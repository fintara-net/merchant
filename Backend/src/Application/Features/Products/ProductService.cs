using Microsoft.Extensions.Logging;
using PermissionApp.Application.Common;
using PermissionApp.Application.Common.Storage;
using PermissionApp.Application.Features.Authorization;
using PermissionApp.Application.Features.Users;
using PermissionApp.Domain.Entities;
using PermissionApp.Domain.Enums;

namespace PermissionApp.Application.Features.Products;

/// <summary>
/// Products sold on EMI. Global products are Fintara's and every merchant sells them; a merchant
/// adds its own, which only it sees. Merchants can't change global products, and another
/// merchant's products are reported as not found. Delete archives.
/// </summary>
public sealed class ProductService(
    IProductStore store,
    IUserRepository users,
    IFileStorage files,
    IAuditLog audit,
    ILogger<ProductService> logger)
{
    public const int MaxImageBytes = 1024 * 1024;

    /// <summary>The categories and the products the caller can see: global ones and their merchant's own.</summary>
    public async Task<ProductCatalogResponse> CatalogAsync(Guid callerId, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(callerId, cancellationToken);
        IReadOnlySet<Guid>? owners = caller.Type switch
        {
            UserType.SuperAdmin => null,
            UserType.Merchant when caller.OrganisationId is { } own => new HashSet<Guid> { own },
            _ => new HashSet<Guid>()
        };

        var categories = await store.GetCategoriesAsync(includeArchived: false, cancellationToken);
        var products = await store.GetProductsAsync(owners, cancellationToken);
        var names = await CategoryNamesAsync(cancellationToken);
        return new ProductCatalogResponse(
            categories.OrderBy(c => c.Name).Select(ProductCategoryService.ToResponse).ToList(),
            products.OrderBy(p => p.Name).Select(p => ToResponse(p, names)).ToList());
    }

    /// <summary>Fintara adds a global product; a merchant user adds one for its own merchant.</summary>
    public async Task<ProductResponse> CreateAsync(Guid actorId, ProductRequest request, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(actorId, cancellationToken);
        Guid? owner = caller.Type switch
        {
            UserType.SuperAdmin => null,
            UserType.Merchant when caller.OrganisationId is { } own => own,
            _ => throw new ForbiddenAccessException("You can't add products.")
        };

        var (category, name, brand, model, specs) = await CleanAsync(request, owner, exceptId: null, cancellationToken);
        var product = new Product(owner, category.Id, await NewSkuAsync(cancellationToken), name, brand,
            request.MrpPaisa!.Value / 100m, model, specs);
        product.SetDeviceLock(category.NeedsImei && request.DeviceLockEnabled == true);
        await store.AddProductAsync(product, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(actorId, "product.created", "Product", product.Id,
            new { product.Sku, product.Name, product.OwnerMerchantId }, cancellationToken);
        return ToResponse(product, await CategoryNamesAsync(cancellationToken));
    }

    public async Task<ProductResponse> UpdateAsync(Guid actorId, Guid id, ProductRequest request, CancellationToken cancellationToken)
    {
        var product = await GetManagedAsync(actorId, id, cancellationToken);
        var (category, name, brand, model, specs) = await CleanAsync(request, product.OwnerMerchantId, product.Id, cancellationToken);

        product.Update(category.Id, name, brand, request.MrpPaisa!.Value / 100m, model, specs);
        // Only phones can be locked: moving to a category without IMEI switches it off
        product.SetDeviceLock(category.NeedsImei && (request.DeviceLockEnabled ?? product.DeviceLockEnabled));
        await store.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(actorId, "product.updated", "Product", product.Id,
            new { product.Sku, product.Name, product.Mrp, product.DeviceLockEnabled }, cancellationToken);
        return ToResponse(product, await CategoryNamesAsync(cancellationToken));
    }

    /// <summary>Inactive products stay listed but can't be sold.</summary>
    public async Task<ProductResponse> SetActiveAsync(Guid actorId, Guid id, bool active, CancellationToken cancellationToken)
    {
        var product = await GetManagedAsync(actorId, id, cancellationToken);
        product.SetActive(active);
        await store.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(actorId, active ? "product.activated" : "product.deactivated", "Product", product.Id,
            new { product.Sku, product.Name }, cancellationToken);
        return ToResponse(product, await CategoryNamesAsync(cancellationToken));
    }

    /// <summary>Our delete: hidden everywhere but kept, so past loans still point at it. The photo stays too.</summary>
    public async Task ArchiveAsync(Guid actorId, Guid id, CancellationToken cancellationToken)
    {
        var product = await GetManagedAsync(actorId, id, cancellationToken);
        product.Archive();
        await store.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(actorId, "product.archived", "Product", product.Id,
            new { product.Sku, product.Name }, cancellationToken);
    }

    /// <summary>
    /// A JPG, PNG or WebP up to 1 MB, recognised from its bytes. The new file is saved before the
    /// database changes, and the old one is removed only after; a failed save removes the new one.
    /// </summary>
    public async Task<ProductResponse> SetImageAsync(Guid actorId, Guid id, Stream content, long length, CancellationToken cancellationToken)
    {
        if (length <= 0) throw new FieldErrorsException("imageUrl", "Choose an image.");
        if (length > MaxImageBytes) throw new FieldErrorsException("imageUrl", "Choose an image under 1 MB.");

        var product = await GetManagedAsync(actorId, id, cancellationToken);

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length > MaxImageBytes) throw new FieldErrorsException("imageUrl", "Choose an image under 1 MB.");
        var format = ImageFormat.Detect(buffer.GetBuffer().AsSpan(0, (int)Math.Min(buffer.Length, 16)))
            ?? throw new FieldErrorsException("imageUrl", "Choose a JPG, PNG or WebP image.");

        var key = StorageKeys.ProductImage(product.Id, format.Extension);
        buffer.Position = 0;
        await files.SaveAsync(key, buffer, format.ContentType, cancellationToken);

        var oldKey = product.ImageKey;
        try
        {
            product.SetImage(key);
            await store.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await files.DeleteAsync(key, CancellationToken.None);
            throw;
        }

        await DeleteQuietlyAsync(oldKey);
        await audit.WriteAsync(actorId, "product.image_changed", "Product", product.Id, new { product.Sku }, cancellationToken);
        return ToResponse(product, await CategoryNamesAsync(cancellationToken));
    }

    public async Task<ProductResponse> RemoveImageAsync(Guid actorId, Guid id, CancellationToken cancellationToken)
    {
        var product = await GetManagedAsync(actorId, id, cancellationToken);
        var oldKey = product.ImageKey;
        if (oldKey is not null)
        {
            product.SetImage(null);
            await store.SaveChangesAsync(cancellationToken);
            await DeleteQuietlyAsync(oldKey);
            await audit.WriteAsync(actorId, "product.image_removed", "Product", product.Id, new { product.Sku }, cancellationToken);
        }
        return ToResponse(product, await CategoryNamesAsync(cancellationToken));
    }

    // ── Helpers ────────────────────────────────────────────────

    /// <summary>
    /// A product the caller may change: any for Fintara; for a merchant user, only its own.
    /// Another merchant's product is not found; a global one is Fintara's.
    /// </summary>
    private async Task<Product> GetManagedAsync(Guid actorId, Guid id, CancellationToken cancellationToken)
    {
        var caller = await GetCallerAsync(actorId, cancellationToken);
        var product = await store.GetProductAsync(id, cancellationToken);
        if (product is null) throw new NotFoundException("This product doesn’t exist.");
        if (caller.Type == UserType.SuperAdmin) return product;

        var own = caller.Type == UserType.Merchant ? caller.OrganisationId : null;
        if (product.IsGlobal) throw new ForbiddenAccessException("Only Fintara can change this product.");
        if (own is null || product.OwnerMerchantId != own) throw new NotFoundException("This product doesn’t exist.");
        return product;
    }

    private async Task<(ProductCategory Category, string Name, string Brand, string? Model, List<string> Specs)> CleanAsync(
        ProductRequest request, Guid? owner, Guid? exceptId, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        var category = await store.GetCategoryAsync(request.CategorySlug.Trim(), cancellationToken)
            ?? throw new ConflictException(new Dictionary<string, string> { ["categorySlug"] = "Choose a category." });
        if (await store.IsProductNameTakenAsync(owner, name, exceptId, cancellationToken))
        {
            throw new ConflictException(new Dictionary<string, string> { ["name"] = "A product with this name already exists." });
        }

        // A brand from the list, saved as the list spells it
        var brand = await store.FindBrandByNameAsync(request.Brand.Trim(), cancellationToken)
            ?? throw new ConflictException(new Dictionary<string, string> { ["brand"] = "Choose a brand from the list." });

        var model = string.IsNullOrWhiteSpace(request.Model) ? null : request.Model.Trim();
        var specs = (request.Specs ?? []).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        return (category, name, brand.Name, model, specs);
    }

    private async Task<string> NewSkuAsync(CancellationToken cancellationToken)
    {
        string sku;
        do
        {
            sku = "P-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        }
        while (await store.IsSkuTakenAsync(sku, cancellationToken));
        return sku;
    }

    /// <summary>A leftover file only wastes space, so a failed delete is logged, not shown.</summary>
    private async Task DeleteQuietlyAsync(string? key)
    {
        if (key is null) return;
        try
        {
            await files.DeleteAsync(key, CancellationToken.None);
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Couldn't delete the old product image {Key}", key);
        }
    }

    private async Task<Dictionary<Guid, ProductCategory>> CategoryNamesAsync(CancellationToken cancellationToken) =>
        (await store.GetCategoriesAsync(includeArchived: true, cancellationToken)).ToDictionary(c => c.Id);

    private ProductResponse ToResponse(Product p, IReadOnlyDictionary<Guid, ProductCategory> categories)
    {
        var category = categories.GetValueOrDefault(p.CategoryId);
        return new ProductResponse(
            p.Id, p.Sku, p.Name, p.Brand, category?.Slug ?? "", category?.Name ?? "", (long)(p.Mrp * 100), p.Model,
            p.Specs, p.ImageKey is null ? null : files.PublicUrl(p.ImageKey), p.IsActive, p.DeviceLockEnabled, p.OwnerMerchantId,
            p.CreatedAt, p.UpdatedAt);
    }

    private async Task<User> GetCallerAsync(Guid callerId, CancellationToken cancellationToken) =>
        await users.GetByIdAsync(callerId, cancellationToken) ?? throw new ForbiddenAccessException("Unknown user.");
}
