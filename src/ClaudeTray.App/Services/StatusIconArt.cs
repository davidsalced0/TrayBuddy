using System.Drawing;
using System.Drawing.Drawing2D;
using ClaudeTray.Core.Presentation;
using ClaudeTray.Core.Settings;

namespace ClaudeTray.App.Services;

/// <summary>How the surroundings of the icon look.</summary>
internal readonly record struct IconSurroundings(bool LightTaskbar, bool HighContrast);

/// <summary>
/// The one drawing of the tray icons, in both styles. <see cref="TrayIconStyle.Dynamic"/> is a
/// little buddy whose face tells the state; <see cref="TrayIconStyle.Simple"/> is colored discs, with
/// rings for the states with nothing going on, that turns into plain dots when the icon is not
/// animated. Depends only on System.Drawing, so it can be rendered outside the app too.
/// </summary>
internal static class StatusIconArt
{
    public static Bitmap Draw(TrayLook look, int size, IconSurroundings surroundings, TrayIconStyle style, bool animated, int frame = 0)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        if (style == TrayIconStyle.Simple && !animated)
        {
            DrawPlainDot(g, look, size, surroundings);
            return bitmap;
        }

        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        if (style == TrayIconStyle.Simple)
        {
            DrawMovingDisc(g, look, size, surroundings, frame);
        }
        else
        {
            g.ScaleTransform(size / 16f, size / 16f);
            DrawBuddy(g, look, surroundings, frame);
        }

        return bitmap;
    }

    /// <summary>
    /// A little head with two leaves on top whose face tells the state, drawn on a 16 by 16 grid: hollow
    /// with no sessions, dashed when not responding. A working buddy shows three jumping dots, as a chat does while
    /// someone writes; one that needs you looks around.
    /// </summary>
    private static void DrawBuddy(Graphics g, TrayLook look, IconSurroundings surroundings, int frame)
    {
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

        var head = new RectangleF(0.8f, 3.8f, 14.4f, 10.4f);
        var hollow = look is TrayLook.NoSessions or TrayLook.Unresponsive;

        DrawSprouts(g, color, surroundings);

        if (hollow)
        {
            using var pen = new Pen(color, 1.7f);
            if (look == TrayLook.Unresponsive)
            {
                // Dash lengths are in pen widths.
                pen.DashPattern = [1.8f, 1.2f];
            }

            using var rim = Rounded(RectangleF.Inflate(head, -0.85f, -0.85f), 3.95f);
            g.DrawPath(pen, rim);
        }
        else
        {
            using var fill = new SolidBrush(color);
            using var shape = Rounded(head, 4.8f);
            g.FillPath(fill, shape);

            // High contrast needs a solid edge, opposite to the taskbar.
            if (surroundings.HighContrast)
            {
                using var edge = new Pen(surroundings.LightTaskbar ? Color.Black : Color.White, 1f);
                using var rim = Rounded(RectangleF.Inflate(head, -0.5f, -0.5f), 4.3f);
                g.DrawPath(edge, rim);
            }
        }

        var ink = hollow ? color : Color.White;
        if (look == TrayLook.Working)
        {
            DrawTypingDots(g, ink, frame);
            return;
        }

        var aside = look == TrayLook.NeedsYou ? 1.6f * TrayAnimation.LookAround(frame) : 0f;
        DrawEye(g, look, ink, 5.2f + aside, 9f);
        DrawEye(g, look, ink, 10.8f + aside, 9f);
    }

    /// <summary>Two leaves in a V on top of the head; they are drawn solid even when the head is hollow.</summary>
    private static void DrawSprouts(Graphics g, Color color, IconSurroundings surroundings)
    {
        using var brush = new SolidBrush(color);
        using var edge = new Pen(surroundings.LightTaskbar ? Color.Black : Color.White, 1f);
        foreach (var angle in new[] { -38f, 38f })
        {
            using var leaf = Rounded(new RectangleF(6.8f, 0.2f, 2.4f, 4.4f), 1.2f);
            using var turn = new Matrix();
            turn.RotateAt(angle, new PointF(8f, 4.6f));
            leaf.Transform(turn);
            g.FillPath(brush, leaf);
            if (surroundings.HighContrast)
            {
                g.DrawPath(edge, leaf);
            }
        }
    }

    private static void DrawTypingDots(Graphics g, Color ink, int frame)
    {
        using var brush = new SolidBrush(ink);
        for (var dot = 0; dot < 3; dot++)
        {
            var y = 10f - (2.8f * TrayAnimation.DotLift(frame, dot));
            g.FillEllipse(brush, 4.2f + (3.8f * dot) - 1.55f, y - 1.55f, 3.1f, 3.1f);
        }
    }

    private static void DrawEye(Graphics g, TrayLook look, Color ink, float x, float y)
    {
        using var brush = new SolidBrush(ink);
        using var pen = new Pen(ink, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

        switch (look)
        {
            case TrayLook.Idle:
                using (var eye = Rounded(new RectangleF(x - 1.2f, y - 2.4f, 2.4f, 4.8f), 1.2f))
                {
                    g.FillPath(brush, eye);
                }

                break;
            case TrayLook.NeedsYou:
                g.FillEllipse(brush, x - 2.1f, y - 2.1f, 4.2f, 4.2f);
                break;
            case TrayLook.Done:
                g.DrawLines(pen, [new PointF(x - 1.7f, y + 1f), new PointF(x, y - 1.1f), new PointF(x + 1.7f, y + 1f)]);
                break;
            case TrayLook.Error:
                g.DrawLine(pen, x - 1.5f, y - 1.5f, x + 1.5f, y + 1.5f);
                g.DrawLine(pen, x + 1.5f, y - 1.5f, x - 1.5f, y + 1.5f);
                break;
            case TrayLook.Unresponsive:
                g.FillEllipse(brush, x - 1.2f, y - 1.2f, 2.4f, 2.4f);
                break;
            default:
                // Closed: no sessions.
                g.DrawLine(pen, x - 1.3f, y + 0.6f, x + 1.3f, y + 0.6f);
                break;
        }
    }

    private static GraphicsPath Rounded(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>The dots as they were first drawn: nothing but color, and a ring where nothing goes on.</summary>
    private static void DrawPlainDot(Graphics g, TrayLook look, int size, IconSurroundings surroundings)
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


        using var fill = new SolidBrush(color);
        g.FillEllipse(fill, box);

        // A dark edge, as before; high contrast makes it solid and opposite to the taskbar.
        var edge = !surroundings.HighContrast ? Color.FromArgb(90, Color.Black)
            : surroundings.LightTaskbar ? Color.Black : Color.White;
        using var outline = new Pen(edge, Math.Max(1f, size / 20f));
        g.DrawEllipse(outline, box);
    }

    /// <summary>
    /// The animated Simple style: a spinner arc turns around a smaller disc while working, the disc
    /// pulses for Needs you, and the other states are still discs and rings drawn to match.
    /// </summary>
    private static void DrawMovingDisc(Graphics g, TrayLook look, int size, IconSurroundings surroundings, int frame)
    {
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
                DrawSpinner(g, box, unit, surroundings, frame);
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
    }

    private static void DrawSpinner(Graphics g, RectangleF box, float unit, IconSurroundings surroundings, int frame)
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
