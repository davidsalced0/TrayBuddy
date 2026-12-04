using System.Numerics;
using ClaudeTray.App.Interop;
using ClaudeTray.App.Services;
using ClaudeTray.App.ViewModels;
using ClaudeTray.Core.Presentation;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;
using WinRT.Interop;

namespace ClaudeTray.App;

/// <summary>
/// The acrylic window that opens on a left click on the tray icon (PLAN.md §4.2): borderless,
/// always on top, not in the taskbar or Alt+Tab, anchored to the tray corner. It is created once
/// and shown and hidden, and it closes when it loses focus.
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
    private readonly DispatcherQueueTimer _clock;
    private int _tick;
    private DateTimeOffset _lastDeactivated = DateTimeOffset.MinValue;
    private PointInt32 _anchor;
    private int _extraHeightPx; // what the up-front measure under-estimates, learned from the real layout

    public SessionWindow(SessionHub hub, HookStatusService hook, SessionActions actions, SettingsService settings)
    {
        _hub = hub;
        _hook = hook;
        _settings = settings;
        _probe = new SessionProbe(DispatcherQueue);
        _panel = new SessionPanel(_viewModel, actions, settings);

        Title = "Claude Code sessions";
        SystemBackdrop = new DesktopAcrylicBackdrop();
        Content = _panel;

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
        settings.Changed += (_, _) => OnHubChanged();
        _probe.Changed += (_, _) => OnHubChanged();
    }

    public bool IsOpen { get; private set; }

    /// <summary>Opens the window if closed, closes it if open; positioned for the current mouse position.</summary>
    public void Toggle()
    {
        if (IsOpen)
        {
            Hide();
        }
        else if (DateTimeOffset.Now - _lastDeactivated >= ReopenGuard)
        {
            Show();
        }
    }

    public void Show()
    {
        NativeMethods.GetCursorPos(out var cursor);
        _anchor = new PointInt32(cursor.X, cursor.Y);

        _hook.Refresh();
        _settings.Reload();
        SampleMemory();
        _extraHeightPx = 0;
        _panel.RequestedTheme = SystemTheme.Current;
        _panel.Visibility = Visibility.Visible;
        Refresh();
        Place();

        IsOpen = true;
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
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (IsOpen)
            {
                GrowToFitContent();
            }
        });
    }

    public void Hide()
    {
        if (!IsOpen)
        {
            return;
        }
        IsOpen = false;
        _clock.Stop();
        AppWindow.Hide();
        _panel.Visibility = Visibility.Collapsed; // stops spinners while hidden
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
        var overflow = _panel.OverflowHeight;
        if (overflow >= 1)
        {
            var scale = NativeMethods.ScaleAt(_anchor.X, _anchor.Y);
            _extraHeightPx += (int)Math.Ceiling(overflow * scale);
        }

        Place();
    }

    private void Refresh() => _viewModel.Refresh(_hub.Tracker, _hook, _probe, _settings.Current, DateTimeOffset.Now);

    /// <summary>Every second: the timers tick and memory is measured again (real time). Every few seconds the window is re-fitted.</summary>
    private void OnClockTick()
    {
        _tick++;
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

    /// <summary>Sizes the window to its content and puts it in the tray-side corner of the click's monitor.</summary>
    private void Place()
    {
        var anchor = new PixelPoint(_anchor.X, _anchor.Y);
        var area = DisplayArea.GetFromPoint(_anchor, DisplayAreaFallback.Nearest);
        var work = ToRect(area.WorkArea);
        var bounds = ToRect(area.OuterBounds);
        var scale = NativeMethods.ScaleAt(anchor.X, anchor.Y);

        _panel.UpdateLayout();
        _panel.Measure(new Size(WidthDip, double.PositiveInfinity));
        var contentHeight = (int)Math.Ceiling(_panel.DesiredSize.Height * scale) + _extraHeightPx;
        var height = Math.Clamp(contentHeight, (int)(MinHeightDip * scale), (int)(work.Height * MaxHeightFraction));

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
        var visual = ElementCompositionPreview.GetElementVisual(_panel);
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
