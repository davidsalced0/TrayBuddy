using ClaudeTray.App.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace ClaudeTray.App;

/// <summary>
/// A tray app with no main window: the tray icon plus the session window it opens. Only one
/// instance runs, because only one process can serve the hook pipe. Starting the app again
/// (for example from a shortcut) opens the session window of the running instance.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "The framework owns the App lifetime; ExitApp disposes these.")]
public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\ClaudeTrayStatus.App";
    private const string ShowEventName = @"Local\ClaudeTrayStatus.Show";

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

    public App()
    {
        InitializeComponent();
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
        var ui = DispatcherQueue.GetForCurrentThread();

        _hub = new SessionHub(ui);
        _hook = new HookStatusService();
        var actions = new SessionActions(_hub, _hook);
        actions.ExitRequested += (_, _) => ExitApp();

        _settings = new SettingsService();
        _window = new SessionWindow(_hub, _hook, actions, _settings);
        _tray = new TrayIconService(_hub, _hook, actions, _window.Toggle);

        _hook.Refresh();
        _hookTimer = ui.CreateTimer();
        _hookTimer.Interval = TimeSpan.FromSeconds(60);
        _hookTimer.Tick += (_, _) => _hook.Refresh();
        _hookTimer.Start();

        _hub.Start();
        _transcripts = new TranscriptWatcher(_hub, ui);
        _transcripts.Start();
        ListenForShowRequests(ui);
    }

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
                    _window?.Show();
                });
            }
        });
    }

    private async void ExitApp()
    {
        AppLog.Info("Exiting");
        _stopListening?.Cancel();
        _hookTimer?.Stop();
        _transcripts?.Stop();
        _tray?.Dispose();
        _window?.Close();
        if (_hub is not null)
        {
            await _hub.DisposeAsync();
        }

        _showSignal?.Dispose();
        _stopListening?.Dispose();
        _singleInstance?.ReleaseMutex();
        _singleInstance?.Dispose();
        Exit();
    }
}
