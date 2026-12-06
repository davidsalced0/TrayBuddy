using System.Runtime.InteropServices;
using Windows.Graphics;

namespace ClaudeTray.App.Interop;

/// <summary>
/// Where the tray icon is on screen, for opening the session window there when it wasn't a click
/// on the icon that opened it (the keyboard shortcut).
/// </summary>
internal static partial class TrayIconLocator
{
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NOTIFYICONIDENTIFIER
    {
        public uint cbSize;
        public nint hWnd;
        public uint uID;
        public Guid guidItem;
    }

    /// <summary>
    /// The center of the icon, or of the notification area when Windows can't tell (the icon may be
    /// hidden behind the ^ arrow); null if there is no taskbar at all.
    /// </summary>
    public static PointInt32? Find(nint window, Guid id)
    {
        var icon = new NOTIFYICONIDENTIFIER { cbSize = (uint)Marshal.SizeOf<NOTIFYICONIDENTIFIER>(), hWnd = window, guidItem = id };
        if (Shell_NotifyIconGetRect(ref icon, out var rect) == 0 && rect.Right > rect.Left && IsOnTaskbar(rect))
        {
            return Center(rect);
        }

        return NotificationArea();
    }

    // An icon behind the ^ arrow is reported where the overflow flyout would show it, away from the taskbar.
    private static bool IsOnTaskbar(RECT icon) =>
        GetWindowRect(NativeMethods.FindWindow("Shell_TrayWnd", null), out var bar)
        && icon.Left >= bar.Left && icon.Right <= bar.Right && icon.Top >= bar.Top && icon.Bottom <= bar.Bottom;

    /// <summary>The far end of the main taskbar, where the clock and the tray icons are.</summary>
    private static PointInt32? NotificationArea()
    {
        var taskbar = NativeMethods.FindWindow("Shell_TrayWnd", null);
        if (taskbar == 0 || !GetWindowRect(taskbar, out var bar))
        {
            return null;
        }

        var notify = NativeMethods.FindWindowEx(taskbar, 0, "TrayNotifyWnd", null);
        if (notify != 0 && GetWindowRect(notify, out var area) && area.Right > area.Left)
        {
            return Center(area);
        }

        var horizontal = bar.Right - bar.Left >= bar.Bottom - bar.Top;
        return horizontal
            ? new PointInt32(bar.Right - 1, (bar.Top + bar.Bottom) / 2)
            : new PointInt32((bar.Left + bar.Right) / 2, bar.Bottom - 1);
    }

    private static PointInt32 Center(RECT r) => new((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);

    [LibraryImport("shell32.dll")]
    private static partial int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER identifier, out RECT iconLocation);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint hWnd, out RECT rect);
}
