using PermissionApp.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence.Configurations;

public sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("Tenants");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(t => t.Code)
            .IsRequired()
            .HasMaxLength(20);

        builder.HasIndex(t => t.Code)
            .IsUnique();

        builder.Property(t => t.Description)
            .HasMaxLength(1000);

        builder.Property(t => t.Type)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(TenantType.Unspecified)
            .HasSentinel((TenantType)(-1));

        builder.HasIndex(t => t.Type);

        builder.Property(t => t.SwiftCode)
            .HasMaxLength(11);

        builder.Property(t => t.PanNumber)
            .HasMaxLength(9);

        // One merchant per PAN
        builder.HasIndex(t => t.PanNumber)
            .IsUnique()
            .HasFilter("\"PanNumber\" IS NOT NULL");

        builder.Property(t => t.PhoneNumber)
            .HasMaxLength(20);

        builder.Property(t => t.Email)
            .HasMaxLength(256);

        builder.Property(t => t.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20);

        // Merchant onboarding (null for banks)
        builder.Property(t => t.OnboardingStatus)
            .HasConversion<string>()
            .HasMaxLength(20);

        // The merchant that onboarded this one; a parent with sub-merchants can't be deleted
        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(t => t.ParentMerchantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(t => t.RegistrationNumber)
            .HasMaxLength(50);

        builder.Property(t => t.BusinessType).HasMaxLength(40);
        builder.Property(t => t.BusinessNature).HasMaxLength(40);
    }
}
