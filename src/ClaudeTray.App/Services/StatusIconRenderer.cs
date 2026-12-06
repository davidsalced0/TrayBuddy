using System.Drawing;
using System.Runtime.InteropServices;
using ClaudeTray.App.Interop;
using ClaudeTray.Core.Presentation;
using ClaudeTray.Core.Settings;

namespace ClaudeTray.App.Services;

/// <summary>
/// Turns <see cref="StatusIconArt"/> into the icon handles the tray needs, at the small-icon size
/// of the taskbar's monitor and for the current taskbar colors. Icons are cached per style until those
/// change (<see cref="UpdateEnvironment"/>) or the app exits, so no handles leak.
/// </summary>
internal sealed partial class StatusIconRenderer : IDisposable
{
    private Dictionary<(TrayIconStyle Style, bool Animated, TrayLook Look, int Frame), Icon> _cache = [];
    private IconSurroundings _surroundings = CurrentSurroundings();
    private int _size = CurrentSize();

    public Icon Get(TrayIconStyle style, bool animated, TrayLook look, int frame = 0)
    {
        if (!_cache.TryGetValue((style, animated, look, frame), out var icon))
        {
            using var bitmap = StatusIconArt.Draw(look, _size, _surroundings, style, animated, frame);
            // Icon.FromHandle doesn't own the handle; Release() destroys it explicitly.
            icon = Icon.FromHandle(bitmap.GetHicon());
            _cache[(style, animated, look, frame)] = icon;
        }

        return icon;
    }

    /// <summary>
    /// Checks the taskbar colors, high contrast and icon size. When one changed, the cache starts
    /// over and the old icons are returned: dispose that after showing a new icon. Otherwise null.
    /// </summary>
    public IDisposable? UpdateEnvironment()
    {
        var surroundings = CurrentSurroundings();
        var size = CurrentSize();
        if (surroundings == _surroundings && size == _size)
        {
            return null;
        }

        AppLog.Info($"Tray icons redrawn: {size} px, {(surroundings.LightTaskbar ? "light" : "dark")} taskbar{(surroundings.HighContrast ? ", high contrast" : "")}");
        (_surroundings, _size) = (surroundings, size);
        var old = new Retired(_cache);
        _cache = [];
        return old;
    }

    public void Dispose()
    {
        Release(_cache);
        _cache.Clear();
    }

    /// <summary>The taskbar's colors as they are now.</summary>
    public static IconSurroundings CurrentSurroundings()
    {
        if (NativeMethods.IsHighContrast())
        {
            return new IconSurroundings(SystemColors.Window.GetBrightness() > 0.5f, HighContrast: true);
        }

        return new IconSurroundings(SystemTheme.IsLight, HighContrast: false);
    }

    private static int CurrentSize()
    {
        var taskbar = NativeMethods.FindWindow("Shell_TrayWnd", null);
        var dpi = taskbar != 0 ? NativeMethods.GetDpiForWindow(taskbar) : 0;
        var size = NativeMethods.GetSystemMetricsForDpi(NativeMethods.SM_CXSMICON, dpi > 0 ? dpi : NativeMethods.GetDpiForSystem());
        return size > 0 ? size : 16;
    }

    private static void Release(Dictionary<(TrayIconStyle, bool, TrayLook, int), Icon> icons)
    {
        foreach (var icon in icons.Values)
        {
            var handle = icon.Handle;
            icon.Dispose();
            DestroyIcon(handle);
        }
    }

    private sealed class Retired(Dictionary<(TrayIconStyle, bool, TrayLook, int), Icon> icons) : IDisposable
    {
        public void Dispose() => Release(icons);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint hIcon);
}
