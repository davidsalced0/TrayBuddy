using ClaudeTray.Core.State;
using ClaudeTray.Core.Transcript;
using Microsoft.UI.Dispatching;

namespace ClaudeTray.App.Services;

/// <summary>
/// Esc and a denied permission fire no hook, so a session would look busy forever. While a
/// session is working or waiting for the user, this follows the end of its transcript (about once
/// a second, reading only new bytes) and reports the interrupt line Claude Code writes.
/// </summary>
internal sealed class TranscriptWatcher
{
    private readonly SessionHub _hub;
    private readonly DispatcherQueueTimer _timer;
    private readonly Dictionary<string, (string Path, TranscriptTail Tail)> _tails = new(StringComparer.Ordinal);

    public TranscriptWatcher(SessionHub hub, DispatcherQueue ui)
    {
        _hub = hub;
        _timer = ui.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += (_, _) => Poll();
    }

    public void Start() => _timer.Start();

    public void Stop() => _timer.Stop();

    private void Poll()
    {
        var watched = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in _hub.Tracker.Sessions)
        {
            if (s.TranscriptPath is not { Length: > 0 } path || !(s.Status.IsWorking() || s.Status.IsWaitingForUser()))
            {
                continue;
            }

            watched.Add(s.SessionId);
            if (Read(s.SessionId, path))
            {
                _hub.ReportInterrupt(s.SessionId);
            }
        }

        // Idle and done sessions need no watching; a later turn starts from the end of the file again.
        foreach (var id in _tails.Keys.Where(id => !watched.Contains(id)).ToList())
        {
            _tails.Remove(id);
        }
    }

    /// <summary>Reads what was appended since the last poll; true if it holds an interrupt.</summary>
    private bool Read(string sessionId, string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (!_tails.TryGetValue(sessionId, out var entry) || entry.Path != path)
            {
                _tails[sessionId] = (path, TranscriptTail.StartingAt(file.Length));
                return false;
            }

            var tail = entry.Tail;
            if (file.Length < tail.Offset)
            {
                tail.Reset();
            }

            var found = false;
            var buffer = new byte[16 * 1024];
            file.Position = tail.Offset;
            int read;
            while ((read = file.Read(buffer, 0, buffer.Length)) > 0)
            {
                foreach (var line in tail.Append(buffer.AsSpan(0, read)))
                {
                    found |= TranscriptInterruptDetector.IsInterrupt(line);
                }
            }

            return found;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false; // not written yet, or locked for a moment: try again next second
        }
    }
}
