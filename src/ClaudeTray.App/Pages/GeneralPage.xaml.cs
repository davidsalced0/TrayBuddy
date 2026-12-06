using ClaudeTray.App.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>Settings page: starting with Windows, ended sessions and exiting.</summary>
internal sealed partial class GeneralPage : UserControl
{
    public GeneralPage(SettingsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public SettingsViewModel ViewModel { get; }
}
