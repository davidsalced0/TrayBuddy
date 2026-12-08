using TrayBuddy.App.Services;
using TrayBuddy.App.ViewModels;
using TrayBuddy.Core.Ipc;
using TrayBuddy.Core.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace TrayBuddy.App.Pages;

/// <summary>Settings page: the version, updates (PLAN.md §10.6), where the files are, and the setup again.</summary>
internal sealed partial class AboutPage : UserControl
{
    private readonly SettingsService _settings;
    private readonly SessionActions _actions;
    private bool _askingChannel; // the Beta warning is open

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

    /// <summary>
    /// Choosing Beta warns that betas may be unstable and asks first; Stable needs no asking. The box
    /// is also set from the settings (a refresh, Cancel below), which changes nothing.
    /// </summary>
    private async void OnChannelChanged(object sender, SelectionChangedEventArgs e)
    {
        var chosen = (UpdateChannel)ChannelBox.SelectedIndex;
        if (ChannelBox.SelectedIndex < 0 || chosen == (UpdateChannel)Updates.ChannelIndex || _askingChannel)
        {
            return;
        }

        if (chosen == UpdateChannel.Beta && !await ConfirmBetaAsync())
        {
            ChannelBox.SelectedIndex = Updates.ChannelIndex;
            return;
        }

        Updates.ChannelIndex = (int)chosen;
    }

    private async Task<bool> ConfirmBetaAsync()
    {
        if (XamlRoot is null)
        {
            return false;
        }

        _askingChannel = true;
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                RequestedTheme = ActualTheme,
                Title = "Get beta versions?",
                Content = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Text = "Betas bring new features first, but they're less tested and may be unstable: something can break "
                        + "or behave oddly until the stable version comes out.\n\n"
                        + "You can go back to Stable at any time. You keep the beta you have until a stable version is newer.",
                },
                PrimaryButtonText = "Switch to Beta",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
            };
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
        finally
        {
            _askingChannel = false;
        }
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
