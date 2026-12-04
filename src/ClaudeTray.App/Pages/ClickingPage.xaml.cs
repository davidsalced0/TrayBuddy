using ClaudeTray.App.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>Settings page: What a click on a session does.</summary>
internal sealed partial class ClickingPage : UserControl
{
    public ClickingPage(SettingsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public SettingsViewModel ViewModel { get; }
}
