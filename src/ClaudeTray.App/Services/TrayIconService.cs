using ClaudeTray.Core.Ipc;
using CommunityToolkit.Mvvm.Input;
using H.NotifyIcon;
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
    private readonly StatusIconRenderer _icons = new();
    private readonly TaskbarIcon _taskbarIcon;
    private readonly ToggleMenuFlyoutItem _showAll;
    private readonly MenuFlyoutItem _hookItem;
    private TrayLook? _currentLook;

    public TrayIconService(SessionHub hub, HookStatusService hookStatus, SessionActions actions, Action toggleWindow)
    {
        _hub = hub;
        _hookStatus = hookStatus;

        _showAll = new ToggleMenuFlyoutItem
        {
            Text = "Show headless and editor sessions",
            IsChecked = hub.ShowAllSessions,
            Command = new RelayCommand(actions.ToggleShowAll),
        };
        _hookItem = new MenuFlyoutItem { Command = new AsyncRelayCommand(actions.InstallHookAsync) };

        var menu = new MenuFlyout();
        menu.Items.Add(_showAll);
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
        _hookStatus.Changed += (_, _) => RefreshHookItem();
    }

    public void Dispose()
    {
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

        var tip = aggregate.Summary;
        _taskbarIcon.ToolTipText = tip.Length <= MaxToolTip ? tip : string.Concat(tip.AsSpan(0, MaxToolTip - 1), "…");
        _showAll.IsChecked = _hub.ShowAllSessions;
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
