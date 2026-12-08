using TrayBuddy.App.Services;
using TrayBuddy.App.ViewModels;
using TrayBuddy.Core.Ipc;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace TrayBuddy.App.Pages;

/// <summary>Settings page: the version, updates (PLAN.md §10.6), where the files are, and the setup again.</summary>
internal sealed partial class AboutPage : UserControl
{
    private readonly SettingsService _settings;
    private readonly SessionActions _actions;

    public AboutPage(SettingsService settings, SessionActions actions, UpdatesViewModel updates)
    {
        _settings = settings;
        _actions = actions;
        Updates = updates;
        InitializeComponent();
    }

    public UpdatesViewModel Updates { get; }

    // "Last checked today at…" may have aged since the page was last shown.
    private void OnLoaded(object sender, RoutedEventArgs e) => Updates.Refresh();

    private async void OnCheck(object sender, RoutedEventArgs e) => await Updates.CheckAsync();

    private void OnRestartToUpdate(object sender, RoutedEventArgs e) => Updates.RestartToUpdate();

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
