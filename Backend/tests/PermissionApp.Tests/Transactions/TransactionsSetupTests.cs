using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using PermissionApp.Application.Features.Transactions;
using PermissionApp.Infrastructure.Transactions;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Transactions;

public sealed class TransactionsSetupTests
{
    private const string Sales = "ConnectionStrings:TransactionsReadOnly";
    private const string Gateway = "ConnectionStrings:GatewayReadOnly";
    private const string Local = "Host=localhost;Username=reader;Password=not-a-real-secret";

    private static ServiceProvider Setup(Dictionary<string, string?> settings) =>
        new ServiceCollection().AddLogging()
            .AddTransactionSources(new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
            .BuildServiceProvider(validateScopes: true);

    private static IReadOnlyList<string> StartupLog(IServiceProvider services)
    {
        var log = new CapturingLoggerProvider();
        TransactionsSetup.LogStartup(services, log.Factory().CreateLogger("startup"));
        return log.Lines;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Without_the_gateway_setting_the_sources_are_the_same_as_before(string? gateway)
    {
        await using var none = Setup(new() { [Gateway] = gateway });
        await using var salesOnly = Setup(new() { [Gateway] = gateway, [Sales] = Local });

        Assert.IsType<NotConfiguredTransactionSource>(none.GetRequiredService<ITransactionSource>());
        var source = Assert.IsType<PostgresTransactionSource>(salesOnly.GetRequiredService<ITransactionSource>());
        Assert.False(((ITransactionSource)source).ReadsOnlinePayments);
        Assert.Contains("Online payments are off", Assert.Single(StartupLog(none)));
    }

    [Fact]
    public async Task With_the_gateway_setting_both_are_combined_even_without_sales()
    {
        await using var services = Setup(new() { [Gateway] = Local });

        var source = services.GetRequiredService<ITransactionSource>();

        Assert.IsType<CombinedTransactionSource>(source);
        Assert.True(source.ReadsOnlinePayments);
        Assert.IsType<NotConfiguredTransactionSource>(services.GetRequiredService<ISalesSource>());
    }

    [Fact]
    public async Task Merchant_ids_are_read_from_the_settings_and_their_problems_logged()
    {
        await using var services = Setup(new()
        {
            [Gateway] = Local,
            ["FintaraGateway:MerchantIds:MER-001"] = "himal-live",
            ["FintaraGateway:MerchantIds:MER-002"] = "",
        });

        Assert.Equal("himal-live", services.GetRequiredService<GatewayMerchantIds>().GatewayIdOf("MER-001"));
        Assert.Contains(StartupLog(services), l => l.StartsWith("Error") && l.Contains("MER-002"));
    }

    [Theory]
    [InlineData("Host=localhost;Password=hunter2-secret;Nonsense=hunter2-secret")]
    [InlineData("hunter2-secret")]
    [InlineData("Host=localhost;Port=hunter2-secret")]
    [InlineData("Username=reader;Password=hunter2-secret")] // no host
    public async Task A_broken_connection_string_only_makes_online_payments_unavailable(string connectionString)
    {
        await using var services = Setup(new() { [Gateway] = connectionString });

        var page = await services.GetRequiredService<ITransactionSource>().SearchAsync(
            new TransactionSearch(DateTime.UtcNow, null, null, null, null, null, null, null, null, 1, 10), TestContext.Current.CancellationToken);

        Assert.Equal(OnlinePaymentsStatus.Unavailable, page.OnlinePayments);
        var log = StartupLog(services);
        Assert.Contains(log, l => l.StartsWith("Error") && l.Contains("ConnectionStrings:GatewayReadOnly isn't a valid"));
        Assert.DoesNotContain(log, l => l.Contains("hunter2-secret"));
    }

    [Fact]
    public async Task The_connection_is_modest_by_default_and_the_setting_can_change_that()
    {
        await using var byDefault = new GatewayDatabase(Local);
        await using var custom = new GatewayDatabase(Local + ";Timeout=20;Maximum Pool Size=3");

        var defaults = new NpgsqlConnectionStringBuilder(byDefault.DataSource.ConnectionString);
        var chosen = new NpgsqlConnectionStringBuilder(custom.DataSource.ConnectionString);

        Assert.Equal((3, 10, 10, "UTC"), (defaults.Timeout, defaults.CommandTimeout, defaults.MaxPoolSize, defaults.Timezone));
        Assert.Equal((20, 10, 3), (chosen.Timeout, chosen.CommandTimeout, chosen.MaxPoolSize));
    }
}
