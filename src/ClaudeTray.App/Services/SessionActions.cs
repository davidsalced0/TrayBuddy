using System.Diagnostics;
using ClaudeTray.Core.Notifications;
using ClaudeTray.Core.Settings;
using Windows.ApplicationModel.DataTransfer;

namespace ClaudeTray.App.Services;

/// <summary>What the user can do from the session window. Keeps the XAML code-behind thin.</summary>
internal sealed class SessionActions
{
    private readonly SessionHub _hub;
    private readonly HookStatusService _hook;
    private readonly SettingsService _settings;

    public SessionActions(SessionHub hub, HookStatusService hook, SettingsService settings)
    {
        _hub = hub;
        _hook = hook;
        _settings = settings;
    }

    /// <summary>The window should close.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>The session window should open.</summary>
    public event EventHandler? ShowRequested;

    /// <summary>The session window should show the settings.</summary>
    public event EventHandler? SettingsRequested;

    /// <summary>Something to tell the user while no window is open (a notification).</summary>
    public event EventHandler<HookActionResult>? MessageRequested;

    /// <summary>The user asked for the first-run setup again.</summary>
    public event EventHandler? SetupRequested;

    /// <summary>The user chose Exit.</summary>
    public event EventHandler? ExitRequested;

    public void RequestClose() => CloseRequested?.Invoke(this, EventArgs.Empty);

    public void RequestExit() => ExitRequested?.Invoke(this, EventArgs.Empty);

    public void OpenSettings() => SettingsRequested?.Invoke(this, EventArgs.Empty);

    public void RunSetup() => SetupRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// Click on a row: by default select the session's tab and bring its terminal to the front
    /// (<see cref="RowClickAction"/>), and mark the session seen (Done → Idle). The window closes
    /// once the terminal is in front; it stays open for headless sessions and with "none".
    /// </summary>
    public async Task ActivateAsync(string sessionId)
    {
        var session = _hub.Tracker.Find(sessionId);
        if (session is null)
        {
            return;
        }

        var focused = await FocusTerminalAsync(session);
        _hub.MarkSeen(sessionId);
        if (focused)
        {
            RequestClose();
        }
    }

    /// <summary>
    /// Click on a session's notification: the same as a row click. When the terminal can't be
    /// brought up (headless, gone, or <see cref="RowClickAction.None"/>) the session window opens instead.
    /// </summary>
    public async Task ActivateFromNotificationAsync(string sessionId)
    {
        var session = _hub.Tracker.Find(sessionId);
        var focused = session is not null && await FocusTerminalAsync(session);
        if (session is not null)
        {
            _hub.MarkSeen(sessionId);
        }

        if (!focused)
        {
            ShowRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task<bool> FocusTerminalAsync(Core.State.SessionState session)
    {
        var action = _settings.Current.RowClickAction;
        if (action == RowClickAction.None || session.TerminalWindow is not { } window)
        {
            return false;
        }

        // Pick the tab first so the window comes up already showing it. UI Automation calls
        // must stay off the UI thread; the foreground right comes from the click, not the thread.
        if (action == RowClickAction.Tab && session.ClaudePid is { } pid)
        {
            await Task.Run(() => TerminalTabSelector.Select(pid, window));
        }

        return TerminalFocus.Activate(window);
    }

    /// <summary>Mutes notifications for a while, or unmutes them.</summary>
    public void SetDoNotDisturb(DoNotDisturbChoice choice)
    {
        _settings.Modify(s => s with { DoNotDisturbUntil = DoNotDisturb.Until(choice, DateTimeOffset.Now) });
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

    /// <summary>Opens the folder of a file with the file selected.</summary>
    public static void ShowInFolder(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            OpenFolder(Path.GetDirectoryName(path));
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            AppLog.Error("Cannot show the file in its folder", ex);
        }
    }

    /// <summary>Opens a file with whatever the user opens such files with.</summary>
    public static void OpenFile(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            AppLog.Error($"Cannot open {Path.GetFileName(path)}", ex);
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

    public Task<HookActionResult> InstallHookAsync() => _hook.InstallAsync();

    /// <summary>From the tray menu, where nothing is on screen: the result comes as a notification.</summary>
    public async Task InstallHookFromMenuAsync()
    {
        var result = await _hook.InstallAsync();
        MessageRequested?.Invoke(this, result);
    }
}
