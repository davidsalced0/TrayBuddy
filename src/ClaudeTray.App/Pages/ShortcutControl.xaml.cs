using ClaudeTray.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>The shortcut that opens the session list: on or off, and the keys (PLAN.md §4.7).</summary>
internal sealed partial class ShortcutControl : UserControl
{
    /// <param name="showIcon">For a list whose other cards have icons, as on the setup's last step.</param>
    public ShortcutControl(ShortcutViewModel viewModel, bool showIcon = false)
    {
        ViewModel = viewModel;
        InitializeComponent();

        if (showIcon)
        {
            SwitchCard.HeaderIcon = new FontIcon { Glyph = "" }; // KeyboardClassic
            KeysCard.Padding = new Thickness(58, 12, 16, 12); // lines its text up with the title above
        }
    }

    public ShortcutViewModel ViewModel { get; }

    private async void OnChange(object sender, RoutedEventArgs e)
    {
        // While the dialog is open the shortcut is let go of, so that pressing it can be recorded too.
        var dialog = new ShortcutDialog(ViewModel.Hotkeys, ViewModel.Shortcut) { XamlRoot = XamlRoot, RequestedTheme = ActualTheme };
        ViewModel.Hotkeys.Suspend();
        try
        {
            if (await dialog.ShowAsync() == ContentDialogResult.Primary && dialog.Chosen is { } chosen)
            {
                ViewModel.Save(chosen);
            }
        }
        finally
        {
            ViewModel.Hotkeys.Resume();
        }
    }
}
