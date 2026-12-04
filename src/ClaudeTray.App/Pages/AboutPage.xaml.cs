using ClaudeTray.App.Services;
using ClaudeTray.Core.Ipc;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>Settings page: the version and where the files are.</summary>
internal sealed partial class AboutPage : UserControl
{
    private readonly SettingsService _settings;

    public AboutPage(SettingsService settings)
    {
        _settings = settings;
        InitializeComponent();
    }

    private void OnOpenSettingsFile(object sender, RoutedEventArgs e)
    {
        _settings.EnsureFile();
        SessionActions.OpenFile(AppPaths.SettingsPath);
    }

    private void OnOpenLog(object sender, RoutedEventArgs e) => SessionActions.OpenFile(AppLog.FilePath);

    private void OnOpenDataFolder(object sender, RoutedEventArgs e) => SessionActions.OpenFolder(AppPaths.DataDirectory);
}
