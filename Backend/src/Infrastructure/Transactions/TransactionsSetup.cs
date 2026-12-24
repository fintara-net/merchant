using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using PermissionApp.Application.Features.Transactions;

namespace PermissionApp.Infrastructure.Transactions;

public static class TransactionsSetup
{
    /// <summary>
    /// Transactions are read with separate read-only logins and raw SQL, never through EF Core: sales
    /// from the txn schema (ConnectionStrings:TransactionsReadOnly) and online payments from the payment
    /// gateway (ConnectionStrings:GatewayReadOnly). Without a setting, that part stays empty.
    /// </summary>
    public static IServiceCollection AddTransactionSources(this IServiceCollection services, IConfiguration configuration)
    {
        var salesConnection = configuration.GetConnectionString("TransactionsReadOnly");
        if (string.IsNullOrWhiteSpace(salesConnection))
        {
            services.AddSingleton<ISalesSource, NotConfiguredTransactionSource>();
        }
        else
        {
            services.AddSingleton(_ => new TransactionsDatabase(NpgsqlDataSource.Create(salesConnection)));
            services.AddSingleton<ISalesSource, PostgresTransactionSource>();
        }

        var gatewayConnection = configuration.GetConnectionString("GatewayReadOnly");
        if (string.IsNullOrWhiteSpace(gatewayConnection))
        {
            services.AddSingleton<ITransactionSource>(sp => sp.GetRequiredService<ISalesSource>());
            return services;
        }

        services.AddSingleton(_ => new GatewayDatabase(gatewayConnection));
        services.AddSingleton(new GatewayMerchantIds(
            configuration.GetSection(GatewayMerchantIds.Section).GetChildren().Select(s => KeyValuePair.Create(s.Key, s.Value))));
        services.AddSingleton<IGatewayTransactions, PostgresGatewayTransactions>();
        services.AddSingleton<ITransactionSource, CombinedTransactionSource>();
        return services;
    }

    /// <summary>Says at startup whether online payments are read, and what's wrong with their settings. Never logs a connection string.</summary>
    public static void LogStartup(IServiceProvider services, ILogger logger)
    {
        if (services.GetService<GatewayDatabase>() is not { } database)
        {
            logger.LogInformation("Online payments are off: ConnectionStrings:GatewayReadOnly isn't set.");
            return;
        }

        string?[] problems = [database.Problem, .. services.GetRequiredService<GatewayMerchantIds>().Problems];
        foreach (var problem in problems.OfType<string>())
        {
            logger.LogError("Online payments settings: {Problem}", problem);
        }
        if (database.Problem is null)
        {
            logger.LogInformation("Online payments are read from the Fintara-Gateway database.");
        }
    }
}
