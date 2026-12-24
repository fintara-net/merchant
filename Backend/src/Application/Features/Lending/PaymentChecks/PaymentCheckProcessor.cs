using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Features.Lending.Applications;
using PermissionApp.Application.Features.Lending.Gateway;

namespace PermissionApp.Application.Features.Lending.PaymentChecks;

/// <summary>
/// One pass over the sales waiting for their QR to be paid: asks the bank about each that is due and
/// books the paid ones, whether or not anybody has them open. When each was last checked is kept in
/// memory, so there is one processor for the app; after a restart every waiting sale is checked again.
/// Several servers may each run one: a sale can still only be booked once.
/// </summary>
public sealed class PaymentCheckProcessor(
    IServiceScopeFactory scopes,
    IOptions<PaymentCheckSettings> settings,
    TimeProvider time,
    ILogger<PaymentCheckProcessor> logger)
{
    /// <summary>Checks in one pass; the rest go first in the next one</summary>
    public const int BatchSize = 50;

    /// <summary>The wait after "too many requests" when the gateway doesn't say how long</summary>
    public static readonly TimeSpan DefaultSlowDown = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MaxSlowDown = TimeSpan.FromMinutes(10);

    private readonly Dictionary<Guid, DateTime> _checkedAt = [];
    private DateTime _pausedUntil = DateTime.MinValue;

    /// <summary>Returns how many sales this pass asked the bank about</summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var gateway = scope.ServiceProvider.GetRequiredService<IPlusGatewayClient>();
        if (!gateway.IsAvailable || Now < _pausedUntil) return 0;

        var waiting = await scope.ServiceProvider.GetRequiredService<ILoanStore>()
            .AwaitingPaymentAsync(LoanScope.Everything, Now - settings.Value.KeepChecking, cancellationToken);
        Forget(waiting);

        var asked = 0;
        foreach (var sale in Due(waiting))
        {
            // Off, or paused after repeated failures (by this pass or by staff): the rest wait
            if (!gateway.IsAvailable || Now < _pausedUntil) break;
            _checkedAt[sale.ApplicationId] = Now;
            asked++;
            await CheckAsync(sale.ApplicationId, cancellationToken);
        }
        return asked;
    }

    /// <summary>Those whose wait is over: never checked first (the newest QR before older ones), then the longest due.</summary>
    private List<AwaitingPayment> Due(IReadOnlyList<AwaitingPayment> waiting)
    {
        var now = Now;
        return waiting
            .Select(sale => (Sale: sale, DueAt: _checkedAt.TryGetValue(sale.ApplicationId, out var last)
                ? last + PaymentCheckSettings.IntervalFor(now - sale.QrExpiresAt)
                : DateTime.MinValue))
            .Where(s => s.DueAt <= now)
            .OrderBy(s => s.DueAt)
            .ThenByDescending(s => s.Sale.QrExpiresAt)
            .Take(BatchSize)
            .Select(s => s.Sale)
            .ToList();
    }

    /// <summary>Drops sales that are booked, cancelled or too old, so the list doesn't grow for good.</summary>
    private void Forget(IReadOnlyList<AwaitingPayment> waiting)
    {
        var ids = waiting.Select(sale => sale.ApplicationId).ToHashSet();
        foreach (var gone in _checkedAt.Keys.Where(id => !ids.Contains(id)).ToList()) _checkedAt.Remove(gone);
    }

    /// <summary>One sale, in its own scope (a fresh database context), so its trouble never reaches the next one.</summary>
    private async Task CheckAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var outcome = await scope.ServiceProvider.GetRequiredService<LoanApplicationService>()
                .CheckPaymentAsync(applicationId, cancellationToken);
            if (outcome == PaymentOutcome.Recorded)
            {
                logger.LogInformation("Payment check: application {ApplicationId} was paid and is saved", applicationId);
            }
            else if (outcome == PaymentOutcome.ChangedMeanwhile)
            {
                logger.LogInformation("Payment check: application {ApplicationId} was paid, but changed by someone else at the same time", applicationId);
            }
        }
        catch (PlusGatewayRejectedException e) when (e.Reason == GatewayRejection.SlowDown)
        {
            // The limit is shared with the staff's own calls, so this one makes room
            var wait = e.RetryAfterSeconds is { } seconds and > 0 ? TimeSpan.FromSeconds(seconds) : DefaultSlowDown;
            if (wait > MaxSlowDown) wait = MaxSlowDown;
            _pausedUntil = Now + wait;
            logger.LogWarning("Payment checks pause for {Seconds} seconds: the gateway asked to slow down", (int)wait.TotalSeconds);
        }
        catch (Exception e) when (e is PlusGatewayRejectedException or PlusGatewayUnavailableException)
        {
            // The gateway client has logged it; this sale is asked about again when it's next due
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("Payment check of application {ApplicationId} failed: {ExceptionType}", applicationId, e.GetType().Name);
        }
    }

    private DateTime Now => time.GetUtcNow().UtcDateTime;
}
