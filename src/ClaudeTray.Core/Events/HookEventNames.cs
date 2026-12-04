namespace ClaudeTray.Core.Events;

/// <summary>Claude Code hook event names (<c>hook_event_name</c>), as verified in Phase 0.</summary>
public static class HookEventNames
{
    public const string SessionStart = "SessionStart";
    public const string SessionEnd = "SessionEnd";
    public const string UserPromptSubmit = "UserPromptSubmit";
    public const string PreToolUse = "PreToolUse";
    public const string PostToolUse = "PostToolUse";
    public const string PostToolUseFailure = "PostToolUseFailure";
    public const string PostToolBatch = "PostToolBatch";
    public const string PermissionRequest = "PermissionRequest";
    public const string PermissionDenied = "PermissionDenied";
    public const string Notification = "Notification";
    public const string SubagentStart = "SubagentStart";
    public const string SubagentStop = "SubagentStop";
    public const string PreCompact = "PreCompact";
    public const string PostCompact = "PostCompact";
    public const string Stop = "Stop";
    public const string StopFailure = "StopFailure";
    public const string CwdChanged = "CwdChanged";

    /// <summary>The events the tray app registers its hook for.</summary>
    public static IReadOnlyList<string> Subscribed { get; } =
    [
        SessionStart, SessionEnd,
        UserPromptSubmit,
        PreToolUse, PostToolUse, PostToolUseFailure,
        PermissionRequest, PermissionDenied,
        Notification,
        SubagentStart, SubagentStop,
        PreCompact, PostCompact,
        Stop, StopFailure,
        CwdChanged,
    ];

    /// <summary>Events whose hook configuration takes a tool <c>matcher</c>.</summary>
    public static IReadOnlyList<string> WithToolMatcher { get; } =
        [PreToolUse, PostToolUse, PostToolUseFailure, PermissionRequest, PermissionDenied];
}

/// <summary>Known values of string fields in hook payloads.</summary>
public static class HookValues
{
    public static class Source
    {
        public const string Startup = "startup";
        public const string Resume = "resume";
        public const string Clear = "clear";
        public const string Compact = "compact";
    }

    public static class EndReason
    {
        public const string Clear = "clear";
    }

    public static class NotificationType
    {
        public const string PermissionPrompt = "permission_prompt";
        public const string IdlePrompt = "idle_prompt";
        public const string ElicitationDialog = "elicitation_dialog";
    }

    public static class Trigger
    {
        public const string Manual = "manual";
        public const string Auto = "auto";
    }

    public static class Tools
    {
        public const string AskUserQuestion = "AskUserQuestion";
        public const string ExitPlanMode = "ExitPlanMode";
    }

    public static class TaskType
    {
        public const string Subagent = "subagent";
        public const string Shell = "shell";
    }

    public static class TaskStatus
    {
        public const string Running = "running";
    }
}
