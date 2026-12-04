using ClaudeTray.Core.Events;
using static ClaudeTray.Core.Events.HookEventNames;

namespace ClaudeTray.Core.State;

/// <summary>A status change produced by the state machine.</summary>
public readonly record struct Transition(SessionStatus From, SessionStatus To)
{
    public bool Changed => From != To;
}

/// <summary>
/// The per-session state machine (PLAN.md §2.2). Pure apart from mutating the
/// <see cref="SessionState"/> it is given: no clocks, no I/O.
/// </summary>
public static class SessionStateMachine
{
    public static Transition Apply(SessionState s, HookEvent e)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(e);

        var from = s.Status;
        s.LastEventAt = e.Timestamp;

        // An ended session only comes back through a new SessionStart (resume).
        if (s.Status == SessionStatus.Ended && e.Name != SessionStart)
        {
            return new(from, s.Status);
        }

        UpdateContext(s, e);

        switch (e.Name)
        {
            case SessionStart: OnSessionStart(s, e); break;
            case UserPromptSubmit: OnUserPrompt(s, e); break;
            case PreToolUse: OnPreToolUse(s, e); break;
            case PostToolUse or PostToolUseFailure or PermissionDenied: OnPostToolUse(s, e); break;
            case PermissionRequest: OnPermissionRequest(s, e); break;
            case Notification: OnNotification(s, e); break;
            case SubagentStart: OnSubagentStart(s, e); break;
            case SubagentStop: OnSubagentStop(s, e); break;
            case PreCompact: Set(s, SessionStatus.Compacting, e.Timestamp, "Compacting conversation"); break;
            case PostCompact: OnPostCompact(s, e); break;
            case Stop: OnStop(s, e); break;
            case StopFailure: OnStopFailure(s, e); break;
            case SessionEnd: OnSessionEnd(s, e); break;
            default: break; // PostToolBatch, CwdChanged and unknown events only update context.
        }

