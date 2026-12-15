using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Infrastructure.PlusGateway.Live;
using PermissionApp.Infrastructure.PlusGateway.Off;
using PermissionApp.Infrastructure.PlusGateway.Signing;

namespace PermissionApp.Infrastructure.PlusGateway;

/// <summary>How loans reach the banks, decided once at startup. <c>Live</c> false means loans are paused.</summary>
public sealed record PlusGatewayStatus(bool Live, string? BaseUrl, IReadOnlyList<string> Problems);

public static class PlusGatewaySetup
{
    /// <summary>
    /// Registers the gateway client. Never throws on bad settings: a broken Live setup runs as Off
    /// (and <see cref="LogStartup"/> says why), so only the loan steps are unavailable. Nothing here
    /// calls the gateway.
    /// </summary>
    public static IServiceCollection AddPlusGateway(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(PlusGatewayOptions.Section).Get<PlusGatewayOptions>() ?? new PlusGatewayOptions();
        var problems = options.Problems();
        var live = options.IsLive && problems.Count == 0;
        services.AddSingleton(new PlusGatewayStatus(live, options.IsLive ? options.BaseUrl.Trim() : null, problems));

        if (!live)
        {
            services.AddSingleton<IPlusGatewayClient, GatewayOff>();
            return services;
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<CircuitBreaker>();
        services.AddSingleton<BankListCache>();
        services.AddTransient(sp => new SigningHandler(options, sp.GetRequiredService<TimeProvider>()));
        services.AddHttpClient<GatewayHttp>(client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl.Trim().TrimEnd('/') + "/");
                client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
                client.DefaultRequestHeaders.Accept.Add(new("application/json"));
            })
            .AddHttpMessageHandler<SigningHandler>();
        services.AddScoped<IPlusGatewayClient, LivePlusGateway>();
        return services;
    }

    /// <summary>One line at startup saying how loans reach the banks. Never logs a key or secret.</summary>
    public static void LogStartup(PlusGatewayStatus status, ILogger logger)
    {
        if (status.Live)
        {
            logger.LogInformation("Plus Gateway: Live at {BaseUrl}", status.BaseUrl);
        }
        else if (status.Problems.Count > 0)
        {
            logger.LogError("Plus Gateway settings are not usable, so loans are unavailable: {Problems}",
                string.Join(" ", status.Problems));
        }
        else
        {
            logger.LogWarning("Plus Gateway is off: loans are unavailable.");
        }
    }
}
