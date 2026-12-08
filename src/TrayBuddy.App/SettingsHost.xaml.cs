using TrayBuddy.App.Pages;
using TrayBuddy.App.Services;
using TrayBuddy.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace TrayBuddy.App;

/// <summary>
/// The settings view of the session window (PLAN.md §4.5): a header with a back arrow and one page
/// at a time. The home lists the sections; back goes from a section to the home, and from the home
/// out of the settings.
/// </summary>
internal sealed partial class SettingsHost : UserControl
{
    private readonly SessionActions _actions;
    private readonly SettingsService _settings;
    private readonly SettingsViewModel _viewModel;
    private readonly HookStatusService _hook;
    private readonly HotkeyService _hotkeys;
    private readonly UpdateController _updates;
    private readonly SettingsHomePage _home = new();
    private readonly Dictionary<SettingsPage, UIElement> _pages = [];
    private ILivePinned? _live; // the shown page's moving part, if it has one
    private bool _onScreen;

    public SettingsHost(SessionActions actions, SettingsService settings, StartupService startup, HookStatusService hook, HotkeyService hotkeys, UpdateController updates)
    {
        _updates = updates;
        _actions = actions;
        _settings = settings;
        _hook = hook;
        _hotkeys = hotkeys;
        _viewModel = new SettingsViewModel(settings, startup);
        InitializeComponent();

        _pages[SettingsPage.Home] = _home;
        _home.PageRequested += (_, page) =>
        {
            Navigate(page, forward: true);
            FocusLater(); // the card that opened it is gone with the home
        };
        settings.Changed += (_, _) => _viewModel.Refresh();
        _home.ShowUpdateDot = updates.ShowsReadyDot;
        updates.Changed += (_, _) => _home.ShowUpdateDot = updates.ShowsReadyDot;
        Navigate(SettingsPage.Home, forward: null);
    }

    /// <summary>Back was chosen on the home.</summary>
    public event EventHandler? Closed;

    public SettingsPage Page { get; private set; }

    /// <summary>Whether the view can be seen; what moves on it only does while it can.</summary>
    public bool OnScreen
    {
        set
        {
            _onScreen = value;
            if (_live is not null)
            {
                _live.Playing = value;
            }
        }
    }

    /// <summary>Shows a page from its top. <paramref name="forward"/> picks the slide's direction; null for none.</summary>
    public void Navigate(SettingsPage page, bool? forward)
    {
        if (!_pages.TryGetValue(page, out var content))
        {
            _pages[page] = content = Create(page);
        }

        Page = page;
        Heading.Text = Title(page);
        _viewModel.Refresh();
        PageContent.Content = content;
        var pinned = (content as IPinnedContent)?.Pinned;
        PinnedContent.Content = pinned;
        if (!ReferenceEquals(pinned, _live))
        {
            if (_live is not null)
            {
                _live.Playing = false;
            }

            _live = pinned as ILivePinned;
        }

        if (_live is not null)
        {
            _live.Playing = _onScreen;
        }

        PinnedContent.Visibility = pinned is null ? Visibility.Collapsed : Visibility.Visible;
        Scroller.ChangeView(null, 0, null, disableAnimation: true);
        if (forward is { } direction)
        {
            ViewTransition.SlideIn(Scroller, direction);
            if (pinned is not null)
            {
                ViewTransition.SlideIn(PinnedContent, direction);
            }
        }
    }

    /// <summary>Gives the view the keyboard, once it is on screen.</summary>
    public void FocusDefault()
    {
        // The page's first control, so Tab and the arrows start where the settings are; Back is one Shift+Tab away.
        if (FocusManager.FindFirstFocusableElement(PageContent) is UIElement first && first.Focus(FocusState.Programmatic))
        {
            return;
        }

        BackButton.Focus(FocusState.Programmatic);
    }

    /// <summary>"Do not disturb" runs out on its own.</summary>
    public void Tick() => _viewModel.RefreshDoNotDisturb();

    private void GoBack()
    {
        if (Page == SettingsPage.Home)
        {
            Closed?.Invoke(this, EventArgs.Empty);
            return;
        }

        Navigate(SettingsPage.Home, forward: false);
        if (!_home.FocusLastOpened())
        {
            FocusDefault();
        }
    }

    /// <summary>Focuses the page once it is laid out, unless it is off screen.</summary>
    private void FocusLater() => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
    {
        if (_onScreen)
        {
            FocusDefault();
        }
    });

    private void OnBackClick(object sender, RoutedEventArgs e) => GoBack();

    private void OnBackKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (OpenPopups.TakeEscape(XamlRoot))
        {
            return; // Esc belongs to the open dialog, menu or list
        }

        args.Handled = true;
        GoBack();
    }

    private UIElement Create(SettingsPage page) => page switch
    {
        SettingsPage.SessionList => new SessionListPage(_viewModel),
        SettingsPage.TrayIcon => new TrayIconPage(_viewModel),
        SettingsPage.Clicking => new ClickingPage(_viewModel),
        SettingsPage.Notifications => new NotificationsPage(_viewModel, _actions),
        SettingsPage.Hooks => new HooksPage(new HookViewModel(_hook)),
        SettingsPage.General => new GeneralPage(_viewModel, new ShortcutViewModel(_settings, _hotkeys)),
        SettingsPage.About => new AboutPage(_settings, _actions, new UpdatesViewModel(_updates, _settings)),
        _ => throw new ArgumentOutOfRangeException(nameof(page)),
    };

    private static string Title(SettingsPage page) => page switch
    {
        SettingsPage.SessionList => "Session list",
        SettingsPage.Clicking => "Clicking a session",
        SettingsPage.Notifications => "Notifications",
        SettingsPage.Hooks => "Claude Code hooks",
        SettingsPage.General => "General",
        SettingsPage.TrayIcon => "Tray icon",
        SettingsPage.About => "About",
        _ => "Settings",
    };
}
