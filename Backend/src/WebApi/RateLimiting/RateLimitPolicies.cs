using System.Globalization;
using System.Threading.RateLimiting;

namespace PermissionApp.WebApi.RateLimiting;

public static class RateLimitPolicies
{
    // The numbers are in appsettings "RateLimits" (RateLimitSettings).

    /// <summary>Sign-in attempts: slows down password guessing from one address.</summary>
    public const string Login = "login";

    /// <summary>Refresh and logout: generous, only there to stop floods.</summary>
    public const string Auth = "auth";

    /// <summary>
    /// Loan requests: each sends the customer an SMS. (The limiter runs before sign-in is read,
    /// so it can't count per user.)
    /// </summary>
    public const string LoanRequest = "loan-request";

    /// <summary>Customer code checks: slows down guessing.</summary>
    public const string LoanConfirmation = "loan-confirmation";

    // Accounts also lock for 15 minutes after 5 wrong passwords (see User.RecordFailedLogin),
    // so guessing is limited per address here and per account there.
    public static IServiceCollection AddAuthRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var limits = configuration.GetSection(RateLimitSettings.SectionName).Get<RateLimitSettings>() ?? new();
        limits.Validate();

        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy(Login, context => RateLimitPartition.GetSlidingWindowLimiter(
                ClientAddress(context),
                _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = limits.Login.PermitLimit,
                    Window = limits.Login.Window,
                    SegmentsPerWindow = 6,
                    QueueLimit = 0
                }));

            options.AddPolicy(Auth, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientAddress(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = limits.Auth.PermitLimit,
                    Window = limits.Auth.Window,
                    QueueLimit = 0
                }));

            options.AddPolicy(LoanRequest, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientAddress(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = limits.LoanRequest.PermitLimit,
                    Window = limits.LoanRequest.Window,
                    QueueLimit = 0
                }));

            options.AddPolicy(LoanConfirmation, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientAddress(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = limits.LoanConfirmation.PermitLimit,
                    Window = limits.LoanConfirmation.Window,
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
