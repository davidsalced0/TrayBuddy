using Microsoft.UI.Xaml;
using Microsoft.Win32;
using TrayBuddy.Core.Settings;

namespace TrayBuddy.App.Services;

/// <summary>
/// The Windows color mode (taskbar, Start, notification area), which is a separate setting from
/// the app color mode that WinUI follows by default. The tray window belongs to the shell, so it
/// follows the Windows mode, and so do the windows unless the Theme setting says otherwise.
/// </summary>
internal static class SystemTheme
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static bool IsLight
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("SystemUsesLightTheme") is 1;
        }
    }

    /// <summary>Whether Tray Buddy's windows are light with the Theme setting (the tray icon ignores it).</summary>
    public static bool IsLightFor(AppTheme theme) => ThemePolicy.IsLight(theme, IsLight);

    public static ElementTheme For(AppTheme theme) => IsLightFor(theme) ? ElementTheme.Light : ElementTheme.Dark;
}
