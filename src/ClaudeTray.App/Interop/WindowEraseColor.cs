using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ClaudeTray.App.Interop;

/// <summary>
/// Paints the parts of a window that nothing else has drawn yet. When the window grows, Windows
/// shows the new area before XAML and the acrylic reach it, and unpainted it is black for a frame.
/// </summary>
internal static unsafe partial class WindowEraseColor
{
    private const uint WM_ERASEBKGND = 0x0014;
    private const nuint SubclassId = 1;

    private static nint _brush;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [LibraryImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowSubclass(nint hWnd, delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nuint, nuint, nint> proc, nuint id, nuint data);

    [LibraryImport("comctl32.dll")]
    private static partial nint DefSubclassProc(nint hWnd, uint msg, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(nint hWnd, RECT* rect);

    [LibraryImport("user32.dll")]
    private static partial int FillRect(nint hdc, RECT* rect, nint brush);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateSolidBrush(uint color);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint handle);

    /// <summary>Sets the color for one window (the app has only one that resizes while open).</summary>
    public static void Set(nint hwnd, byte r, byte g, byte b)
    {
        var old = _brush;
        _brush = CreateSolidBrush((uint)(r | (g << 8) | (b << 16))); // COLORREF is 0x00BBGGRR
        if (old != 0)
        {
            DeleteObject(old);
        }

        SetWindowSubclass(hwnd, &Procedure, SubclassId, 0); // again for the same window changes nothing
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint Procedure(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
    {
        if (msg == WM_ERASEBKGND && _brush != 0)
        {
            RECT rect;
            if (GetClientRect(hwnd, &rect))
            {
                _ = FillRect(wParam, &rect, _brush); // nothing to do if it fails
                return 1;
            }
        }

        return DefSubclassProc(hwnd, msg, wParam, lParam);
    }
}
