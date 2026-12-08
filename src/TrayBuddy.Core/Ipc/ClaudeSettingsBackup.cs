using System.Globalization;

namespace TrayBuddy.Core.Ipc;

/// <summary>
/// Copies of Claude Code's settings, made before Tray Buddy changes them (PLAN.md §5). They go to
/// Tray Buddy's own folder (<see cref="AppPaths.BackupsDirectory"/>), not into <c>~/.claude</c>,
/// which is Claude Code's; only the newest few are kept.
/// </summary>
public static class ClaudeSettingsBackup
{
    /// <summary>How many backups are kept; older ones are deleted when a new one is written.</summary>
    public const int Kept = 5;

    private const string Prefix = "claude-settings-";
    private const string Extension = ".json";

    /// <summary>
    /// Copies <paramref name="settingsPath"/> into <paramref name="directory"/> as
    /// <c>claude-settings-yyyyMMdd-HHmmss-fff.json</c>, then deletes all but the newest
    /// <see cref="Kept"/>. Returns the backup's path.
    /// </summary>
    /// <exception cref="IOException">The backup can't be written: the settings must not be changed then.</exception>
    /// <exception cref="UnauthorizedAccessException">The backup can't be written.</exception>
    public static string Write(string settingsPath, string directory, DateTime now)
    {
        Directory.CreateDirectory(directory);
        var backup = Path.Combine(directory, Prefix + now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + Extension);
        File.Copy(settingsPath, backup, overwrite: true);
        Prune(directory, Kept);
        return backup;
    }

    /// <summary>
    /// Deletes our backups beyond the newest <paramref name="keep"/>. The names sort by time. Other
    /// files in the folder are left alone, and one that can't be deleted waits for the next time.
    /// </summary>
    internal static void Prune(string directory, int keep)
    {
        var old = Directory.GetFiles(directory, Prefix + "*" + Extension)
            .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
            .Skip(keep);
        foreach (var file in old)
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Open elsewhere, say: it goes next time.
            }
        }
    }
}
