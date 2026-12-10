using Microsoft.Extensions.Options;
using PermissionApp.Application.Common.Outbox;

namespace PermissionApp.WebApi.Outbox;

/// <summary>
/// Runs the outbox in the background: every few seconds (Outbox:PollSeconds) it does whatever work
/// is due, each pass in its own scope so it gets a fresh database context.
/// </summary>
public sealed class OutboxWorker(
    IServiceScopeFactory scopes,
    IOptions<OutboxSettings> settings,
    TimeProvider time,
    ILogger<OutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(1, settings.Value.PollSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // The database was unreachable, say: try again next time rather than stop for good
                logger.LogError("Outbox pass failed: {ExceptionType}", ex.GetType().Name);
            }

            try
            {
                await Task.Delay(interval, time, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
