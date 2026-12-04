namespace ClaudeTray.Core.Presentation;

/// <summary>
/// Which Windows Terminal tab holds a session. A tab is named after the console title of the
/// program in its focused pane, so claude.exe's console title names its tab. Pure, so it is unit-tested.
/// </summary>
public static class TerminalTabs
{
    /// <summary>
    /// The index of the only tab named <paramref name="title"/>, or null when none or several
    /// are (two fresh "✳ Claude Code" sessions, say): a guess could pick the wrong session.
    /// </summary>
    public static int? UniqueMatch(IReadOnlyList<string> tabNames, string? title)
    {
        ArgumentNullException.ThrowIfNull(tabNames);
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        int? found = null;
        for (var i = 0; i < tabNames.Count; i++)
        {
            if (!string.Equals(tabNames[i], title, StringComparison.Ordinal))
            {
                continue;
            }

            if (found is not null)
            {
                return null;
            }

            found = i;
        }

        return found;
    }

    /// <summary>A title no other tab has, set for a moment to find the session's tab when titles collide.</summary>
    public static string MarkerTitle(Guid id) => $"ClaudeTray {id:N}";
}
