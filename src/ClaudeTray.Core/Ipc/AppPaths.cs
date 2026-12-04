namespace ClaudeTray.Core.Ipc;

/// <summary>Names and locations shared by the hook and the tray app.</summary>
public static class AppPaths
{
    /// <summary>Named pipe the tray app listens on. Per user, so sessions of different users don't mix.</summary>
    public static string PipeName { get; } = "ClaudeTrayStatus-" + Sanitize(Environment.UserName);

    /// <summary>%LOCALAPPDATA%\ClaudeTray</summary>
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaudeTray");

    /// <summary>User settings (JSON), see <see cref="ClaudeTray.Core.Settings.AppSettings"/>.</summary>
    public static string SettingsPath { get; } = Path.Combine(DataDirectory, "settings.json");

    /// <summary>Where the hook executable is deployed and registered (a fixed place, not a build folder).</summary>
    public static string HookExecutablePath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "ClaudeTray", "hook", "ClaudeTray.Hook.exe");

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
