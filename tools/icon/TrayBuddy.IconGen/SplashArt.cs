using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace TrayBuddy.IconGen;

/// <summary>
/// The installer's splash (PLAN.md §10.2): what Setup.exe shows while it installs. A light card with
/// the application icon, the name and "Installing…", and along the bottom a track that Velopack's
/// progress bar fills.
/// </summary>
/// <remarks>
/// Velopack shows the image at its pixel size times the screen's scale, so it is drawn for 100 %.
/// Its progress bar is a solid strip <see cref="TrackHeight"/> px high across the whole width of
/// the image's bottom edge, so the card has square bottom corners for the bar to run into.
/// </remarks>
internal static class SplashArt
{
    public const int Width = 400;
    public const int Height = 220;

    /// <summary>The height of Velopack's progress bar at 100 % scale.</summary>
    private const int TrackHeight = 12;

    /// <summary>Velopack's progress bar color, given to vpk pack as --splashProgressColor.</summary>
    public const string ProgressColor = "#4D6DD1";

    private static readonly Color Card = Color.FromArgb(0xF7, 0xF8, 0xFC);
    private static readonly Color Outline = Color.FromArgb(0xC9, 0xD0, 0xE3);
    private static readonly Color Track =Color.FromArgb(0xDF, 0xE4, 0xF4);
    private static readonly Color Title = Color.FromArgb(0x1B, 0x1F, 0x2E);
    private static readonly Color Caption = Color.FromArgb(0x5C, 0x63, 0x78);

    private const int CornerRadius = 10;
    private const int IconSize = 112;

    public static Bitmap Draw()
    {
        var bitmap = new Bitmap(Width, Height);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        // Grayscale smoothing: the window is see-through at the corners, where ClearType's colored
        // fringes would show.
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        using (var card = CardShape(0f))
        using (var fill = new SolidBrush(Card))
        {
            g.FillPath(fill, card);
        }

        // A thin outline: the window has no frame or shadow, and on a light desktop the card's
        // edge would disappear.
        using (var edge = CardShape(0.5f))
        using (var pen = new Pen(Outline, 1f))
        {
            g.DrawPath(pen, edge);
        }

        using (var track = new SolidBrush(Track))
        {
            g.FillRectangle(track, 0, Height - TrackHeight, Width, TrackHeight);
        }

        var content = Height - TrackHeight;
        var iconLeft = 40;
        var iconTop = (content - IconSize) / 2;
        using (var icon = AppIconArt.Draw(IconSize))
        {
            g.DrawImage(icon, iconLeft, iconTop, IconSize, IconSize);
        }

        var textLeft = iconLeft + IconSize + 24f;
        using var titleFont = new Font("Segoe UI Semibold", 26f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var captionFont = new Font("Segoe UI", 15f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var titleBrush = new SolidBrush(Title);
        using var captionBrush = new SolidBrush(Caption);

        var titleSize = g.MeasureString("Tray Buddy", titleFont);
        var captionSize = g.MeasureString("Installing…", captionFont);
        const float gap = 2f;
        var top = (content - (titleSize.Height + gap + captionSize.Height)) / 2f;
        g.DrawString("Tray Buddy", titleFont, titleBrush, textLeft, top);
        g.DrawString("Installing…", captionFont, captionBrush, textLeft + 1f, top + titleSize.Height + gap);

        return bitmap;
    }

    /// <summary>
    /// The card: rounded at the top, square at the bottom where the progress bar runs. Inset by
    /// half a pixel it is the outline's path, so the 1 px line falls inside the image.
    /// </summary>
    private static GraphicsPath CardShape(float inset)
    {
        const float d = CornerRadius * 2;
        float left = inset, top = inset, right = Width - inset, bottom = Height;
        var path = new GraphicsPath();
        path.AddLine(left, bottom, left, top + CornerRadius);
        path.AddArc(left, top, d, d, 180, 90);
        path.AddArc(right - d, top, d, d, 270, 90);
        path.AddLine(right, top + CornerRadius, right, bottom);
        if (inset == 0f)
        {
            path.CloseFigure();
        }

        return path;
    }
}
