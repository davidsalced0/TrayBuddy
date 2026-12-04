using System.Runtime.InteropServices;
using ClaudeTray.App.Interop;
using ClaudeTray.Core.State;
using Microsoft.UI.Dispatching;

namespace ClaudeTray.App.Services;

/// <summary>
/// With <see cref="Core.Settings.AppSettings.MarkSeenOnTerminalFocus"/> on, a finished session
/// counts as seen when its terminal window comes to the front, or is already in front when the turn
/// ends. Listens to foreground changes with a WinEvent hook; the callbacks arrive on the UI thread,
/// which created the hook and runs the message loop.
/// </summary>
internal sealed class TerminalFocusWatcher : IDisposable
{
    // The hook callback is static (an unmanaged function pointer); only one watcher exists.
    private static TerminalFocusWatcher? s_current;

    private readonly SessionHub _hub;
    private readonly SettingsService _settings;
    private readonly DispatcherQueue _ui;
    private nint _hook;

    public unsafe TerminalFocusWatcher(SessionHub hub, SettingsService settings, DispatcherQueue ui)
    {
        _hub = hub;
        _settings = settings;
        _ui = ui;
        s_current = this;

        _hook = NativeMethods.SetWinEventHook(
            NativeMethods.EVENT_SYSTEM_FOREGROUND, NativeMethods.EVENT_SYSTEM_FOREGROUND, 0,
            &OnWinEvent, 0, 0, NativeMethods.WINEVENT_OUTOFCONTEXT);
        if (_hook == 0)
        {
            AppLog.Error($"Cannot watch the foreground window (error {Marshal.GetLastPInvokeError()})");
        }

        _hub.SessionChanged += OnSessionChanged;
    }

    public void Dispose()
    {
        _hub.SessionChanged -= OnSessionChanged;
        if (_hook != 0)
        {
            NativeMethods.UnhookWinEvent(_hook);
            _hook = 0;
        }

        s_current = null;
    }

    [UnmanagedCallersOnly]
    private static void OnWinEvent(nint hook, uint eventType, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try
        {
            s_current?.OnForeground(hwnd);
        }
        catch (Exception ex)
        {
            // Nothing may escape into native code.
            AppLog.Error("Foreground change handling failed", ex);
        }
    }

    private void OnForeground(nint hwnd)
    {
        if (!_settings.Current.MarkSeenOnTerminalFocus)
        {
            return;
        }

        var window = RootOf(hwnd);
        if (window != 0)
        {
            _hub.MarkSeenInWindow(window);
        }
    }

    /// <summary>A turn that ends while its terminal is already in front was seen as it happened.</summary>
    private void OnSessionChanged(object? sender, SessionUpdate update)
    {
        if (!_settings.Current.MarkSeenOnTerminalFocus
            || update.Removed
            || update.Transition.To != SessionStatus.Done
            || update.Session.TerminalWindow is not { } window
            || RootOf(NativeMethods.GetForegroundWindow()) != window)
        {
            return;
        }

        // Not from inside the event that reported Done: let every listener see Done first.
        var sessionId = update.Session.SessionId;
        _ui.TryEnqueue(() => _hub.MarkSeen(sessionId));
    }

    // The terminal window was recorded as a root owner (TerminalWindowLocator); compare the same.
    private static long RootOf(nint hwnd)
    {
        if (hwnd == 0)
        {
            return 0;
        }

        var root = NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOTOWNER);
        return root != 0 ? root : hwnd;
    }
}
