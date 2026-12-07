using System.ComponentModel;
using ClaudeTray.App.Pages;
using ClaudeTray.App.Services;
using ClaudeTray.App.ViewModels;
using ClaudeTray.Core.Presentation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;

namespace ClaudeTray.App;

/// <summary>
/// The first-run setup (PLAN.md §4.6), one step at a time: welcome, connect Claude Code, tray icon, all set
/// (with Start with Windows, the shortcut and notifications). Every choice saves at once, as in the settings.
/// </summary>
internal sealed partial class SetupView : UserControl
{
    private readonly HookViewModel _hook;
    private readonly ShortcutViewModel _shortcut;
    private readonly ToastService _toasts;
    private readonly bool _firstRun;
    private readonly TrayPreview _preview;
    private readonly UIElement[] _steps;
    private bool _startupOffered;
    private bool _onScreen;
    private int _step;

    /// <param name="firstRun">The app shows the setup on its own (not "Run setup again"): Start with Windows is turned on for the user to keep or not.</param>
    public SetupView(SettingsViewModel settings, HookViewModel hook, ShortcutViewModel shortcut, ToastService toasts, bool firstRun)
    {
        Settings = settings;
        _hook = hook;
        _shortcut = shortcut;
        _toasts = toasts;
        _firstRun = firstRun;
        InitializeComponent();
        StatusIconColors.Follow(this, (DoneIcon, StatusColor.Done), (NeedsYouIcon, StatusColor.NeedsYou), (ErrorIcon, StatusColor.Error));

        _steps = [WelcomeStep, HookStep, IconStep, DoneStep];
        Pips.NumberOfPages = _steps.Length;

        var picture = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.png");
        WelcomeIcon.Source = new BitmapImage(new Uri(picture)) { DecodePixelWidth = 192 };
        TitleIcon.Source = new BitmapImage(new Uri(picture)) { DecodePixelWidth = 32 };

        HookConnection.Content = new HookConnectionControl(hook);
        ShortcutHost.Content = new ShortcutControl(shortcut, showIcon: true);
        _preview = new TrayPreview(settings);
        IconPreview.Content = _preview;
        _hook.PropertyChanged += OnHookChanged;
        _shortcut.Hotkeys.Changed += OnShortcutChanged;
        UpdateDoneText();

        ShowStep(0, forward: null);
    }

    /// <summary>Finish was clicked on the last step.</summary>
    public event EventHandler? Finished;

    /// <summary>Esc was pressed: the window closes, asking first if it has to.</summary>
    public event EventHandler? CloseRequested;

    public SettingsViewModel Settings { get; }

    public UIElement TitleBarElement => TitleBar;

    /// <summary>Whether the window can be seen; the icon preview only moves while it can.</summary>
    public bool OnScreen
    {
        set
        {
            _onScreen = value;
            UpdatePreview();
        }
    }

    /// <summary>Reads again what may have changed while the window was in the background.</summary>
    public void Refresh()
    {
        Settings.Refresh();
        _hook.Refresh();
        UpdateNotificationState();
    }

    /// <summary>Gives the keyboard to the main button.</summary>
    public void FocusDefault() => NextButton.Focus(FocusState.Programmatic);

    /// <summary>Stops listening to the shared view model; the window is going away.</summary>
    public void Detach()
    {
        _hook.PropertyChanged -= OnHookChanged;
        _shortcut.Hotkeys.Changed -= OnShortcutChanged;
        _preview.Playing = false;
    }

    private bool IsLast => _step == _steps.Length - 1;

    private void ShowStep(int step, bool? forward)
    {
        _step = step;
        for (var i = 0; i < _steps.Length; i++)
        {
            _steps[i].Visibility = i == step ? Visibility.Visible : Visibility.Collapsed;
        }

        if (_steps[step] == DoneStep && _firstRun && !_startupOffered)
        {
            // On by default: turned on as the last step shows, so the switch says what will happen.
            // Not sooner: someone who quits the setup halfway never saw the switch.
            _startupOffered = true;
            if (!Settings.StartWithWindows)
            {
                Settings.StartWithWindows = true;
            }
        }

        if (_steps[step] == DoneStep)
        {
            UpdateNotificationState();
        }


        Pips.SelectedPageIndex = step;
        AutomationProperties.SetName(Pips, $"Step {step + 1} of {_steps.Length}");
        BackButton.Visibility = step == 0 ? Visibility.Collapsed : Visibility.Visible;
        UpdateButtons();
        UpdatePreview();

        Scroller.ChangeView(null, 0, null, disableAnimation: true);
        if (forward is { } direction)
        {
            ViewTransition.SlideIn(Scroller, direction);
        }
    }

    private void UpdateButtons()
    {
        var onHookStep = _steps[_step] == HookStep;
        NextButton.Content = _step switch
        {
            0 => "Get started",
            _ when IsLast => "Finish",
            _ when onHookStep && !_hook.IsConnected => "Skip for now",
            _ => "Next",
        };
        SkipNote.Visibility = _hook.IsConnected ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>The last step names the shortcut while it works; it can be changed on that same step.</summary>
    private void UpdateDoneText()
    {
        var open = _shortcut.Hotkeys.ActiveText is { } keys ? $"Click its icon, or press {keys}, to see your sessions" : "Click its icon to see your sessions";
        DoneText.Text = $"Claude Tray lives in the notification area, at the right end of the taskbar. {open}; right-click it for more.";
    }

    private void OnShortcutChanged(object? sender, EventArgs e) => UpdateDoneText();

    private void UpdatePreview() => _preview.Playing = _onScreen && _steps[_step] == IconStep;

    private void UpdateNotificationState()
    {
        var allowed = _toasts.CanNotify;
        BlockedBar.IsOpen = !allowed;
        BlockedBar.Visibility = allowed ? Visibility.Collapsed : Visibility.Visible; // closed, it would still take space
        TestButton.IsEnabled = allowed;
    }

    private void OnHookChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(HookViewModel.IsConnected) or null or "")
        {
            UpdateButtons();
        }
    }

    private void OnNext(object sender, RoutedEventArgs e)
    {
        if (IsLast)
        {
            Finished?.Invoke(this, EventArgs.Empty);
            return;
        }

        ShowStep(_step + 1, forward: true);
        FocusDefault();
    }

    private void OnEscape(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (OpenPopups.TakeEscape(XamlRoot))
        {
            return;
        }

        args.Handled = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnBackKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (OpenPopups.TakeEscape(XamlRoot))
        {
            return;
        }

        args.Handled = true;
        OnBack(sender, new RoutedEventArgs());
    }

    private void OnBack(object sender, RoutedEventArgs e)
    {
        if (_step > 0)
        {
            ShowStep(_step - 1, forward: false);
            FocusDefault();
        }
    }

    private void OnTestNotification(object sender, RoutedEventArgs e) => _toasts.ShowTest();

    private async void OnOpenNotificationSettings(object sender, RoutedEventArgs e) => await OpenSettingsPageAsync("ms-settings:notifications");

    private async void OnOpenTaskbarSettings(object sender, RoutedEventArgs e) => await OpenSettingsPageAsync("ms-settings:taskbar");

    private static async Task OpenSettingsPageAsync(string uri)
    {
        try
        {
            await Windows.System.Launcher.LaunchUriAsync(new Uri(uri));
        }
        catch (Exception ex)
        {
            AppLog.Error($"Cannot open {uri}", ex);
        }
    }
}
