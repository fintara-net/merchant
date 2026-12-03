using Microsoft.EntityFrameworkCore;
using PermissionApp.Application.Features.Products;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence;

public sealed class EfProductStore(AppDbContext db) : IProductStore
{
    public async Task<IReadOnlyList<ProductCategory>> GetCategoriesAsync(bool includeArchived = false, CancellationToken cancellationToken = default) =>
        await db.ProductCategories.Where(c => includeArchived || c.ArchivedAt == null).ToListAsync(cancellationToken);

    public Task<ProductCategory?> GetCategoryAsync(string slug, CancellationToken cancellationToken = default) =>
        db.ProductCategories.FirstOrDefaultAsync(c => c.Slug == slug && c.ArchivedAt == null, cancellationToken);

    public Task<bool> IsCategoryNameTakenAsync(string name, Guid? exceptId, CancellationToken cancellationToken = default)
    {
        var value = name.ToLower();
        return db.ProductCategories.AnyAsync(
            c => c.ArchivedAt == null && c.Id != exceptId && c.Name.ToLower() == value, cancellationToken);
    }

    public Task<bool> IsSlugTakenAsync(string slug, CancellationToken cancellationToken = default) =>
        db.ProductCategories.AnyAsync(c => c.Slug == slug, cancellationToken);

    public Task<bool> CategoryHasProductsAsync(Guid categoryId, CancellationToken cancellationToken = default) =>
        db.Products.AnyAsync(p => p.CategoryId == categoryId && p.ArchivedAt == null, cancellationToken);

    public async Task AddCategoryAsync(ProductCategory category, CancellationToken cancellationToken = default) =>
        await db.ProductCategories.AddAsync(category, cancellationToken);

    public async Task<IReadOnlyList<Product>> GetProductsAsync(IReadOnlySet<Guid>? owners, CancellationToken cancellationToken = default)
    {
        var query = db.Products.Where(p => p.ArchivedAt == null);
        if (owners is not null)
        {
            var ids = owners.ToList();
            query = query.Where(p => p.OwnerMerchantId == null || ids.Contains(p.OwnerMerchantId.Value));
        }
        return await query.ToListAsync(cancellationToken);
    }

    public Task<Product?> GetProductAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Products.FirstOrDefaultAsync(p => p.Id == id && p.ArchivedAt == null, cancellationToken);

    public Task<bool> IsProductNameTakenAsync(Guid? ownerMerchantId, string name, Guid? exceptId, CancellationToken cancellationToken = default)
    {
        var value = name.ToLower();
        return db.Products.AnyAsync(
            p => p.ArchivedAt == null && p.OwnerMerchantId == ownerMerchantId && p.Id != exceptId && p.Name.ToLower() == value,
            cancellationToken);
    }

    public Task<bool> IsSkuTakenAsync(string sku, CancellationToken cancellationToken = default) =>
        db.Products.AnyAsync(p => p.Sku == sku, cancellationToken);

    public async Task AddProductAsync(Product product, CancellationToken cancellationToken = default) =>
        await db.Products.AddAsync(product, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => db.SaveChangesAsync(cancellationToken);
}
