using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence.Configurations;

public sealed class UserTenantConfiguration : IEntityTypeConfiguration<UserTenant>
{
    public void Configure(EntityTypeBuilder<UserTenant> builder)
    {
        builder.ToTable("UserTenants");

        builder.HasKey(ut => ut.Id);

        builder.HasIndex(ut => new { ut.UserId, ut.TenantId })
            .IsUnique();

        // At most one default tenant per user - without this, nothing stops two rows for the
        // same user both having IsDefault = true, and GetDefaultTenantIdAsync's
        // FirstOrDefaultAsync (no ORDER BY) would then pick one non-deterministically at login.
        builder.HasIndex(new[] { nameof(UserTenant.UserId) }, "IX_UserTenants_DefaultPerUser")
            .IsUnique()
            .HasFilter("\"IsDefault\" = true");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(ut => ut.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(ut => ut.TenantId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
