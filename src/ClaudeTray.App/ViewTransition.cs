using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace ClaudeTray.App;

/// <summary>The short drill-in slide and fade between the views and pages of the session window.</summary>
internal static class ViewTransition
{
    private const float Distance = 32f;

    private static readonly TimeSpan FadeOutTime = TimeSpan.FromMilliseconds(90);

    // How long to wait for a frame that never comes, for example while the screen is off.
    private static readonly TimeSpan FrameTimeout = TimeSpan.FromMilliseconds(100);

    /// <summary>Slides and fades a view away, leaving it invisible; completes when it is gone.</summary>
    /// <param name="element">What is leaving.</param>
    /// <param name="forward">True going deeper (out to the left), false going back (out to the right).</param>
    public static Task SlideOutAsync(UIElement element, bool forward)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var easing = compositor.CreateCubicBezierEasingFunction(new Vector2(0.7f, 0f), new Vector2(1f, 0.5f));

        var slide = compositor.CreateVector3KeyFrameAnimation();
        slide.InsertKeyFrame(1f, new Vector3(forward ? -Distance / 2 : Distance / 2, 0f, 0f), easing);
        slide.Duration = FadeOutTime;

        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(1f, 0f, easing);
        fade.Duration = FadeOutTime;

        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        var done = new TaskCompletionSource();
        batch.Completed += (_, _) => done.TrySetResult();
        visual.StartAnimation("Translation", slide);
        visual.StartAnimation("Opacity", fade);
        batch.End();
        return done.Task;
    }

    /// <summary>Makes a view invisible until it slides in, or visible and in place again.</summary>
    public static void SetShown(UIElement element, bool shown)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        visual.StopAnimation("Translation");
        visual.StopAnimation("Opacity");
        visual.Properties.InsertVector3("Translation", Vector3.Zero);
        visual.Opacity = shown ? 1f : 0f;
    }

    /// <summary>Completes once this many more frames have gone by.</summary>
    public static async Task FramesAsync(int count)
    {
        var done = new TaskCompletionSource();
        void OnFrame(object? sender, object e)
        {
            if (--count <= 0)
            {
                done.TrySetResult();
            }
        }

        // Rendering, unlike Rendered, keeps frames coming while nothing on screen changes.
        CompositionTarget.Rendering += OnFrame;
        try
        {
            await Task.WhenAny(done.Task, Task.Delay(FrameTimeout));
        }
        finally
        {
            CompositionTarget.Rendering -= OnFrame;
        }
    }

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
