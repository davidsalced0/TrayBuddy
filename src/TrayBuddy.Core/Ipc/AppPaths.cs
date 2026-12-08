namespace TrayBuddy.Core.Ipc;

/// <summary>Names and locations shared by the hook and the tray app.</summary>
public static class AppPaths
{
    /// <summary>Named pipe the tray app listens on. Per user, so sessions of different users don't mix.</summary>
    public static string PipeName { get; } = "TrayBuddy-" + Sanitize(Environment.UserName);

    /// <summary>
    /// %APPDATA%\TrayBuddy: what the user chose, kept when the app is uninstalled (PLAN.md §10.2).
    /// </summary>
    public static string SettingsDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TrayBuddy");

    /// <summary>User settings (JSON), see <see cref="TrayBuddy.Core.Settings.AppSettings"/>.</summary>
    public static string SettingsPath { get; } = Path.Combine(SettingsDirectory, "settings.json");

    /// <summary>What the app records about itself (JSON), see <see cref="TrayBuddy.Core.Settings.AppState"/>.</summary>
    public static string StatePath { get; } = Path.Combine(SettingsDirectory, "state.json");

    /// <summary>
    /// Copies of Claude Code's settings from before Tray Buddy changed them (see <see cref="ClaudeSettingsBackup"/>).
    /// Kept with the settings, so the backup the uninstall makes outlives the app.
    /// </summary>
    public static string BackupsDirectory { get; } = Path.Combine(SettingsDirectory, "backups");

    /// <summary>
    /// %LOCALAPPDATA%\TrayBuddy: this machine's files (the hook, journals, logs), which can all be rebuilt.
    /// Also the installer's folder, so uninstalling removes them (PLAN.md §10.2).
    /// </summary>
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrayBuddy");

    /// <summary>
    /// Where the hook executable is deployed and registered: a fixed place, not a build folder, and
    /// outside the installer's <c>current</c> folder, so updates leave the path Claude Code runs alone.
    /// </summary>
    public static string HookExecutablePath { get; } = Path.Combine(DataDirectory, "hook", "TrayBuddy.Hook.exe");

    /// <summary>Per-session event journals, so the app can rebuild state after starting late.</summary>
    public static string SessionsDirectory { get; } = Path.Combine(DataDirectory, "sessions");

    /// <summary>Where the hook records its own failures (it never writes to stdout/stderr).</summary>
    public static string HookErrorLog { get; } = Path.Combine(DataDirectory, "hook-errors.log");

    public static string JournalPath(string sessionId) => Path.Combine(SessionsDirectory, Sanitize(sessionId) + ".jsonl");

    /// <summary>Keeps only characters that are safe in file and pipe names.</summary>
    internal static string Sanitize(string value)
    {
        var chars = value.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.').ToArray();
        return chars.Length == 0 ? "unknown" : new string(chars);
    }
}
