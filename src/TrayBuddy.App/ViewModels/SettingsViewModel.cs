using System.Runtime.CompilerServices;
using TrayBuddy.App.Services;
using TrayBuddy.Core.Notifications;
using TrayBuddy.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace TrayBuddy.App.ViewModels;

/// <summary>
/// The settings pages' view of <see cref="SettingsService"/>: every property reads the current
/// settings, and setting one saves at once. <see cref="Refresh"/> updates all bindings.
/// </summary>
internal sealed class SettingsViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly StartupService _startup;

    public SettingsViewModel(SettingsService settings, StartupService startup)
    {
        _settings = settings;
        _startup = startup;
        _startup.Changed += OnStartupChanged;
    }

    /// <summary>Stops following the startup entry, for a view model that goes away with its window.</summary>
    public void Detach() => _startup.Changed -= OnStartupChanged;

    private void OnStartupChanged(object? sender, EventArgs e) => OnPropertyChanged(nameof(StartWithWindows));

    private AppSettings S => _settings.Current;

    /// <summary>The settings as they are now, for the session list's preview.</summary>
    public AppSettings Current => S;

    public bool ShowPermissionMode { get => S.ShowPermissionMode; set => Set(s => s with { ShowPermissionMode = value }); }

    public bool ShowCurrentDirectory { get => S.ShowCurrentDirectory; set => Set(s => s with { ShowCurrentDirectory = value }); }

    public bool ShowGitBranch { get => S.ShowGitBranch; set => Set(s => s with { ShowGitBranch = value }); }

    public bool ShowGitChanges { get => S.ShowGitChanges; set => Set(s => s with { ShowGitChanges = value }); }

    public bool ShowMemory { get => S.ShowMemory; set => Set(s => s with { ShowMemory = value }); }

    public bool ShowBackgroundWork { get => S.ShowBackgroundWork; set => Set(s => s with { ShowBackgroundWork = value }); }

    public bool ShowStepTimer { get => S.ShowStepTimer; set => Set(s => s with { ShowStepTimer = value }); }

    public bool ShowDetailIcons { get => S.ShowDetailIcons; set => Set(s => s with { ShowDetailIcons = value }); }

    /// <summary>The combo box position, in the order of <see cref="RowClickAction"/>.</summary>
    public int RowClickIndex
    {
        get => (int)S.RowClickAction;
        set
        {
            if (value >= 0) // -1 while the box is being set up
            {
                Set(s => s with { RowClickAction = (RowClickAction)value });
            }
        }
    }

    public bool MarkSeenOnTerminalFocus { get => S.MarkSeenOnTerminalFocus; set => Set(s => s with { MarkSeenOnTerminalFocus = value }); }

    public bool NotifyNeedsYou { get => S.NotifyNeedsYou; set => Set(s => s with { NotifyNeedsYou = value }); }

    public bool NotifyErrors { get => S.NotifyErrors; set => Set(s => s with { NotifyErrors = value }); }

    public bool NotifyDone { get => S.NotifyDone; set => Set(s => s with { NotifyDone = value }); }

    public double DoneNotificationMinSeconds
    {
        get => S.DoneNotificationMinSeconds;
        set => SetNumber(value, (s, n) => s with { DoneNotificationMinSeconds = n });
    }

    public double NotificationDelaySeconds
    {
        get => S.NotificationDelaySeconds;
        set => SetNumber(value, (s, n) => s with { NotificationDelaySeconds = n });
    }

    public double EndedRetentionSeconds
    {
        get => S.EndedRetentionSeconds;
        set => SetNumber(value, (s, n) => s with { EndedRetentionSeconds = n });
    }

    public static double MaxDoneNotificationMinSeconds => AppSettings.MaxDoneNotificationMinSeconds;

    public static double MaxNotificationDelaySeconds => AppSettings.MaxNotificationDelaySeconds;

    public static double MaxEndedRetentionSeconds => AppSettings.MaxEndedRetentionSeconds;

    public string DoNotDisturbText => DoNotDisturb.Describe(S, DateTimeOffset.Now) ?? "Off";

    /// <summary>The combo box position, in the order of <see cref="AppTheme"/>: Windows, light, dark.</summary>
    public int ThemeIndex
    {
        get => (int)S.Theme;
        set
        {
            if (value >= 0) // -1 while the box is being set up
            {
                Set(s => s with { Theme = (AppTheme)value });
            }
        }
    }

    /// <summary>The combo box position, in the order of <see cref="TrayIconStyle"/>.</summary>
    public int TrayIconStyleIndex
    {
        get => (int)S.TrayIconStyle;
        set
        {
            if (value >= 0) // -1 while the box is being set up
            {
                Set(s => s with { TrayIconStyle = (TrayIconStyle)value });
                OnPropertyChanged(nameof(AnimateIconDescription));
            }
        }
    }

    public bool AnimateIcon { get => S.AnimateIcon; set => Set(s => s with { AnimateIcon = value }); }

    public string AnimateIconDescription => S.TrayIconStyle == TrayIconStyle.Simple
        ? "A turning arc while working, a pulse while a session needs you; off shows plain dots"
        : "Jumping dots while working, eyes that look around when a session needs you";

    public bool ConfirmExit { get => S.ConfirmExit; set => Set(s => s with { ConfirmExit = value }); }

    /// <summary>Kept in the registry, not the settings file (<see cref="StartupService"/>).</summary>
    public bool StartWithWindows
    {
        get => _startup.IsEnabled;
        set
        {
            if (value != _startup.IsEnabled)
            {
                _startup.SetEnabled(value);
                OnPropertyChanged(); // puts the switch back if the change failed
            }
        }
    }

    public static string Version => AppVersion.Current;

    /// <summary>Also reads the startup entry again, which Task Manager may have changed.</summary>
    public void Refresh()
    {
        _startup.Refresh();
        OnPropertyChanged(string.Empty);
    }

    public void RefreshDoNotDisturb() => OnPropertyChanged(nameof(DoNotDisturbText));

    private void SetNumber(double value, Func<AppSettings, int, AppSettings> change)
    {
        if (double.IsNaN(value))
        {
            Refresh(); // the box was cleared: show the value again
            return;
        }

        Set(s => change(s, (int)Math.Round(value)));
    }

    // The service raises Changed, which refreshes every binding through the settings view.
    private void Set(Func<AppSettings, AppSettings> change, [CallerMemberName] string? property = null)
    {
        _settings.Modify(change);
        OnPropertyChanged(property);
    }
}
