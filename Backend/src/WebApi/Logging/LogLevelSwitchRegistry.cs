using Microsoft.Extensions.Configuration;
using PermissionApp.Domain.Entities;
using Serilog.Core;
using Serilog.Events;

namespace PermissionApp.WebApi.Logging;

// Holds the live, mutable LoggingLevelSwitch objects that actually control verbosity at
// runtime. Seeded once at startup (from the LogLevelSettings table, falling back to
// appsettings.json, falling back to Information) and wired into the Serilog pipeline via
// MinimumLevel.ControlledBy/.Override at that point - Serilog's pipeline only ever learns
// about these exact switch instances once, when the logger is built. From then on, nothing
// can add a switch for a brand-new category without rebuilding the pipeline (i.e. a restart),
// which is why every known module gets a switch up front regardless of whether it has a row
// in the table yet - the periodic refresh (see LogLevelRefreshService) only ever needs to
// mutate an existing switch's MinimumLevel, never register a new one.
public sealed class LogLevelSwitchRegistry
{
    // The fixed set of module namespaces this app knows how to control independently - every
    // TRequest flowing through LoggingBehavior logs under one of these (verified against every
    // Commands/Queries namespace in the codebase). Adding a new Feature module to the code is
    // itself a deploy, so it needs this list updated (and a restart) regardless - the dynamic
    // refresh below is only about changing levels for modules that already exist.
    public static readonly string[] KnownModules =
    {
        "PermissionApp.Application.Features.Authentication",
        "PermissionApp.Application.Features.Branches",
        "PermissionApp.Application.Features.Me",
        "PermissionApp.Application.Features.Permissions",
        "PermissionApp.Application.Features.Roles",
        "PermissionApp.Application.Features.Tenants",
        "PermissionApp.Application.Features.Users",
    };

    private const LogEventLevel HardFloor = LogEventLevel.Information;

    // The static, appsettings.json-sourced fallback for each category - resolved once (config
    // never changes at runtime the way the DB does) and reused by every later Apply(). A
    // module with neither a DB row nor one of these falls through to the resolved Default
    // below, exactly like Serilog's own Default/Override relationship - it never independently
    // defaults to a hardcoded level behind the global Default's back.
    private readonly Dictionary<string, LogEventLevel?> _jsonFallbacks = new();

    public LoggingLevelSwitch Default { get; } = new(HardFloor);
    public Dictionary<string, LoggingLevelSwitch> Modules { get; } = new();

    public LogLevelSwitchRegistry()
    {
        foreach (var module in KnownModules)
        {
            Modules[module] = new LoggingLevelSwitch(HardFloor);
        }
    }

    // Called once, inside Program.cs's UseSerilog callback, before the Serilog pipeline is
    // built. dbRows may be empty (table unreachable/empty) - every module still gets a sane
    // level either way.
    public void Seed(IReadOnlyList<LogLevelSetting> dbRows, IConfiguration configuration)
    {
        _jsonFallbacks[string.Empty] = ReadConfigLevel("Serilog:MinimumLevel:Default", configuration);
        foreach (var module in KnownModules)
        {
            _jsonFallbacks[module] = ReadConfigLevel($"Serilog:MinimumLevel:Override:{module}", configuration);
        }

        Apply(dbRows);
    }

    // Called on every LogLevelRefreshService tick (and once from Seed above). A category
    // missing from dbRows (row deleted, or never existed) reverts that switch to its fallback
    // rather than freezing it at whatever the last successful read happened to be. Recomputes
    // the whole cascade fresh each time, so a changed Default correctly flows through to every
    // module that has no more-specific row or JSON override of its own.
    public void Apply(IReadOnlyList<LogLevelSetting> dbRows)
    {
        var byCategory = dbRows.ToDictionary(r => r.Category ?? string.Empty, r => r.MinimumLevel);

        Default.MinimumLevel = ResolveDbLevel(byCategory.GetValueOrDefault(string.Empty))
            ?? _jsonFallbacks.GetValueOrDefault(string.Empty)
            ?? HardFloor;

        foreach (var module in KnownModules)
        {
            Modules[module].MinimumLevel = ResolveDbLevel(byCategory.GetValueOrDefault(module))
                ?? _jsonFallbacks.GetValueOrDefault(module)
                ?? Default.MinimumLevel;
        }
    }

    private static LogEventLevel? ReadConfigLevel(string key, IConfiguration configuration)
    {
        var raw = configuration[key];
        return raw is not null && Enum.TryParse<LogEventLevel>(raw, ignoreCase: true, out var parsed)
            ? parsed
            : null;
    }

    private static LogEventLevel? ResolveDbLevel(string? dbValue)
    {
        return dbValue is not null && Enum.TryParse<LogEventLevel>(dbValue, ignoreCase: true, out var parsed)
            ? parsed
            : null;
    }
}
