using ClaudeTray.Core.Events;

namespace ClaudeTray.Core.State;

/// <summary>What happened to one session after an input.</summary>
public sealed record SessionUpdate(SessionState Session, Transition Transition, bool Removed = false);

/// <summary>
/// Keeps every known session and routes inputs to <see cref="SessionStateMachine"/>.
/// Handles the cross-session rules: <c>/clear</c> replacing a session, resume, process
/// exit and pruning. Not thread-safe: call it from one thread (the app's UI thread).
/// </summary>
public sealed class SessionTracker
{
    private readonly Dictionary<string, SessionState> _sessions = new(StringComparer.Ordinal);

    /// <summary>How long an ended session stays in the list (zero: it is removed at once).</summary>
    public TimeSpan EndedRetention { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>How long an unresponsive session (process gone) stays in the list.</summary>
    public TimeSpan UnresponsiveRetention { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// How long a tool permission may wait without <c>Notification(permission_prompt)</c> before
    /// it is taken as approved. Claude Code sends that notification 6.0 s after the dialog appears
    /// when nobody touches it (measured), so this leaves 2 s of margin.
    /// </summary>
    public TimeSpan PermissionAnsweredAfter { get; init; } = TimeSpan.FromSeconds(8);

    public int Count => _sessions.Count;

    /// <summary>
    /// Show every session, including headless (<c>claude -p</c>) and editor-hosted ones.
    /// Off by default: only sessions in a terminal window are shown and counted.
    /// </summary>
    public bool ShowAllSessions { get; set; }

    /// <summary>All tracked sessions, ordered for display: most urgent first, then most recently changed.</summary>
    public IReadOnlyList<SessionState> Sessions =>
        _sessions.Values
            .OrderByDescending(s => s.Status.Priority())
            .ThenByDescending(s => s.StatusSince)
            .ToList();

    /// <summary>The sessions the tray shows, honoring <see cref="ShowAllSessions"/>.</summary>
    public IReadOnlyList<SessionState> VisibleSessions => Sessions.Where(IsVisible).ToList();

    /// <summary>Live sessions known to have no terminal window and therefore hidden (0 when all are shown).</summary>
    public int HiddenCount => ShowAllSessions ? 0 : _sessions.Values.Count(s => s.Terminal == TerminalBinding.None && s.Status != SessionStatus.Ended);

    /// <summary>Sessions whose terminal window hasn't been looked up yet.</summary>
    public IReadOnlyList<SessionState> PendingTerminalLookups =>
        _sessions.Values.Where(s => s.Terminal == TerminalBinding.Unknown && s.ClaudePid is not null && s.Status != SessionStatus.Ended).ToList();

    public SessionState? Find(string sessionId) => _sessions.GetValueOrDefault(sessionId);

    /// <summary>Applies a hook event. Returns every session that changed or was removed.</summary>
    public IReadOnlyList<SessionUpdate> Apply(HookEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var updates = new List<SessionUpdate>();

        if (e.Name == HookEventNames.SessionStart && e.ClaudePid is { } pid)
        {
            // One claude.exe runs one session at a time: a new SessionStart (after /clear, or
            // after a lost SessionEnd) replaces whatever else that process was running.
            foreach (var other in _sessions.Values.Where(o => o.SessionId != e.SessionId && SameProcess(o, pid, e.ClaudeStart)).ToList())
            {
                _sessions.Remove(other.SessionId);
                updates.Add(new SessionUpdate(other, new Transition(other.Status, SessionStatus.Ended), Removed: true));
            }
        }

        if (!_sessions.TryGetValue(e.SessionId, out var session))
        {
            session = new SessionState(e.SessionId, e.Timestamp);
            _sessions.Add(e.SessionId, session);
        }

        var transition = SessionStateMachine.Apply(session, e);

        // After /clear the next SessionStart follows at once; don't show an "ended" row meanwhile.
        if (session.Status == SessionStatus.Ended
            && (EndedRetention <= TimeSpan.Zero || string.Equals(session.EndReason, HookValues.EndReason.Clear, StringComparison.Ordinal)))
        {
            _sessions.Remove(session.SessionId);
            updates.Add(new SessionUpdate(session, transition, Removed: true));
        }
        else
        {
            updates.Add(new SessionUpdate(session, transition));
        }

        return updates;
    }

    /// <summary>The user looked at a session (clicked its row or its notification).</summary>
    public SessionUpdate? MarkSeen(string sessionId, DateTimeOffset now) =>
        _sessions.TryGetValue(sessionId, out var s) ? new SessionUpdate(s, SessionStateMachine.MarkSeen(s, now)) : null;

    /// <summary>
    /// A terminal window came to the front: every finished session it hosts counts as seen.
    /// Only used with <see cref="Settings.AppSettings.MarkSeenOnTerminalFocus"/>. A window can hold
    /// several tabs, so this can't tell which of its sessions the user actually looked at.
    /// </summary>
    public IReadOnlyList<SessionUpdate> MarkSeenInWindow(long terminalWindow, DateTimeOffset now) =>
        _sessions.Values
            .Where(s => s.TerminalWindow == terminalWindow)
            .Select(s => new SessionUpdate(s, SessionStateMachine.MarkSeen(s, now)))
            .Where(u => u.Transition.Changed)
            .ToList();

    /// <summary>
    /// Marks every session seen. Not used by the app: opening the session window deliberately
    /// changes no state (PLAN.md §8.3).
    /// </summary>
    public IReadOnlyList<SessionUpdate> MarkAllSeen(DateTimeOffset now) =>
        _sessions.Values.Select(s => new SessionUpdate(s, SessionStateMachine.MarkSeen(s, now))).Where(u => u.Transition.Changed).ToList();

    /// <summary>The session's transcript shows a user interrupt (Esc or denied permission).</summary>
    public SessionUpdate? ReportInterrupt(string sessionId, DateTimeOffset now) =>
        _sessions.TryGetValue(sessionId, out var s) ? new SessionUpdate(s, SessionStateMachine.ApplyInterrupt(s, now)) : null;

    /// <summary>A claude.exe process exited. Pass its start time when known, to ignore reused PIDs.</summary>
    public IReadOnlyList<SessionUpdate> ReportProcessExited(int claudePid, DateTimeOffset? claudeStart, DateTimeOffset now) =>
        _sessions.Values
            .Where(s => SameProcess(s, claudePid, claudeStart))
            .Select(s => new SessionUpdate(s, SessionStateMachine.MarkProcessExited(s, now)))
            .Where(u => u.Transition.Changed)
            .ToList();

    /// <summary>
    /// Takes tool permissions that waited <see cref="PermissionAnsweredAfter"/> without Claude Code
    /// saying they're still waiting as approved (see <see cref="SessionStateMachine.AssumePermissionAnswered"/>).
    /// Call it about once a second.
    /// </summary>
    public IReadOnlyList<SessionUpdate> AssumePermissionsAnswered(DateTimeOffset now) =>
        _sessions.Values
            .Select(s => new SessionUpdate(s, SessionStateMachine.AssumePermissionAnswered(s, now, PermissionAnsweredAfter)))
            .Where(u => u.Transition.Changed)
            .ToList();

    /// <summary>Removes ended and unresponsive sessions whose retention has passed.</summary>
    public IReadOnlyList<SessionUpdate> Prune(DateTimeOffset now)
    {
        var expired = _sessions.Values.Where(s =>
            (s.Status == SessionStatus.Ended && now - s.StatusSince >= EndedRetention) ||
            (s.Status == SessionStatus.Unresponsive && now - s.StatusSince >= UnresponsiveRetention)).ToList();

        foreach (var s in expired)
        {
            _sessions.Remove(s.SessionId);
        }

        return expired.Select(s => new SessionUpdate(s, new Transition(s.Status, s.Status), Removed: true)).ToList();
    }

    /// <summary>Removes a session on request (e.g. "Remove from list").</summary>
    public bool Remove(string sessionId) => _sessions.Remove(sessionId);

    /// <summary>
    /// Records the result of looking up the terminal window of a claude.exe process
    /// (<paramref name="window"/> null = no terminal window). Returns the sessions it applied to.
    /// </summary>
    public IReadOnlyList<SessionState> SetTerminalWindow(int claudePid, DateTimeOffset? claudeStart, long? window)
    {
        var matched = _sessions.Values.Where(s => SameProcess(s, claudePid, claudeStart)).ToList();
        foreach (var s in matched)
        {
            s.Terminal = window is null ? TerminalBinding.None : TerminalBinding.Attached;
            s.TerminalWindow = window;
        }

        return matched;
    }

    public bool IsVisible(SessionState session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return ShowAllSessions || session.IsInteractiveTerminalSession;
    }

    /// <summary>Aggregate of the visible sessions (what the tray icon shows).</summary>
    public AggregateStatus Aggregate() => AggregateStatus.From(_sessions.Values.Where(IsVisible));

    private static bool SameProcess(SessionState s, int pid, DateTimeOffset? start) =>
        s.ClaudePid == pid && (start is null || s.ClaudeStart is null || s.ClaudeStart == start);
}
