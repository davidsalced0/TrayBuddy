namespace ClaudeTray.Core.State;

/// <summary>The state of one Claude Code session (PLAN.md §2.1).</summary>
public enum SessionStatus
{
    /// <summary>Session opened, no prompt yet.</summary>
    Ready,

    /// <summary>A turn is running and no tool is in progress.</summary>
    Thinking,

    /// <summary>At least one main-thread tool call is in progress.</summary>
    RunningTool,

    /// <summary>The main turn stopped but subagents are still running; it will continue by itself.</summary>
    WaitingOnSubagents,

    /// <summary>Context compaction in progress.</summary>
    Compacting,

    /// <summary>A tool permission dialog is waiting for the user.</summary>
    NeedsPermission,

    /// <summary>Claude asked the user a question.</summary>
    NeedsAnswer,

    /// <summary>A plan is waiting for the user's approval.</summary>
    PlanReady,

    /// <summary>The turn finished and the user hasn't looked yet.</summary>
    Done,

    /// <summary>Waiting for a prompt; the user has seen the result (or interrupted it).</summary>
    Idle,

    /// <summary>The turn ended with an API error.</summary>
    Error,

    /// <summary>claude.exe disappeared without ending the session.</summary>
    Unresponsive,

    /// <summary>The session ended.</summary>
    Ended,
}

/// <summary>Groups of <see cref="SessionStatus"/> that share a tray color and behavior.</summary>
public enum StatusCategory
{
    Idle,
    Working,
    Attention,
    Finished,
    Problem,
    Terminal,
}

public static class SessionStatusExtensions
{
    public static StatusCategory Category(this SessionStatus status) => status switch
    {
        SessionStatus.Ready or SessionStatus.Idle => StatusCategory.Idle,
        SessionStatus.Thinking or SessionStatus.RunningTool or SessionStatus.WaitingOnSubagents or SessionStatus.Compacting => StatusCategory.Working,
        SessionStatus.NeedsPermission or SessionStatus.NeedsAnswer or SessionStatus.PlanReady or SessionStatus.Error => StatusCategory.Attention,
        SessionStatus.Done => StatusCategory.Finished,
        SessionStatus.Unresponsive => StatusCategory.Problem,
        SessionStatus.Ended => StatusCategory.Terminal,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    public static bool IsWorking(this SessionStatus status) => status.Category() == StatusCategory.Working;

    /// <summary>A dialog is waiting for the user (not counting <see cref="SessionStatus.Error"/>).</summary>
    public static bool IsWaitingForUser(this SessionStatus status) =>
        status is SessionStatus.NeedsPermission or SessionStatus.NeedsAnswer or SessionStatus.PlanReady;

    /// <summary>
    /// Priority for the aggregate tray icon (PLAN.md §2.3); higher wins.
    /// Error &gt; waiting for user &gt; Done &gt; Working &gt; Unresponsive &gt; Idle.
    /// </summary>
    public static int Priority(this SessionStatus status) => status switch
    {
        SessionStatus.Error => 60,
        SessionStatus.NeedsPermission or SessionStatus.NeedsAnswer or SessionStatus.PlanReady => 50,
        SessionStatus.Done => 40,
        SessionStatus.Thinking or SessionStatus.RunningTool or SessionStatus.WaitingOnSubagents or SessionStatus.Compacting => 30,
        SessionStatus.Unresponsive => 20,
        SessionStatus.Ready or SessionStatus.Idle => 10,
        SessionStatus.Ended => 0,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    public static string DisplayName(this SessionStatus status) => status switch
    {
        SessionStatus.Ready => "Ready",
        SessionStatus.Thinking => "Thinking",
        SessionStatus.RunningTool => "Running tool",
        SessionStatus.WaitingOnSubagents => "Waiting on subagents",
        SessionStatus.Compacting => "Compacting",
        SessionStatus.NeedsPermission => "Needs permission",
        SessionStatus.NeedsAnswer => "Needs answer",
        SessionStatus.PlanReady => "Plan ready",
        SessionStatus.Done => "Done",
        SessionStatus.Idle => "Idle",
        SessionStatus.Error => "Error",
        SessionStatus.Unresponsive => "Unresponsive",
        SessionStatus.Ended => "Ended",
        _ => status.ToString(),
    };
}
