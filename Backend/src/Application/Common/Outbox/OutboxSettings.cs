namespace PermissionApp.Application.Common.Outbox;

/// <summary>Settings section "Outbox": how often work is looked for and how failures are retried.</summary>
public sealed class OutboxSettings
{
    public const string SectionName = "Outbox";

    private static readonly int[] DefaultBackoffSeconds = [60, 300, 900, 3600];

    /// <summary>How often the worker looks for due work</summary>
    public int PollSeconds { get; set; } = 10;

    /// <summary>Attempts in all, the first included, before giving up</summary>
    public int MaxAttempts { get; set; } = 5;

    /// <summary>
    /// The wait after the 1st, 2nd, … failure; the last value repeats. Empty: 1, 5, 15, 60 minutes.
    /// (No default list here: settings would be added to it rather than replace it.)
    /// </summary>
    public int[]? BackoffSeconds { get; set; }

    /// <summary>How long a worker holds a message before another may take it over</summary>
    public int LeaseSeconds { get; set; } = 120;

    /// <summary>Messages taken per pass</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>The wait after failure number <paramref name="failures"/> (1 = the first)</summary>
    public TimeSpan BackoffAfter(int failures)
    {
        var steps = BackoffSeconds is { Length: > 0 } configured ? configured : DefaultBackoffSeconds;
        return TimeSpan.FromSeconds(steps[Math.Clamp(failures - 1, 0, steps.Length - 1)]);
    }
}
