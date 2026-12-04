using ClaudeTray.Core.Settings;
using ClaudeTray.Core.State;

namespace ClaudeTray.Core.Notifications;

/// <summary>What a notification is about.</summary>
public enum ToastKind
{
    NeedsPermission,
    NeedsAnswer,
    PlanReady,
    Error,
    Done,
}

/// <summary>A notification to show now. <paramref name="Silent"/>: update Action Center without a pop-up.</summary>
public sealed record ToastRequest(string SessionId, ToastKind Kind, bool Silent);

/// <summary>
/// Decides when a session deserves a notification (PLAN.md §4.4). Pure: the caller feeds it every
/// session update and asks it, on a timer, which notifications are due.
/// <list type="bullet">
/// <item>Permission, question and plan wait <see cref="AppSettings.NotificationDelaySeconds"/>
/// first, and are dropped if the user acts meanwhile (the usual case). Permission and plan also
/// wait for Claude Code to confirm the dialog is still waiting (<see cref="WaitsForConfirmation"/>).</item>
/// <item>Errors are notified at once; finished turns at once, only when they took long enough.</item>
/// <item>A shown notification is withdrawn when its session leaves the status it was about.</item>
/// <item>A second notification for a session within <see cref="Cooldown"/> is silent: it replaces
/// the first in Action Center but doesn't pop up again.</item>
/// </list>
/// Not thread-safe: call it from one thread.
/// </summary>
public sealed class ToastPlanner
{
    private readonly Dictionary<string, Pending> _pending = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SessionStatus> _shown = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _lastPopup = new(StringComparer.Ordinal);

    /// <summary>Minimum time between two pop-ups for the same session.</summary>
    public TimeSpan Cooldown { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>Some notification is waiting for its time; keep calling <see cref="Due"/>.</summary>
    public bool HasPending => _pending.Count > 0;

    public static ToastKind? KindFor(SessionStatus status) => status switch
    {
        SessionStatus.NeedsPermission => ToastKind.NeedsPermission,
        SessionStatus.NeedsAnswer => ToastKind.NeedsAnswer,
        SessionStatus.PlanReady => ToastKind.PlanReady,
        SessionStatus.Error => ToastKind.Error,
        SessionStatus.Done => ToastKind.Done,
        _ => null,
    };

    /// <summary>
    /// Permission and plan notifications also wait for Claude Code's own
    /// <c>Notification(permission_prompt)</c>, sent only while the dialog is unanswered and
    /// untouched for 6 s. Without it, approving a long-running tool would still be notified (its
    /// <c>PostToolUse</c> comes only when it finishes), and so would a user busy in the dialog.
    /// Questions (AskUserQuestion) never get that notification, so they rely on the delay alone.
    /// </summary>
    public static bool WaitsForConfirmation(ToastKind kind) => kind is ToastKind.NeedsPermission or ToastKind.PlanReady;

    public static bool IsEnabled(ToastKind kind, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return kind switch
        {
            ToastKind.Error => settings.NotifyErrors,
            ToastKind.Done => settings.NotifyDone,
            _ => settings.NotifyNeedsYou,
        };
    }

    /// <summary>
    /// Records a session update. Returns true when the notification already shown for this
    /// session is out of date (the user acted, or the session is gone) and should be withdrawn.
    /// </summary>
    public bool Observe(SessionUpdate update, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(update);
        ArgumentNullException.ThrowIfNull(settings);
        var s = update.Session;
        var id = s.SessionId;

        if (update.Removed)
        {
            _pending.Remove(id);
            _lastPopup.Remove(id);
            return _shown.Remove(id);
        }

        var withdraw = _shown.TryGetValue(id, out var shownFor) && shownFor != s.Status && _shown.Remove(id);

        if (_pending.TryGetValue(id, out var pending) && !pending.Matches(s))
        {
            _pending.Remove(id);
        }

        if (update.Transition.Changed && KindFor(s.Status) is { } kind)
        {
            var delay = kind switch
            {
                ToastKind.NeedsPermission or ToastKind.NeedsAnswer or ToastKind.PlanReady => TimeSpan.FromSeconds(Math.Max(0, settings.NotificationDelaySeconds)),
                _ => TimeSpan.Zero,
            };

            var worthIt = kind != ToastKind.Done
                || s.LastTurnDuration >= TimeSpan.FromSeconds(Math.Max(0, settings.DoneNotificationMinSeconds));
            if (worthIt)
            {
                _pending[id] = new Pending(kind, s.Status, s.StatusSince, s.StatusSince + delay);
            }
        }

        return withdraw;
    }

    /// <summary>
    /// Notifications whose time has come. Each is checked again first: the session must still be
    /// in the same status, the kind enabled, Do not disturb off, and <paramref name="suppress"/>
    /// false (the caller's checks, e.g. the session is hidden or its terminal is in front).
    /// </summary>
    public IReadOnlyList<ToastRequest> Due(DateTimeOffset now, AppSettings settings, Func<string, SessionState?> find, Func<SessionState, bool> suppress)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(find);
        ArgumentNullException.ThrowIfNull(suppress);

        var due = _pending.Where(p => p.Value.DueAt <= now).ToList();
        var result = new List<ToastRequest>(due.Count);
        foreach (var (id, p) in due)
        {
            if (WaitsForConfirmation(p.Kind) && find(id) is { AttentionNotified: false } waiting && p.Matches(waiting))
            {
                continue; // Still pending: Claude Code hasn't said the dialog is waiting yet.
            }

            _pending.Remove(id);
            if (find(id) is not { } s || !p.Matches(s) || !IsEnabled(p.Kind, settings)
                || DoNotDisturb.IsActive(settings, now) || suppress(s))
            {
                continue;
            }

            var silent = _lastPopup.TryGetValue(id, out var last) && now - last < Cooldown;
            if (!silent)
            {
                _lastPopup[id] = now;
            }

            _shown[id] = p.Status;
            result.Add(new ToastRequest(id, p.Kind, silent));
        }

        return result;
    }

    /// <summary>Forgets a notification the user clicked or dismissed.</summary>
    public void Forget(string sessionId) => _shown.Remove(sessionId);

    private sealed record Pending(ToastKind Kind, SessionStatus Status, DateTimeOffset StatusSince, DateTimeOffset DueAt)
    {
        // Same episode: same status entered at the same moment (not left and re-entered meanwhile).
        public bool Matches(SessionState s) => s.Status == Status && s.StatusSince == StatusSince;
    }
}
