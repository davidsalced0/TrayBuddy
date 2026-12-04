using ClaudeTray.App.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>Settings page: Which details each session shows.</summary>
internal sealed partial class SessionListPage : UserControl
{
    public SessionListPage(SettingsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public SettingsViewModel ViewModel { get; }
}
