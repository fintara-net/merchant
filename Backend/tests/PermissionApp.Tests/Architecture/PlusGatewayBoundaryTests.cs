using PermissionApp.Application.Features.Lending.Gateway;
using PermissionApp.Infrastructure.PlusGateway;

namespace PermissionApp.Tests.Architecture;

/// <summary>
/// Only Infrastructure/PlusGateway knows the gateway (its HTTP, JSON and signing). Everything else
/// sees our own types, so a change at the gateway stays in that one folder.
/// </summary>
public sealed class PlusGatewayBoundaryTests
{
    private static string SourceRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Application")))
        {
            dir = dir.Parent;
        }
        return dir is null
            ? throw new InvalidOperationException("Can't find Backend/src from the test output folder.")
            : Path.Combine(dir.FullName, "src");
    }

    private static IEnumerable<(string File, string Text)> Sources() =>
        Directory.EnumerateFiles(SourceRoot(), "*.cs", SearchOption.AllDirectories)
            .Select(f => (Path.GetRelativePath(SourceRoot(), f).Replace('\\', '/'), f))
            .Where(f => !f.Item1.Contains("/obj/") && !f.Item1.Contains("/bin/") && !f.Item1.Contains("/Migrations/"))
            .Select(f => (f.Item1, File.ReadAllText(f.f)));

    [Fact]
    public void Only_the_gateway_folder_uses_its_wire_signing_and_live_code()
    {
        var leaks = Sources()
            .Where(s => !s.File.StartsWith("Infrastructure/PlusGateway/"))
            .Where(s => s.Text.Contains("PlusGateway.Wire") || s.Text.Contains("PlusGateway.Signing") || s.Text.Contains("PlusGateway.Live"))
            .Select(s => s.File)
            .ToList();

        Assert.Empty(leaks);
    }

    [Fact]
    public void Lending_has_no_http_or_json()
    {
        string[] banned = ["HttpClient", "System.Net.Http", "System.Text.Json", "JsonPropertyName"];
        var leaks = Sources()
            .Where(s => s.File.StartsWith("Application/Features/Lending/"))
            .Where(s => banned.Any(s.Text.Contains))
            .Select(s => s.File)
            .ToList();

        Assert.Empty(leaks);
    }

    [Fact]
    public void Every_gateway_client_lives_in_the_gateway_folder()
    {
        var clients = typeof(PlusGatewaySetup).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IPlusGatewayClient).IsAssignableFrom(t))
            .ToList();

        Assert.NotEmpty(clients);
        Assert.All(clients, t => Assert.StartsWith("PermissionApp.Infrastructure.PlusGateway", t.Namespace));
    }
}
