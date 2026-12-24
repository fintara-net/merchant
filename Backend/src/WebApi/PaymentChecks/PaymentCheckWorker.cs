using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Lending.PaymentChecks;

namespace PermissionApp.WebApi.PaymentChecks;

/// <summary>
/// Looks for paid QRs in the background, every few seconds (PaymentChecks:PollSeconds), so a sale is
/// booked even when nobody has it open. Does nothing while the gateway is off.
/// </summary>
public sealed class PaymentCheckWorker(
    PaymentCheckProcessor processor,
    IOptions<PaymentCheckSettings> settings,
    TimeProvider time,
    ILogger<PaymentCheckWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(1, settings.Value.PollSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await processor.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // The database was unreachable, say: try again next time rather than stop for good
                logger.LogError("Payment check pass failed: {ExceptionType}", ex.GetType().Name);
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
