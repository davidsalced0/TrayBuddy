using System.Diagnostics;
using ClaudeTray.Core.State;

namespace ClaudeTray.App.Services;

/// <summary>Is the claude.exe of a session still running?</summary>
internal static class ClaudeProcess
{
    /// <summary>
    /// True if the process exists and is the one the hook saw (same start time, so a reused PID
    /// doesn't count). Sessions whose PID was never recorded count as alive: nothing to check.
    /// </summary>
    public static bool IsAlive(SessionState s)
    {
        if (s.ClaudePid is not { } pid)
        {
            return true;
        }

        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.HasExited)
            {
                return false;
            }

            return s.ClaudeStart is not { } start || Math.Abs((process.StartTime - start.LocalDateTime).TotalSeconds) <= 5;
        }
        catch (ArgumentException)
        {
            return false; // no such process
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return true; // can't tell (access denied): don't report a live session as dead
        }
    }
}
