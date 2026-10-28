using Microsoft.Extensions.Logging;

namespace PermissionApp.Application.Logging;

public sealed class LoggerHelper : ILoggerHelper
{
    private readonly ILoggerFactory _loggerFactory;

    public LoggerHelper(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
    }

    public void LogDetail(object request, string label, object detail)
    {
        LogDetail(request, LogLevel.Debug, label, detail);
    }

    public void LogDetail(object request, LogLevel level, string label, object detail)
    {
        // Same category derivation as LoggingBehavior - this is what makes the per-module
        // LogLevelSettings gating apply here automatically, with no extra wiring, as long as
        // this method (not a hand-rolled ILogger<T> call) is what every call site uses.
        var logger = _loggerFactory.CreateLogger(request.GetType().Namespace ?? nameof(LoggerHelper));
        logger.Log(level, "{Label}: {@Detail}", label, detail);
    }
}
