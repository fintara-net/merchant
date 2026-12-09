using System.Text.RegularExpressions;

namespace PermissionApp.Tests.Architecture;

/// <summary>
/// What a merchant user sees comes from where they work (UserBranches), chosen per user in User
/// Management, never from their role. Roles.Level is an unused column left from an earlier design.
/// </summary>
public sealed class PlaceScopingRuleTests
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

    [Fact]
    public void RoleLevel_is_not_read_for_scoping()
    {
        var problems = new List<string>();
        foreach (var file in Directory.EnumerateFiles(SourceRoot(), "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(SourceRoot(), file).Replace('\\', '/');
            // The entity and its mapping keep the column; migrations describe it
            if (relative.Contains("/obj/") || relative.Contains("/Migrations/")
                || relative == "Domain/Entities/Role.cs" || relative.EndsWith("RoleConfiguration.cs")) continue;
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                // A role's Level, or anything setting it
                if (Regex.IsMatch(lines[i], @"\b(role|r|Role)\.Level\b|\.SetLevel\(|=> r\.Level|\(_, r\) => r\.Level"))
                {
                    problems.Add($"{relative}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }
        Assert.True(problems.Count == 0, "Scope must come from where the user works, not the role:\n" + string.Join("\n", problems));
    }
}
