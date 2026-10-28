using PermissionApp.Application.Features.LogLevelSettings;

namespace PermissionApp.WebApi.Logging;

// Polls LogLevelSettings on an interval and mutates the already-live LoggingLevelSwitch
// instances in LogLevelSwitchRegistry - this is what actually makes a DB change take effect
// without a restart. Safe to resolve scoped services here (unlike Program.cs's UseSerilog
// callback): by the time any BackgroundService starts, the host has fully finished building,
// so there's no risk of the circular ILoggerFactory-construction recursion that ruled out
// using the repository/DbContext during startup's Serilog setup.
public sealed class LogLevelRefreshService : BackgroundService
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(60);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly LogLevelSwitchRegistry _registry;
    private readonly ILogger<LogLevelRefreshService> _logger;

    public LogLevelRefreshService(
        IServiceScopeFactory scopeFactory,
        LogLevelSwitchRegistry registry,
        ILogger<LogLevelRefreshService> logger)
    {
        _scopeFactory = scopeFactory;
        _registry = registry;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(RefreshInterval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            // A single bad tick (DB unreachable, anything) must never crash this loop or the
            // app - skip it, keep the switches at their last-known-good values, try again on
            // the next tick.
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var repository = scope.ServiceProvider.GetRequiredService<ILogLevelSettingsRepository>();
                var rows = await repository.GetAllAsync(stoppingToken);
                _registry.Apply(rows);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Could not refresh LogLevelSettings - keeping current levels");
            }
        }
    }
}
