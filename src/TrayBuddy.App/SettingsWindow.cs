using TrayBuddy.App.Interop;
using TrayBuddy.App.Services;
using TrayBuddy.App.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.Win32;
using Windows.Graphics;
using WinRT.Interop;

namespace TrayBuddy.App;

/// <summary>
/// The settings window (PLAN.md §4.5): an ordinary window that follows the Windows color mode,
/// like the session window. Closing it destroys it; a new one is made the next time.
/// </summary>
internal sealed class SettingsWindow : Window
{
    private const double WidthDip = 640;
    private const double HeightDip = 720;

    private readonly SettingsService _settings;
    private readonly SettingsViewModel _viewModel;
    private readonly SettingsPanel _panel;
    private readonly DispatcherQueueTimer _clock;

    public SettingsWindow(SessionActions actions, SettingsService settings)
    {
        _settings = settings;
        _viewModel = new SettingsViewModel(settings, new StartupService());
        _panel = new SettingsPanel(_viewModel, actions, settings);

        Title = "Tray Buddy settings";
        SystemBackdrop = new MicaBackdrop();
        Content = _panel;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(_panel.TitleBarElement);
        ApplyTheme();
        PlaceCentered();

        // "Do not disturb" runs out on its own.
        _clock = DispatcherQueue.CreateTimer();
        _clock.Interval = TimeSpan.FromSeconds(15);
        _clock.Tick += (_, _) => _viewModel.Refresh();
        _clock.Start();

        _settings.Changed += OnSettingsChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        Closed += (_, _) =>
        {
            _clock.Stop();
            _settings.Changed -= OnSettingsChanged;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        };
    }

    public void BringToFront()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        Activate();
        NativeMethods.SetForegroundWindow(WindowNative.GetWindowHandle(this));
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        _viewModel.Refresh();
        ApplyTheme();
    }

    // Raised on a SystemEvents thread.
    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) => DispatcherQueue.TryEnqueue(ApplyTheme);

    private void ApplyTheme()
    {
        var light = SystemTheme.IsLightFor(_settings.Current.Theme);
        _panel.RequestedTheme = light ? ElementTheme.Light : ElementTheme.Dark;
        AppWindow.TitleBar.PreferredTheme = light ? TitleBarTheme.Light : TitleBarTheme.Dark;
    }

    /// <summary>In the middle of the monitor under the mouse, where the click that opened it was.</summary>
    private void PlaceCentered()
    {
        NativeMethods.GetCursorPos(out var cursor);
        var work = DisplayArea.GetFromPoint(new PointInt32(cursor.X, cursor.Y), DisplayAreaFallback.Nearest).WorkArea;
        var scale = NativeMethods.ScaleAt(cursor.X, cursor.Y);
        var width = Math.Min((int)(WidthDip * scale), work.Width);
        var height = Math.Min((int)(HeightDip * scale), work.Height);
        AppWindow.MoveAndResize(new RectInt32(work.X + ((work.Width - width) / 2), work.Y + ((work.Height - height) / 2), width, height));
    }
}
