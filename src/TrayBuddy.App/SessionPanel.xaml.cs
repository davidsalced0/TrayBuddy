using TrayBuddy.App.Services;
using TrayBuddy.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace TrayBuddy.App;

/// <summary>The content of the session window: header, session groups, footer.</summary>
internal sealed partial class SessionPanel : UserControl
{
    private readonly SessionActions _actions;
    private readonly SettingsService _settings;

    public SessionPanel(SessionListViewModel viewModel, SessionActions actions, SettingsService settings)
    {
        ViewModel = viewModel;
        _actions = actions;
        _settings = settings;
        InitializeComponent();

        var openSettings = new KeyboardAccelerator { Key = (VirtualKey)0xBC, Modifiers = VirtualKeyModifiers.Control }; // VK_OEM_COMMA
        openSettings.Invoked += (_, args) =>
        {
            args.Handled = true;
            _actions.OpenSettings();
        };
        Root.KeyboardAccelerators.Add(openSettings);
    }

    /// <summary>
    /// Gives the keyboard to the first session (the Settings button when there are none).
    /// <paramref name="keyboard"/> shows the focus rectangle even if the mouse was used last.
    /// </summary>
    public void FocusDefault(bool keyboard)
    {
        var state = keyboard ? FocusState.Keyboard : FocusState.Programmatic;
        if (Rows().FirstOrDefault() is { } first)
        {
            first.Focus(state);
        }
        else
        {
            SettingsButton.Focus(state);
        }
    }

    /// <summary>The session whose row has the keyboard focus, if one has.</summary>
    public string? FocusedSessionId() =>
        XamlRoot is { } root && FocusManager.GetFocusedElement(root) is Button { Tag: SessionItemViewModel item } ? item.SessionId : null;

    /// <summary>After the rows changed: puts the focus back on the session that had it, if its row was made again.</summary>
    public void KeepFocusOn(string sessionId)
    {
        if (FocusedSessionId() == sessionId)
        {
            return;
        }

        UpdateLayout(); // realizes the new rows
        var row = Rows().FirstOrDefault(r => Item(r)?.SessionId == sessionId);
        if (row is not null)
        {
            row.Focus(FocusState.Programmatic);
        }
        else
        {
            FocusDefault(keyboard: false); // the session is gone from the list
        }
    }

    /// <summary>The session rows, top to bottom.</summary>
    private IEnumerable<Button> Rows() => Descendants(SessionList).OfType<Button>().Where(b => b.Tag is SessionItemViewModel);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var grandchild in Descendants(child))
            {
                yield return grandchild;
            }
        }
    }

    private void OnListKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var row = e.Key switch
        {
            VirtualKey.Home => Rows().FirstOrDefault(),
            VirtualKey.End => Rows().LastOrDefault(),
            _ => null,
        };
        if (row is not null)
        {
            row.Focus(FocusState.Keyboard);
            e.Handled = true;
        }
    }

    public SessionListViewModel ViewModel { get; }

    /// <summary>
    /// The yellow dot on the settings button: a downloaded version waits to be installed from About
    /// (PLAN.md §10.6). The only sign of an update outside About.
    /// </summary>
    public bool ShowUpdateDot
    {
        set
        {
            UpdateDot.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            var name = value ? "Settings — update ready" : "Settings";
            ToolTipService.SetToolTip(SettingsButton, name);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(SettingsButton, name);
        }
    }

    /// <summary>How many DIPs of content are scrolled out of view because the window is too short.</summary>
    public double OverflowHeight => Math.Max(0, Scroller.ExtentHeight - Scroller.ViewportHeight);

    private static SessionItemViewModel? Item(object sender) => (sender as FrameworkElement)?.Tag as SessionItemViewModel;

    private async void OnRowClick(object sender, RoutedEventArgs e)
    {
        if (Item(sender) is { } item)
        {
            await _actions.ActivateAsync(item.SessionId);
        }
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e) => SessionActions.OpenFolder(Item(sender)?.Cwd);

    private void OnCopyPath(object sender, RoutedEventArgs e) => SessionActions.Copy(Item(sender)?.Cwd);

    private void OnCopyId(object sender, RoutedEventArgs e) => SessionActions.Copy(Item(sender)?.SessionId);

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (Item(sender) is { } item)
        {
            _actions.Remove(item.SessionId);
        }
    }

    private async void OnHookAction(object sender, RoutedEventArgs e) => ViewModel.ShowHookActionResult(await _actions.InstallHookAsync());

    private void OnHookResultClosed(InfoBar sender, InfoBarClosedEventArgs args) => ViewModel.DismissHookResult();

    private void OnHiddenClick(object sender, RoutedEventArgs e) => _actions.ToggleShowAll();

    // The tray menu's Exit never asks; this button does, unless the user turned that off.
    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        if (_settings.Current.ConfirmExit && sender is FrameworkElement button)
        {
            FlyoutBase.ShowAttachedFlyout(button);
        }
        else
        {
            _actions.RequestExit();
        }
    }

    private void OnConfirmExit(object sender, RoutedEventArgs e) => _actions.RequestExit();

    private void OnSettingsClick(object sender, RoutedEventArgs e) => _actions.OpenSettings();

    private void OnEscape(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (OpenPopups.TakeEscape(XamlRoot))
        {
            return; // Esc closes the open menu first
        }

        args.Handled = true;
        _actions.RequestClose();
    }
}
