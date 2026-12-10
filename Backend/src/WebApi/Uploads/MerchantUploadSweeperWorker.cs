using PermissionApp.Application.Features.Organisations;

namespace PermissionApp.WebApi.Uploads;

/// <summary>Runs <see cref="MerchantUploadSweeper"/> soon after startup, then every hour.</summary>
public sealed class MerchantUploadSweeperWorker(
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<MerchantUploadSweeperWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Let startup (migrations, seeding) finish first
        var delay = TimeSpan.FromMinutes(1);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(delay, time, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            delay = Interval;

            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var removed = await scope.ServiceProvider.GetRequiredService<MerchantUploadSweeper>().SweepAsync(stoppingToken);
                if (removed > 0) logger.LogInformation("Removed {Count} unused merchant uploads", removed);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // The database or storage was unreachable, say: try again next time
                logger.LogError("Merchant upload sweep failed: {ExceptionType}", ex.GetType().Name);
            }
        }
    }
}
