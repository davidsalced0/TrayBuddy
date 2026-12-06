using ClaudeTray.App.Services;
using ClaudeTray.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

namespace ClaudeTray.App;

/// <summary>The content of the session window: header, session groups, footer.</summary>
internal sealed partial class SessionPanel : UserControl
{
    private readonly SessionActions _actions;
    private readonly SettingsService _settings;

    public SessionPanel(SessionListViewModel viewModel, SessionActions actions, SettingsService settings)
    {
        ViewModel = viewModel;
        _actions = actions;
        _settings = settings;
        InitializeComponent();
    }

    public SessionListViewModel ViewModel { get; }

    /// <summary>How many DIPs of content are scrolled out of view because the window is too short.</summary>
    public double OverflowHeight => Math.Max(0, Scroller.ExtentHeight - Scroller.ViewportHeight);

    private static SessionItemViewModel? Item(object sender) => (sender as FrameworkElement)?.Tag as SessionItemViewModel;

    private async void OnRowClick(object sender, RoutedEventArgs e)
    {
        if (Item(sender) is { } item)
        {
            await _actions.ActivateAsync(item.SessionId);
        }
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e) => SessionActions.OpenFolder(Item(sender)?.Cwd);

    private void OnCopyPath(object sender, RoutedEventArgs e) => SessionActions.Copy(Item(sender)?.Cwd);

    private void OnCopyId(object sender, RoutedEventArgs e) => SessionActions.Copy(Item(sender)?.SessionId);

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (Item(sender) is { } item)
        {
            _actions.Remove(item.SessionId);
        }
    }

    private async void OnHookAction(object sender, RoutedEventArgs e) => ViewModel.ShowHookActionResult(await _actions.InstallHookAsync());

    private void OnHookResultClosed(InfoBar sender, InfoBarClosedEventArgs args) => ViewModel.DismissHookResult();

    private void OnHiddenClick(object sender, RoutedEventArgs e) => _actions.ToggleShowAll();

    // The tray menu's Exit never asks; this button does, unless the user turned that off.
    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        if (_settings.Current.ConfirmExit && sender is FrameworkElement button)
        {
            FlyoutBase.ShowAttachedFlyout(button);
        }
        else
        {
            _actions.RequestExit();
        }
    }

    private void OnConfirmExit(object sender, RoutedEventArgs e) => _actions.RequestExit();

    private void OnSettingsClick(object sender, RoutedEventArgs e) => _actions.OpenSettings();

    private void OnEscape(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        _actions.RequestClose();
    }
}
