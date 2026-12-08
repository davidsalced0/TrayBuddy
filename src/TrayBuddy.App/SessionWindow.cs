using System.Numerics;
using TrayBuddy.App.Interop;
using TrayBuddy.App.Pages;
using TrayBuddy.App.Services;
using TrayBuddy.App.ViewModels;
using TrayBuddy.Core.Presentation;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;
using WinRT.Interop;

namespace TrayBuddy.App;

/// <summary>
/// The acrylic window that opens on a left click on the tray icon (PLAN.md §4.2): borderless,
/// always on top, not in the taskbar or Alt+Tab, anchored to the tray corner. It is created once
/// and shown and hidden, and it closes when it loses focus. It shows either the sessions or the
/// settings (§4.5).
/// </summary>
internal sealed class SessionWindow : Window
{
    private const double WidthDip = 380;
    private const double MarginDip = 12;
    private const double GapDip = 6; // distance from the taskbar
    private const double MinHeightDip = 140;
    private const double MaxHeightFraction = 0.7;
    private const int ProbeEveryTicks = 5;

    // Clicking the tray icon to close the window first deactivates it (closing it), then the
    // click arrives: without this guard the click would reopen it at once.
    private static readonly TimeSpan ReopenGuard = TimeSpan.FromMilliseconds(300);


    private readonly SessionHub _hub;
    private readonly HookStatusService _hook;
    private readonly SettingsService _settings;
    private readonly SessionProbe _probe;
    private readonly SessionListViewModel _viewModel = new();
    private readonly SessionPanel _panel;
    private readonly SettingsHost _settingsHost;
    private readonly Grid _root = new();
    private readonly DispatcherQueueTimer _clock;
    private int _tick;
    private DateTimeOffset _lastDeactivated = DateTimeOffset.MinValue;
    private bool _inSettings;
    private bool? _switchingTo; // the view the open window is changing to, while it does
    private int _switch; // numbers those changes, so that a newer one, or hiding, ends the older
    private PointInt32 _anchor;
    private PointInt32? _nextAnchor; // where the next opening goes when not at the mouse pointer
    private bool _openedByKeyboard;
    private int _extraHeightPx; // what the up-front measure under-estimates, learned from the real layout

    public SessionWindow(SessionHub hub, HookStatusService hook, SessionActions actions, SettingsService settings, StartupService startup, HotkeyService hotkeys, UpdateController updates)
    {
        _hub = hub;
        _hook = hook;
        _settings = settings;
        _probe = new SessionProbe(DispatcherQueue);
        _panel = new SessionPanel(_viewModel, actions, settings);

        Title = "Claude Code sessions";
        SystemBackdrop = new DesktopAcrylicBackdrop();
        _settingsHost = new SettingsHost(actions, settings, startup, hook, hotkeys, updates) { Visibility = Visibility.Collapsed };
        _settingsHost.Closed += (_, _) => SwitchView(settings: false);
        _root.Children.Add(_panel);
        _root.Children.Add(_settingsHost);
        Content = _root;

        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
        AppWindow.IsShownInSwitchers = false;

        // Alt+F4 must not destroy the window; it only hides it.
        AppWindow.Closing += (_, e) =>
        {
            e.Cancel = true;
            Hide();
        };
        Activated += OnActivated;

        _clock = DispatcherQueue.CreateTimer();
        _clock.Interval = TimeSpan.FromSeconds(1);
        _clock.Tick += (_, _) => OnClockTick();

        actions.CloseRequested += (_, _) => Hide();
        hub.Changed += (_, _) => OnHubChanged();
        hook.Changed += (_, _) => OnHubChanged();
        settings.Changed += (_, _) =>
        {
            if (IsOpen)
            {
                ApplyTheme(); // the Theme setting, changed in the settings view
            }

            OnHubChanged();
        };
        _probe.Changed += (_, _) => OnHubChanged();
        updates.Changed += (_, _) => _panel.ShowUpdateDot = updates.ShowsReadyDot;
    }

    public bool IsOpen { get; private set; }

    /// <summary>Light or dark as the Theme setting says, applied each time the window opens and when the setting changes.</summary>
    private void ApplyTheme()
    {
        var light = SystemTheme.IsLightFor(_settings.Current.Theme);
        _root.RequestedTheme = light ? ElementTheme.Light : ElementTheme.Dark;
        var shade = light ? (byte)0xF3 : (byte)0x2E; // close to what the acrylic comes out as
        WindowEraseColor.Set(WindowNative.GetWindowHandle(this), shade, shade, shade);
    }

    /// <summary>Opens the window if closed, closes it if open; positioned for the current mouse position.</summary>
    public void Toggle()
    {
        if (IsOpen)
        {
            Hide();
        }
        else if (DateTimeOffset.Now - _lastDeactivated >= ReopenGuard)
        {
            ShowSessions();
        }
    }

