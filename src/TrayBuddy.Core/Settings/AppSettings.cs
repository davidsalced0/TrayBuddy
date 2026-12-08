using System.Text.Json.Serialization;

namespace TrayBuddy.Core.Settings;

/// <summary>
/// What the user can customize (PLAN.md §4.5), in the settings window or by editing <c>settings.json</c>.
/// Unknown or missing keys keep their defaults, and numbers are kept within their ranges.
/// </summary>
// Plain setters, not init: the System.Text.Json source generator resets init-only properties missing from the file to false.
public sealed record AppSettings
{
    public const int MaxNotificationDelaySeconds = 60;
    public const int MaxDoneNotificationMinSeconds = 600;
    public const int MaxEndedRetentionSeconds = 600;

    private int _doneNotificationMinSeconds = 30;
    private int _notificationDelaySeconds = 5;
    private int _endedRetentionSeconds = 30;

    // --- What a session row shows (the second line is the status; these fill the third) ---
    // By default only the basics: the working folder, subagents and the step timer, without icons.

    /// <summary>Claude's permission mode when it isn't the default: "auto mode", "plan mode"…</summary>
    public bool ShowPermissionMode { get; set; }

    /// <summary>The folder Claude is working in, when it differs from the one it was launched in.</summary>
    public bool ShowCurrentDirectory { get; set; } = true;

    /// <summary>The git branch of the working folder.</summary>
    public bool ShowGitBranch { get; set; }

    /// <summary>How many files have uncommitted changes in the working folder.</summary>
    public bool ShowGitChanges { get; set; }

    /// <summary>Live memory of the whole session: Claude Code plus the shells and MCP servers it started.</summary>
    public bool ShowMemory { get; set; }

    /// <summary>Running subagents and background tasks.</summary>
    public bool ShowBackgroundWork { get; set; } = true;

    /// <summary>The timer for the current step (time in the current status), under the session timer.</summary>
    public bool ShowStepTimer { get; set; } = true;

    /// <summary>Mark each detail on a row with its icon; without them the details are separated by dots.</summary>
    public bool ShowDetailIcons { get; set; }

    // --- Sessions ---

    /// <summary>How long an ended session stays in the list (0: removed at once). Crashed sessions have a fixed time.</summary>
    public int EndedRetentionSeconds
    {
        get => _endedRetentionSeconds;
        set => _endedRetentionSeconds = Math.Clamp(value, 0, MaxEndedRetentionSeconds);
    }

    // --- Behavior ---

    /// <summary>Ask before exiting from the session window. The tray menu's Exit never asks.</summary>
    public bool ConfirmExit { get; set; } = true;

    /// <summary>
    /// A finished session also counts as seen (Done → Idle) when its terminal window comes to the
    /// front, or is already in front when the turn ends. On by default; when off, only clicking its row
    /// or notification, or a new prompt, clears Done. A window can hold several tabs, so bringing it
    /// up clears every finished session in it, not only the tab you look at.
    /// </summary>
    public bool MarkSeenOnTerminalFocus { get; set; } = true;

    /// <summary>What clicking a session's row (or its notification) does in the terminal.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<RowClickAction>))]
    public RowClickAction RowClickAction { get; set; } = RowClickAction.Tab;

    // --- Keyboard shortcut (PLAN.md §4.7) ---

    /// <summary>A system-wide shortcut opens and hides the session list.</summary>
    public bool ShortcutEnabled { get; set; } = true;

    /// <summary>The shortcut, written as "Ctrl+Alt+Shift+K" (see <see cref="Hotkey"/>).</summary>
    public string Shortcut { get; set; } = Hotkey.Default.ToString();

    // --- Tray icon ---

    /// <summary>How the tray icon draws the states.</summary>
    [JsonConverter(typeof(TrayIconStyleConverter))]
    public TrayIconStyle TrayIconStyle { get; set; } = TrayIconStyle.Buddy;

    /// <summary>The tray icon moves while a session is working or needs you (see <see cref="Settings.TrayIconStyle"/>).</summary>
    public bool AnimateIcon { get; set; } = true;

    // --- Notifications (PLAN.md §4.4) ---

    /// <summary>Notify when a session waits for a permission, an answer or a plan approval.</summary>
    public bool NotifyNeedsYou { get; set; } = true;

