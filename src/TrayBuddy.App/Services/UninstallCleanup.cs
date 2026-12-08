using TrayBuddy.Core.Ipc;
using TrayBuddy.Core.Settings;
using Microsoft.Win32;
using Microsoft.Windows.AppNotifications;

namespace TrayBuddy.App.Services;

/// <summary>
/// Undoes what the app set up outside its own folder, before the installer deletes that folder
/// (PLAN.md §10.2). Runs in Velopack's uninstall hook, which gives it 30 seconds. Each part is
/// tried on its own, so one failure doesn't leave the others behind. The settings in
/// %APPDATA%\TrayBuddy stay, so a reinstall finds them.
/// </summary>
internal static class UninstallCleanup
{
    public static void Run()
    {
        AppLog.Info("Uninstalling: cleaning up");
        Try("remove the hook from Claude Code's settings", RemoveHook);
        Try("remove Start with Windows", RemoveStartupEntry);
        Try("remove the notification registration", () => AppNotificationManager.Default.UnregisterAll());
    }

    /// <summary>
    /// Otherwise Claude Code would run a deleted program on every event. Sessions already open
    /// keep their hooks until they restart.
    /// </summary>
    private static void RemoveHook()
    {
        var backup = HookInstaller.UninstallFromFile(HookInstaller.UserSettingsPath, AppPaths.BackupsDirectory);
        AppLog.Info("Hook removed from Claude Code's settings" + (backup is null ? "" : $", backup {backup}"));
    }

    /// <summary>Only our own entry: one pointing at another copy (a development build) is left alone.</summary>
    private static void RemoveStartupEntry()
    {
        var exePath = Environment.ProcessPath ?? throw new InvalidOperationException("No process path");
        using var run = Registry.CurrentUser.OpenSubKey(StartupEntry.RunKey, writable: true);
        if (run is null || !StartupEntry.StartsExecutable(run.GetValue(StartupEntry.ValueName) as string, exePath))
        {
            return;
        }

        run.DeleteValue(StartupEntry.ValueName, throwOnMissingValue: false);
        using var approved = Registry.CurrentUser.OpenSubKey(StartupEntry.ApprovedKey, writable: true);
        approved?.DeleteValue(StartupEntry.ValueName, throwOnMissingValue: false);
        AppLog.Info("Start with Windows removed");
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031", Justification = "Uninstalling goes on whatever fails.")]
    private static void Try(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            AppLog.Error($"Cannot {what}", ex);
        }
    }
}
