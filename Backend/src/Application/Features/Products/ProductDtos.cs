namespace PermissionApp.Application.Features.Products;

// Shapes the dashboard reads and sends (Frontend/src/features/products/types.ts). Prices go out
// and come in as paisa; they're kept in rupees. OwnerMerchantId is null for a global product.

public sealed record CategoryResponse(string Slug, string Name, bool NeedsImei);

public sealed record ProductResponse(
    Guid Id,
    string Sku,
    string Name,
    string Brand,
    string CategorySlug,
    string CategoryName,
    long MrpPaisa,
    string? Model,
    IReadOnlyList<string> Specs,
    string? ImageUrl,
    bool Active,
    Guid? OwnerMerchantId,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record ProductCatalogResponse(IReadOnlyList<CategoryResponse> Categories, IReadOnlyList<ProductResponse> Products);

public sealed record ProductRequest(
    string Name, string Brand, string CategorySlug, long? MrpPaisa, string? Model, IReadOnlyList<string>? Specs);

public sealed record CategoryRequest(string Name, bool? NeedsImei);
