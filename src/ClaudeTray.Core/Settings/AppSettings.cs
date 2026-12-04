using System.Text.Json.Serialization;

namespace ClaudeTray.Core.Settings;

/// <summary>
/// What the user can customize (PLAN.md §4.5). Stored as JSON in <c>settings.json</c>, so it can
/// be edited by hand until the settings window exists. Unknown or missing keys keep their defaults.
/// </summary>
// Plain setters, not init: the System.Text.Json source generator resets init-only properties missing from the file to false.
public sealed record AppSettings
{
    // --- What a session row shows (the second line is the status; these fill the third) ---

    /// <summary>Claude's permission mode when it isn't the default: "auto mode", "plan mode"…</summary>
    public bool ShowPermissionMode { get; set; } = true;

    /// <summary>The folder Claude is working in, when it differs from the one it was launched in.</summary>
    public bool ShowCurrentDirectory { get; set; } = true;

    /// <summary>The git branch of the working folder.</summary>
    public bool ShowGitBranch { get; set; } = true;

    /// <summary>How many files have uncommitted changes in the working folder.</summary>
    public bool ShowGitChanges { get; set; } = true;

    /// <summary>Live memory of the whole session: Claude Code plus the shells and MCP servers it started.</summary>
    public bool ShowMemory { get; set; } = true;

    /// <summary>Running subagents and background tasks.</summary>
    public bool ShowBackgroundWork { get; set; } = true;

    /// <summary>The timer for the current step (time in the current status), under the session timer.</summary>
    public bool ShowStepTimer { get; set; } = true;

    // --- Behavior ---

    /// <summary>Ask before exiting from the session window. The tray menu's Exit never asks.</summary>
    public bool ConfirmExit { get; set; } = true;

    /// <summary>True when any setting needs the git status of the working folder.</summary>
    [JsonIgnore]
    public bool NeedsGit => ShowGitBranch || ShowGitChanges;
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class AppSettingsJsonContext : JsonSerializerContext;
