using ClaudeTray.Core.Events;

namespace ClaudeTray.Core.State;

/// <summary>
/// Everything the tray app knows about one Claude Code session. Mutated only by
/// <see cref="SessionStateMachine"/>; not thread-safe.
/// </summary>
public sealed class SessionState
{
    private readonly Dictionary<string, string?> _openTools = new(StringComparer.Ordinal);
    private readonly HashSet<string> _runningSubagents = new(StringComparer.Ordinal);

    // Stop.background_tasks can still list a subagent as running after its SubagentStop
    // (seen in Phase 0), so remember which ones finished.
    private readonly HashSet<string> _finishedSubagents = new(StringComparer.Ordinal);

    public SessionState(string sessionId, DateTimeOffset createdAt)
    {
        SessionId = sessionId;
        FirstSeenAt = createdAt;
        StatusSince = createdAt;
        LastEventAt = createdAt;
    }

    public string SessionId { get; }

    /// <summary>When the tracker first heard of this session; stable, used to number duplicate names.</summary>
    public DateTimeOffset FirstSeenAt { get; }

    public SessionStatus Status { get; internal set; } = SessionStatus.Ready;

    /// <summary>When <see cref="Status"/> last changed.</summary>
    public DateTimeOffset StatusSince { get; internal set; }

    public DateTimeOffset LastEventAt { get; internal set; }

    /// <summary>When the current turn started (first prompt that left an idle state). Null between turns.</summary>
    public DateTimeOffset? TurnStartedAt { get; internal set; }

    /// <summary>How long the last finished turn took, set on Stop.</summary>
    public TimeSpan? LastTurnDuration { get; internal set; }

    /// <summary>Human detail for the current status: tool, notification text, error.</summary>
    public string? Detail { get; internal set; }

    /// <summary>The directory Claude is working in right now; follows <c>cd</c> and CwdChanged.</summary>
    public string? Cwd { get; internal set; }

    /// <summary>
    /// The directory the session was launched in: the first <see cref="Cwd"/> seen, renewed by a
    /// startup or resume. It never follows <c>cd</c>, so it names the session.
    /// </summary>
    public string? LaunchCwd { get; internal set; }

    /// <summary>When the Claude Code process started, or when the tracker first heard of the session if unknown.</summary>
    public DateTimeOffset OpenedAt => ClaudeStart ?? FirstSeenAt;
    public string? TranscriptPath { get; internal set; }
    public string? PermissionMode { get; internal set; }
    public string? Model { get; internal set; }

    public int? ClaudePid { get; internal set; }
    public DateTimeOffset? ClaudeStart { get; internal set; }
    public int? ShellPid { get; internal set; }

    /// <summary>Whether claude.exe runs in a Windows Terminal window (looked up by the app).</summary>
    public TerminalBinding Terminal { get; internal set; } = TerminalBinding.Unknown;

    /// <summary>Handle of the Windows Terminal window hosting the session, when <see cref="Terminal"/> is Attached.</summary>
    public long? TerminalWindow { get; internal set; }

    /// <summary>
    /// Shown in the tray by default: only interactive sessions in a terminal window. Headless
    /// (<c>claude -p</c>) and editor-hosted sessions are hidden unless the user asks for all.
    /// </summary>
    public bool IsInteractiveTerminalSession => Terminal == TerminalBinding.Attached;

    /// <summary>Tool whose permission dialog / question is pending (attention states).</summary>
    public string? PendingToolName { get; internal set; }

    /// <summary>
    /// A Notification arrived for the current attention state. For a permission it means Claude
    /// Code itself saw the dialog still unanswered, and untouched, for 6 s.
    /// </summary>
    public bool AttentionNotified { get; internal set; }

    /// <summary>
    /// A permission dialog we assumed was approved because Claude Code never said it was still
    /// waiting (see <see cref="SessionStateMachine.AssumePermissionAnswered"/>). Kept so a late
    /// notification can bring it back as it was.
    /// </summary>
    internal AssumedPermission? AssumedAnswered { get; set; }

    /// <summary>Background shells still running at the last Stop.</summary>
    public int RunningShells { get; internal set; }

    /// <summary>SessionEnd reason, once ended.</summary>
    public string? EndReason { get; internal set; }

    /// <summary>Main-thread tool calls started but not finished, by tool_use_id.</summary>
    public IReadOnlyDictionary<string, string?> OpenTools => _openTools;

    /// <summary>Subagents started (SubagentStart) and not yet stopped.</summary>
    public IReadOnlySet<string> RunningSubagents => _runningSubagents;

    /// <summary>Session name for display: the folder Claude was launched in (stable while it <c>cd</c>s around).</summary>
    public string DisplayName => FolderName(LaunchCwd ?? Cwd) ?? SessionId[..Math.Min(8, SessionId.Length)];

    /// <summary>Last segment of a path; the whole path for a drive root; null when empty.</summary>
    public static string? FolderName(string? path) =>
        string.IsNullOrEmpty(path) ? null : Path.GetFileName(path.TrimEnd('\\', '/')) is { Length: > 0 } n ? n : path;

    internal void OpenTool(string toolUseId, string? summary) => _openTools[toolUseId] = summary;

    internal void CloseTool(string? toolUseId)
    {
        if (toolUseId is not null)
        {
            _openTools.Remove(toolUseId);
        }
    }

    internal void ClearOpenTools() => _openTools.Clear();

    internal void AddSubagent(string agentId)
    {
        _finishedSubagents.Remove(agentId);
        _runningSubagents.Add(agentId);
    }

    /// <summary>Marks a subagent finished. Returns false if it was never seen starting (internal helper agents).</summary>
    internal bool RemoveSubagent(string agentId)
    {
        if (!_runningSubagents.Remove(agentId))
        {
            return false;
        }

        _finishedSubagents.Add(agentId);
        return true;
    }

    /// <summary>Replaces the running set with the reported one, minus subagents known to have finished.</summary>
    internal void SetSubagents(IEnumerable<string> agentIds)
    {
        _runningSubagents.Clear();
        _runningSubagents.UnionWith(agentIds.Where(id => !_finishedSubagents.Contains(id)));
    }

    internal void ForgetSubagents()
    {
        _runningSubagents.Clear();
        _finishedSubagents.Clear();
    }

    internal static string? Describe(HookEvent e)
    {
        if (e.ToolName is null)
        {
            return null;
        }

        var tool = ToolSummary.DisplayToolName(e.ToolName);
        return e.ToolSummary is null ? tool : $"{tool}: {e.ToolSummary}";
    }
}

/// <summary>Result of looking up the terminal window that hosts a session's claude.exe.</summary>
public enum TerminalBinding
{
    /// <summary>Not looked up yet (new session, or resumed in a new process).</summary>
    Unknown,

    /// <summary>claude.exe runs in a Windows Terminal window.</summary>
    Attached,

    /// <summary>No terminal window: headless run, editor extension, or the process is gone.</summary>
    None,
}

/// <summary>A permission dialog assumed approved: what it was about, and since when it was showing.</summary>
internal sealed record AssumedPermission(string? ToolName, string? Detail, DateTimeOffset Since);
