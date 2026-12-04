using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace ClaudeTray.App;

/// <summary>
/// The details line of a session row. The first child keeps to the right of the first line; the
/// others fill the room left of it and wrap onto further lines, which have the full width. Any
/// TextBlock children are separators, shown between neighbors on a line when asked for.
/// </summary>
internal sealed partial class DetailsPanel : Panel
{
    private const double ColumnGap = 10;
    private const double LineGap = 2;

    public static readonly DependencyProperty ShowSeparatorsProperty = DependencyProperty.Register(
        nameof(ShowSeparators), typeof(bool), typeof(DetailsPanel), new PropertyMetadata(false, (d, _) => ((DetailsPanel)d).InvalidateMeasure()));

    public bool ShowSeparators
    {
        get => (bool)GetValue(ShowSeparatorsProperty);
        set => SetValue(ShowSeparatorsProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
        {
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        }

        var used = Flow(availableSize.Width, arrange: false);
        return new Size(double.IsInfinity(availableSize.Width) ? used.Width : availableSize.Width, used.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Flow(finalSize.Width, arrange: true);
        return finalSize;
    }

    // Places the children in a given width and returns the room they take.
    private Size Flow(double width, bool arrange)
    {
        if (Children.Count == 0)
        {
            return default;
        }

        var trailing = Children[0];
        var end = trailing.DesiredSize;
        var limit = end.Width > 0 ? Math.Max(0, width - end.Width - ColumnGap) : width;
        double x = 0, y = 0, lineHeight = end.Height, widest = end.Width;
        var separators = new Queue<UIElement>(Children.Skip(1).Where(c => c is TextBlock));

        foreach (var child in Children.Skip(1).Where(c => c is not TextBlock && c.Visibility == Visibility.Visible))
        {
            var size = child.DesiredSize;
            var left = x > 0 ? x + ColumnGap : 0;

            // Too wide for what is left: the next line. The first line may stay without details
            // when the trailing part leaves too little room.
            if (left + size.Width > limit && (x > 0 || limit < width))
            {
                y += lineHeight > 0 ? lineHeight + LineGap : 0;
                lineHeight = 0;
                limit = width;
                left = 0;
            }

            if (arrange)
            {
                child.Arrange(new Rect(left, y, Math.Min(size.Width, width), size.Height));

                // Centered in the gap before this detail, when another one precedes it on the line.
                if (ShowSeparators && left > 0 && separators.TryDequeue(out var dot))
                {
                    var mark = dot.DesiredSize;
                    dot.Opacity = 1;
                    dot.Arrange(new Rect(left - (ColumnGap + mark.Width) / 2, y, mark.Width, mark.Height));
                }
            }

            x = left + size.Width;
            lineHeight = Math.Max(lineHeight, size.Height);
            widest = Math.Max(widest, y == 0 && end.Width > 0 ? x + ColumnGap + end.Width : x);
        }

        if (arrange)
        {
            foreach (var unused in separators)
            {
                unused.Opacity = 0;
                unused.Arrange(default);
            }

            trailing.Arrange(new Rect(Math.Max(0, width - end.Width), 0, end.Width, end.Height));
        }

        return new Size(widest, y + lineHeight);
    }
}
