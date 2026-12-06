using ClaudeTray.App.Interop;
using ClaudeTray.Core.Notifications;
using ClaudeTray.Core.Presentation;
using ClaudeTray.Core.State;
using Microsoft.UI.Dispatching;
using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace ClaudeTray.App.Services;

/// <summary>
/// Windows notifications for sessions that need the user (PLAN.md §4.4). <see cref="ToastPlanner"/>
/// decides when; this class shows and withdraws them, skips sessions that are hidden or whose
/// terminal window is already in front, and reports clicks.
/// </summary>
internal sealed class ToastService : IDisposable
{
    private const string Group = "sessions";
    private const string SessionArgument = "session";

    private readonly SessionHub _hub;
    private readonly SettingsService _settings;
    private readonly DispatcherQueue _ui;
    private readonly DispatcherQueueTimer _timer;
    private readonly ToastPlanner _planner = new();
    private readonly AppNotificationManager? _manager;

    public ToastService(SessionHub hub, SettingsService settings, DispatcherQueue ui)
    {
        _hub = hub;
        _settings = settings;
        _ui = ui;
        _timer = ui.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += (_, _) => Flush();

        if (!AppNotificationManager.IsSupported())
        {
            AppLog.Info("Notifications are not supported on this system");
            return;
        }

        try
        {
            var manager = AppNotificationManager.Default;
            // Subscribe before Register, or a click that launched the app can be lost.
            manager.NotificationInvoked += OnInvoked;
            manager.Register();
            _manager = manager;
        }
        catch (Exception ex)
        {
            AppLog.Error("Cannot register for notifications", ex);
            return;
        }

        _hub.SessionChanged += OnSessionChanged;
    }

    /// <summary>The user clicked a session's notification (raised on the UI thread with its session id).</summary>
    public event EventHandler<string>? Invoked;

    /// <summary>
    /// Whether Windows lets the app show notifications at all, whatever the app's own settings say.
    /// False also when they can't be used on this system.
    /// </summary>
    public bool CanNotify
    {
        get
        {
            try
            {
                return _manager is not null && _manager.Setting == AppNotificationSetting.Enabled;
            }
            catch (Exception ex)
            {
                AppLog.Error("Cannot read the notification setting", ex);
                return false;
            }
        }
    }

    /// <summary>Shows a notification that only says notifications work (the setup's test button).</summary>
    public void ShowTest()
    {
        if (_manager is null)
        {
            return;
        }

        try
        {
            var notification = new AppNotificationBuilder()
                .AddText("Notifications are on")
                .AddText("Claude Tray will tell you here when a session needs you.")
                .BuildNotification();
            notification.Tag = "test";
            notification.Group = "setup";
            notification.ExpiresOnReboot = true;
            _manager.Show(notification);
            AppLog.Info("Showed a test notification");
        }
        catch (Exception ex)
        {
            AppLog.Error("Cannot show the test notification", ex);
        }
    }

    /// <summary>The session whose notification started this process, if a click on one did.</summary>
    public static string? LaunchSessionId()
    {
        try
        {
            return AppInstance.GetCurrent().GetActivatedEventArgs() is { Kind: ExtendedActivationKind.AppNotification, Data: AppNotificationActivatedEventArgs args }
                ? SessionOf(args)
                : null;
        }
        catch (Exception ex)
        {
            AppLog.Error("Cannot read the launch activation", ex);
            return null;
        }
    }

    public void Dispose()
    {
        _timer.Stop();
        _hub.SessionChanged -= OnSessionChanged;
        if (_manager is not null)
        {
            _manager.NotificationInvoked -= OnInvoked;
        }
    }

    /// <summary>A notification about the app itself rather than a session (for example a hook installed from the tray menu).</summary>
    public void ShowMessage(string title, string body)
    {
        if (_manager is null)
        {
            return;
        }

        try
        {
            var notification = new AppNotificationBuilder().AddText(title).AddText(body).BuildNotification();
            notification.Tag = "message";
            notification.Group = "app";
            notification.ExpiresOnReboot = true;
            _manager.Show(notification);
        }
        catch (Exception ex)
        {
            AppLog.Error("Cannot show a notification", ex);
        }
    }

    private void OnSessionChanged(object? sender, SessionUpdate update)
    {
        if (_planner.Observe(update, _settings.Current))
        {
            Withdraw(update.Session.SessionId);
        }

        Flush();
    }

    private void Flush()
    {
        var now = DateTimeOffset.Now;
        foreach (var request in _planner.Due(now, _settings.Current, _hub.Tracker.Find, Suppressed))
        {
            Show(request);
        }

        if (_planner.HasPending)
        {
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    /// <summary>Hidden sessions (headless, editor) aren't notified, nor those whose terminal is in front.</summary>
    private bool Suppressed(SessionState s) =>
        !_hub.Tracker.IsVisible(s)
        || (s.TerminalWindow is { } window && NativeMethods.GetForegroundWindow() == (nint)window);

    private void Show(ToastRequest request)
    {
        if (_manager is null || _hub.Tracker.Find(request.SessionId) is not { } session)
        {
            return;
        }

        var name = SessionPresentation.DisplayNames(_hub.Tracker.Sessions).GetValueOrDefault(session.SessionId, session.DisplayName);
        var (title, body) = ToastText.For(request.Kind, name, session);

        try
        {
            var notification = new AppNotificationBuilder()
                .AddArgument(SessionArgument, session.SessionId)
                .AddText(title)
                .AddText(body)
                .BuildNotification();
            notification.Tag = Tag(session.SessionId);
            notification.Group = Group;
            notification.SuppressDisplay = request.Silent;
            notification.ExpiresOnReboot = true;
            _manager.Show(notification);
            AppLog.Info($"Notified {name} [{Short(session.SessionId)}]: {request.Kind}{(request.Silent ? " (silent)" : "")}");
        }
        catch (Exception ex)
        {
            AppLog.Error("Cannot show a notification", ex);
        }
    }

    private async void Withdraw(string sessionId)
    {
        if (_manager is null)
        {
            return;
        }

        try
        {
            await _manager.RemoveByTagAndGroupAsync(Tag(sessionId), Group);
        }
        catch (Exception ex)
        {
            AppLog.Error("Cannot withdraw a notification", ex);
        }
    }

    private void OnInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        // Arrives on a background thread.
        if (SessionOf(args) is { } sessionId)
        {
            _ui.TryEnqueue(() =>
            {
                _planner.Forget(sessionId);
                Invoked?.Invoke(this, sessionId);
            });
        }
    }

    private static string? SessionOf(AppNotificationActivatedEventArgs args) =>
        args.Arguments.TryGetValue(SessionArgument, out var id) && !string.IsNullOrEmpty(id) ? id : null;

    // Tags are limited to 64 characters; session ids are GUIDs (36).
    private static string Tag(string sessionId) => sessionId.Length <= 64 ? sessionId : sessionId[..64];

    private static string Short(string sessionId) => sessionId[..Math.Min(8, sessionId.Length)];
}
