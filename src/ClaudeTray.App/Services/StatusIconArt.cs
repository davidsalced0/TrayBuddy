using System.Drawing;
using System.Drawing.Drawing2D;
using ClaudeTray.Core.Presentation;

namespace ClaudeTray.App.Services;

/// <summary>How the surroundings of the icon look.</summary>
internal readonly record struct IconStyle(bool LightTaskbar, bool HighContrast);

/// <summary>
/// The one drawing of the tray icon set: a colored disc per state, a spinner arc around the
/// Working disc, a pulse for Needs you and rings for the states with nothing going on. Depends
/// only on System.Drawing, so it can be rendered outside the app too.
/// </summary>
internal static class StatusIconArt
{
    public static Bitmap Draw(TrayLook look, int size, IconStyle style, int frame = 0)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        var unit = size / 16f;
        var box = new RectangleF(unit * 0.75f, unit * 0.75f, size - (unit * 1.5f), size - (unit * 1.5f));

        switch (look)
        {
            case TrayLook.NoSessions:
                Ring(g, box, ColorOf(StatusColor.Idle, style), unit * 1.75f, dashed: false);
                break;
            case TrayLook.Unresponsive:
                Ring(g, box, ColorOf(StatusColor.Error, style), unit * 2f, dashed: true);
                break;
            case TrayLook.Working:
                DrawWorking(g, box, unit, style, frame);
                break;
            case TrayLook.NeedsYou:
                DrawPulse(g, box, unit, style, frame);
                break;
            default:
                var color = look switch
                {
                    TrayLook.Done => StatusColor.Done,
                    TrayLook.Error => StatusColor.Error,
                    _ => StatusColor.Idle,
                };
                Disc(g, box, ColorOf(color, style), unit, style);
                break;
        }

        return bitmap;
    }

    private static void DrawWorking(Graphics g, RectangleF box, float unit, IconStyle style, int frame)
    {
        var color = ColorOf(StatusColor.Working, style);
        Disc(g, RectangleF.Inflate(box, -unit * 3.4f, -unit * 3.4f), color, unit, style);

        var width = unit * 2f;
        var track = RectangleF.Inflate(box, -width / 2, -width / 2);
        using var faint = new Pen(Color.FromArgb(70, color), width);
        g.DrawEllipse(faint, track);
        using var arc = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(arc, track, TrayAnimation.SpinnerDegrees(frame) - 90, 120);
    }

    /// <summary>The disc shrinks a little and brightens, then comes back.</summary>
    private static void DrawPulse(Graphics g, RectangleF box, float unit, IconStyle style, int frame)
    {
        var pulse = TrayAnimation.Pulse(frame);
        var color = Blend(ColorOf(StatusColor.NeedsYou, style), Color.White, pulse * 0.3f);
        var inset = unit * 1.5f * pulse;
        Disc(g, RectangleF.Inflate(box, -inset, -inset), color, unit, style);
    }

    private static void Disc(Graphics g, RectangleF rect, Color color, float unit, IconStyle style)
    {
        using var fill = new SolidBrush(color);
        g.FillEllipse(fill, rect);

        // A thin edge sets the disc off the taskbar: light on dark ones, dark on light ones.
        var edge = style.LightTaskbar ? Color.Black : Color.White;
        var width = Math.Max(1f, unit * 0.75f);
        using var pen = new Pen(Color.FromArgb(style.HighContrast ? 255 : 80, edge), width);
        g.DrawEllipse(pen, RectangleF.Inflate(rect, -width / 2, -width / 2));
    }

    private static void Ring(Graphics g, RectangleF box, Color color, float width, bool dashed)
    {
        using var pen = new Pen(color, width);
        if (dashed)
        {
            // Dash lengths are in pen widths; this gives about six dashes at every size.
            pen.DashPattern = [1.8f, 1.2f];
        }

        g.DrawEllipse(pen, RectangleF.Inflate(box, -width / 2, -width / 2));
    }

    private static Color ColorOf(StatusColor color, IconStyle style)
    {
        var rgb = StatusPalette.Get(color, style.LightTaskbar);
        return Color.FromArgb(rgb.R, rgb.G, rgb.B);
    }

    private static Color Blend(Color from, Color to, float amount) => Color.FromArgb(
        (int)(from.R + ((to.R - from.R) * amount)),
        (int)(from.G + ((to.G - from.G) * amount)),
        (int)(from.B + ((to.B - from.B) * amount)));
}
