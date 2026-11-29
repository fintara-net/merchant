using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence.Configurations;

public sealed class RewardIntegrationConfiguration : IEntityTypeConfiguration<RewardIntegration>
{
    public void Configure(EntityTypeBuilder<RewardIntegration> builder)
    {
        builder.ToTable("RewardIntegrations");
        builder.HasKey(i => i.Id);

        // One integration per bank, and an engine client is never shared between banks
        builder.HasIndex(i => i.TenantId).IsUnique();
        builder.HasIndex(i => i.EngineClientId).IsUnique();

        builder.Property(i => i.EngineClientId).IsRequired().HasMaxLength(RewardIntegration.MaxClientIdLength);
        builder.Property(i => i.SecretReference).IsRequired().HasMaxLength(RewardIntegration.MaxSecretReferenceLength);
    }
}

public sealed class RewardProductConfiguration : IEntityTypeConfiguration<RewardProduct>
{
    public void Configure(EntityTypeBuilder<RewardProduct> builder)
    {
        builder.ToTable("RewardProducts");
        builder.HasKey(p => p.Id);

        builder.HasIndex(p => new { p.TenantId, p.Code }).IsUnique();

        builder.Property(p => p.Code).IsRequired().HasMaxLength(RewardProduct.MaxCodeLength);
        builder.Property(p => p.Name).IsRequired().HasMaxLength(RewardProduct.MaxNameLength);
    }
}

public sealed class RewardIssuanceConfiguration : IEntityTypeConfiguration<RewardIssuance>
{
    public void Configure(EntityTypeBuilder<RewardIssuance> builder)
    {
        builder.ToTable("RewardIssuances");
        builder.HasKey(i => i.Id);

        // The database is the last word on "at most once per attempt": two racing requests with
        // the same key can't both be saved
        builder.HasIndex(i => new { i.TenantId, i.IdempotencyKey }).IsUnique();
        builder.HasIndex(i => new { i.TenantId, i.CreatedAt });

        builder.Property(i => i.ProductCode).IsRequired().HasMaxLength(RewardProduct.MaxCodeLength);
        builder.Property(i => i.ProductName).IsRequired().HasMaxLength(RewardProduct.MaxNameLength);
        builder.Property(i => i.EngineClientId).IsRequired().HasMaxLength(RewardIntegration.MaxClientIdLength);
        builder.Property(i => i.CustomerReference).HasMaxLength(RewardIssuance.MaxCustomerReferenceLength);
        builder.Property(i => i.RecipientMasked).HasMaxLength(20);
        builder.Property(i => i.Status).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.EngineRequestId).HasMaxLength(64);
        builder.Property(i => i.EngineTransactionId).HasMaxLength(64);
        builder.Property(i => i.VoucherCode).HasMaxLength(128);
        builder.Property(i => i.Amount).HasPrecision(18, 2);
        builder.Property(i => i.FailureReason).HasMaxLength(RewardIssuance.MaxTextLength);
        builder.Property(i => i.Warning).HasMaxLength(RewardIssuance.MaxTextLength);
        builder.Property(i => i.CorrelationId).HasMaxLength(64);
    }
}
