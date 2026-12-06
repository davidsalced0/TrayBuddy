using ClaudeTray.Core.Ipc;
using ClaudeTray.Core.Notifications;
using ClaudeTray.Core.Presentation;
using ClaudeTray.Core.Settings;
using CommunityToolkit.Mvvm.Input;
using H.NotifyIcon;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;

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
    private readonly DispatcherQueue _ui;
    private readonly DispatcherQueueTimer _animation;
    private readonly DispatcherQueueTimer _redraw;
    private readonly TaskbarIcon _taskbarIcon;
    private readonly ToggleMenuFlyoutItem _showAll;
    private readonly MenuFlyoutItem _hookItem;
    private TrayLook? _currentLook;
    private TrayIconStyle _currentStyle;
    private bool _currentAnimated;
    private int _frame;
    private long _lastKeyboardSelect = -1000;

    public TrayIconService(SessionHub hub, HookStatusService hookStatus, SettingsService settings, StartupService startup, HotkeyService hotkeys, SessionActions actions, Action toggleWindow)
    {
        _hub = hub;
        _hookStatus = hookStatus;
        _settings = settings;
        _ui = DispatcherQueue.GetForCurrentThread();

        _animation = _ui.CreateTimer();
        _animation.Interval = TrayAnimation.FrameInterval;
        _animation.Tick += (_, _) => NextFrame();

        // Windows sends several messages for one theme or scale change; redraw once they settle.
        _redraw = _ui.CreateTimer();
        _redraw.Interval = TimeSpan.FromMilliseconds(500);
        _redraw.IsRepeating = false;
        _redraw.Tick += (_, _) => RedrawIfChanged();

        _showAll = new ToggleMenuFlyoutItem
        {
            Text = "Show headless and editor sessions",
            IsChecked = hub.ShowAllSessions,
            Command = new RelayCommand(actions.ToggleShowAll),
        };
        _hookItem = new MenuFlyoutItem { Command = new AsyncRelayCommand(actions.InstallHookFromMenuAsync) };

        _dndOff = new ToggleMenuFlyoutItem { Text = "Off", Command = new RelayCommand(() => actions.SetDoNotDisturb(DoNotDisturbChoice.Off)) };
        _dnd = new MenuFlyoutSubItem { Text = "Do not disturb" };
        _dnd.Items.Add(_dndOff);
        _dnd.Items.Add(new MenuFlyoutItem { Text = "For 30 minutes", Command = new RelayCommand(() => actions.SetDoNotDisturb(DoNotDisturbChoice.ThirtyMinutes)) });
        _dnd.Items.Add(new MenuFlyoutItem { Text = "For 1 hour", Command = new RelayCommand(() => actions.SetDoNotDisturb(DoNotDisturbChoice.OneHour)) });
        _dnd.Items.Add(new MenuFlyoutItem { Text = "Until tomorrow", Command = new RelayCommand(() => actions.SetDoNotDisturb(DoNotDisturbChoice.UntilTomorrow)) });

        // Refreshes the menu and tooltip when Do not disturb runs out.
        _dndExpiry = _ui.CreateTimer();
        _dndExpiry.IsRepeating = false;
        _dndExpiry.Tick += (_, _) => Refresh();

        // The item flips its own check when clicked; the service's state then sets it right.
        var startWithWindows = new ToggleMenuFlyoutItem { Text = "Start with Windows", IsChecked = startup.IsEnabled };
        startWithWindows.Command = new RelayCommand(() =>
        {
            startup.SetEnabled(!startup.IsEnabled);
            startWithWindows.IsChecked = startup.IsEnabled; // also when the change failed
        });
        startup.Changed += (_, _) => startWithWindows.IsChecked = startup.IsEnabled;

        // Also the way in from the keyboard: Win+B, the arrows to the icon, Shift+F10.
        // A tab before the shortcut puts it at the right of the native menu, as accelerators are.
        var open = new MenuFlyoutItem { Command = new RelayCommand(toggleWindow) };
        void ShowShortcut() => open.Text = hotkeys.ActiveText is { } keys ? $"Open sessions\t{keys}" : "Open sessions";
        ShowShortcut();
        hotkeys.Changed += (_, _) => ShowShortcut();

        var menu = new MenuFlyout();
        menu.Items.Add(open);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(_showAll);
        menu.Items.Add(_dnd);
        menu.Items.Add(_hookItem);
        menu.Items.Add(startWithWindows);
        menu.Items.Add(new MenuFlyoutItem { Text = "Settings…", Command = new RelayCommand(actions.OpenSettings) });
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

        // Win+B, the arrows to the icon, then Enter or Space: the library only reports it.
        _taskbarIcon.TrayIcon.MessageWindow.KeyboardEventReceived += (_, args) =>
        {
            // Only KeySelect: Windows also reports a plain left click as Select, which the click command already handles.
            // Windows can report one Enter twice; a second one right after would close the window again.
            var now = Environment.TickCount64;
            if (args.KeyboardEvent == H.NotifyIcon.Core.KeyboardEvent.KeySelect
                && now - _lastKeyboardSelect > 300)
            {
                _lastKeyboardSelect = now;
                _ui.TryEnqueue(() => KeyboardSelected?.Invoke(this, EventArgs.Empty));
            }
        };
        _hub.Changed += (_, _) => Refresh();
        _settings.Changed += (_, _) => Refresh();
        _hookStatus.Changed += (_, _) => RefreshHookItem();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    /// <summary>The icon was chosen with the keyboard (Enter or Space after Win+B).</summary>
    public event EventHandler? KeyboardSelected;

    /// <summary>Where the icon is on screen (or the notification area, if it's hidden); null without a taskbar.</summary>
    public Windows.Graphics.PointInt32? IconLocation() =>
        Interop.TrayIconLocator.Find(_taskbarIcon.TrayIcon.WindowHandle, _taskbarIcon.TrayIcon.Id);

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; // static events: they would keep us alive
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _animation.Stop();
        _redraw.Stop();
        _dndExpiry.Stop();
        _taskbarIcon.Dispose();
        _icons.Dispose();
    }

    private void Refresh()
    {
        var aggregate = _hub.Tracker.Aggregate();

        var look = TrayLooks.For(aggregate.Top);
        var style = _settings.Current.TrayIconStyle;
        var animated = _settings.Current.AnimateIcon;
        if (look != _currentLook || style != _currentStyle || animated != _currentAnimated)
        {
            _currentLook = look;
            _currentStyle = style;
            _currentAnimated = animated;
            _frame = 0;
            ShowIcon();
        }

        UpdateAnimation();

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

    private void ShowIcon() => _taskbarIcon.Icon = _icons.Get(_currentStyle, _currentAnimated, _currentLook ?? TrayLook.NoSessions, _frame);

    /// <summary>The timer only runs while there is something to move, so the app is otherwise idle.</summary>
    private void UpdateAnimation()
    {
        if (_settings.Current.AnimateIcon && _currentLook is { } look && look.IsAnimated())
        {
            if (!_animation.IsRunning)
            {
                _animation.Start();
            }
        }
        else if (_animation.IsRunning || _frame != 0)
        {
            _animation.Stop();
            _frame = 0;
            ShowIcon();
        }
    }

    private void NextFrame()
    {
        _frame = (_frame + 1) % TrayAnimation.FrameCount;
        ShowIcon();
    }

    // Raised on a SystemEvents thread.
    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) => QueueRedraw();

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => QueueRedraw();

    private void QueueRedraw() => _ui.TryEnqueue(() =>
    {
        _redraw.Stop();
        _redraw.Start();
    });

    private void RedrawIfChanged()
    {
        if (_icons.UpdateEnvironment() is { } old)
        {
            ShowIcon();
            old.Dispose();
        }
    }

    private void RefreshHookItem()
    {
        (_hookItem.Text, _hookItem.IsEnabled) = _hookStatus.ExecutableMissing
            ? ("Claude Code hook missing", false)
            : _hookStatus.State switch
            {
                HookInstallState.NotInstalled => ("Install Claude Code hook", true),
                HookInstallState.NeedsRepair => ("Repair Claude Code hook", true),
                _ => ("Claude Code hook installed ✔", false),
            };
    }
}
