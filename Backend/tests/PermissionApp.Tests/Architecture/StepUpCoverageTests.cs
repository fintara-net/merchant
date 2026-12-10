using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using PermissionApp.WebApi;
using PermissionApp.WebApi.Authentication;

namespace PermissionApp.Tests.Architecture;

/// <summary>
/// Required rule: every endpoint that changes something needs a recent 2FA check, unless it is
/// on the exemption list below. A new write endpoint is covered without doing anything; making
/// one exempt means adding it here too, where a reviewer sees it.
/// </summary>
public sealed class StepUpCoverageTests
{
    /// <summary>The only write endpoints that work without a recent 2FA check, and why.</summary>
    private static readonly HashSet<string> Exempt =
    [
        // Signing in and out, and keeping the session alive
        "AuthController.Login",
        "AuthController.LoginTwoFactor",
        "AuthController.RefreshToken",
        "AuthController.Logout",
        // The forced first password change comes before any 2FA
        "MePasswordController.Change",
        // Setting up and verifying 2FA can't need 2FA; new recovery codes ask for a code themselves
        "MeTwoFactorController.Setup",
        "MeTwoFactorController.Confirm",
        "MeTwoFactorController.Verify",
        "MeTwoFactorController.RegenerateRecoveryCodes",
    ];

    private static readonly Assembly WebApi = typeof(StepUpFilter).Assembly;

    private static IEnumerable<(string Name, MethodInfo Action)> Actions() =>
        from controller in WebApi.GetTypes()
        where typeof(ControllerBase).IsAssignableFrom(controller) && !controller.IsAbstract
        from action in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        where !action.IsSpecialName && action.GetCustomAttribute<NonActionAttribute>() is null
        select ($"{controller.Name}.{action.Name}", action);

    private static IEnumerable<string> MethodsOf(MethodInfo action) =>
        action.GetCustomAttributes<HttpMethodAttribute>(inherit: true).SelectMany(a => a.HttpMethods);

    private static bool IsExempt(MethodInfo action) =>
        action.GetCustomAttribute<StepUpExemptAttribute>() is not null
        || action.DeclaringType!.GetCustomAttribute<StepUpExemptAttribute>(inherit: true) is not null;

    [Fact]
    public void Every_write_endpoint_needs_a_recent_2fa_check_or_is_a_listed_exemption()
    {
        var writes = Actions()
            .Where(a => MethodsOf(a.Action).Any(m => m is not ("GET" or "HEAD" or "OPTIONS")))
            .ToList();
        Assert.True(writes.Count > 40, $"Found only {writes.Count} write endpoints: is the scan still finding the controllers?");

        var exempt = writes.Where(w => IsExempt(w.Action)).Select(w => w.Name).ToHashSet();

        Assert.Empty(exempt.Except(Exempt)); // exempt in code but not listed here
        Assert.Empty(Exempt.Except(exempt)); // listed here but no longer exempt (or renamed)
    }

    [Fact]
    public void No_read_endpoint_is_marked_exempt()
    {
        var readsMarked = Actions()
            .Where(a => a.Action.GetCustomAttribute<StepUpExemptAttribute>() is not null)
            .Where(a => MethodsOf(a.Action).All(m => m is "GET" or "HEAD"))
            .Select(a => a.Name);

        Assert.Empty(readsMarked);
    }

    [Fact]
    public void Every_action_names_its_http_method()
    {
        // An action without one answers every method, POST included, unnoticed by the rule above
        var unnamed = Actions().Where(a => !MethodsOf(a.Action).Any()).Select(a => a.Name);

        Assert.Empty(unnamed);
    }

    [Fact]
    public void The_check_runs_for_every_controller()
    {
        var options = new MvcOptions();
        MvcSetup.Configure(options);

        Assert.Contains(options.Filters, f => f is TypeFilterAttribute t && t.ImplementationType == typeof(StepUpFilter));
    }

    [Fact]
    public void Program_uses_that_setup_and_maps_no_write_endpoints_outside_controllers()
    {
        var program = File.ReadAllText(Path.Combine(SourceRoot(), "src", "WebApi", "Program.cs"));

        Assert.Contains("AddControllers(MvcSetup.Configure)", program);
        Assert.DoesNotMatch(new Regex(@"\.Map(Post|Put|Patch|Delete|Methods)\b"), program);
    }

    private static string SourceRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "WebApi")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new DirectoryNotFoundException("Backend folder not found");
    }
}
