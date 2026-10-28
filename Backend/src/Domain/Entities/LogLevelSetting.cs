using PermissionApp.Domain.Common;

namespace PermissionApp.Domain.Entities;

public sealed class LogLevelSetting : BaseEntity
{
    public LogLevelSetting(string? category, string minimumLevel)
    {
        Category = category;

        if (string.IsNullOrWhiteSpace(minimumLevel))
        {
            throw new ArgumentException("MinimumLevel cannot be null or empty.", nameof(minimumLevel));
        }
        MinimumLevel = minimumLevel;
    }

    // Null means the global default (Serilog's MinimumLevel.Default); a module namespace
    // (e.g. "PermissionApp.Application.Features.Users") means a per-module override. Stored
    // as a plain string, not Serilog's LogEventLevel - Domain has zero package references.
    public string? Category { get; private set; }
    public string MinimumLevel { get; private set; } = null!;

    public void ChangeMinimumLevel(string minimumLevel)
    {
        if (string.IsNullOrWhiteSpace(minimumLevel))
        {
            throw new ArgumentException("MinimumLevel cannot be null or empty.", nameof(minimumLevel));
        }
        MinimumLevel = minimumLevel;
    }
}
