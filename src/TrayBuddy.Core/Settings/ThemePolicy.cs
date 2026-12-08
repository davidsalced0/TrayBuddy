namespace TrayBuddy.Core.Settings;

/// <summary>Which colors the windows use for the <see cref="AppSettings.Theme"/> setting.</summary>
public static class ThemePolicy
{
    /// <param name="theme">The setting.</param>
    /// <param name="windowsIsLight">Whether Windows' own mode (taskbar and Start) is light.</param>
    public static bool IsLight(AppTheme theme, bool windowsIsLight) => theme switch
    {
        AppTheme.Light => true,
        AppTheme.Dark => false,
        _ => windowsIsLight,
    };
}
