using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence.Configurations;

// Merchant onboarding details. Lengths match the onboarding validators.

public sealed class MerchantShareholderConfiguration : IEntityTypeConfiguration<MerchantShareholder>
{
    public void Configure(EntityTypeBuilder<MerchantShareholder> builder)
    {
        builder.ToTable("MerchantShareholders");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Name).IsRequired().HasMaxLength(100);
        builder.Property(s => s.SharePercent).HasPrecision(5, 2);
        builder.Property(s => s.PhoneNumber).IsRequired().HasMaxLength(20);
        builder.Property(s => s.Email).IsRequired().HasMaxLength(256);
        builder.HasIndex(s => new { s.TenantId, s.Position });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class MerchantContactConfiguration : IEntityTypeConfiguration<MerchantContact>
{
    public void Configure(EntityTypeBuilder<MerchantContact> builder)
    {
        builder.ToTable("MerchantContacts");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Role).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Name).IsRequired().HasMaxLength(100);
        builder.Property(c => c.PhoneNumber).IsRequired().HasMaxLength(20);
        builder.Property(c => c.Email).IsRequired().HasMaxLength(256);
        // One contact per role
        builder.HasIndex(c => new { c.TenantId, c.Role }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class MerchantDocumentConfiguration : IEntityTypeConfiguration<MerchantDocument>
{
    public void Configure(EntityTypeBuilder<MerchantDocument> builder)
    {
        builder.ToTable("MerchantDocuments");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Kind).IsRequired().HasConversion<string>().HasMaxLength(30);
        builder.Property(d => d.FileName).IsRequired().HasMaxLength(255);
        builder.Property(d => d.ContentType).IsRequired().HasMaxLength(100);
        builder.Property(d => d.StorageKey).HasMaxLength(500);
        // One of each kind
        builder.HasIndex(d => new { d.TenantId, d.Kind }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(d => d.TenantId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class MerchantUploadConfiguration : IEntityTypeConfiguration<MerchantUpload>
{
    public void Configure(EntityTypeBuilder<MerchantUpload> builder)
    {
        builder.ToTable("MerchantUploads");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Kind).IsRequired().HasConversion<string>().HasMaxLength(30);
        builder.Property(u => u.StorageKey).IsRequired().HasMaxLength(500);
        builder.Property(u => u.FileName).IsRequired().HasMaxLength(255);
        builder.Property(u => u.ContentType).IsRequired().HasMaxLength(100);
        builder.HasIndex(u => u.TenantId);
        // The sweeper looks for old ones
        builder.HasIndex(u => u.UploadedAt);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(u => u.TenantId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class TerminalConfiguration : IEntityTypeConfiguration<Terminal>
{
    public void Configure(EntityTypeBuilder<Terminal> builder)
    {
        builder.ToTable("Terminals");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Tid).IsRequired().HasMaxLength(50);
        // A TID belongs to one outlet across all merchants, because transactions are matched by it
        builder.HasIndex(t => t.Tid).IsUnique();
        builder.HasOne<Branch>().WithMany().HasForeignKey(t => t.OutletId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SettlementAccountConfiguration : IEntityTypeConfiguration<SettlementAccount>
{
    public void Configure(EntityTypeBuilder<SettlementAccount> builder)
    {
        builder.ToTable("SettlementAccounts");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.BankName).IsRequired().HasMaxLength(100);
        builder.Property(a => a.AccountName).IsRequired().HasMaxLength(100);
        builder.Property(a => a.AccountNumber).IsRequired().HasMaxLength(30);
        builder.Property(a => a.BankBranch).IsRequired().HasMaxLength(100);
        builder.Property(a => a.ChequeFileName).IsRequired().HasMaxLength(255);
        builder.Property(a => a.ChequeContentType).IsRequired().HasMaxLength(100);
        builder.Property(a => a.ChequeStorageKey).HasMaxLength(500);
        // One company account, and at most one account per outlet
        builder.HasIndex(a => a.TenantId).IsUnique().HasFilter("\"OutletId\" IS NULL");
        builder.HasIndex(a => a.OutletId).IsUnique().HasFilter("\"OutletId\" IS NOT NULL");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(a => a.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Branch>().WithMany().HasForeignKey(a => a.OutletId).OnDelete(DeleteBehavior.Cascade);
    }
}
