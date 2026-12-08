using TrayBuddy.App.Services;
using TrayBuddy.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace TrayBuddy.App.Pages;

/// <summary>Adds the hooks to Claude Code: their state, the Add hooks / Repair button and what Tray Buddy sees (PLAN.md §5).</summary>
internal sealed partial class HookConnectionControl : UserControl
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822", Justification = "x:Bind needs an instance member.")]
    public Uri PrivacyUri => AppLinks.Privacy;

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
