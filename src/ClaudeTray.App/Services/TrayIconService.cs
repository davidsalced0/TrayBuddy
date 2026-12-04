using ClaudeTray.Core.Ipc;
using ClaudeTray.Core.Notifications;
using CommunityToolkit.Mvvm.Input;
using H.NotifyIcon;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;

namespace ClaudeTray.App.Services;

/// <summary>
/// The tray icon: its picture follows the most urgent visible session, the tooltip shows the
/// summary, a left click toggles the session window, and the right-click menu has the commands.
/// </summary>
internal sealed class TrayIconService : IDisposable
{
    // Shell_NotifyIcon tooltips are limited to 127 characters.
    private const int MaxToolTip = 127;

    private readonly SessionHub _hub;
    private readonly HookStatusService _hookStatus;
    private readonly SettingsService _settings;
    private readonly MenuFlyoutSubItem _dnd;
    private readonly ToggleMenuFlyoutItem _dndOff;
    private readonly DispatcherQueueTimer _dndExpiry;
    private readonly StatusIconRenderer _icons = new();
    private readonly TaskbarIcon _taskbarIcon;
    private readonly ToggleMenuFlyoutItem _showAll;
    private readonly MenuFlyoutItem _hookItem;
    private TrayLook? _currentLook;

    public TrayIconService(SessionHub hub, HookStatusService hookStatus, SettingsService settings, SessionActions actions, Action toggleWindow)
    {
        _hub = hub;
        _hookStatus = hookStatus;
        _settings = settings;

        _showAll = new ToggleMenuFlyoutItem
        {
            Text = "Show headless and editor sessions",
            IsChecked = hub.ShowAllSessions,
            Command = new RelayCommand(actions.ToggleShowAll),
        };
        _hookItem = new MenuFlyoutItem { Command = new AsyncRelayCommand(actions.InstallHookAsync) };

        _dndOff = new ToggleMenuFlyoutItem { Text = "Off", Command = new RelayCommand(() => actions.SetDoNotDisturb(DoNotDisturbChoice.Off)) };
        _dnd = new MenuFlyoutSubItem { Text = "Do not disturb" };
        _dnd.Items.Add(_dndOff);
        _dnd.Items.Add(new MenuFlyoutItem { Text = "For 30 minutes", Command = new RelayCommand(() => actions.SetDoNotDisturb(DoNotDisturbChoice.ThirtyMinutes)) });
        _dnd.Items.Add(new MenuFlyoutItem { Text = "For 1 hour", Command = new RelayCommand(() => actions.SetDoNotDisturb(DoNotDisturbChoice.OneHour)) });
        _dnd.Items.Add(new MenuFlyoutItem { Text = "Until tomorrow", Command = new RelayCommand(() => actions.SetDoNotDisturb(DoNotDisturbChoice.UntilTomorrow)) });

        // Refreshes the menu and tooltip when Do not disturb runs out.
        _dndExpiry = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _dndExpiry.IsRepeating = false;
        _dndExpiry.Tick += (_, _) => Refresh();

        var menu = new MenuFlyout();
        menu.Items.Add(_showAll);
        menu.Items.Add(_dnd);
        menu.Items.Add(_hookItem);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(new MenuFlyoutItem { Text = "Exit", Command = new RelayCommand(actions.RequestExit) });

        _taskbarIcon = new TaskbarIcon
        {
            ContextMenuMode = ContextMenuMode.PopupMenu,
            ContextFlyout = menu,
            LeftClickCommand = new RelayCommand(toggleWindow),
            NoLeftClickDelay = true,
        };

        Refresh();
        RefreshHookItem();
        _taskbarIcon.ForceCreate(enablesEfficiencyMode: false);
        _hub.Changed += (_, _) => Refresh();
        _settings.Changed += (_, _) => Refresh();
        _hookStatus.Changed += (_, _) => RefreshHookItem();
    }

    public void Dispose()
    {
        _dndExpiry.Stop();
        _taskbarIcon.Dispose();
        _icons.Dispose();
    }

    private void Refresh()
    {
        var aggregate = _hub.Tracker.Aggregate();

        var look = StatusIconRenderer.LookFor(aggregate.Top);
        if (look != _currentLook)
        {
            _taskbarIcon.Icon = _icons.Get(look);
            _currentLook = look;
        }

        var now = DateTimeOffset.Now;
        var paused = DoNotDisturb.Describe(_settings.Current, now);
        var tip = paused is null ? aggregate.Summary : $"{aggregate.Summary}\n{paused}";
        _taskbarIcon.ToolTipText = tip.Length <= MaxToolTip ? tip : string.Concat(tip.AsSpan(0, MaxToolTip - 1), "…");
        _showAll.IsChecked = _hub.ShowAllSessions;

        _dndOff.IsChecked = paused is null;
        _dnd.Text = DoNotDisturb.EndText(_settings.Current, now) is { } end ? $"Do not disturb ({end})" : "Do not disturb";
        _dndExpiry.Stop();
        if (_settings.Current.DoNotDisturbUntil is { } until && until > now)
        {
            _dndExpiry.Interval = until - now + TimeSpan.FromSeconds(1);
            _dndExpiry.Start();
        }
    }

    private void RefreshHookItem()
    {
        (_hookItem.Text, _hookItem.IsEnabled) = _hookStatus.ExecutableMissing
            ? ("Claude Code hook not deployed", false)
            : _hookStatus.State switch
            {
                HookInstallState.NotInstalled => ("Install Claude Code hook", true),
                HookInstallState.NeedsRepair => ("Repair Claude Code hook", true),
                _ => ("Claude Code hook installed ✔", false),
            };
    }
}
