using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ClaudeTray.Core.Settings;

namespace ClaudeTray.App.Interop;

/// <summary>
/// A hidden message-only window that owns the app's system-wide shortcuts: RegisterHotKey sends
/// WM_HOTKEY to a window, and this one exists for nothing else. Created on the UI thread, so
/// <see cref="Pressed"/> is raised there.
/// </summary>
internal sealed unsafe partial class HotkeyWindow : IDisposable
{
    private const uint WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;
    private static readonly nint HWND_MESSAGE = -3;
    private const string ClassName = "ClaudeTray.Hotkeys";

    // One window per process; the window procedure finds it here.
    private static HotkeyWindow? _instance;
    private static bool _classRegistered;

    private readonly nint _handle;

    [StructLayout(LayoutKind.Sequential)]
    private struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint> lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public nint hInstance;
        public nint hIcon;
        public nint hCursor;
        public nint hbrBackground;
        public char* lpszMenuName;
        public char* lpszClassName;
        public nint hIconSm;
    }

    public HotkeyWindow()
    {
        if (_instance is not null)
        {
            throw new InvalidOperationException("Only one hotkey window per process.");
        }

        var module = GetModuleHandleW(null);
        fixed (char* className = ClassName)
        {
            if (!_classRegistered)
            {
                var wc = new WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(WNDCLASSEXW),
                    lpfnWndProc = &Procedure,
                    hInstance = module,
                    lpszClassName = className,
                };
                _classRegistered = RegisterClassExW(&wc) != 0;
            }

            _handle = CreateWindowExW(0, className, className, 0, 0, 0, 0, 0, HWND_MESSAGE, 0, module, 0);
        }

        if (_handle == 0)
        {
            throw new InvalidOperationException($"Couldn't create the hotkey window (error {Marshal.GetLastPInvokeError()}).");
        }

        _instance = this;
    }

    /// <summary>Raised with the id of the shortcut that was pressed.</summary>
    public event EventHandler<int>? Pressed;

    /// <summary>
    /// Registers a shortcut under an id (registering the same id again replaces nothing: unregister
    /// first). Returns false when another app has it, or when Windows keeps it for itself.
    /// </summary>
    public bool TryRegister(int id, Hotkey hotkey, out int error)
    {
        var ok = RegisterHotKey(_handle, id, (uint)hotkey.Modifiers | MOD_NOREPEAT, (uint)hotkey.Key);
        error = ok ? 0 : Marshal.GetLastPInvokeError();
        return ok;
    }

    public void Unregister(int id) => UnregisterHotKey(_handle, id);

    public void Dispose()
    {
        if (_instance == this)
        {
            DestroyWindow(_handle);
            _instance = null;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint Procedure(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == WM_HOTKEY && _instance is { } window)
        {
            try
            {
                window.Pressed?.Invoke(window, (int)wParam);
            }
            catch (Exception e)
            {
                // An exception can't cross back into Windows' message loop.
                Services.AppLog.Error("Shortcut handler failed", e);
            }

            return 0;
        }

        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandleW(string? name);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial ushort RegisterClassExW(WNDCLASSEXW* wc);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint CreateWindowExW(uint exStyle, char* className, char* windowName, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial nint DefWindowProcW(nint hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint hwnd, int id);
}