    /// <summary>
    /// From the keyboard (the shortcut, or Enter on the tray icon): opens the sessions at
    /// <paramref name="anchor"/> (the tray icon) with the first row focused, or hides the window if it
    /// is open. No reopen guard: the keyboard does not take the focus away first.
    /// </summary>
    public void ToggleFromKeyboard(PointInt32? anchor)
    {
        if (IsOpen)
        {
            Hide();
            return;
        }

        _nextAnchor = anchor;
        _openedByKeyboard = true;
        ShowSessions();
    }

    /// <summary>Opens, or switches, to the sessions.</summary>
    public void ShowSessions()
    {
        if (IsOpen)
        {
            SwitchView(settings: false);
        }
        else
        {
            SetView(settings: false);
        }

        Present();
    }

    /// <summary>Opens, or switches, to the settings home.</summary>
    public void ShowSettings()
    {
        _settingsHost.Navigate(SettingsPage.Home, forward: null);
        if (IsOpen)
        {
            SwitchView(settings: true);
        }
        else
        {
            SetView(settings: true);
        }

        Present();
    }

    private void SetView(bool settings)
    {
        _switch++;
        _switchingTo = null;
        _inSettings = settings;
        ViewTransition.SetShown(_panel, true);
        ViewTransition.SetShown(_settingsHost, true);
        _panel.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        _settingsHost.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        _settingsHost.OnScreen = settings && IsOpen;
    }

    /// <summary>
    /// Changes the view of the open window in three steps: the old view slides out, the window
    /// resizes while nothing is on it, and the new view slides in once the new size has been drawn.
    /// Resizing under visible content would show it doubled, and black where the window grew.
    /// </summary>
    private async void SwitchView(bool settings)
    {
        if ((_switchingTo ?? _inSettings) == settings)
        {
            return;
        }

        var turn = ++_switch;
        _switchingTo = settings;
        var leaving = _inSettings ? _settingsHost : (UIElement)_panel;
        await ViewTransition.SlideOutAsync(leaving, forward: settings);
        await ViewTransition.FramesAsync(2); // until the empty window is what is on screen
        if (turn != _switch)
        {
            return;
        }

        var entering = settings ? _settingsHost : (UIElement)_panel;
        SetView(settings);
        turn = _switch;
        ViewTransition.SetShown(entering, false);
        if (!settings)
        {
            Refresh();
        }

        Place();
        await ViewTransition.FramesAsync(2);
        if (turn != _switch)
        {
            return;
        }

        // The rows are laid out now. Fit the window to them while it is still empty.
        var height = AppWindow.Size.Height;
        GrowToFitContent();
        if (AppWindow.Size.Height != height)
        {
            await ViewTransition.FramesAsync(2);
            if (turn != _switch)
            {
                return;
            }
        }

        ViewTransition.SlideIn(entering, forward: settings);
        SettleLater();
    }

