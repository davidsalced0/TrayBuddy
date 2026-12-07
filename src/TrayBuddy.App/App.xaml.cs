using TrayBuddy.App.Services;
using TrayBuddy.Core.Ipc;
using TrayBuddy.Core.Settings;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace TrayBuddy.App;

/// <summary>
/// A tray app with no main window: the tray icon plus the session window it opens. Only one
/// instance runs, because only one process can serve the hook pipe. Starting the app again
/// (for example from a shortcut) opens the session window of the running instance.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "The framework owns the App lifetime; ExitApp disposes these.")]
public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\TrayBuddy.App";
    private const string ShowEventName = @"Local\TrayBuddy.Show";

    /// <summary>How often an installed copy looks for a new version (PLAN.md §10.6), besides at startup.</summary>
    private static readonly TimeSpan UpdateCheckInterval = TimeSpan.FromHours(6);

    private Mutex? _singleInstance;
    private EventWaitHandle? _showSignal;
    private CancellationTokenSource? _stopListening;
    private DispatcherQueueTimer? _hookTimer;
    private SessionHub? _hub;
    private HookStatusService? _hook;
    private SettingsService? _settings;
    private SessionWindow? _window;
    private TrayIconService? _tray;
    private TranscriptWatcher? _transcripts;
    private ToastService? _toasts;
    private TerminalFocusWatcher? _focusWatcher;
    private StartupService? _startup;
    private SetupWindow? _setup;
    private HotkeyService? _hotkeys;
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1859", Justification = "The interface keeps the installer replaceable (PLAN.md §10.2).")]
    private IUpdateService? _updates;
    private DispatcherQueueTimer? _updateTimer;
    private bool _exiting;

    public App()
    {
        InitializeComponent();

        // A tray app: closing a window (the setup, say) never ends it; only Exit does.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        UnhandledException += (_, e) => AppLog.Error("Unhandled exception", e.Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _singleInstance = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            AppLog.Info("Another instance is already running; asking it to open the session window.");
            _singleInstance.Dispose();
            _singleInstance = null;
            if (EventWaitHandle.TryOpenExisting(ShowEventName, out var running))
            {
                running.Set();
                running.Dispose();
            }

            Exit();
            return;
        }

        AppLog.Info("Starting");
        var versionChange = RecordVersion();
        var ui = DispatcherQueue.GetForCurrentThread();

        _hub = new SessionHub(ui);
        _hook = new HookStatusService();
        var settingsFileExisted = File.Exists(AppPaths.SettingsPath);
        _settings = new SettingsService(ui);
        ApplyRetention();
        _settings.Changed += (_, _) => ApplyRetention();
        var startup = _startup = new StartupService();
        startup.Refresh();
        var actions = new SessionActions(_hub, _hook, _settings);
        actions.ExitRequested += (_, _) => ExitApp();
        actions.SetupRequested += (_, _) => ShowSetup(firstRun: false);

        _hotkeys = new HotkeyService(_settings);
        _window = new SessionWindow(_hub, _hook, actions, _settings, startup, _hotkeys);
        actions.ShowRequested += (_, _) => _window.ShowSessions();
        actions.SettingsRequested += (_, _) => _window.ShowSettings();
        _tray = new TrayIconService(_hub, _hook, _settings, startup, _hotkeys, actions, _window.Toggle);
        _hotkeys.Pressed += (_, _) => _window.ToggleFromKeyboard(_tray.IconLocation());
        _tray.KeyboardSelected += (_, _) => _window.ToggleFromKeyboard(_tray.IconLocation());
        _toasts = new ToastService(_hub, _settings, ui);
        _toasts.Invoked += async (_, sessionId) => await actions.ActivateFromNotificationAsync(sessionId);
        actions.MessageRequested += (_, result) => _toasts.ShowMessage(result.Title, result.Message);
        _focusWatcher = new TerminalFocusWatcher(_hub, _settings, ui);

        _hook.Refresh();
        _ = HookUpgrade.ShouldRepair(versionChange, _hook.State)
            ? _hook.RepairAfterVersionChangeAsync() // deploys this version's hook too
            : _hook.UpdateDeployedCopyAsync();
        _hookTimer = ui.CreateTimer();
        _hookTimer.Interval = TimeSpan.FromSeconds(60);
        _hookTimer.Tick += (_, _) =>
        {
            // Both can change outside the app: Claude Code's settings, and Task Manager's startup apps.
            _hook.Refresh();
            startup.Refresh();
            _hotkeys.Retry(); // the app that had the shortcut may have let go of it
        };
        _hookTimer.Start();

        _updates = new VelopackUpdateService();
        if (_updates.CanUpdate)
        {
            _updateTimer = ui.CreateTimer();
            _updateTimer.Interval = UpdateCheckInterval;
            _updateTimer.Tick += (_, _) => _ = CheckForUpdatesAsync();
            _updateTimer.Start();
            _ = CheckForUpdatesAsync();
        }

        _hub.Start();
        _transcripts = new TranscriptWatcher(_hub, ui);
        _transcripts.Start();
        ListenForShowRequests(ui);
        ShowSetupIfNeeded(settingsFileExisted);

        // Clicking a notification after the app exited starts it again; the session was recovered above.
        if (ToastService.LaunchSessionId() is { } launchedFor)
        {
            _ = actions.ActivateFromNotificationAsync(launchedFor);
        }
    }

    /// <summary>
    /// Records the running version in <c>state.json</c> and logs a change of version (PLAN.md §10.4).
    /// Null when it can't be recorded: nothing that depends on a version change runs then.
    /// </summary>
    private static VersionChange? RecordVersion()
    {
        try
        {
            var change = AppStateStore.RecordRun(AppPaths.StatePath, AppVersion.Current);
            if (change.IsFirstRun)
            {
                AppLog.Info($"First run of version {change.Current}");
            }
            else if (change.IsChanged)
            {
                AppLog.Info($"Version changed from {change.Previous} to {change.Current}");
            }

            return change;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Error("Cannot record the running version", ex);
            return null;
        }
    }

    /// <summary>The first-run setup (PLAN.md §4.6), unless it was finished or this is an existing, connected user.</summary>
    private void ShowSetupIfNeeded(bool settingsFileExisted)
    {
        switch (FirstRunSetup.Decide(_settings!.Current.SetupCompleted, settingsFileExisted, _hook!.State))
        {
            case SetupDecision.MarkDone:
                AppLog.Info("Settings from before the setup and the hook installed: marking the setup done");
                _settings.Modify(s => s with { SetupCompleted = FirstRunSetup.Version });
                break;

            case SetupDecision.Show:
                // Written now, so that closing the setup before the end shows it again next time.
                if (_settings.Current.SetupCompleted is null)
                {
                    _settings.Modify(s => s with { SetupCompleted = 0 });
                }

                ShowSetup(firstRun: true);
                break;
        }
    }

    private void ShowSetup(bool firstRun)
    {
        if (_setup is not null)
        {
            _setup.BringToFront();
            return;
        }

        var setup = _setup = new SetupWindow(_settings!, _startup!, _hook!, _hotkeys!, _toasts!, firstRun);
        setup.Closed += (_, _) =>
        {
            if (setup.Finished)
            {
                AppLog.Info("Setup finished");
                _settings!.Modify(s => s with { SetupCompleted = Math.Max(s.SetupCompleted ?? 0, FirstRunSetup.Version) });
            }

            _setup = null;
            if (!setup.Finished && setup.FirstRun)
            {
                // The user confirmed quitting a first-run setup: the app goes too, and the setup comes back next time.
                AppLog.Info("First-run setup closed before the end");
                ExitApp();
            }
        };
        AppLog.Info(firstRun ? "Showing the first-run setup" : "Showing the setup again");
        setup.BringToFront();
    }

    private void ApplyRetention() => _hub!.Tracker.EndedRetention = TimeSpan.FromSeconds(_settings!.Current.EndedRetentionSeconds);

    private void ListenForShowRequests(DispatcherQueue ui)
    {
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _stopListening = new CancellationTokenSource();
        var signal = _showSignal;
        var stop = _stopListening.Token;

        _ = Task.Run(() =>
        {
            WaitHandle[] handles = [signal, stop.WaitHandle];
            while (WaitHandle.WaitAny(handles) == 0)
            {
                ui.TryEnqueue(() =>
                {
                    // While the setup is open, starting the app again brings it back instead.
                    if (_setup is not null)
                    {
                        _setup.BringToFront();
                    }
                    else
                    {
                        _window?.ShowSessions();
                    }
                });
            }
        });
    }

    /// <summary>Downloads a new version in the background; it is applied when the app exits.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031", Justification = "Offline, GitHub down or a bad release: the app runs on, and tries again later.")]
    private async Task CheckForUpdatesAsync()
    {
        try
        {
            var before = _updates!.ReadyVersion;
            var ready = await _updates.CheckAndDownloadAsync();
            if (ready is not null && ready != before)
            {
                AppLog.Info($"Version {ready} downloaded: it is applied when the app exits");
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Cannot check for updates", ex);
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031", Justification = "Exiting goes on: the update is tried again next time.")]
    private void ApplyUpdateOnExit()
    {
        try
        {
            if (_updates?.ReadyVersion is { } version)
            {
                AppLog.Info($"Applying version {version} once the app has exited");
                _updates.ApplyOnExit();
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Cannot apply the update", ex);
        }
    }

    private async void ExitApp()
    {
        if (_exiting)
        {
            return; // closing the setup below can ask for it again
        }

        _exiting = true;
        AppLog.Info("Exiting");
        _stopListening?.Cancel();
        _hookTimer?.Stop();
        _updateTimer?.Stop();
        _transcripts?.Stop();
        _toasts?.Dispose();
        _focusWatcher?.Dispose();
        _tray?.Dispose();
        _hotkeys?.Dispose();
        _setup?.CloseWithoutAsking();
        _window?.Close();
        _settings?.Dispose();
        if (_hub is not null)
        {
            await _hub.DisposeAsync();
        }

        ApplyUpdateOnExit();
        _showSignal?.Dispose();
        _stopListening?.Dispose();
        _singleInstance?.ReleaseMutex();
        _singleInstance?.Dispose();
        Exit();
    }
}
