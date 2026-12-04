using Microsoft.UI.Xaml;
using Microsoft.Win32;

namespace ClaudeTray.App.Services;

/// <summary>
/// The Windows color mode (taskbar, Start, notification area), which is a separate setting from
/// the app color mode that WinUI follows by default. The tray window belongs to the shell, so it
/// follows the Windows mode.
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

    public static ElementTheme Current => IsLight ? ElementTheme.Light : ElementTheme.Dark;
}