    /// <summary>What needs a layout pass first: the keyboard focus, or sizing to the realized rows.</summary>
    private void SettleLater() => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
    {
        if (!IsOpen)
        {
            return;
        }

        var keyboard = _openedByKeyboard;
        _openedByKeyboard = false;
        if (_inSettings)
        {
            _settingsHost.FocusDefault();
        }
        else
        {
            GrowToFitContent();

            // Gives the keyboard to the first session, so Esc and the arrows work at once. Opened by
            // the shortcut, its focus rectangle shows: the keys were pressed in another app.
            _panel.FocusDefault(keyboard);
        }
    });

    private void Present()
    {
        if (IsOpen)
        {
            NativeMethods.SetForegroundWindow(WindowNative.GetWindowHandle(this));
            return;
        }

        if (_nextAnchor is { } anchor)
        {
            _anchor = anchor;
        }
        else
        {
            NativeMethods.GetCursorPos(out var cursor);
            _anchor = new PointInt32(cursor.X, cursor.Y);
        }

        _nextAnchor = null;

        _hook.Refresh();
        SampleMemory();
        _extraHeightPx = 0;
        ApplyTheme();
        _root.Visibility = Visibility.Visible;
        Refresh();
        Place();

        IsOpen = true;
        _settingsHost.OnScreen = _inSettings;
        Activate();
        var handle = WindowNative.GetWindowHandle(this);
        // The presenter's always-on-top flag does not survive Hide/Show; without it the window can
        // open behind the foreground app when Windows refuses to move focus to us.
        NativeMethods.SetWindowPos(handle, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0, NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = false;
            presenter.IsAlwaysOnTop = true;
        }

        AppWindow.MoveInZOrderAtTop();
        NativeMethods.SetForegroundWindow(handle);
        PlayEntrance();
        _clock.Start();

        // Item templates are realized by the first layout pass; size again once it has run.
        SettleLater();
    }

    public void Hide()
    {
        if (!IsOpen)
        {
            return;
        }
        IsOpen = false;
        OpenPopups.CloseDialogs(Content.XamlRoot);
        SetView(_switchingTo ?? _inSettings); // a view change under way ends here, fully shown
        _settingsHost.OnScreen = false;
        _clock.Stop();
        AppWindow.Hide();
        _root.Visibility = Visibility.Collapsed; // stops spinners while hidden
    }

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated && IsOpen)
        {
            _lastDeactivated = DateTimeOffset.Now;
            Hide();
        }
    }

    private void OnHubChanged()
    {
        if (!IsOpen)
        {
            return;
        }

        Refresh();
        Place(); // the content height may have changed
    }

    /// <summary>After a real layout pass: if rows are scrolled out of view, add their height back.</summary>
    private void GrowToFitContent()
    {
        if (_inSettings)
        {
            return;
        }

        var overflow = _panel.OverflowHeight;
        if (overflow >= 1)
        {
            var scale = NativeMethods.ScaleAt(_anchor.X, _anchor.Y);
            _extraHeightPx += (int)Math.Ceiling(overflow * scale);
        }

        Place();
    }

    /// <summary>
    /// Updates the rows. A row that moves is made again, which loses the keyboard focus: it goes
    /// back to the same session.
    /// </summary>
    private void Refresh()
    {
        var focused = IsOpen ? _panel.FocusedSessionId() : null;
        _viewModel.Refresh(_hub.Tracker, _hook, _probe, _settings.Current, DateTimeOffset.Now);
        if (focused is not null)
        {
            _panel.KeepFocusOn(focused);
        }
    }

    /// <summary>Every second: the timers tick and memory is measured again (real time). Every few seconds the window is re-fitted.</summary>
    private void OnClockTick()
    {
        _tick++;
        if (_inSettings)
        {
            _settingsHost.Tick();
            return;
        }

        _viewModel.Tick(DateTimeOffset.Now);
        SampleMemory();
        Refresh();
        if (_tick % ProbeEveryTicks == 0)
        {
            Place(); // memory and git may have changed the row heights
        }
    }

    private void SampleMemory()
    {
        if (_settings.Current.ShowMemory)
        {
            _probe.SampleMemory(_hub.Tracker.Sessions); // all of them, hidden ones too, for the total
        }
    }

    /// <summary>Sizes the window to its content (the settings take the maximum) and puts it in the tray-side corner of the click's monitor.</summary>
    private void Place()
    {
        var anchor = new PixelPoint(_anchor.X, _anchor.Y);
        var area = DisplayArea.GetFromPoint(_anchor, DisplayAreaFallback.Nearest);
        var work = ToRect(area.WorkArea);
        var bounds = ToRect(area.OuterBounds);
        var scale = NativeMethods.ScaleAt(anchor.X, anchor.Y);

        var maxHeight = (int)(work.Height * MaxHeightFraction);
        var height = maxHeight;
        if (!_inSettings)
        {
            _panel.UpdateLayout();
            _panel.Measure(new Size(WidthDip, double.PositiveInfinity));
            var contentHeight = (int)Math.Ceiling(_panel.DesiredSize.Height * scale) + _extraHeightPx;
            height = Math.Clamp(contentHeight, (int)(MinHeightDip * scale), maxHeight);
        }

        var rect = FlyoutPlacement.Calculate(
            work,
            bounds,
            anchor,
            (int)Math.Round(WidthDip * scale),
            height,
            (int)Math.Round(MarginDip * scale),
            (int)Math.Round(GapDip * scale));
        AppWindow.MoveAndResize(new RectInt32(rect.Left, rect.Top, rect.Width, rect.Height));
    }

    /// <summary>A short slide-up and fade, like the system flyouts.</summary>
    private void PlayEntrance()
    {
        var visual = ElementCompositionPreview.GetElementVisual(_root);
        var compositor = visual.Compositor;
        var easing = compositor.CreateCubicBezierEasingFunction(new Vector2(0.1f, 0.9f), new Vector2(0.2f, 1f));

        var slide = compositor.CreateVector3KeyFrameAnimation();
        slide.InsertKeyFrame(0f, new Vector3(0f, 16f, 0f));
        slide.InsertKeyFrame(1f, Vector3.Zero, easing);
        slide.Duration = TimeSpan.FromMilliseconds(200);

        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0f);
        fade.InsertKeyFrame(1f, 1f, easing);
        fade.Duration = TimeSpan.FromMilliseconds(160);

        visual.StartAnimation("Offset", slide);
        visual.StartAnimation("Opacity", fade);
    }

    private static PixelRect ToRect(RectInt32 r) => new(r.X, r.Y, r.X + r.Width, r.Y + r.Height);
}
