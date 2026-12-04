using System.IO.Pipes;
using ClaudeTray.Core.Ipc;
using static ClaudeTray.Hook.NativeMethods;

namespace ClaudeTray.Hook;

/// <summary>Gets an envelope to the tray app (pipe) and to the session journal (disk).</summary>
internal static class Delivery
{
    private const int ConnectTimeoutMs = 200;
    private const int JournalLockTimeoutMs = 1000;

    /// <summary>Sends the envelope to the tray app if it is running. Never waits for a missing app.</summary>
    public static bool SendToTray(byte[] envelope)
    {
        // NamedPipeClientStream.Connect keeps retrying a pipe that doesn't exist until the
        // timeout; check first so a closed tray app costs nothing.
        if (!WaitNamedPipe($@"\\.\pipe\{AppPaths.PipeName}", 1)
            && System.Runtime.InteropServices.Marshal.GetLastPInvokeError() == ERROR_FILE_NOT_FOUND)
        {
            return false;
        }

        // CurrentUserOnly: refuse to talk to a pipe server owned by another user.
        using var pipe = new NamedPipeClientStream(".", AppPaths.PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
        try
        {
            pipe.Connect(ConnectTimeoutMs);
        }
        catch (TimeoutException)
        {
            return false;
        }

        pipe.Write(envelope);
        pipe.Flush();
        return true;
    }

    /// <summary>Applies the journal action for this event to the session's journal file.</summary>
    public static void WriteJournal(string sessionId, JournalAction action, byte[] envelope)
    {
        var path = AppPaths.JournalPath(sessionId);

        // Hooks for parallel tool calls run at the same time; serialize per session.
        using var mutex = new Mutex(false, @"Local\ClaudeTray-journal-" + Path.GetFileNameWithoutExtension(path));
        var owned = false;
        try
        {
            try
            {
                owned = mutex.WaitOne(JournalLockTimeoutMs);
            }
            catch (AbandonedMutexException)
            {
                owned = true;
            }

            switch (action)
            {
                case JournalAction.Delete:
                    File.Delete(path);
                    break;
                case JournalAction.Replace:
                    Directory.CreateDirectory(AppPaths.SessionsDirectory);
                    var tmp = path + ".tmp";
                    File.WriteAllBytes(tmp, envelope);
                    File.Move(tmp, path, overwrite: true);
                    break;
                default:
                    Directory.CreateDirectory(AppPaths.SessionsDirectory);
                    using (var file = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                    {
                        file.Write(envelope);
                    }

                    break;
            }
        }
        finally
        {
            if (owned)
            {
                mutex.ReleaseMutex();
            }
        }
    }
}
