using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence.Configurations;

// Products and their categories. Lengths match the product validators and the dashboard forms.

public sealed class ProductCategoryConfiguration : IEntityTypeConfiguration<ProductCategory>
{
    public void Configure(EntityTypeBuilder<ProductCategory> builder)
    {
        builder.ToTable("ProductCategories");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Slug).IsRequired().HasMaxLength(60);
        builder.Property(c => c.Name).IsRequired().HasMaxLength(60);
        builder.HasIndex(c => c.Slug).IsUnique();
        // An archived category doesn't block a new one with the same name
        builder.HasIndex(c => c.Name).IsUnique().HasFilter("\"ArchivedAt\" IS NULL");
    }
}

public sealed class BrandConfiguration : IEntityTypeConfiguration<Brand>
{
    public void Configure(EntityTypeBuilder<Brand> builder)
    {
        builder.ToTable("Brands");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Slug).IsRequired().HasMaxLength(60);
        builder.Property(b => b.Name).IsRequired().HasMaxLength(60);
        builder.HasIndex(b => b.Slug).IsUnique();
        // An archived brand doesn't block a new one with the same name
        builder.HasIndex(b => b.Name).IsUnique().HasFilter("\"ArchivedAt\" IS NULL");
    }
}

public sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Sku).IsRequired().HasMaxLength(20);
        builder.Property(p => p.Name).IsRequired().HasMaxLength(120);
        builder.Property(p => p.Brand).IsRequired().HasMaxLength(60);
        builder.Property(p => p.Model).HasMaxLength(60);
        builder.Property(p => p.Mrp).HasPrecision(12, 2);
        builder.Property(p => p.ImageKey).HasMaxLength(300);
        builder.HasIndex(p => p.Sku).IsUnique();

        builder.HasOne<ProductCategory>().WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(p => p.OwnerMerchantId).OnDelete(DeleteBehavior.Restrict);

        // One name per owner among products that aren't archived. Two indexes, because an empty
        // owner (a global product) never counts as equal to another empty owner in PostgreSQL.
        builder.HasIndex(p => p.Name)
            .HasDatabaseName("IX_Products_GlobalName")
            .IsUnique()
            .HasFilter("\"OwnerMerchantId\" IS NULL AND \"ArchivedAt\" IS NULL");
        builder.HasIndex(p => new { p.OwnerMerchantId, p.Name })
            .HasDatabaseName("IX_Products_MerchantName")
            .IsUnique()
            .HasFilter("\"OwnerMerchantId\" IS NOT NULL AND \"ArchivedAt\" IS NULL");

        // The catalog asks for "global and mine" every time
        builder.HasIndex(p => new { p.OwnerMerchantId, p.IsActive });
    }
}
