using ClaudeTray.App.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>Settings page: how the tray icon looks and whether it moves.</summary>
internal sealed partial class TrayIconPage : UserControl
{
    public TrayIconPage(SettingsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public SettingsViewModel ViewModel { get; }
}
