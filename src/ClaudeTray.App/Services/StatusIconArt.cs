using System.Drawing;
using System.Drawing.Drawing2D;
using ClaudeTray.Core.Presentation;
using ClaudeTray.Core.Settings;

namespace ClaudeTray.App.Services;

/// <summary>How the surroundings of the icon look.</summary>
internal readonly record struct IconSurroundings(bool LightTaskbar, bool HighContrast);

/// <summary>
/// The one drawing of the tray icons, in both styles: a colored disc per state and rings for the
/// states with nothing going on. <see cref="TrayIconStyle.Dynamic"/> puts a spinner arc around the
/// Working disc and edges the discs against the taskbar; <see cref="TrayIconStyle.Simple"/> is the
/// plain dots. Depends only on System.Drawing, so it can be rendered outside the app too.
/// </summary>
internal static class StatusIconArt
{
    public static Bitmap Draw(TrayLook look, int size, IconSurroundings surroundings, TrayIconStyle style, int frame = 0)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        if (style == TrayIconStyle.Simple)
        {
            DrawSimple(g, look, size, surroundings, frame);
            return bitmap;
        }

        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var unit = size / 16f;
        var box = new RectangleF(unit * 0.75f, unit * 0.75f, size - (unit * 1.5f), size - (unit * 1.5f));

        switch (look)
        {
            case TrayLook.NoSessions:
                Ring(g, box, ColorOf(StatusColor.Idle, surroundings), unit * 1.75f, dashed: false);
                break;
            case TrayLook.Unresponsive:
                Ring(g, box, ColorOf(StatusColor.Error, surroundings), unit * 2f, dashed: true);
                break;
            case TrayLook.Working:
                DrawWorking(g, box, unit, surroundings, frame);
                break;
            case TrayLook.NeedsYou:
                DrawPulse(g, box, unit, surroundings, frame);
                break;
            default:
                var color = look switch
                {
                    TrayLook.Done => StatusColor.Done,
                    TrayLook.Error => StatusColor.Error,
                    _ => StatusColor.Idle,
                };
                Disc(g, box, ColorOf(color, surroundings), unit, surroundings);
                break;
        }

        return bitmap;
    }

    /// <summary>The dots as they were first drawn; Working and Needs you pulse like the Dynamic Needs you.</summary>
    private static void DrawSimple(Graphics g, TrayLook look, int size, IconSurroundings surroundings, int frame)
    {
        var pad = Math.Max(1f, size / 16f);
        var box = new RectangleF(pad, pad, size - (2 * pad) - 1, size - (2 * pad) - 1);
        var stroke = Math.Max(1.5f, size / 10f);
        var color = ColorOf(
            look switch
            {
                TrayLook.Working => StatusColor.Working,
                TrayLook.NeedsYou => StatusColor.NeedsYou,
                TrayLook.Done => StatusColor.Done,
                TrayLook.Error or TrayLook.Unresponsive => StatusColor.Error,
                _ => StatusColor.Idle,
            },
            surroundings);

        if (look is TrayLook.NoSessions or TrayLook.Unresponsive)
        {
            using var ring = new Pen(color, stroke) { DashStyle = look == TrayLook.Unresponsive ? DashStyle.Dash : DashStyle.Solid };
            g.DrawEllipse(ring, RectangleF.Inflate(box, -stroke / 2, -stroke / 2));
            return;
        }

        if (look.IsAnimated())
        {
            var pulse = TrayAnimation.Pulse(frame);
            color = Blend(color, Color.White, pulse * 0.3f);
            var inset = size / 16f * 1.5f * pulse;
            box.Inflate(-inset, -inset);
        }

        using var fill = new SolidBrush(color);
        g.FillEllipse(fill, box);

        // A dark edge, as before; high contrast makes it solid and opposite to the taskbar.
        var edge = !surroundings.HighContrast ? Color.FromArgb(90, Color.Black)
            : surroundings.LightTaskbar ? Color.Black : Color.White;
        using var outline = new Pen(edge, Math.Max(1f, size / 20f));
        g.DrawEllipse(outline, box);
    }

    private static void DrawWorking(Graphics g, RectangleF box, float unit, IconSurroundings surroundings, int frame)
    {
        var color = ColorOf(StatusColor.Working, surroundings);
        Disc(g, RectangleF.Inflate(box, -unit * 3.4f, -unit * 3.4f), color, unit, surroundings);

        var width = unit * 2f;
        var track = RectangleF.Inflate(box, -width / 2, -width / 2);
        using var faint = new Pen(Color.FromArgb(70, color), width);
        g.DrawEllipse(faint, track);
        using var arc = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(arc, track, TrayAnimation.SpinnerDegrees(frame) - 90, 120);
    }

    /// <summary>The disc shrinks a little and brightens, then comes back.</summary>
    private static void DrawPulse(Graphics g, RectangleF box, float unit, IconSurroundings surroundings, int frame)
    {
        var pulse = TrayAnimation.Pulse(frame);
        var color = Blend(ColorOf(StatusColor.NeedsYou, surroundings), Color.White, pulse * 0.3f);
        var inset = unit * 1.5f * pulse;
        Disc(g, RectangleF.Inflate(box, -inset, -inset), color, unit, surroundings);
    }

    private static void Disc(Graphics g, RectangleF rect, Color color, float unit, IconSurroundings surroundings)
    {
        using var fill = new SolidBrush(color);
        g.FillEllipse(fill, rect);

        // A thin edge sets the disc off the taskbar: light on dark ones, dark on light ones.
        var edge = surroundings.LightTaskbar ? Color.Black : Color.White;
        var width = Math.Max(1f, unit * 0.75f);
        using var pen = new Pen(Color.FromArgb(surroundings.HighContrast ? 255 : 80, edge), width);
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

    private static Color ColorOf(StatusColor color, IconSurroundings surroundings)
    {
        var rgb = StatusPalette.Get(color, surroundings.LightTaskbar);
        return Color.FromArgb(rgb.R, rgb.G, rgb.B);
    }

    private static Color Blend(Color from, Color to, float amount) => Color.FromArgb(
        (int)(from.R + ((to.R - from.R) * amount)),
        (int)(from.G + ((to.G - from.G) * amount)),
        (int)(from.B + ((to.B - from.B) * amount)));
}
