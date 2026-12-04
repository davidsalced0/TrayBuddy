using ClaudeTray.App.Interop;

namespace ClaudeTray.App.Services;

internal static class TerminalFocus
{
    /// <summary>
    /// Brings a Windows Terminal window to the front, restoring it if minimized. Works because
    /// our process has just received the user's click; if Windows still refuses, a synthetic Alt
    /// key press (the usual workaround) lifts the foreground lock.
    /// </summary>
    public static bool Activate(long hwnd)
    {
        var handle = (nint)hwnd;
        if (!NativeMethods.IsWindow(handle))
        {
            return false;
        }

        if (NativeMethods.IsIconic(handle))
        {
            NativeMethods.ShowWindow(handle, NativeMethods.SW_RESTORE);
        }

        if (NativeMethods.SetForegroundWindow(handle))
        {
            return true;
        }

        NativeMethods.keybd_event(NativeMethods.VK_MENU, 0, 0, 0);
        NativeMethods.keybd_event(NativeMethods.VK_MENU, 0, NativeMethods.KEYEVENTF_KEYUP, 0);
        return NativeMethods.SetForegroundWindow(handle);
    }
}
