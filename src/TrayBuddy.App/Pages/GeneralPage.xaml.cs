using TrayBuddy.App.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace TrayBuddy.App.Pages;

/// <summary>Settings page: starting with Windows, the theme, the keyboard shortcut, ended sessions and exiting.</summary>
internal sealed partial class GeneralPage : UserControl
{
    public GeneralPage(SettingsViewModel viewModel, ShortcutViewModel shortcut)
    {
        ViewModel = viewModel;
        InitializeComponent();
        ShortcutHost.Content = new ShortcutControl(shortcut, showIcon: true);
    }

    public SettingsViewModel ViewModel { get; }
}
