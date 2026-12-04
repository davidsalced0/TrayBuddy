using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using ClaudeTray.App.Interop;
using ClaudeTray.Core.State;

namespace ClaudeTray.App.Services;

/// <summary>What the tray icon looks like for each aggregate state.</summary>
internal enum TrayLook
{
    NoSessions,
    Idle,
    Working,
    NeedsYou,
    Done,
    Error,
    Unresponsive,
}

/// <summary>
/// Draws the tray icons at runtime (placeholder art until Phase 6): a colored disc per state,
/// rendered at the system small-icon size for the current DPI. Icons are cached for the
/// lifetime of the app so no icon handles leak.
/// </summary>
internal sealed partial class StatusIconRenderer : IDisposable
{
    private readonly Dictionary<TrayLook, Icon> _cache = [];

    public static TrayLook LookFor(SessionStatus? top) => top switch
    {
        null => TrayLook.NoSessions,
        SessionStatus.Error => TrayLook.Error,
        SessionStatus.NeedsPermission or SessionStatus.NeedsAnswer or SessionStatus.PlanReady => TrayLook.NeedsYou,
        SessionStatus.Done => TrayLook.Done,
        SessionStatus.Thinking or SessionStatus.RunningTool or SessionStatus.WaitingOnSubagents or SessionStatus.Compacting => TrayLook.Working,
        SessionStatus.Unresponsive => TrayLook.Unresponsive,
        _ => TrayLook.Idle,
    };

    public Icon Get(TrayLook look)
    {
        if (!_cache.TryGetValue(look, out var icon))
        {
            icon = Render(look);
            _cache[look] = icon;
        }

        return icon;
    }

    public void Dispose()
    {
        foreach (var icon in _cache.Values)
        {
            var handle = icon.Handle;
            icon.Dispose();
            DestroyIcon(handle);
        }

        _cache.Clear();
    }

    private static Icon Render(TrayLook look)
    {
        var size = NativeMethods.GetSystemMetricsForDpi(NativeMethods.SM_CXSMICON, NativeMethods.GetDpiForSystem());
        if (size <= 0)
        {
            size = 16;
        }

        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            var pad = Math.Max(1f, size / 16f);
            var rect = new RectangleF(pad, pad, size - (2 * pad) - 1, size - (2 * pad) - 1);
            var stroke = Math.Max(1.5f, size / 10f);

            switch (look)
            {
                case TrayLook.NoSessions:
                    using (var pen = new Pen(Color.FromArgb(150, 150, 150), stroke))
                    {
                        g.DrawEllipse(pen, Inset(rect, stroke / 2));
                    }

                    break;
                case TrayLook.Unresponsive:
                    using (var pen = new Pen(Color.FromArgb(220, 60, 60), stroke) { DashStyle = DashStyle.Dash })
                    {
                        g.DrawEllipse(pen, Inset(rect, stroke / 2));
                    }

                    break;
                default:
                    using (var brush = new SolidBrush(ColorFor(look)))
                    using (var outline = new Pen(Color.FromArgb(90, 0, 0, 0), Math.Max(1f, size / 20f)))
                    {
                        g.FillEllipse(brush, rect);
                        g.DrawEllipse(outline, rect);
                    }

                    break;
            }
        }

        // Icon.FromHandle doesn't own the handle; Dispose() destroys it explicitly.
        return Icon.FromHandle(bitmap.GetHicon());
    }

    private static Color ColorFor(TrayLook look) => look switch
    {
        TrayLook.Working => Color.FromArgb(59, 130, 246),    // blue
        TrayLook.NeedsYou => Color.FromArgb(245, 158, 11),   // orange
        TrayLook.Done => Color.FromArgb(34, 197, 94),        // green
        TrayLook.Error => Color.FromArgb(239, 68, 68),       // red
        _ => Color.FromArgb(140, 140, 140),                  // gray
    };

    private static RectangleF Inset(RectangleF r, float by) => RectangleF.Inflate(r, -by, -by);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint hIcon);
}
