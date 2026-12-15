namespace PermissionApp.Infrastructure.PlusGateway.Live;

/// <summary>
/// After <see cref="FailuresToOpen"/> failures in a row the gateway isn't called for
/// <see cref="OpenFor"/>: staff get "unavailable" at once instead of waiting for each timeout.
/// Then one call is let through; a success closes it, a failure opens it again.
/// </summary>
internal sealed class CircuitBreaker(TimeProvider time)
{
    public const int FailuresToOpen = 5;
    public static readonly TimeSpan OpenFor = TimeSpan.FromSeconds(30);

    private readonly Lock _lock = new();
    private int _failures;
    private DateTimeOffset _openUntil = DateTimeOffset.MinValue;

    public bool IsOpen
    {
        get
        {
            lock (_lock) return time.GetUtcNow() < _openUntil;
        }
    }

    public void Succeeded()
    {
        lock (_lock)
        {
            _failures = 0;
            _openUntil = DateTimeOffset.MinValue;
        }
    }

    /// <summary>True when this failure opened the breaker.</summary>
    public bool Failed()
    {
        lock (_lock)
        {
            _failures++;
            if (_failures < FailuresToOpen) return false;
            _openUntil = time.GetUtcNow() + OpenFor;
            return true;
        }
    }
}
