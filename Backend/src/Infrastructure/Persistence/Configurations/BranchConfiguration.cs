using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence.Configurations;

public sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> builder)
    {
        builder.ToTable("Branches");

        builder.HasKey(b => b.Id);

        builder.Property(b => b.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(b => b.Code)
            .IsRequired()
            .HasMaxLength(20);

        builder.HasIndex(b => new { b.TenantId, b.Code })
            .IsUnique();

        builder.Property(b => b.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(b => b.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        // Outlets belong to a branch; removing a branch during onboarding removes its outlets
        builder.Property(b => b.ContactNumber).HasMaxLength(20);
        builder.HasOne<Branch>()
            .WithMany()
            .HasForeignKey(b => b.ParentBranchId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
