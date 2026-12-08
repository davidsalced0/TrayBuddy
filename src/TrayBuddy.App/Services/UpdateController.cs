using TrayBuddy.Core.Ipc;
using TrayBuddy.Core.Presentation;
using TrayBuddy.Core.Settings;
using Microsoft.UI.Dispatching;

namespace TrayBuddy.App.Services;

/// <summary>
/// Updates as the app runs them (PLAN.md §10.6): checks at startup and every few hours unless
/// updates are off, follows the update mode and channel settings, keeps the status the About page
/// and the settings button show, and installs on exit or when the user asks. There are no
/// notifications for updates.
/// </summary>
internal sealed class UpdateController : IDisposable
{
    private readonly IUpdateService _updates;
    private readonly SettingsService _settings;
    private readonly DispatcherQueue _ui;
    private readonly DispatcherQueueTimer _timer;
    private UpdateMode _mode;
    private UpdateChannel _channel;
    private bool _busy;
    private bool _checkAgain; // asked for while a check ran, say after changing the channel

    public UpdateController(IUpdateService updates, SettingsService settings, DispatcherQueue ui)
    {
        _updates = updates;
        _settings = settings;
        _ui = ui;
        _mode = settings.Current.UpdateMode;
        _channel = settings.Current.UpdateChannel;
        LastChecked = AppStateStore.Load(AppPaths.StatePath).LastUpdateCheck;

        _timer = ui.CreateTimer();
        _timer.Interval = UpdatePolicy.CheckInterval;
        _timer.Tick += (_, _) => _ = CheckNowAsync();
    }

    /// <summary>The status, the ready version or the settings changed. Raised on the UI thread.</summary>
    public event EventHandler? Changed;

    /// <summary>The user asked to install the ready version now: the app exits and starts again.</summary>
    public event EventHandler? RestartRequested;

    public bool CanUpdate => _updates.CanUpdate;

    public UpdateStatus Status { get; private set; } = UpdateStatus.Unavailable;

    /// <summary>The version downloaded, or being downloaded while <see cref="Status"/> is Downloading.</summary>
    public string? ReadyVersion { get; private set; }

    public int DownloadPercent { get; private set; }

    public DateTimeOffset? LastChecked { get; private set; }

    public UpdateMode Mode => _mode;

    /// <summary>The settings button shows the update dot.</summary>
    public bool ShowsReadyDot => Status == UpdateStatus.Ready && UpdatePolicy.ShowsReadyDot(_mode, ReadyVersion);

    public Uri ReleaseNotes(string version) => _updates.ReleaseNotes(version);

    /// <summary>Begins: an earlier download is picked up, and a check runs unless updates are off.</summary>
    public void Start()
    {
        if (!_updates.CanUpdate)
        {
            return; // stays Unavailable
        }

        _updates.IncludeBetas = UpdatePolicy.IncludesBetas(_channel);
        ReadyVersion = _updates.ReadyVersion;
        Status = ReadyVersion is null ? UpdateStatus.Idle : UpdateStatus.Ready;
        _settings.Changed += OnSettingsChanged;
        Schedule(checkNow: true);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Looks for a new version now and downloads it. Asked for while a check runs, it checks again after.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031", Justification = "Offline, GitHub down or a bad release: the app runs on, and the card offers to try again.")]
    public async Task CheckNowAsync()
    {
        if (!_updates.CanUpdate)
        {
            return;
        }

        if (_busy)
        {
            _checkAgain = true;
            return;
        }

        _busy = true;
        var before = ReadyVersion;
        Set(UpdateStatus.Checking);
        try
        {
            var ready = await _updates.CheckAndDownloadAsync((version, percent) => _ui.TryEnqueue(() =>
            {
                if (_busy)
                {
                    ReadyVersion = version;
                    DownloadPercent = percent;
                    Set(UpdateStatus.Downloading);
                }
            }));

            ReadyVersion = ready;
            RecordCheck();
            if (ready is not null && ready != before)
            {
                AppLog.Info(UpdatePolicy.InstallsOnExit(_mode)
                    ? $"Version {ready} downloaded: it is applied when the app exits"
                    : $"Version {ready} downloaded: it waits to be installed from About");
            }

            Set(ready is null ? UpdateStatus.Idle : UpdateStatus.Ready);
        }
        catch (Exception ex)
        {
            AppLog.Error("Cannot check for updates", ex);
            // A version downloaded earlier is still there to install; only without one does the card say it failed.
            ReadyVersion = _updates.ReadyVersion;
            Set(ReadyVersion is null ? UpdateStatus.Failed : UpdateStatus.Ready);
        }
        finally
        {
            _busy = false;
        }

        if (_checkAgain)
        {
            _checkAgain = false;
            await CheckNowAsync();
        }
    }

    /// <summary>Installs the ready version: asks the app to exit, after which it starts again.</summary>
    public void RestartToUpdate()
    {
        if (Status == UpdateStatus.Ready)
        {
            RestartRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Called as the app exits: the ready version is applied after it if the user asked to restart,
    /// or if the mode installs on exit.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031", Justification = "Exiting goes on: the update is tried again next time.")]
    public void ApplyOnExit(bool restart)
    {
        try
        {
            if (_updates.CanUpdate && _updates.ReadyVersion is { } version && (restart || UpdatePolicy.InstallsOnExit(_mode)))
            {
                AppLog.Info(restart
                    ? $"Installing version {version} and starting again"
                    : $"Applying version {version} once the app has exited");
                _updates.ApplyOnExit(restart);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Cannot apply the update", ex);
        }
    }

    public void Dispose()
    {
        _timer.Stop();
        _settings.Changed -= OnSettingsChanged;
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        var mode = _settings.Current.UpdateMode;
        var channel = _settings.Current.UpdateChannel;
        if (mode == _mode && channel == _channel)
        {
            return;
        }

        var channelChanged = channel != _channel;
        var startedChecking = !UpdatePolicy.ChecksOnItsOwn(_mode) && UpdatePolicy.ChecksOnItsOwn(mode);
        _mode = mode;
        _channel = channel;
        if (channelChanged)
        {
            AppLog.Info($"Update channel set to {channel}");
            _updates.IncludeBetas = UpdatePolicy.IncludesBetas(channel);
        }

        // A new channel may have a newer version; turning checks on looks at once.
        Schedule(checkNow: (channelChanged || startedChecking) && UpdatePolicy.ChecksOnItsOwn(mode));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Schedule(bool checkNow)
    {
        if (!UpdatePolicy.ChecksOnItsOwn(_mode))
        {
            _timer.Stop();
            return;
        }

        if (!_timer.IsRunning)
        {
            _timer.Start();
        }

        if (checkNow)
        {
            _ = CheckNowAsync();
        }
    }

    private void RecordCheck()
    {
        LastChecked = DateTimeOffset.Now;
        try
        {
            AppStateStore.RecordUpdateCheck(AppPaths.StatePath, LastChecked.Value);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Error("Cannot record the update check", ex);
        }
    }

    private void Set(UpdateStatus status)
    {
        Status = status;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
