namespace PermissionApp.Tests.Architecture;

/// <summary>Checks on the source itself, for mistakes the compiler doesn't report here.</summary>
public sealed class DocCommentTests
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

    /// <summary>
    /// Code inserted between a member and its comment leaves two summaries on the wrong member
    /// (the next one) and none on the right one.
    /// </summary>
    [Fact]
    public void No_member_has_more_than_one_summary()
    {
        var problems = new List<string>();
        foreach (var file in Directory.EnumerateFiles(SourceRoot(), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;

            var lines = File.ReadAllLines(file);
            var summaries = 0;
            for (var i = 0; i < lines.Length; i++)
            {
                if (!lines[i].TrimStart().StartsWith("///"))
                {
                    summaries = 0;
                    continue;
                }
                if (lines[i].Contains("<summary>") && ++summaries == 2)
                {
                    problems.Add($"{Path.GetRelativePath(SourceRoot(), file)}:{i + 1}");
                }
            }
        }

        Assert.True(problems.Count == 0, "More than one <summary> on a member: " + string.Join(", ", problems));
    }
}
