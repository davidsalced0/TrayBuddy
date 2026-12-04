using System.Diagnostics;
using Windows.ApplicationModel.DataTransfer;

namespace ClaudeTray.App.Services;

/// <summary>What the user can do from the session window. Keeps the XAML code-behind thin.</summary>
internal sealed class SessionActions
{
    private readonly SessionHub _hub;
    private readonly HookStatusService _hook;

    public SessionActions(SessionHub hub, HookStatusService hook)
    {
        _hub = hub;
        _hook = hook;
    }

    /// <summary>The window should close.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>The user chose Exit.</summary>
    public event EventHandler? ExitRequested;

    public void RequestClose() => CloseRequested?.Invoke(this, EventArgs.Empty);

    public void RequestExit() => ExitRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// Click on a row: select the session's tab, bring its terminal to the front and mark the
    /// session seen (Done → Idle). Headless sessions have no window; they are only marked seen and
    /// the window stays open.
    /// </summary>
    public async Task ActivateAsync(string sessionId)
    {
        var session = _hub.Tracker.Find(sessionId);
        if (session is null)
        {
            return;
        }

        var focused = false;
        if (session.TerminalWindow is { } window)
        {
            // Pick the tab first so the window comes up already showing it. UI Automation calls
            // must stay off the UI thread; the foreground right comes from the click, not the thread.
            if (session.ClaudePid is { } pid)
            {
                await Task.Run(() => TerminalTabSelector.Select(pid, window));
            }

            focused = TerminalFocus.Activate(window);
        }

        _hub.MarkSeen(sessionId);
        if (focused)
        {
            RequestClose();
        }
    }

    public static void OpenFolder(string? path)
    {
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            AppLog.Error("Cannot open folder", ex);
        }
    }

    public static void Copy(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
    }

    public void Remove(string sessionId) => _hub.RemoveSession(sessionId);

    public void ToggleShowAll() => _hub.ShowAllSessions = !_hub.ShowAllSessions;

    public Task InstallHookAsync() => _hook.InstallAsync();
}
