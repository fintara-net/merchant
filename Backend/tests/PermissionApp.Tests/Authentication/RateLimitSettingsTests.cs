using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PermissionApp.WebApi.RateLimiting;

namespace PermissionApp.Tests.Authentication;

/// <summary>The rate limits come from appsettings "RateLimits"; missing values keep the defaults.</summary>
public sealed class RateLimitSettingsTests
{
    private static IConfiguration Config(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static RateLimitSettings Bind(Dictionary<string, string?> values) =>
        Config(values).GetSection(RateLimitSettings.SectionName).Get<RateLimitSettings>() ?? new();

    [Fact]
    public void Without_the_section_the_limits_are_the_previous_fixed_ones()
    {
        var limits = Bind([]);

        Assert.Equal((10, 60), (limits.Login.PermitLimit, limits.Login.WindowSeconds));
        Assert.Equal((60, 60), (limits.Auth.PermitLimit, limits.Auth.WindowSeconds));
        Assert.Equal((10, 600), (limits.LoanRequest.PermitLimit, limits.LoanRequest.WindowSeconds));
        Assert.Equal((20, 600), (limits.LoanConfirmation.PermitLimit, limits.LoanConfirmation.WindowSeconds));
    }

    [Fact]
    public void The_shipped_appsettings_matches_the_defaults()
    {
        var file = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .Build();
        var shipped = file.GetSection(RateLimitSettings.SectionName).Get<RateLimitSettings>();
        var defaults = new RateLimitSettings();

        Assert.NotNull(shipped);
        foreach (var (a, b) in new[]
                 {
                     (shipped.Login, defaults.Login), (shipped.Auth, defaults.Auth),
                     (shipped.LoanRequest, defaults.LoanRequest), (shipped.LoanConfirmation, defaults.LoanConfirmation),
                 })
        {
            Assert.Equal((b.PermitLimit, b.WindowSeconds), (a.PermitLimit, a.WindowSeconds));
        }
    }

    [Fact]
    public void Setting_one_value_keeps_the_rest()
    {
        var limits = Bind(new() { ["RateLimits:Login:PermitLimit"] = "30" });

        Assert.Equal(30, limits.Login.PermitLimit);
        Assert.Equal(60, limits.Login.WindowSeconds);
        Assert.Equal(10, limits.LoanRequest.PermitLimit);
    }

    [Theory]
    [InlineData("RateLimits:Login:PermitLimit", "0")]
    [InlineData("RateLimits:Auth:WindowSeconds", "0")]
    [InlineData("RateLimits:LoanRequest:PermitLimit", "-1")]
    [InlineData("RateLimits:LoanConfirmation:WindowSeconds", "-5")]
    public void A_limit_below_one_stops_startup(string key, string value)
    {
        var services = new ServiceCollection();

        var error = Assert.Throws<InvalidOperationException>(
            () => services.AddAuthRateLimiting(Config(new() { [key] = value })));

        Assert.Contains(key.Split(':')[1], error.Message);
    }
}
