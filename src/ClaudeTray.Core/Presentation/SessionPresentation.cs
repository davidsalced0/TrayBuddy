using System.Globalization;
using ClaudeTray.Core.Settings;
using ClaudeTray.Core.State;

namespace ClaudeTray.Core.Presentation;

/// <summary>The sections of the session window, in display order (they map to status categories).</summary>
public enum StatusGroup
{
    NeedsYou,
    Working,
    Done,
    Idle,
    Problems,
}

public sealed record SessionGroup(StatusGroup Group, IReadOnlyList<SessionState> Sessions);

/// <summary>The details a session row shows, each marked with its own icon.</summary>
public enum DetailKind
{
    PermissionMode,
    WorkingFolder,
    GitBranch,
    GitChanges,
    Memory,
    Subagents,
    BackgroundTasks,
    Headless,
    StepTimer,
    SessionTimer,
}

/// <summary>One detail of a session row, such as its git branch.</summary>
public sealed record SessionDetail(DetailKind Kind, string Text);

/// <summary>Text and grouping rules for the session window (PLAN.md §4.2). Pure, so they are unit-tested.</summary>
public static class SessionPresentation
{
    public static StatusGroup GroupOf(SessionStatus status) => status switch
    {
        SessionStatus.Error or SessionStatus.NeedsPermission or SessionStatus.NeedsAnswer or SessionStatus.PlanReady => StatusGroup.NeedsYou,
        SessionStatus.Thinking or SessionStatus.RunningTool or SessionStatus.WaitingOnSubagents or SessionStatus.Compacting => StatusGroup.Working,
        SessionStatus.Done => StatusGroup.Done,
        SessionStatus.Unresponsive => StatusGroup.Problems,
        _ => StatusGroup.Idle,
    };

    public static string Title(StatusGroup group) => group switch
    {
        StatusGroup.NeedsYou => "NEEDS YOU",
        StatusGroup.Working => "WORKING",
        StatusGroup.Done => "DONE",
        StatusGroup.Idle => "IDLE",
        _ => "PROBLEMS",
    };

    /// <summary>Non-empty groups in display order; most recent status change first within a group. Ended sessions are left out.</summary>
    public static IReadOnlyList<SessionGroup> Group(IEnumerable<SessionState> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        return sessions
            .Where(s => s.Status != SessionStatus.Ended)
            .GroupBy(s => GroupOf(s.Status))
            .OrderBy(g => g.Key)
            .Select(g => new SessionGroup(g.Key, g.OrderByDescending(s => s.StatusSince).ThenBy(s => s.FirstSeenAt).ToList()))
            .ToList();
    }

    /// <summary>
    /// Display name per session id: the project folder, with " (2)", " (3)"… for sessions that
    /// share it, numbered by first-seen order so names don't swap while the window is open.
    /// </summary>
    public static IReadOnlyDictionary<string, string> DisplayNames(IEnumerable<SessionState> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var same in sessions.GroupBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            var n = 0;
            foreach (var s in same.OrderBy(s => s.FirstSeenAt).ThenBy(s => s.SessionId, StringComparer.Ordinal))
            {
                n++;
                names[s.SessionId] = n == 1 ? s.DisplayName : $"{s.DisplayName} ({n})";
            }
        }

