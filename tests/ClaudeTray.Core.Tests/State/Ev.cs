using ClaudeTray.Core.Events;
using static ClaudeTray.Core.Events.HookEventNames;

namespace ClaudeTray.Core.Tests.State;

/// <summary>Builds synthetic hook events for state machine tests, one second apart.</summary>
internal sealed class Ev
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    private readonly string _session;
    private int _tick;

    public Ev(string session = "s1") => _session = session;

    public DateTimeOffset Now => T0.AddSeconds(_tick);

    public HookEvent Make(string name, Func<HookEvent, HookEvent>? with = null)
    {
        _tick++;
        var e = new HookEvent { Timestamp = Now, SessionId = _session, Name = name, ClaudePid = 100, ShellPid = 10, Cwd = @"C:\repo\app" };
        return with is null ? e : with(e);
    }

    public HookEvent Start(string source = HookValues.Source.Startup) => Make(SessionStart, e => e with { Source = source });
    public HookEvent Prompt(bool synthetic = false) => Make(UserPromptSubmit, e => e with { IsSyntheticPrompt = synthetic });
    public HookEvent Pre(string tool, string id, string? agent = null) => Make(PreToolUse, e => e with { ToolName = tool, ToolUseId = id, ToolSummary = "sum " + id, AgentId = agent });
    public HookEvent Post(string tool, string id, string? agent = null) => Make(PostToolUse, e => e with { ToolName = tool, ToolUseId = id, AgentId = agent });
    public HookEvent Permission(string tool) => Make(PermissionRequest, e => e with { ToolName = tool, ToolSummary = "sum" });
    public HookEvent Notify(string type, string message = "msg") => Make(Notification, e => e with { NotificationType = type, Message = message });
    public HookEvent SubStart(string agent) => Make(SubagentStart, e => e with { AgentId = agent, AgentType = "Explore" });
    public HookEvent SubStop(string agent, string type = "Explore") => Make(SubagentStop, e => e with { AgentId = agent, AgentType = type });
    public HookEvent Stopped(params BackgroundTask[] tasks) => Make(Stop, e => e with { BackgroundTasks = tasks });
    public HookEvent Failure(string error) => Make(StopFailure, e => e with { Error = error });
    public HookEvent PreCompactEv(string trigger) => Make(PreCompact, e => e with { Trigger = trigger });
    public HookEvent PostCompactEv(string trigger) => Make(PostCompact, e => e with { Trigger = trigger });
    public HookEvent End(string reason) => Make(SessionEnd, e => e with { Reason = reason });

    public static BackgroundTask RunningSubagent(string id) => new(id, HookValues.TaskType.Subagent, HookValues.TaskStatus.Running, "work");
    public static BackgroundTask RunningShell(string id) => new(id, HookValues.TaskType.Shell, HookValues.TaskStatus.Running, "sleep");
}

internal static class SessionStateTestExtensions
{
    public static void AddSubagentForTest(this ClaudeTray.Core.State.SessionState s, string id) => s.AddSubagent(id);
}
