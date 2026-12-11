namespace PermissionApp.Tests.Architecture;

/// <summary>
/// UAT runs PostgreSQL 10, while development and these tests use a newer one, so SQL that only
/// newer versions understand passes here and breaks startup there. Hand-written SQL (migrations
/// and raw queries) must stay within PostgreSQL 10.
/// </summary>
public sealed class PostgresVersionTests
{
    /// <summary>What each needs: the version that added it, and what to use instead.</summary>
    private static readonly (string Sql, string Problem)[] TooNew =
    [
        ("gen_random_uuid(", "built in from PostgreSQL 13; use md5(random()::text || clock_timestamp()::text)::uuid"),
        ("NULLS NOT DISTINCT", "PostgreSQL 15"),
        ("MERGE INTO", "PostgreSQL 15"),
        ("GENERATED ALWAYS AS", "generated columns need PostgreSQL 12"),
        ("stored: true", "generated columns need PostgreSQL 12"),
        ("INCLUDE (", "covering indexes need PostgreSQL 11"),
        ("CREATE PROCEDURE", "PostgreSQL 11"),
        ("jsonb_path_", "PostgreSQL 12"),
        ("IS JSON", "PostgreSQL 16"),
    ];

    private static string InfrastructureRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Infrastructure")))
        {
            dir = dir.Parent;
        }
        return dir is null
            ? throw new InvalidOperationException("Can't find Backend/src from the test output folder.")
            : Path.Combine(dir.FullName, "src", "Infrastructure");
    }

    [Fact]
    public void Hand_written_SQL_runs_on_PostgreSQL_10()
    {
        var problems = new List<string>();
        foreach (var file in Directory.EnumerateFiles(InfrastructureRoot(), "*.cs", SearchOption.AllDirectories))
        {
            // Designer files and the snapshot are EF's own model code, not SQL
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                || file.EndsWith(".Designer.cs", StringComparison.Ordinal)
                || file.EndsWith("ModelSnapshot.cs", StringComparison.Ordinal)) continue;

            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                foreach (var (sql, problem) in TooNew)
                {
                    if (lines[i].Contains(sql, StringComparison.OrdinalIgnoreCase)
                        && !lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal))
                    {
                        problems.Add($"{Path.GetFileName(file)}:{i + 1}: {sql} ({problem})");
                    }
                }
            }
        }

        Assert.True(problems.Count == 0, "SQL too new for PostgreSQL 10:\n" + string.Join("\n", problems));
    }
}