        return names;
    }

    /// <summary>"Needs permission · Bash: npm test", or "Finished in 3m 12s" for a finished turn.</summary>
    public static string StatusLine(SessionState s)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (s.Status == SessionStatus.Done)
        {
            return s.LastTurnDuration is { } d ? $"Finished in {Words(d)}" : "Finished";
        }

        var name = s.Status.DisplayName();
        return string.IsNullOrEmpty(s.Detail) ? name : $"{name} · {s.Detail}";
    }

    /// <summary>Facts gathered outside the hook events (git, the process); each is null while unknown.</summary>
    public sealed record SessionExtras(string? GitBranch = null, int? GitChanges = null, MemoryUsage? Memory = null);

    /// <summary>"auto mode", "plan mode"…; null for the default mode or none.</summary>
    public static string? ModeLabel(string? permissionMode) =>
        string.IsNullOrEmpty(permissionMode) || string.Equals(permissionMode, "default", StringComparison.OrdinalIgnoreCase)
            ? null
            : permissionMode switch
            {
                "plan" => "plan mode",
                "auto" => "auto mode",
                "acceptEdits" => "accept edits",
                "bypassPermissions" => "bypass permissions",
                var other => other,
            };

    /// <summary>
    /// The quiet line under a row, in display order: what the user chose to see (permission mode,
    /// working folder, git branch, background work) and "headless" when there is no window.
    /// </summary>
    public static IReadOnlyList<SessionDetail> Details(SessionState s, AppSettings settings, SessionExtras? extras = null)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(settings);
        var parts = new List<SessionDetail>(6);

        if (settings.ShowPermissionMode && ModeLabel(s.PermissionMode) is { } mode)
        {
            parts.Add(new(DetailKind.PermissionMode, mode));
        }

        if (settings.ShowCurrentDirectory && RelativeDirectory(s.LaunchCwd, s.Cwd) is { } dir)
        {
            parts.Add(new(DetailKind.WorkingFolder, dir));
        }

        if (settings.ShowGitBranch && !string.IsNullOrEmpty(extras?.GitBranch))
        {
            parts.Add(new(DetailKind.GitBranch, extras.GitBranch));
        }

        if (settings.ShowBackgroundWork)
        {
            if (s.RunningSubagents.Count > 0)
            {
                parts.Add(new(DetailKind.Subagents, s.RunningSubagents.Count == 1 ? "1 subagent" : $"{s.RunningSubagents.Count} subagents"));
            }

            if (s.RunningShells > 0)
            {
                parts.Add(new(DetailKind.BackgroundTasks, s.RunningShells == 1 ? "1 background task" : $"{s.RunningShells} background tasks"));
            }
        }

        if (s.Terminal == TerminalBinding.None)
        {
            parts.Add(new(DetailKind.Headless, "headless"));
        }

        return parts;
    }

    /// <summary>
    /// A detail in words, for hover text and screen readers, so its icon isn't the only clue:
    /// "Git branch: main". Texts that already say what they are, such as "2 subagents", stay as they are.
    /// </summary>
    public static string Describe(DetailKind kind, string text) => kind switch
    {
        DetailKind.PermissionMode => $"Permission mode: {text}",
        DetailKind.WorkingFolder => $"Working folder: {text}",
        DetailKind.GitBranch => $"Git branch: {text}",
        DetailKind.GitChanges => $"Uncommitted changes: {text}",
        DetailKind.Memory => $"Memory: {text}",
        DetailKind.Headless => "Headless: no terminal window",
        DetailKind.StepTimer => $"Time in this step: {text}",
        DetailKind.SessionTimer => $"Time since this session opened: {text}",
        _ => text,
    };

    /// <summary>The session's own claude.exe memory ("231 MB"), for its spot on the row; empty when hidden or unknown.</summary>
    public static string MemoryText(AppSettings settings, SessionExtras? extras)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.ShowMemory && extras?.Memory is { } m ? Memory(m.OwnBytes) : string.Empty;
    }

    /// <summary>The memory of all Claude Code together ("1.2 GB"), for the window footer; empty when hidden or unknown.</summary>
    public static string TotalMemoryText(AppSettings settings, MemoryUsage? total)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.ShowMemory && total is not null ? Memory(total.TotalBytes) : string.Empty;
    }

    /// <summary>
    /// The uncommitted changes in the working folder, for their own spot on the row:
    /// "5 changes", "1 change" or "clean"; empty when hidden or not (yet) known.
    /// </summary>
    public static string GitChangesText(AppSettings settings, SessionExtras? extras)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.ShowGitChanges && extras?.GitChanges is { } changes
            ? changes switch { 0 => "clean", 1 => "1 change", _ => $"{changes} changes" }
            : string.Empty;
    }

    /// <summary>
    /// Where Claude is now, relative to where it was launched (for example "src\api"); the full path when it
    /// left that folder; null when it is still there or either is unknown.
    /// </summary>
    public static string? RelativeDirectory(string? launch, string? current)
    {
        if (string.IsNullOrEmpty(launch) || string.IsNullOrEmpty(current))
        {
            return null;
        }

        var root = launch.TrimEnd('\\', '/');
        var here = current.TrimEnd('\\', '/');
        if (string.Equals(root, here, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (here.Length > root.Length && here.StartsWith(root, StringComparison.OrdinalIgnoreCase) && here[root.Length] is '\\' or '/')
        {
            return here[(root.Length + 1)..];
        }

        return here;
    }

    /// <summary>"85 MB", "1.2 GB".</summary>
    public static string Memory(long bytes)
    {
        const double Mb = 1024 * 1024;
        var mb = Math.Max(0, bytes) / Mb;
        return mb >= 1024
            ? string.Create(CultureInfo.InvariantCulture, $"{mb / 1024:0.0} GB")
            : string.Create(CultureInfo.InvariantCulture, $"{mb:0} MB");
    }

    /// <summary>
    /// The step timer: time in the current status, while there is a step going on (working, or
    /// waiting for the user). Empty for idle, done and finished sessions, whose row already says so.
    /// </summary>
    public static string StepClock(SessionState s, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(s);
        return s.Status.IsWorking() || s.Status.IsWaitingForUser() ? Clock(now - s.StatusSince) : string.Empty;
    }

    /// <summary>How long the session has been open.</summary>
    public static string SessionClock(SessionState s, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Clock(now - s.OpenedAt);
    }

    /// <summary>A time as a clock: "00:41", "12:05", "1:02:03".</summary>
    public static string Clock(TimeSpan elapsed)
    {
        var t = elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed;
        return t.TotalHours >= 1
            ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
            : $"{t.Minutes:00}:{t.Seconds:00}";
    }

    /// <summary>A duration in words: "45s", "3m 12s", "1h 5m".</summary>
    public static string Words(TimeSpan d)
    {
        var t = d < TimeSpan.Zero ? TimeSpan.Zero : d;
        if (t.TotalHours >= 1)
        {
            return $"{(int)t.TotalHours}h {t.Minutes}m";
        }

        return t.TotalMinutes >= 1 ? $"{t.Minutes}m {t.Seconds}s" : $"{t.Seconds}s";
    }

    /// <summary>"3 hidden sessions", or "Showing headless sessions" when they are shown; empty when there is nothing to say.</summary>
    public static string HiddenSessionsText(int hiddenCount, bool showingAll, int headlessShown) =>
        showingAll
            ? (headlessShown > 0 ? "Showing headless sessions" : string.Empty)
            : hiddenCount switch
            {
                0 => string.Empty,
                1 => "1 hidden session",
                _ => $"{hiddenCount} hidden sessions",
            };
}
