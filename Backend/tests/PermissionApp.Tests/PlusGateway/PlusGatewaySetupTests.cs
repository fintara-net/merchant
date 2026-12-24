using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Infrastructure.PlusGateway;
using PermissionApp.Infrastructure.PlusGateway.Live;
using PermissionApp.Infrastructure.PlusGateway.Off;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.PlusGateway;

public sealed class PlusGatewaySetupTests
{
    private const string Secret = "a-test-hmac-secret-that-is-long-enough-1234";
    private const string ApiKey = "los_test_key";

    private static readonly Dictionary<string, string?> GoodLive = new()
    {
        ["PlusGateway:Mode"] = "Live",
        ["PlusGateway:BaseUrl"] = "https://gateway.example.com",
        ["PlusGateway:ApiKey"] = ApiKey,
        ["PlusGateway:HmacSecret"] = Secret,
        ["PlusGateway:TimeoutSeconds"] = "10",
    };

    private static (IServiceProvider Services, PlusGatewayStatus Status) Setup(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection().AddLogging().AddPlusGateway(configuration).BuildServiceProvider();
        return (services, services.GetRequiredService<PlusGatewayStatus>());
    }

    private static Dictionary<string, string?> LiveWith(string key, string? value) =>
        new(GoodLive) { [$"PlusGateway:{key}"] = value };

    [Fact]
    public void No_settings_means_off_without_problems()
    {
        var (services, status) = Setup([]);

        Assert.False(status.Live);
        Assert.Null(status.BaseUrl);
        Assert.Empty(status.Problems);
        Assert.IsType<GatewayOff>(services.GetRequiredService<IPlusGatewayClient>());
    }

    [Theory]
    [InlineData("BaseUrl", "", "BaseUrl must be an absolute")]
    [InlineData("BaseUrl", "not a url", "BaseUrl must be an absolute")]
    [InlineData("BaseUrl", "ftp://gateway.example.com", "BaseUrl must be an absolute")]
    [InlineData("BaseUrl", "http://gateway.example.com", "must use https")]
    [InlineData("ApiKey", "", "ApiKey is missing")]
    [InlineData("HmacSecret", "", "HmacSecret is missing")]
    [InlineData("HmacSecret", "too-short", "shorter than 32")]
    [InlineData("TimeoutSeconds", "0", "TimeoutSeconds must be between")]
    [InlineData("TimeoutSeconds", "61", "TimeoutSeconds must be between")]
    public void A_broken_live_setup_names_the_problem_and_runs_as_off(string key, string value, string expected)
    {
        var (services, status) = Setup(LiveWith(key, value));

        Assert.False(status.Live);
        Assert.Contains(status.Problems, p => p.Contains(expected));
        Assert.IsType<GatewayOff>(services.GetRequiredService<IPlusGatewayClient>());
    }

    [Theory]
    [InlineData("http://localhost:5080")]
    [InlineData("http://127.0.0.1:5080")]
    [InlineData("http://[::1]:5080")]
    [InlineData("https://gateway.example.com")]
    public void Https_or_a_local_address_is_accepted(string baseUrl)
    {
        Assert.Empty(Setup(LiveWith("BaseUrl", baseUrl)).Status.Problems);
    }

    [Fact]
    public void An_unknown_mode_is_a_problem_and_runs_as_off()
    {
        var (services, status) = Setup(new() { ["PlusGateway:Mode"] = "Simulated" });

        Assert.Contains(status.Problems, p => p.Contains("Mode must be"));
        Assert.IsType<GatewayOff>(services.GetRequiredService<IPlusGatewayClient>());
    }

    [Fact]
    public void Problems_never_contain_the_key_or_secret()
    {
        var settings = LiveWith("BaseUrl", "http://gateway.example.com");
        settings["PlusGateway:HmacSecret"] = "short-secret-value";

        var problems = string.Join(" ", Setup(settings).Status.Problems);

        Assert.DoesNotContain("short-secret-value", problems);
        Assert.DoesNotContain(ApiKey, problems);
    }

    [Fact]
    public async Task Every_step_is_unavailable_while_off()
    {
        var off = new GatewayOff();
        var merchant = new GatewayMerchant("MID", "STORE", "Merchant", "TID");

        Assert.False(off.IsAvailable);
        await Assert.ThrowsAsync<PlusGatewayUnavailableException>(() => off.GetBanksAsync(TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<PlusGatewayUnavailableException>(() => off.SendOtpAsync(null!, merchant, "1234567890", "9800000000", DateTime.UtcNow, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<PlusGatewayUnavailableException>(() => off.VerifyOtpAsync(null!, "123456", TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<PlusGatewayUnavailableException>(() => off.CreateQrAsync(null!, merchant, 100, DateTime.UtcNow, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<PlusGatewayUnavailableException>(() => off.CheckPaymentAsync(null!, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Startup_warns_when_off()
    {
        var line = LogStartup(Setup([]).Status);

        Assert.StartsWith("Warning", line);
        Assert.Contains("Plus Gateway is off", line);
    }

    [Fact]
    public void Startup_logs_an_error_for_a_broken_setup_without_the_secret()
    {
        var settings = LiveWith("ApiKey", "");
        var line = LogStartup(Setup(settings).Status);

        Assert.StartsWith("Error", line);
        Assert.Contains("ApiKey is missing", line);
        Assert.DoesNotContain(Secret, line);
    }

    [Fact]
    public void A_good_live_setup_uses_the_gateway()
    {
        var (services, status) = Setup(GoodLive);
        using var scope = services.CreateScope();

        Assert.True(status.Live);
        Assert.Empty(status.Problems);
        Assert.IsType<LivePlusGateway>(scope.ServiceProvider.GetRequiredService<IPlusGatewayClient>());
    }

    [Fact]
    public void Startup_says_where_the_gateway_is_without_the_key_or_secret()
    {
        var line = LogStartup(Setup(GoodLive).Status);

        Assert.StartsWith("Information", line);
        Assert.Contains("Live at https://gateway.example.com", line);
        Assert.DoesNotContain(Secret, line);
        Assert.DoesNotContain(ApiKey, line);
    }

    private static string LogStartup(PlusGatewayStatus status)
    {
        var logs = new CapturingLoggerProvider();
        PlusGatewaySetup.LogStartup(status, logs.Factory().CreateLogger("Startup"));
        return Assert.Single(logs.Lines);
    }
}
