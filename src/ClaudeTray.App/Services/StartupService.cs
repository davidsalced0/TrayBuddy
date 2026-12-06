using ClaudeTray.Core.Settings;
using Microsoft.Win32;

namespace ClaudeTray.App.Services;

/// <summary>
/// Start with Windows (PLAN.md §4.3): our value in the user's Run key. Read again with
/// <see cref="Refresh"/>, since Task Manager and Windows Settings can change it too.
/// </summary>
internal sealed class StartupService
{
    private readonly string _exePath = Environment.ProcessPath ?? throw new InvalidOperationException("No process path");

    public bool IsEnabled { get; private set; }

    public event EventHandler? Changed;

    public void Refresh()
    {
        bool enabled;
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(StartupEntry.RunKey);
            using var approved = Registry.CurrentUser.OpenSubKey(StartupEntry.ApprovedKey);
            enabled = StartupEntry.IsEnabled(
                run?.GetValue(StartupEntry.ValueName) as string,
                approved?.GetValue(StartupEntry.ValueName) as byte[],
                _exePath);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            AppLog.Error("Cannot read the startup entry", ex);
            return;
        }

        if (enabled != IsEnabled)
        {
            IsEnabled = enabled;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// On: writes our Run value and clears a "turned off" mark left by Task Manager, which would
    /// otherwise still win. Off: deletes both.
    /// </summary>
    public void SetEnabled(bool enabled)
    {
        try
        {
            using (var run = Registry.CurrentUser.CreateSubKey(StartupEntry.RunKey))
            {
                if (enabled)
                {
                    run.SetValue(StartupEntry.ValueName, StartupEntry.CommandFor(_exePath), RegistryValueKind.String);
                }
                else
                {
                    run.DeleteValue(StartupEntry.ValueName, throwOnMissingValue: false);
                }
            }

            using var approved = Registry.CurrentUser.OpenSubKey(StartupEntry.ApprovedKey, writable: true);
            approved?.DeleteValue(StartupEntry.ValueName, throwOnMissingValue: false);
            AppLog.Info(enabled ? "Start with Windows turned on" : "Start with Windows turned off");
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            AppLog.Error("Cannot change the startup entry", ex);
        }

        Refresh();
    }
}
