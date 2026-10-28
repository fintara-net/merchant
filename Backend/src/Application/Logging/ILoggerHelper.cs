using Microsoft.Extensions.Logging;

namespace PermissionApp.Application.Logging;

// For one-off Debug/Verbose detail logs a developer adds at a specific point in their own
// handler - not for the automatic Information/Error logging every command/query already gets
// for free from LoggingBehavior. Takes the request/command object itself (not an ILogger)
// specifically so the log category is always derived the same way LoggingBehavior derives its
// own - a handler can never accidentally log this under its own class name instead of its
// module's namespace, which would silently fall outside the per-module LogLevelSettings
// gating entirely.
public interface ILoggerHelper
{
    void LogDetail(object request, string label, object detail);
    void LogDetail(object request, LogLevel level, string label, object detail);
}
