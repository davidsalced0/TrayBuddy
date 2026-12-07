using TrayBuddy.Core.Events;
using TrayBuddy.Core.Ipc;
using TrayBuddy.Core.State;
using Microsoft.UI.Dispatching;

namespace TrayBuddy.App.Services;

/// <summary>
/// Owns the <see cref="SessionTracker"/> and feeds it: hook events from the pipe, terminal
/// window lookups and periodic pruning. Everything touching the tracker runs on the UI thread.
/// </summary>
internal sealed class SessionHub : IAsyncDisposable
{
    private static readonly TimeSpan PruneInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PermissionCheckInterval = TimeSpan.FromSeconds(1);

    private readonly DispatcherQueue _ui;
    private readonly PipeServer _pipe;
    private readonly DispatcherQueueTimer _pruneTimer;
    private readonly DispatcherQueueTimer _permissionTimer;
    private readonly HashSet<(int Pid, DateTimeOffset? Start)> _lookupsInFlight = [];

    public SessionHub(DispatcherQueue ui)
    {
        _ui = ui;
        _pipe = new PipeServer(AppPaths.PipeName, line => _ui.TryEnqueue(() => OnLine(line)));
        _pruneTimer = ui.CreateTimer();
        _pruneTimer.Interval = PruneInterval;
        _pruneTimer.Tick += (_, _) => Prune();
        _permissionTimer = ui.CreateTimer();
        _permissionTimer.Interval = PermissionCheckInterval;
        _permissionTimer.Tick += (_, _) => AssumePermissionsAnswered();
    }

    /// <summary>Raised on the UI thread whenever what the tray shows may have changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised on the UI thread for every status change, including hidden sessions.</summary>
    public event EventHandler<SessionUpdate>? SessionChanged;

    public SessionTracker Tracker { get; } = new();

