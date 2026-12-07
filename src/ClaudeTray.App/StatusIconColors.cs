using ClaudeTray.App.ViewModels;
using ClaudeTray.Core.Presentation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App;

/// <summary>Gives icons the colors of the session rows, for the light or dark theme of their view.</summary>
internal static class StatusIconColors
{
    public static void Follow(FrameworkElement view, params (FontIcon Icon, StatusColor Color)[] icons)
    {
        void Paint()
        {
            foreach (var (icon, color) in icons)
            {
                icon.Foreground = SessionItemViewModel.BrushFor(color, view.ActualTheme == ElementTheme.Light);
            }
        }

        // The theme is only known for sure once the view is in a window.
        view.Loaded += (_, _) => Paint();
        view.ActualThemeChanged += (_, _) => Paint();
        Paint();
    }
}
