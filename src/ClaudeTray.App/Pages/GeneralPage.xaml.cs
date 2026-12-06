using ClaudeTray.App.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>Settings page: starting with Windows, the keyboard shortcut, ended sessions and exiting.</summary>
internal sealed partial class GeneralPage : UserControl
{
    public GeneralPage(SettingsViewModel viewModel, ShortcutViewModel shortcut)
    {
        ViewModel = viewModel;
        InitializeComponent();
        ShortcutHost.Content = new ShortcutControl(shortcut);
    }

    public SettingsViewModel ViewModel { get; }
}
