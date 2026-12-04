using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace ClaudeTray.App;

/// <summary>The short drill-in slide and fade between the views and pages of the session window.</summary>
internal static class ViewTransition
{
    private const float Distance = 32f;

    /// <param name="element">What is coming into view.</param>
    /// <param name="forward">True going deeper (in from the right), false going back (in from the left).</param>
    public static void SlideIn(UIElement element, bool forward)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var easing = compositor.CreateCubicBezierEasingFunction(new Vector2(0.1f, 0.9f), new Vector2(0.2f, 1f));

        var slide = compositor.CreateVector3KeyFrameAnimation();
        slide.InsertKeyFrame(0f, new Vector3(forward ? Distance : -Distance, 0f, 0f));
        slide.InsertKeyFrame(1f, Vector3.Zero, easing);
        slide.Duration = TimeSpan.FromMilliseconds(220);

        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0f);
        fade.InsertKeyFrame(1f, 1f, easing);
        fade.Duration = TimeSpan.FromMilliseconds(180);

        visual.StartAnimation("Translation", slide);
        visual.StartAnimation("Opacity", fade);
    }
}