    /// <summary>Notify when a turn ends with an API error.</summary>
    public bool NotifyErrors { get; set; } = true;

    /// <summary>Notify when a long turn finishes (see <see cref="DoneNotificationMinSeconds"/>).</summary>
    public bool NotifyDone { get; set; } = true;

    /// <summary>A finished turn is notified only if it took at least this long (0: every turn).</summary>
    public int DoneNotificationMinSeconds
    {
        get => _doneNotificationMinSeconds;
        set => _doneNotificationMinSeconds = Math.Clamp(value, 0, MaxDoneNotificationMinSeconds);
    }

    /// <summary>
    /// How long a permission, question or plan may wait before it is notified. Most are answered
    /// within seconds, at the terminal, and never need a notification. Permissions and plans are
    /// also held until Claude Code reports them still waiting (~6 s), so for them this is a minimum.
    /// </summary>
    public int NotificationDelaySeconds
    {
        get => _notificationDelaySeconds;
        set => _notificationDelaySeconds = Math.Clamp(value, 0, MaxNotificationDelaySeconds);
    }

    /// <summary>Notifications are muted until this time ("Do not disturb"); null when not muted.</summary>
    public DateTimeOffset? DoNotDisturbUntil { get; set; }

    // --- Appearance ---

    /// <summary>Light or dark windows, or the Windows mode (see <see cref="ThemePolicy"/>). The tray icon always follows the taskbar.</summary>
    [JsonConverter(typeof(AppThemeConverter))]
    public AppTheme Theme { get; set; } = AppTheme.System;

    // --- Updates (PLAN.md §10.6) ---

    /// <summary>Whether new versions are looked for, downloaded and installed on their own.</summary>
    [JsonConverter(typeof(UpdateModeConverter))]
    public UpdateMode UpdateMode { get; set; } = UpdateMode.Automatic;

    /// <summary>Stable versions only, or betas too (GitHub pre-releases, PLAN.md §10.10).</summary>
    [JsonConverter(typeof(UpdateChannelConverter))]
    public UpdateChannel UpdateChannel { get; set; } = UpdateChannel.Stable;

    /// <summary>
    /// The version of the first-run setup that was finished (<see cref="FirstRunSetup.Version"/>); 0 while
    /// it was started but not finished; null in a settings file older than the setup (PLAN.md §4.6).
    /// </summary>
    public int? SetupCompleted { get; set; }

    /// <summary>True when any setting needs the git status of the working folder.</summary>
    [JsonIgnore]
    public bool NeedsGit => ShowGitBranch || ShowGitChanges;
}

/// <summary>How the tray icon draws the states.</summary>
public enum TrayIconStyle
{
    /// <summary>A buddy whose face tells the state; typing dots while working, looking around for Needs you.</summary>
    Buddy,

    /// <summary>Colored discs and rings with a turning arc and a pulse; plain dots when not animated.</summary>
    Simple,
}

/// <summary>What clicking a session (its row or its notification) does in the terminal.</summary>
public enum RowClickAction
{
    /// <summary>Select the session's tab and bring its window to the front.</summary>
    [JsonStringEnumMemberName("tab")]
    Tab,

    /// <summary>Bring the terminal window to the front without changing tab.</summary>
    [JsonStringEnumMemberName("window")]
    Window,

    /// <summary>Leave the terminal alone; the session is only marked seen.</summary>
    [JsonStringEnumMemberName("none")]
    None,
}

/// <summary>The colors of Tray Buddy's windows.</summary>
public enum AppTheme
{
    /// <summary>Follow Windows: the mode of the taskbar and Start, as the tray window always has.</summary>
    System,

    Light,

    Dark,
}

/// <summary>How new versions reach the app (PLAN.md §10.6).</summary>
public enum UpdateMode
{
    /// <summary>Check, download, and install when the app exits or at its next start.</summary>
    Automatic,

    /// <summary>Check and download; install only when the user chooses to.</summary>
    DownloadOnly,

    /// <summary>Never check on its own; the user can still check from About.</summary>
    Off,
}

/// <summary>Which versions the app updates to.</summary>
public enum UpdateChannel
{
    /// <summary>Stable versions only.</summary>
    Stable,

    /// <summary>Betas as well: GitHub pre-releases.</summary>
    Beta,
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class AppSettingsJsonContext : JsonSerializerContext;
