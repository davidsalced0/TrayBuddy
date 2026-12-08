using System.Drawing;
using System.Drawing.Drawing2D;

namespace TrayBuddy.IconGen;

/// <summary>
/// The application icon: the tray buddy in Windows sky blue turning a little violet toward the
/// bottom, with cream eyes and two violet leaves on top, the one on the right in front of the other.
/// Blue and violet keep it apart from Claude's clay orange (PLAN.md §3.4). Drawn on the same 16 by
/// 16 grid as the tray icon. Follows Fluent's rule for product icons: below 48 px the detail is
/// simplified (no highlight).
/// </summary>
internal static class AppIconArt
{
    private static readonly Color HeadTop = Color.FromArgb(0x89, 0xC3, 0xF4);
    private static readonly Color HeadBottom = Color.FromArgb(0x4D, 0x6D, 0xD1);
    private static readonly Color FrontLeafTop = Color.FromArgb(0xC7, 0xB5, 0xF7);
    private static readonly Color FrontLeafBottom = Color.FromArgb(0x94, 0x79, 0xE0);
    private static readonly Color BackLeafTop = Color.FromArgb(0x6E, 0x52, 0xC4);
    private static readonly Color BackLeafBottom = Color.FromArgb(0x4A, 0x35, 0x91);
    private static readonly Color Eyes = Color.FromArgb(0xFF, 0xF6, 0xEA);

    private static readonly RectangleF Head = new(0.8f, 3.8f, 14.4f, 10.4f);

    /// <summary>From this size up the icon has its full detail.</summary>
    private const int DetailedFrom = 48;

    public static Bitmap Draw(int size)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        // The art spans x 0.8 to 15.2 and y 0.9 to 14.2; center it with a little room around it.
        var scale = size / 16f * 0.94f;
        g.TranslateTransform(size / 2f, size / 2f);
        g.ScaleTransform(scale, scale);
        g.TranslateTransform(-8f, -7.55f);

        DrawLeaf(g, -33f, BackLeafTop, BackLeafBottom);
        DrawLeaf(g, 33f, FrontLeafTop, FrontLeafBottom);
        DrawHead(g, detailed: size >= DetailedFrom);
        DrawEyes(g);
        return bitmap;
    }

    private static void DrawLeaf(Graphics g, float angle, Color top, Color bottom)
    {
        using var leaf = Rounded(new RectangleF(6.7f, 0f, 2.6f, 4.8f), 1.3f);
        using var turn = new Matrix();
        turn.RotateAt(angle, new PointF(8f, 4.8f));
        leaf.Transform(turn);

        using var brush = Gradient(leaf.GetBounds(), top, bottom);
        g.FillPath(brush, leaf);
    }

    private static void DrawHead(Graphics g, bool detailed)
    {
        using var head = Rounded(Head, 4.8f);
        using (var fill = Gradient(Head, HeadTop, HeadBottom))
        {
            g.FillPath(fill, head);
        }

        if (!detailed)
        {
            return;
        }

        // A soft light from above.
        var state = g.Save();
        g.SetClip(head, CombineMode.Intersect);
        var glow = new RectangleF(Head.X, Head.Y, Head.Width, 4f);
        using var light = new LinearGradientBrush(glow, Color.FromArgb(70, Color.White), Color.FromArgb(0, Color.White), 90f);
        g.FillRectangle(light, glow);
        g.Restore(state);
    }

    private static void DrawEyes(Graphics g)
    {
        using var brush = new SolidBrush(Eyes);
        foreach (var x in new[] { 5.2f, 10.8f })
        {
            using var eye = Rounded(new RectangleF(x - 1.2f, 6.6f, 2.4f, 4.8f), 1.2f);
            g.FillPath(brush, eye);
        }
    }

    private static LinearGradientBrush Gradient(RectangleF bounds, Color top, Color bottom)
        => new(RectangleF.Inflate(bounds, 0.01f, 0.01f), top, bottom, 90f);

    private static GraphicsPath Rounded(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2) * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
