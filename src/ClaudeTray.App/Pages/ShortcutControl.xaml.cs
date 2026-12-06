using ClaudeTray.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>The shortcut that opens the session list: on or off, and the keys (PLAN.md §4.7).</summary>
internal sealed partial class ShortcutControl : UserControl
{
    public ShortcutControl(ShortcutViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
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
