using PermissionApp.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");

        builder.HasKey(u => u.Id);

        builder.Property(u => u.Username)
            .IsRequired()
            .HasMaxLength(100);

        builder.HasIndex(u => u.Username)
            .IsUnique();

        builder.Property(u => u.Email)
            .IsRequired()
            .HasMaxLength(256);

        builder.HasIndex(u => u.Email)
            .IsUnique();

        builder.Property(u => u.PasswordHash)
            .IsRequired()
            .HasMaxLength(500);

        builder.Property(u => u.FirstName)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(u => u.LastName)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(u => u.PhoneNumber)
            .HasMaxLength(20);

        builder.Property(u => u.MiddleName)
            .HasMaxLength(100);

        // Existing rows predate user types; the only one is the seeded super admin.
        builder.Property(u => u.Type)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(UserType.SuperAdmin)
            .HasSentinel((UserType)(-1));

        // The bank or merchant the user belongs to. Restrict: an organisation with users can't be deleted.
        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(u => u.OrganisationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(u => u.OrganisationId);

        builder.Property(u => u.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(u => u.CredentialDelivery)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(PermissionApp.Domain.Enums.CredentialDelivery.NotEmailed)
            .HasSentinel(PermissionApp.Domain.Enums.CredentialDelivery.NotEmailed);

        builder.Property(u => u.FailedLoginAttempts)
            .HasDefaultValue(0);

        builder.Property(u => u.LockedUntil);

        builder.Property(u => u.MustChangePassword)
            .IsRequired();

        builder.Property(u => u.LastLoginAt);

        // Encrypted, so longer than the 32-character base32 secret itself
        builder.Property(u => u.TwoFactorSecret).HasMaxLength(200);
        builder.Property(u => u.TwoFactorPendingSecret).HasMaxLength(200);
        builder.Property(u => u.TwoFactorEnabledAt);
        builder.Property(u => u.TwoFactorLastUsedStep);
        builder.Ignore(u => u.TwoFactorEnabled);

    }
}
