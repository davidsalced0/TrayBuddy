using ClaudeTray.Core.Events;

namespace ClaudeTray.Core.Ipc;

public enum JournalAction
{
    /// <summary>Add the event to the session's journal.</summary>
    Append,

    /// <summary>Start the journal over with just this event.</summary>
    Replace,

    /// <summary>The session is over: remove its journal.</summary>
    Delete,
}

/// <summary>
/// Keeps each session journal short. Replaying the journal through the state machine must give
/// the same state as the full history, so it may only restart at events that fully determine
/// the state: a non-compact <c>SessionStart</c>, and a <c>Stop</c> that lists no running
/// subagents (that list can be stale, and the earlier SubagentStops are needed to correct it).
/// </summary>
public static class JournalPolicy
{
    public static JournalAction For(HookEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return e.Name switch
        {
            HookEventNames.SessionEnd => JournalAction.Delete,
            HookEventNames.SessionStart when e.Source != HookValues.Source.Compact => JournalAction.Replace,
            HookEventNames.Stop when !(e.BackgroundTasks?.Any(t => t.IsSubagent && t.IsRunning) ?? false) => JournalAction.Replace,
            _ => JournalAction.Append,
        };
    }
}
