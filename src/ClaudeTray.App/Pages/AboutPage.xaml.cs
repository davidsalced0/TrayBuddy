using ClaudeTray.App.Services;
using ClaudeTray.Core.Ipc;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>Settings page: the version, where the files are, and the setup again.</summary>
internal sealed partial class AboutPage : UserControl
{
    private readonly SettingsService _settings;
    private readonly SessionActions _actions;

    public AboutPage(SettingsService settings, SessionActions actions)
    {
        _settings = settings;
        _actions = actions;
        InitializeComponent();
    }

    private void OnRunSetup(object sender, RoutedEventArgs e)
    {
        _actions.RequestClose();
        _actions.RunSetup();
    }

    private void OnOpenSettingsFile(object sender, RoutedEventArgs e)
    {
        _settings.EnsureFile();
        SessionActions.OpenFile(AppPaths.SettingsPath);
    }

    private void OnOpenLog(object sender, RoutedEventArgs e) => SessionActions.OpenFile(AppLog.FilePath);

    private void OnOpenDataFolder(object sender, RoutedEventArgs e) => SessionActions.OpenFolder(AppPaths.DataDirectory);
}
