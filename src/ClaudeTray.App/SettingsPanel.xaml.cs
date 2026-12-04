using ClaudeTray.App.Services;
using ClaudeTray.App.ViewModels;
using ClaudeTray.Core.Ipc;
using ClaudeTray.Core.Notifications;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App;

/// <summary>The content of the settings window.</summary>
internal sealed partial class SettingsPanel : UserControl
{
    private readonly SessionActions _actions;
    private readonly SettingsService _settings;

    public SettingsPanel(SettingsViewModel viewModel, SessionActions actions, SettingsService settings)
    {
        ViewModel = viewModel;
        _actions = actions;
        _settings = settings;
        InitializeComponent();
    }

    public SettingsViewModel ViewModel { get; }

    /// <summary>What the window uses as its title bar.</summary>
    public UIElement TitleBarElement => TitleBar;

    private void OnDndOff(object sender, RoutedEventArgs e) => _actions.SetDoNotDisturb(DoNotDisturbChoice.Off);

    private void OnDndThirtyMinutes(object sender, RoutedEventArgs e) => _actions.SetDoNotDisturb(DoNotDisturbChoice.ThirtyMinutes);

    private void OnDndOneHour(object sender, RoutedEventArgs e) => _actions.SetDoNotDisturb(DoNotDisturbChoice.OneHour);

    private void OnDndTomorrow(object sender, RoutedEventArgs e) => _actions.SetDoNotDisturb(DoNotDisturbChoice.UntilTomorrow);

    private void OnOpenSettingsFile(object sender, RoutedEventArgs e)
    {
        _settings.EnsureFile();
        SessionActions.OpenFile(AppPaths.SettingsPath);
    }

    private void OnOpenLog(object sender, RoutedEventArgs e) => SessionActions.OpenFile(AppLog.FilePath);

    private void OnOpenDataFolder(object sender, RoutedEventArgs e) => SessionActions.OpenFolder(AppPaths.DataDirectory);
}
