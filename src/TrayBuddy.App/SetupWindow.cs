using TrayBuddy.App.Interop;
using TrayBuddy.App.Services;
using TrayBuddy.App.ViewModels;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Win32;
using Windows.Graphics;
using WinRT.Interop;

namespace TrayBuddy.App;

/// <summary>
/// The first-run setup's window (PLAN.md §4.6): an ordinary window, unlike the session window,
/// centered on the screen with Mica, the app icon, and a place in the taskbar and Alt+Tab.
/// Closing it destroys it; a new one is made the next time.
/// </summary>
internal sealed class SetupWindow : Window
{
    private const double WidthDip = 640;
    private const double HeightDip = 600;

    private readonly SettingsService _settings;
    private readonly SettingsViewModel _settingsViewModel;
    private readonly HookViewModel _hookViewModel;
    private readonly ShortcutViewModel _shortcutViewModel;
    private readonly SetupView _view;
    private bool _closeConfirmed;
    private bool _asking;

    public SetupWindow(SettingsService settings, StartupService startup, HookStatusService hook, HotkeyService hotkeys, ToastService toasts, bool firstRun)
    {
        _settings = settings;
        _settingsViewModel = new SettingsViewModel(settings, startup);
        _hookViewModel = new HookViewModel(hook);
        _shortcutViewModel = new ShortcutViewModel(settings, hotkeys);
        _view = new SetupView(_settingsViewModel, _hookViewModel, _shortcutViewModel, toasts, firstRun);
        FirstRun = firstRun;
        _view.Finished += (_, _) =>
        {
            Finished = true;
            Close();
        };
        _view.CloseRequested += (_, _) => Close(); // Esc: asks first, like the close button
        AppWindow.Closing += OnClosing;

        Title = "Tray Buddy setup";
        SystemBackdrop = new MicaBackdrop();
        Content = _view;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(_view.TitleBarElement);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = true;
        }

        ApplyTheme();
        PlaceCentered();

        Activated += OnActivated;
        _settings.Changed += OnSettingsChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        Closed += (_, _) =>
        {
            _settings.Changed -= OnSettingsChanged;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; // a static event: it would keep us alive
            _view.Detach();
            _hookViewModel.Detach();
            _shortcutViewModel.Detach();
            _settingsViewModel.Detach();
        };
    }

    /// <summary>Finish was clicked: the setup is done. False when the window was closed before the end.</summary>
    public bool Finished { get; private set; }

    /// <summary>The app showed the setup on its own; closing it before the end quits the app.</summary>
    public bool FirstRun { get; }

    /// <summary>Closes without asking, for the app's own Exit.</summary>
    public void CloseWithoutAsking()
    {
        _closeConfirmed = true;
        Close();
    }

    /// <summary>
    /// The title bar's close button or Alt+F4 on a first run before Finish: quitting the setup quits
    /// the app (it shows again next time), so the user confirms it first.
    /// </summary>
    private async void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!FirstRun || Finished || _closeConfirmed)
        {
            return;
        }

        args.Cancel = true;
        // Only one dialog at a time: with the shortcut dialog open, the window stays.
        if (_asking || _view.XamlRoot is null || OpenPopups.TakeEscape(_view.XamlRoot))
        {
            return;
        }

        _asking = true;
        var dialog = new ContentDialog
        {
            XamlRoot = _view.XamlRoot,
            RequestedTheme = _view.RequestedTheme,
            Title = "Quit the setup?",
            Content = "Tray Buddy will close too. The setup starts again the next time you open Tray Buddy.",
            PrimaryButtonText = "Quit",
            CloseButtonText = "Continue setup",
            DefaultButton = ContentDialogButton.Close,
        };

        ContentDialogResult answer;
        try
        {
            answer = await dialog.ShowAsync();
        }
        finally
        {
            _asking = false;
        }

        if (answer == ContentDialogResult.Primary)
        {
            CloseWithoutAsking();
        }
    }

    public void BringToFront()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        Activate();
        NativeMethods.SetForegroundWindow(WindowNative.GetWindowHandle(this));
        _view.FocusDefault();
    }

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        var active = args.WindowActivationState != WindowActivationState.Deactivated;
        _view.OnScreen = active || AppWindow.IsVisible;
        if (active)
        {
            // The user may have installed the hook or allowed notifications elsewhere meanwhile.
            _view.Refresh();
        }
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        _settingsViewModel.Refresh();
        ApplyTheme();
    }

    // Raised on a SystemEvents thread.
    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) => DispatcherQueue.TryEnqueue(ApplyTheme);

    private void ApplyTheme()
    {
        var light = SystemTheme.IsLightFor(_settings.Current.Theme);
        _view.RequestedTheme = light ? ElementTheme.Light : ElementTheme.Dark;
        AppWindow.TitleBar.PreferredTheme = light ? TitleBarTheme.Light : TitleBarTheme.Dark;
    }

    /// <summary>In the middle of the monitor under the mouse.</summary>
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
