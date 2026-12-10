using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace PermissionApp.Application.Common.Outbox;

/// <summary>
/// One pass over due outbox work: claim each message, hand it to the handler for its kind, then
/// mark it done, schedule a retry, or give up after the last attempt.
/// </summary>
public sealed class OutboxProcessor
{
    public const string NoHandlerReason = "No handler for this kind";

    private readonly IOutboxStore _store;
    private readonly IReadOnlyDictionary<string, IOutboxHandler> _handlers;
    private readonly TimeProvider _time;
    private readonly OutboxSettings _settings;
    private readonly ILogger<OutboxProcessor> _logger;

    public OutboxProcessor(
        IOutboxStore store,
        IEnumerable<IOutboxHandler> handlers,
        TimeProvider time,
        IOptions<OutboxSettings> settings,
        ILogger<OutboxProcessor> logger)
    {
        _store = store;
        _handlers = handlers.ToDictionary(h => h.Kind, StringComparer.Ordinal);
        _time = time;
        _settings = settings.Value;
        _logger = logger;
    }

    /// <summary>Returns how many messages this pass worked on</summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var due = await _store.DueAsync(Now, _settings.BatchSize, cancellationToken);
        var worked = 0;
        foreach (var message in due)
        {
            if (!await _store.TryClaimAsync(message.Id, Now, Now.AddSeconds(_settings.LeaseSeconds), cancellationToken))
            {
                continue; // another worker has it
            }
            worked++;

            if (!_handlers.TryGetValue(message.Kind, out var handler))
            {
                message.Failed(Now, NoHandlerReason, retryAfter: null);
                await _store.SaveAsync(message, cancellationToken);
                _logger.LogError("Outbox {MessageId}: no handler for kind {Kind}", message.Id, message.Kind);
                continue;
            }

            try
            {
                await handler.HandleAsync(message.SubjectId, cancellationToken);
                message.Succeeded(Now);
                await _store.SaveAsync(message, cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                // Only our own reasons are kept: other exception messages could hold anything
                var reason = ex is OutboxRetryException ? ex.Message : ex.GetType().Name;
                var giveUp = message.Attempts + 1 >= _settings.MaxAttempts;
                message.Failed(Now, reason, giveUp ? null : _settings.BackoffAfter(message.Attempts + 1));
                await _store.SaveAsync(message, cancellationToken);

                if (giveUp)
                {
                    _logger.LogError("Outbox {MessageId} ({Kind}) gave up after {Attempts} attempts: {Reason}",
                        message.Id, message.Kind, message.Attempts, reason);
                    await handler.OnGaveUpAsync(message.SubjectId, cancellationToken);
                }
                else
                {
                    _logger.LogWarning("Outbox {MessageId} ({Kind}) attempt {Attempts} failed: {Reason}; next at {NextAttemptAt:O}",
                        message.Id, message.Kind, message.Attempts, reason, message.NextAttemptAt);
                }
            }
        }
        return worked;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;
}
