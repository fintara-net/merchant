namespace PermissionApp.WebApi.RateLimiting;

/// <summary>
/// The "RateLimits" section: for each policy, how many requests one IP address may make per
/// window. Read once at startup, so a change needs a restart. Missing values keep the defaults.
/// </summary>
public sealed class RateLimitSettings
{
    public const string SectionName = "RateLimits";

    public RateLimit Login { get; set; } = new(10, 60);
    public RateLimit Auth { get; set; } = new(60, 60);
    public RateLimit LoanRequest { get; set; } = new(10, 600);
    public RateLimit LoanConfirmation { get; set; } = new(20, 600);

    /// <summary>Stops startup on a limit that would block everyone or nobody.</summary>
    public void Validate()
    {
        foreach (var (name, limit) in new[]
                 {
                     (nameof(Login), Login), (nameof(Auth), Auth),
                     (nameof(LoanRequest), LoanRequest), (nameof(LoanConfirmation), LoanConfirmation),
                 })
        {
            if (limit.PermitLimit < 1 || limit.WindowSeconds < 1)
            {
                throw new InvalidOperationException(
                    $"{SectionName}:{name} needs PermitLimit and WindowSeconds of at least 1.");
            }
        }
    }
}

public sealed class RateLimit
{
    public RateLimit() { }

    public RateLimit(int permitLimit, int windowSeconds)
    {
        PermitLimit = permitLimit;
        WindowSeconds = windowSeconds;
    }

    public int PermitLimit { get; set; }
    public int WindowSeconds { get; set; }

    public TimeSpan Window => TimeSpan.FromSeconds(WindowSeconds);
}
