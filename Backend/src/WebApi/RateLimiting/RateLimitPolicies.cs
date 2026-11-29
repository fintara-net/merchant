using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace PermissionApp.WebApi.RateLimiting;

public static class RateLimitPolicies
{
    /// <summary>Sign-in attempts: slows down password guessing from one address.</summary>
    public const string Login = "login";

    /// <summary>Refresh and logout: generous, only there to stop floods.</summary>
    public const string Auth = "auth";

    /// <summary>
    /// Loan requests: each sends the customer an SMS, so 10 per address per 10 minutes. (The
    /// limiter runs before sign-in is read, so it can't count per user.)
    /// </summary>
    public const string LoanRequest = "loan-request";

    /// <summary>Code checks: 20 per address per 10 minutes, to slow down guessing.</summary>
    public const string LoanConfirmation = "loan-confirmation";

    /// <summary>
    /// Reward issuing: each can pay a customer, so 30 per address per minute. Idempotency keys
    /// stop repeats; this only slows a runaway script.
    /// </summary>
    public const string RewardIssue = "reward-issue";

    // Accounts also lock for 15 minutes after 5 wrong passwords (see User.RecordFailedLogin),
    // so guessing is limited per address here and per account there.
    public static IServiceCollection AddAuthRateLimiting(this IServiceCollection services)
    {
        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy(Login, context => RateLimitPartition.GetSlidingWindowLimiter(
                ClientAddress(context),
                _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    SegmentsPerWindow = 6,
                    QueueLimit = 0
                }));

            options.AddPolicy(Auth, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientAddress(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 60,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));

            options.AddPolicy(LoanRequest, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientAddress(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(10),
                    QueueLimit = 0
                }));

            options.AddPolicy(LoanConfirmation, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientAddress(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(10),
                    QueueLimit = 0
                }));

            options.AddPolicy(RewardIssue, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientAddress(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));

            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                }

                await context.HttpContext.Response.WriteAsJsonAsync(
                    new { message = "Too many attempts. Please wait a moment and try again." },
                    cancellationToken);
            };
        });
    }

    // The real visitor's IP: behind nginx, UseForwardedHeaders (Program.cs) has already
    // replaced the proxy's address with the one from X-Forwarded-For.
    private static string ClientAddress(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
