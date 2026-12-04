using System.Diagnostics;
using ClaudeTray.App.Interop;
using ClaudeTray.Core.Presentation;
using ClaudeTray.Core.State;
using Microsoft.UI.Dispatching;

namespace ClaudeTray.App.Services;

/// <summary>
/// Looks up what the hook events don't say: the git state of a session's working folder and the
/// memory of its Claude Code process. Git runs in the background, at most once per folder every
/// <see cref="GitMaxAge"/>, and only when asked for; results arrive through <see cref="Changed"/>.
/// </summary>
internal sealed class SessionProbe
{
    private static readonly TimeSpan GitMaxAge = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan GitTimeout = TimeSpan.FromSeconds(5);

    private readonly DispatcherQueue _ui;
    private readonly Dictionary<string, (GitSnapshot? Snapshot, DateTimeOffset At)> _git = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _inFlight = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MemoryUsage> _memory = new(StringComparer.Ordinal);
    private readonly HashSet<(int Pid, DateTimeOffset? Start)> _verified = [];
    private bool _gitMissing;

    public SessionProbe(DispatcherQueue ui) => _ui = ui;

    /// <summary>Raised on the UI thread when a git lookup finishes with a different answer.</summary>
    public event EventHandler? Changed;

    /// <summary>What is known about a session now. Asks for fresh git data in the background when the cache is stale.</summary>
    public SessionPresentation.SessionExtras Get(SessionState s, bool wantGit, bool wantMemory)
    {
        GitSnapshot? git = null;
        if (wantGit && !string.IsNullOrEmpty(s.Cwd))
        {
            git = _git.TryGetValue(s.Cwd, out var cached) ? cached.Snapshot : null;
            if (!_git.TryGetValue(s.Cwd, out cached) || DateTimeOffset.Now - cached.At >= GitMaxAge)
            {
                StartGit(s.Cwd);
            }
        }

        return new SessionPresentation.SessionExtras(git?.Branch, git?.Changes, wantMemory ? _memory.GetValueOrDefault(s.SessionId) : null);
    }

    /// <summary>
    /// Measures the memory of every given session in one go: its claude.exe and all processes it
    /// started, as private working set. Cheap enough to run every second while the window is open.
    /// </summary>
    public void SampleMemory(IEnumerable<SessionState> sessions)
    {
        var live = sessions.Where(s => s.ClaudePid is not null && s.Status != SessionStatus.Ended).ToList();
        var processes = live.Count > 0 ? ProcessSnapshot.List() : [];
        _memory.Clear();

        // The grand total counts each process once, even if two sessions' trees overlap.
        var counted = new HashSet<int>();
        long totalOwn = 0;
        long totalChildren = 0;
        var totalChildCount = 0;

        foreach (var s in live)
        {
            var root = s.ClaudePid!.Value;
            // A reused PID is another program: check it is the process the hook saw, once per process.
            if (!_verified.Contains((root, s.ClaudeStart)))
            {
                if (!ClaudeProcess.IsAlive(s))
                {
                    continue;
                }

                _verified.Add((root, s.ClaudeStart));
            }

            var tree = ProcessTree.SubtreeOf(processes, root);
            if (tree.Count == 0 || ProcessSnapshot.PrivateWorkingSet(root) is not { } own)
            {
                continue;
            }

            long children = 0;
            for (var i = 1; i < tree.Count; i++)
            {
                var bytes = ProcessSnapshot.PrivateWorkingSet(tree[i]) ?? 0;
                children += bytes;
                if (counted.Add(tree[i]))
                {
                    totalChildren += bytes;
                    totalChildCount++;
                }
            }

            if (counted.Add(root))
            {
                totalOwn += own;
            }

            _memory[s.SessionId] = new MemoryUsage(own, children, tree.Count - 1);
        }

        Total = _memory.Count > 0 ? new MemoryUsage(totalOwn, totalChildren, totalChildCount) : null;
    }

    /// <summary>Memory of all Claude Code sessions together (every claude.exe and what they started); null when none is measured.</summary>
    public MemoryUsage? Total { get; private set; }

    private void StartGit(string folder)
    {
        if (_gitMissing || !Directory.Exists(folder) || !_inFlight.Add(folder))
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            var (snapshot, missing) = await QueryGitAsync(folder).ConfigureAwait(false);
            _ui.TryEnqueue(() =>
            {
                _inFlight.Remove(folder);
                _gitMissing |= missing;
                var changed = !_git.TryGetValue(folder, out var old) || old.Snapshot != snapshot;
                _git[folder] = (snapshot, DateTimeOffset.Now);
                if (changed)
                {
                    Changed?.Invoke(this, EventArgs.Empty);
                }
            });
        });
    }

    /// <summary>Null snapshot: not a repository, or git failed. <c>missing</c>: git isn't installed.</summary>
    private static async Task<(GitSnapshot?, bool Missing)> QueryGitAsync(string folder)
    {
        try
        {
            var info = new ProcessStartInfo("git")
            {
                WorkingDirectory = folder,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var arg in new[] { "--no-optional-locks", "status", "--porcelain=v1", "--branch" })
            {
                info.ArgumentList.Add(arg);
            }

            using var process = Process.Start(info);
            if (process is null)
            {
                return (null, false);
            }

            using var timeout = new CancellationTokenSource(GitTimeout);
            try
            {
                var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
                _ = process.StandardError.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                return process.ExitCode == 0 ? (GitStatusParser.Parse(await output.ConfigureAwait(false)), false) : (null, false);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true); // a hung git must not pile up
                throw;
            }
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return (null, true); // git isn't on PATH: stop asking
        }
        catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException or IOException)
        {
            return (null, false);
        }
    }
}
