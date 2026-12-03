using PermissionApp.Domain.Entities;

namespace PermissionApp.Application.Features.Products;

/// <summary>Products and categories in the database. Archived rows are left out unless asked for.</summary>
public interface IProductStore
{
    Task<IReadOnlyList<ProductCategory>> GetCategoriesAsync(bool includeArchived = false, CancellationToken cancellationToken = default);
    Task<ProductCategory?> GetCategoryAsync(string slug, CancellationToken cancellationToken = default);
    Task<bool> IsCategoryNameTakenAsync(string name, Guid? exceptId, CancellationToken cancellationToken = default);
    /// <summary>Archived categories keep their slug, so it's never reused.</summary>
    Task<bool> IsSlugTakenAsync(string slug, CancellationToken cancellationToken = default);
    Task<bool> CategoryHasProductsAsync(Guid categoryId, CancellationToken cancellationToken = default);
    Task AddCategoryAsync(ProductCategory category, CancellationToken cancellationToken = default);

    /// <summary>Global products and, when given, the products of these merchants; every product when null.</summary>
    Task<IReadOnlyList<Product>> GetProductsAsync(IReadOnlySet<Guid>? owners, CancellationToken cancellationToken = default);
    Task<Product?> GetProductAsync(Guid id, CancellationToken cancellationToken = default);
    Task<bool> IsProductNameTakenAsync(Guid? ownerMerchantId, string name, Guid? exceptId, CancellationToken cancellationToken = default);
    Task<bool> IsSkuTakenAsync(string sku, CancellationToken cancellationToken = default);
    Task AddProductAsync(Product product, CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
