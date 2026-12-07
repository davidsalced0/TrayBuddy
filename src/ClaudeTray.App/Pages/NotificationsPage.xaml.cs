using ClaudeTray.App.Services;
using ClaudeTray.App.ViewModels;
using ClaudeTray.Core.Notifications;
using ClaudeTray.Core.Presentation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Pages;

/// <summary>Settings page: what notifies, when, and do not disturb.</summary>
internal sealed partial class NotificationsPage : UserControl
{
    private readonly SessionActions _actions;

    public NotificationsPage(SettingsViewModel viewModel, SessionActions actions)
    {
        ViewModel = viewModel;
        _actions = actions;
        InitializeComponent();
        StatusIconColors.Follow(this, (DoneIcon, StatusColor.Done), (NeedsYouIcon, StatusColor.NeedsYou), (ErrorIcon, StatusColor.Error));
    }

    public SettingsViewModel ViewModel { get; }

    private void OnDndOff(object sender, RoutedEventArgs e) => _actions.SetDoNotDisturb(DoNotDisturbChoice.Off);

    private void OnDndThirtyMinutes(object sender, RoutedEventArgs e) => _actions.SetDoNotDisturb(DoNotDisturbChoice.ThirtyMinutes);

    private void OnDndOneHour(object sender, RoutedEventArgs e) => _actions.SetDoNotDisturb(DoNotDisturbChoice.OneHour);

    private void OnDndTomorrow(object sender, RoutedEventArgs e) => _actions.SetDoNotDisturb(DoNotDisturbChoice.UntilTomorrow);
}