        return new(from, s.Status);
    }

    /// <summary>
    /// The user looked at the session: clicked its row or its notification, or (only with
    /// <see cref="Settings.AppSettings.MarkSeenOnTerminalFocus"/>) brought its terminal window to
    /// the front. Opening the session window doesn't count (PLAN.md §8.3).
    /// </summary>
    public static Transition MarkSeen(SessionState s, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(s);
        var from = s.Status;
        if (s.Status == SessionStatus.Done)
        {
            Set(s, SessionStatus.Idle, now, null);
        }

        return new(from, s.Status);
    }

    /// <summary>
    /// The transcript shows "[Request interrupted by user…": Esc, or a denied permission.
    /// Neither fires a hook. The user was at the terminal, so the result is Idle, not Done.
    /// </summary>
    public static Transition ApplyInterrupt(SessionState s, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(s);
        var from = s.Status;
        if (s.Status.IsWorking() || s.Status.IsWaitingForUser())
        {
            EndTurn(s);
            Set(s, SessionStatus.Idle, now, "Interrupted");
        }

        return new(from, s.Status);
    }

    /// <summary>
    /// Approving a permission fires no hook until the tool finishes, which for a build or a test
    /// run can take minutes. Claude Code sends <c>Notification(permission_prompt)</c> once the
    /// dialog has been left unanswered and untouched for 6 s. So when a tool permission has waited
    /// <paramref name="after"/> without that notification, it was most likely approved and the
    /// tool is running. If the notification comes after all (the user was moving around the
    /// dialog), <see cref="OnNotification"/> brings the dialog back as it was.
    /// Questions and plans are left alone: answering them ends their tool at once.
    /// </summary>
    public static Transition AssumePermissionAnswered(SessionState s, DateTimeOffset now, TimeSpan after)
    {
        ArgumentNullException.ThrowIfNull(s);
        var from = s.Status;
        if (s.Status == SessionStatus.NeedsPermission && !s.AttentionNotified && now - s.StatusSince >= after)
        {
            s.AssumedAnswered = new AssumedPermission(s.PendingToolName, s.Detail, s.StatusSince);
            s.PendingToolName = null;
            Set(s, SessionStatus.RunningTool, now, s.OpenTools.Values.LastOrDefault(v => v is not null) ?? s.Detail);
        }

        return new(from, s.Status);
    }

    /// <summary>claude.exe exited without a SessionEnd (crash, killed terminal).</summary>
    public static Transition MarkProcessExited(SessionState s, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(s);
        var from = s.Status;
        if (s.Status != SessionStatus.Ended)
        {
            EndTurn(s);
            s.ForgetSubagents();
            Set(s, SessionStatus.Unresponsive, now, "Claude Code process exited");
        }

        return new(from, s.Status);
    }

    private static void UpdateContext(SessionState s, HookEvent e)
    {
        if (e.Cwd is not null && !e.IsFromSubagent)
        {
            s.Cwd = e.Cwd;
            var launched = e.Name == SessionStart && e.Source is HookValues.Source.Startup or HookValues.Source.Resume;
            if (s.LaunchCwd is null || launched)
            {
                s.LaunchCwd = e.Cwd;
            }
        }

        s.TranscriptPath = e.TranscriptPath ?? s.TranscriptPath;
        s.PermissionMode = e.PermissionMode ?? s.PermissionMode;
        s.Model = e.Model ?? s.Model;
        if (e.ClaudePid is not null)
        {
            var sameProcess = s.ClaudePid == e.ClaudePid
                && (e.ClaudeStart is null || s.ClaudeStart is null || s.ClaudeStart == e.ClaudeStart);
            if (!sameProcess)
            {
                // Resumed in another claude.exe: its terminal window must be looked up again.
                s.Terminal = TerminalBinding.Unknown;
                s.TerminalWindow = null;
            }

            s.ClaudeStart = e.ClaudeStart ?? (sameProcess ? s.ClaudeStart : null);
            s.ClaudePid = e.ClaudePid;
            s.ShellPid = e.ShellPid ?? s.ShellPid;
        }
    }

    private static void OnSessionStart(SessionState s, HookEvent e)
    {
        switch (e.Source)
        {
            case HookValues.Source.Compact:
                // Fires in the middle of a compaction; PostCompact decides what comes next.
                if (s.Status == SessionStatus.Ended)
                {
                    Reset(s, SessionStatus.Idle, e.Timestamp);
                }

                break;
            case HookValues.Source.Resume:
                Reset(s, SessionStatus.Idle, e.Timestamp);
                break;
            default: // startup, clear, unknown
                Reset(s, SessionStatus.Ready, e.Timestamp);
                break;
        }
    }

    private static void OnUserPrompt(SessionState s, HookEvent e)
    {
        if (!s.Status.IsWorking() || s.TurnStartedAt is null)
        {
            s.TurnStartedAt = e.Timestamp;
        }

        s.PendingToolName = null;
        s.AttentionNotified = false;
        s.AssumedAnswered = null;
        s.ClearOpenTools();
        Set(s, SessionStatus.Thinking, e.Timestamp, e.IsSyntheticPrompt ? "Subagent reported back" : null);
    }

    private static void OnPreToolUse(SessionState s, HookEvent e)
    {
        if (e.IsFromSubagent)
        {
            if (s.Status.IsWorking())
            {
                s.Detail = $"Subagent · {SessionState.Describe(e)}";
            }

            return;
        }

        if (e.ToolUseId is not null)
        {
            s.OpenTool(e.ToolUseId, SessionState.Describe(e));
        }

        if (s.Status.IsWaitingForUser())
        {
            return; // A parallel tool call doesn't answer the pending dialog.
        }

        if (e.ToolName == HookValues.Tools.AskUserQuestion)
        {
            // Always needs the user; don't wait ~1.5 s for the PermissionRequest that follows.
            OnPermissionRequest(s, e);
            return;
        }

        s.TurnStartedAt ??= e.Timestamp;
        Set(s, SessionStatus.RunningTool, e.Timestamp, SessionState.Describe(e));
    }

    private static void OnPostToolUse(SessionState s, HookEvent e)
    {
        if (!e.IsFromSubagent)
        {
            s.CloseTool(e.ToolUseId);
        }

        // The tool of a permission we assumed approved finished: it really was approved.
        var assumedDone = s.AssumedAnswered is { } assumed
            && (assumed.ToolName is null || string.Equals(assumed.ToolName, e.ToolName, StringComparison.Ordinal));
        if (assumedDone)
        {
            s.AssumedAnswered = null;
        }

        if (s.Status.IsWaitingForUser())
        {
            // Only the tool the dialog was about answers it (a subagent's tool can need permission too).
            var resolvesDialog = s.PendingToolName is null
                || string.Equals(s.PendingToolName, e.ToolName, StringComparison.Ordinal);
            if (!resolvesDialog)
            {
                return;
            }

            s.PendingToolName = null;
            s.AttentionNotified = false;
        }
        else if (e.IsFromSubagent && !assumedDone)
        {
            return; // Subagent activity never changes the main status (but it ends a subagent's approved tool).
        }

        if (s.OpenTools.Count > 0)
        {
            Set(s, SessionStatus.RunningTool, e.Timestamp, s.OpenTools.Values.LastOrDefault(v => v is not null));
        }
        else
        {
            s.TurnStartedAt ??= e.Timestamp;
            Set(s, SessionStatus.Thinking, e.Timestamp, null);
        }
    }

    private static void OnPermissionRequest(SessionState s, HookEvent e)
    {
        s.PendingToolName = e.ToolName;
        s.AttentionNotified = false;
        s.AssumedAnswered = null;
        s.TurnStartedAt ??= e.Timestamp;

        switch (e.ToolName)
        {
            case HookValues.Tools.AskUserQuestion:
                Set(s, SessionStatus.NeedsAnswer, e.Timestamp, e.ToolSummary ?? "Claude has a question");
                break;
            case HookValues.Tools.ExitPlanMode:
                Set(s, SessionStatus.PlanReady, e.Timestamp, "Plan ready for review");
                break;
            default:
                Set(s, SessionStatus.NeedsPermission, e.Timestamp, SessionState.Describe(e) ?? "Permission needed");
                break;
        }
    }

    private static void OnNotification(SessionState s, HookEvent e)
    {
        switch (e.NotificationType)
        {
            case HookValues.NotificationType.PermissionPrompt:
                if (s.AssumedAnswered is { } assumed && !s.Status.IsWaitingForUser())
                {
                    // We took the dialog for approved, but it is still waiting: put it back, with
                    // its original start time so the step timer and the toast don't start over.
                    s.AssumedAnswered = null;
                    s.PendingToolName = assumed.ToolName;
                    s.Status = SessionStatus.NeedsPermission;
                    s.StatusSince = assumed.Since;
                    s.Detail = assumed.Detail;
                }
                else if (!s.Status.IsWaitingForUser())
                {
                    // We missed the PermissionRequest (e.g. the app started late).
                    s.PendingToolName = null;
                    Set(s, SessionStatus.NeedsPermission, e.Timestamp, e.Message ?? "Permission needed");
                }

                s.AttentionNotified = true;
                break;
            case HookValues.NotificationType.ElicitationDialog:
                s.PendingToolName = null;
                Set(s, SessionStatus.NeedsAnswer, e.Timestamp, e.Message ?? "Claude has a question");
                s.AttentionNotified = true;
                break;
            default:
                break; // idle_prompt and others don't change the state.
        }
    }

    private static void OnSubagentStart(SessionState s, HookEvent e)
    {
        if (e.AgentId is not null)
        {
            s.AddSubagent(e.AgentId);
        }
    }

    private static void OnSubagentStop(SessionState s, HookEvent e)
    {
        // Internal helper agents stop without ever starting: ignored.
        if (e.AgentId is null || !s.RemoveSubagent(e.AgentId))
        {
            return;
        }

        // Normally a hand-back prompt arrives first and moves us to Thinking.
        // If not, don't stay "waiting" forever.
        if (s.Status == SessionStatus.WaitingOnSubagents && s.RunningSubagents.Count == 0)
        {
            FinishTurn(s, e.Timestamp);
        }
    }

    private static void OnPostCompact(SessionState s, HookEvent e)
    {
        if (string.Equals(e.Trigger, HookValues.Trigger.Auto, StringComparison.OrdinalIgnoreCase))
        {
            Set(s, SessionStatus.Thinking, e.Timestamp, null);
        }
        else
        {
            Set(s, SessionStatus.Idle, e.Timestamp, null);
        }
    }

    private static void OnStop(SessionState s, HookEvent e)
    {
        s.ClearOpenTools();
        s.PendingToolName = null;
        s.AttentionNotified = false;
        s.AssumedAnswered = null;

        if (e.BackgroundTasks is { } tasks)
        {
            s.SetSubagents(tasks.Where(t => t.IsSubagent && t.IsRunning).Select(t => t.Id));
            s.RunningShells = tasks.Count(t => t.IsShell && t.IsRunning);
        }

        if (s.RunningSubagents.Count > 0)
        {
            var n = s.RunningSubagents.Count;
            Set(s, SessionStatus.WaitingOnSubagents, e.Timestamp, n == 1 ? "1 subagent running" : $"{n} subagents running");
        }
        else
        {
            FinishTurn(s, e.Timestamp);
        }
    }

    private static void OnStopFailure(SessionState s, HookEvent e)
    {
        EndTurn(s);
        Set(s, SessionStatus.Error, e.Timestamp, e.Error ?? "API error");
    }

    private static void OnSessionEnd(SessionState s, HookEvent e)
    {
        EndTurn(s);
        s.ForgetSubagents();
        s.EndReason = e.Reason;
        Set(s, SessionStatus.Ended, e.Timestamp, e.Reason is null ? null : $"Ended ({e.Reason})");
    }

    private static void FinishTurn(SessionState s, DateTimeOffset at)
    {
        if (s.TurnStartedAt is { } started)
        {
            s.LastTurnDuration = at - started;
        }

        s.TurnStartedAt = null;
        Set(s, SessionStatus.Done, at, null);
    }

    private static void EndTurn(SessionState s)
    {
        s.ClearOpenTools();
        s.PendingToolName = null;
        s.AttentionNotified = false;
        s.AssumedAnswered = null;
        s.TurnStartedAt = null;
    }

    private static void Reset(SessionState s, SessionStatus status, DateTimeOffset at)
    {
        EndTurn(s);
        s.ForgetSubagents();
        s.RunningShells = 0;
        s.EndReason = null;
        s.LastTurnDuration = null;
        Set(s, status, at, null);
    }

    private static void Set(SessionState s, SessionStatus status, DateTimeOffset at, string? detail)
    {
        if (s.Status != status)
        {
            s.Status = status;
            s.StatusSince = at;
        }

        s.Detail = detail;
    }
}
