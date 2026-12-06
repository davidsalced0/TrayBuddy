using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>The settings home: one card per section.</summary>
internal sealed partial class SettingsHomePage : UserControl
{
    private Control? _lastOpened;

    public SettingsHomePage() => InitializeComponent();

    public event EventHandler<SettingsPage>? PageRequested;

    /// <summary>Puts the focus back on the card the user came from.</summary>
    public bool FocusLastOpened() => _lastOpened?.Focus(FocusState.Programmatic) ?? false;

    private void OnSessionList(object? sender, EventArgs e) => Open(sender, SettingsPage.SessionList);

    private void OnTrayIcon(object? sender, EventArgs e) => Open(sender, SettingsPage.TrayIcon);

    private void OnClicking(object? sender, EventArgs e) => Open(sender, SettingsPage.Clicking);

    private void OnNotifications(object? sender, EventArgs e) => Open(sender, SettingsPage.Notifications);

    private void OnHooks(object? sender, EventArgs e) => Open(sender, SettingsPage.Hooks);

    private void OnGeneral(object? sender, EventArgs e) => Open(sender, SettingsPage.General);

    private void OnAbout(object? sender, EventArgs e) => Open(sender, SettingsPage.About);

    private void Open(object? sender, SettingsPage page)
    {
        _lastOpened = sender as Control;
        PageRequested?.Invoke(this, page);
    }
}
