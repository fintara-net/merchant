using System.Text.RegularExpressions;

namespace PermissionApp.Tests.Architecture;

/// <summary>
/// Loans are only read through a scope (merchant, and outlets for branch and outlet managers).
/// These rules keep a new query from skipping it.
/// </summary>
public sealed class LoanScopingRuleTests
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

    private static IEnumerable<(string File, int Line, string Text)> SourceLines()
    {
        foreach (var file in Directory.EnumerateFiles(SourceRoot(), "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(SourceRoot(), file).Replace('\\', '/');
            if (relative.Contains("/obj/") || relative.Contains("/Migrations/")) continue;
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++) yield return (relative, i + 1, lines[i]);
        }
    }

    /// <summary>
    /// The loans table is touched in three known places only: adding one, the store's GetAsync (used
    /// only by GetScopedAsync, below) and the store's Scoped query. Onboarding checks whether an
    /// outlet has any (no loan data leaves it).
    /// </summary>
    [Fact]
    public void The_loans_table_is_only_queried_through_the_scoped_store()
    {
        var allowed = new Dictionary<string, int>
        {
            ["Infrastructure/Persistence/EfLoanStore.cs"] = 3,
            ["Infrastructure/Persistence/EfMerchantOnboardingStore.cs"] = 1,
        };
        var uses = SourceLines()
            .Where(l => Regex.IsMatch(l.Text, @"\.LoanApplications\b") && !l.File.EndsWith("AppDbContext.cs"))
            .GroupBy(l => l.File)
            .ToDictionary(g => g.Key, g => g.ToList());

        var problems = uses.Where(u => allowed.GetValueOrDefault(u.Key) != u.Value.Count)
            .SelectMany(u => u.Value.Select(l => $"{l.File}:{l.Line}: {l.Text.Trim()}"))
            .ToList();
        Assert.True(problems.Count == 0, "New use of the loans table; go through EfLoanStore.Scoped:\n" + string.Join("\n", problems));

        var store = File.ReadAllText(Path.Combine(SourceRoot(), "Infrastructure/Persistence/EfLoanStore.cs"));
        // Every list/summary query starts from Scoped(...)
        Assert.Matches(@"IQueryable<LoanApplication> Scoped\(LoanScope scope\)", store);
    }

    /// <summary>An application by id comes only from GetScopedAsync, which checks merchant and outlet.</summary>
    [Fact]
    public void A_loan_by_id_is_only_loaded_in_GetScopedAsync()
    {
        var calls = SourceLines().Where(l => l.File.StartsWith("Application/") && Regex.IsMatch(l.Text, @"\bstore\.GetAsync\(")).ToList();

        var service = File.ReadAllLines(Path.Combine(SourceRoot(), "Application/Features/Lending/Applications/LoanApplicationService.cs"));
        var owner = Array.FindLastIndex(service, calls.Single().Line - 1, l => Regex.IsMatch(l, @"^\s+(private|public|internal) "));
        Assert.Contains("GetScopedAsync(", service[owner]);
    }
}
