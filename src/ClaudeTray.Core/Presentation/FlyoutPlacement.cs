namespace ClaudeTray.Core.Presentation;

public readonly record struct PixelPoint(int X, int Y);

public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

public enum TaskbarEdge
{
    Bottom,
    Top,
    Left,
    Right,
}

/// <summary>
/// Where the session window goes: right next to the taskbar, centered on the tray icon. Pure math in physical pixels; the app
/// supplies the monitor rectangles and converts sizes from device-independent pixels.
/// </summary>
public static class FlyoutPlacement
{
    /// <summary>
    /// Which screen edge the taskbar is on, from the part of the monitor the work area gives up.
    /// With an auto-hiding taskbar the work area equals the monitor, so the edge nearest to
    /// <paramref name="anchor"/> (the tray icon click) is used.
    /// </summary>
    public static TaskbarEdge DetectEdge(PixelRect workArea, PixelRect bounds, PixelPoint anchor)
    {
        if (workArea.Bottom < bounds.Bottom)
        {
            return TaskbarEdge.Bottom;
        }

        if (workArea.Top > bounds.Top)
        {
            return TaskbarEdge.Top;
        }

        if (workArea.Left > bounds.Left)
        {
            return TaskbarEdge.Left;
        }

        if (workArea.Right < bounds.Right)
        {
            return TaskbarEdge.Right;
        }

        // Ties prefer Bottom, then Right, Left, Top.
        (TaskbarEdge Edge, int Distance)[] candidates =
        [
            (TaskbarEdge.Bottom, bounds.Bottom - anchor.Y),
            (TaskbarEdge.Right, bounds.Right - anchor.X),
            (TaskbarEdge.Left, anchor.X - bounds.Left),
            (TaskbarEdge.Top, anchor.Y - bounds.Top),
        ];
        return candidates.MinBy(c => c.Distance).Edge;
    }

    /// <summary>
    /// The window rectangle: <paramref name="width"/> × <paramref name="height"/> (shrunk to fit
    /// the work area), centered on <paramref name="anchor"/> (the tray icon) along the taskbar and
    /// kept <paramref name="margin"/> away from the screen edges. Across the taskbar it sits
    /// <paramref name="gap"/> away from it, so the window looks attached to the icon.
    /// </summary>
    public static PixelRect Calculate(PixelRect workArea, PixelRect bounds, PixelPoint anchor, int width, int height, int margin, int gap)
    {
        var edge = DetectEdge(workArea, bounds, anchor);
        var horizontal = edge is TaskbarEdge.Bottom or TaskbarEdge.Top;

        var w = Math.Max(1, Math.Min(width, workArea.Width - (horizontal ? 2 * margin : margin + gap)));
        var h = Math.Max(1, Math.Min(height, workArea.Height - (horizontal ? margin + gap : 2 * margin)));

        int left;
        int top;
        if (horizontal)
        {
            left = Math.Clamp(anchor.X - (w / 2), workArea.Left + margin, workArea.Right - margin - w);
            top = edge == TaskbarEdge.Bottom ? workArea.Bottom - gap - h : workArea.Top + gap;
        }
        else
        {
            top = Math.Clamp(anchor.Y - (h / 2), workArea.Top + margin, workArea.Bottom - margin - h);
            left = edge == TaskbarEdge.Right ? workArea.Right - gap - w : workArea.Left + gap;
        }

        return new PixelRect(left, top, left + w, top + h);
    }
}
