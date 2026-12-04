namespace ClaudeTray.Core.Presentation;

/// <summary>What <c>git status --porcelain=v1 --branch</c> says about a working folder.</summary>
public sealed record GitSnapshot(string? Branch, int Changes);

/// <summary>Reads the output of <c>git status --porcelain=v1 --branch</c>. Pure, so it is unit-tested.</summary>
public static class GitStatusParser
{
    /// <summary>The branch (or "HEAD" when detached) and the number of changed or untracked files.</summary>
    public static GitSnapshot Parse(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        string? branch = null;
        var changes = 0;

        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var text = line.TrimEnd('\r');
            if (text.StartsWith("## ", StringComparison.Ordinal))
            {
                branch = BranchOf(text[3..]);
            }
            else if (text.Length > 2)
            {
                changes++;
            }
        }

        return new GitSnapshot(branch, changes);
    }

    private static string? BranchOf(string header)
    {
        const string NoCommits = "No commits yet on ";
        const string Initial = "Initial commit on ";
        if (header.StartsWith(NoCommits, StringComparison.Ordinal))
        {
            return header[NoCommits.Length..];
        }

        if (header.StartsWith(Initial, StringComparison.Ordinal))
        {
            return header[Initial.Length..];
        }

        if (header.StartsWith("HEAD (no branch)", StringComparison.Ordinal))
        {
            return "HEAD";
        }

        // "main...origin/main [ahead 1]": the local name ends at the first "..."; a branch name can't contain it.
        var end = header.IndexOf("...", StringComparison.Ordinal);
        if (end < 0)
        {
            end = header.IndexOf(' ', StringComparison.Ordinal);
        }

        var name = end < 0 ? header : header[..end];
        return name.Length > 0 ? name : null;
    }
}
