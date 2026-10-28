using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PermissionApp.Domain.Entities;

namespace PermissionApp.Infrastructure.Persistence.Configurations;

public sealed class LogLevelSettingConfiguration : IEntityTypeConfiguration<LogLevelSetting>
{
    public void Configure(EntityTypeBuilder<LogLevelSetting> builder)
    {
        builder.ToTable("LogLevelSettings");

        builder.HasKey(l => l.Id);

        builder.Property(l => l.Category)
            .HasMaxLength(250);

        // Postgres treats every NULL as distinct from every other NULL under a plain unique
        // index, so a single HasIndex(l => l.Category).IsUnique() would NOT stop two rows both
        // having Category = null (two "global default" rows, which one wins is then
        // ambiguous) - the same class of bug as UserTenant.IsDefault having no uniqueness
        // enforcement. Two partial unique indexes close both halves of this correctly: at most
        // one row per named module, and separately, at most one row with Category = null.
        // Two HasIndex(l => l.Category) calls on the identical property merge into ONE index
        // object (the second call's .HasDatabaseName just renames the first) - EF only creates
        // genuinely separate indexes on the same property when each is named at the HasIndex
        // call itself, via this array-of-property-names overload.
        builder.HasIndex(new[] { nameof(LogLevelSetting.Category) }, "IX_LogLevelSettings_Category")
            .IsUnique()
            .HasFilter("\"Category\" IS NOT NULL");

        builder.HasIndex(new[] { nameof(LogLevelSetting.Category) }, "IX_LogLevelSettings_DefaultRow")
            .IsUnique()
            .HasFilter("\"Category\" IS NULL");

        builder.Property(l => l.MinimumLevel)
            .IsRequired()
            .HasMaxLength(50);
    }
}
