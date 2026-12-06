using ClaudeTray.App.Services;
using ClaudeTray.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>Connects Claude Code: the hook's state and its Install / Repair button (PLAN.md §5).</summary>
internal sealed partial class HookConnectionControl : UserControl
{
    public HookConnectionControl(HookViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public HookViewModel ViewModel { get; }

    private async void OnAction(object sender, RoutedEventArgs e) => await ViewModel.InstallAsync();

    private void OnResultClosed(InfoBar sender, InfoBarClosedEventArgs args) => ViewModel.ClearResult();

    private void OnShowBackup(object sender, RoutedEventArgs e) => SessionActions.ShowInFolder(ViewModel.BackupPath);
}
