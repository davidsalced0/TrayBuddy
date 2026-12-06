using ClaudeTray.App.Services;
using ClaudeTray.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ClaudeTray.App.Pages;

/// <summary>Settings page: the Claude Code hook, installed, repaired or removed (PLAN.md §5).</summary>
internal sealed partial class HooksPage : UserControl
{
    public HooksPage(HookViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Connection.Content = new HookConnectionControl(viewModel);

        // Each time the page is shown: the file may have been edited, and an old result is stale.
        Loaded += (_, _) =>
        {
            ViewModel.ClearResult();
            ViewModel.Refresh();
        };
    }

    public HookViewModel ViewModel { get; }

    private void OnRemoveClick(object sender, RoutedEventArgs e) => FlyoutBase.ShowAttachedFlyout(RemoveButton);

    private async void OnConfirmRemove(object sender, RoutedEventArgs e)
    {
        FlyoutBase.GetAttachedFlyout(RemoveButton)?.Hide();
        await ViewModel.RemoveAsync();
    }

    private void OnOpenSettings(object sender, RoutedEventArgs e) => SessionActions.OpenFile(HookViewModel.SettingsPath);

    private void OnShowProgram(object sender, RoutedEventArgs e) => SessionActions.ShowInFolder(HookViewModel.ProgramPath);
}