    public bool ShowAllSessions
    {
        get => Tracker.ShowAllSessions;
        set
        {
            Tracker.ShowAllSessions = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The user clicked a session: Done becomes Idle.</summary>
    public void MarkSeen(string sessionId)
    {
        if (Tracker.MarkSeen(sessionId, DateTimeOffset.Now) is { } update && update.Transition.Changed)
        {
            Log(update, "seen");
            SessionChanged?.Invoke(this, update);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A terminal window came to the front: its finished sessions become Idle.</summary>
    public void MarkSeenInWindow(long terminalWindow)
    {
        var updates = Tracker.MarkSeenInWindow(terminalWindow, DateTimeOffset.Now);
        foreach (var update in updates)
        {
            Log(update, "terminal in front");
            SessionChanged?.Invoke(this, update);
        }

        if (updates.Count > 0)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Takes a session off the list. It comes back if it sends another event.</summary>
    public void RemoveSession(string sessionId)
    {
        if (Tracker.Remove(sessionId))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The transcript shows the user interrupted (Esc or a denied permission): the session goes Idle.</summary>
    public void ReportInterrupt(string sessionId)
    {
        if (Tracker.ReportInterrupt(sessionId, DateTimeOffset.Now) is { } update && update.Transition.Changed)
        {
            Log(update, "interrupt");
            SessionChanged?.Invoke(this, update);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Start()
    {
        Recover();
        _pipe.Start();
        _pruneTimer.Start();
        _permissionTimer.Start();
        AppLog.Info($"Listening on pipe {AppPaths.PipeName}");
    }

    public async ValueTask DisposeAsync()
    {
        _pruneTimer.Stop();
        _permissionTimer.Stop();
        await _pipe.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// The app may start in the middle of a Claude Code session. The hook keeps a short journal per
    /// session; replaying them rebuilds the state, and sessions whose claude.exe is gone are dropped.
    /// </summary>
    private void Recover()
    {
        if (!Directory.Exists(AppPaths.SessionsDirectory))
        {
            return;
        }

        var files = Directory.EnumerateFiles(AppPaths.SessionsDirectory, "*.jsonl").ToList();
        var lines = new List<string>();
        foreach (var file in files)
        {
            try
            {
                lines.AddRange(File.ReadAllLines(file));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Error($"Cannot read journal {Path.GetFileName(file)}", ex);
            }
        }

        foreach (var e in JournalReader.ReadEvents(lines))
        {
            Tracker.Apply(e);
        }

        var dead = Tracker.Sessions.Where(s => s.Status == SessionStatus.Ended || !ClaudeProcess.IsAlive(s)).ToList();
        foreach (var s in dead)
        {
            Tracker.Remove(s.SessionId);
            TryDelete(AppPaths.JournalPath(s.SessionId));
        }

        // A journal that produced no session at all is junk too (unreadable, or from a crashed hook).
        var kept = Tracker.Sessions.Select(s => AppPaths.JournalPath(s.SessionId)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files.Where(f => !kept.Contains(f)))
        {
            TryDelete(file);
        }

        AppLog.Info($"Recovered {Tracker.Count} session(s) from {files.Count} journal(s); dropped {dead.Count} whose Claude Code process is gone");
        StartTerminalLookups();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Error($"Cannot delete {Path.GetFileName(path)}", ex);
        }
    }

    private void OnLine(string line)
    {
        var e = HookEventParser.ParseEnvelope(line);
        if (e is null)
        {
            AppLog.Error("Ignored a pipe message that is unreadable or from a newer hook");
            return;
        }

        foreach (var update in Tracker.Apply(e))
        {
            if (update.Transition.Changed || update.Removed)
            {
                Log(update, e.Name);
                SessionChanged?.Invoke(this, update);
            }
        }

        StartTerminalLookups();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void StartTerminalLookups()
    {
        foreach (var session in Tracker.PendingTerminalLookups)
        {
            var key = (session.ClaudePid!.Value, session.ClaudeStart);
            if (!_lookupsInFlight.Add(key))
            {
                continue;
            }

            _ = Task.Run(() =>
            {
                long? window = null;
                try
                {
                    window = TerminalWindowLocator.Find(key.Item1);
                }
                catch (Exception ex)
                {
                    AppLog.Error($"Terminal lookup failed for pid {key.Item1}", ex);
                }

                _ui.TryEnqueue(() =>
                {
                    _lookupsInFlight.Remove(key);
                    var sessions = Tracker.SetTerminalWindow(key.Item1, key.Item2, window);
                    AppLog.Info($"claude.exe {key.Item1}: {(window is { } w ? $"Windows Terminal window 0x{w:X}" : "no terminal window (hidden)")}, {sessions.Count} session(s)");
                    Changed?.Invoke(this, EventArgs.Empty);
                });
            });
        }
    }

    private static void Log(SessionUpdate update, string cause)
    {
        var s = update.Session;
        var change = update.Removed ? "removed" : $"{update.Transition.From} -> {update.Transition.To}";
        AppLog.Info($"{s.DisplayName} [{s.SessionId[..Math.Min(8, s.SessionId.Length)]}] {change} ({cause}) {s.Detail}");
    }

    /// <summary>A claude.exe that exited without a SessionEnd (crash, closed terminal) makes its session Unresponsive.</summary>
    private void CheckProcesses()
    {
        var now = DateTimeOffset.Now;
        var gone = Tracker.Sessions
            .Where(s => s.Status is not (SessionStatus.Unresponsive or SessionStatus.Ended) && !ClaudeProcess.IsAlive(s))
            .ToList();
        foreach (var s in gone)
        {
            foreach (var update in Tracker.ReportProcessExited(s.ClaudePid!.Value, s.ClaudeStart, now))
            {
                Log(update, "process exited");
                SessionChanged?.Invoke(this, update);
            }
        }

        if (gone.Count > 0)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A tool permission that Claude Code never reported still waiting was most likely approved: its tool is running.</summary>
    private void AssumePermissionsAnswered()
    {
        var updates = Tracker.AssumePermissionsAnswered(DateTimeOffset.Now);
        foreach (var update in updates)
        {
            Log(update, "no permission_prompt, assumed approved");
            SessionChanged?.Invoke(this, update);
        }

        if (updates.Count > 0)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Prune()
    {
        CheckProcesses();
        var removed = Tracker.Prune(DateTimeOffset.Now);
        foreach (var update in removed)
        {
            Log(update, "prune");
            SessionChanged?.Invoke(this, update);
        }

        if (removed.Count > 0)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
