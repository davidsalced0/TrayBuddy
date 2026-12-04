namespace ClaudeTray.Core.Presentation;

/// <summary>
/// The timing of the animated tray looks: one cycle of <see cref="FrameCount"/> frames (about 1.2 s),
/// a full turn of the Working arc or one Needs-you pulse. Frame 0 is also the still picture.
/// </summary>
public static class TrayAnimation
{
    public const int FrameCount = 8;

    public static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(150);

    /// <summary>Where the spinner arc starts, in degrees clockwise from the top.</summary>
    public static float SpinnerDegrees(int frame) => 360f * Wrap(frame) / FrameCount;

    /// <summary>Which way the eyes of a working buddy look: -1 all the way left, 1 all the way right.</summary>
    public static float Glance(int frame) => (float)Math.Sin(2 * Math.PI * Wrap(frame) / FrameCount);

    /// <summary>How far into the pulse a frame is: 0 at rest, 1 half way through the cycle.</summary>
    public static float Pulse(int frame) => (float)((1 - Math.Cos(2 * Math.PI * Wrap(frame) / FrameCount)) / 2);

    private static int Wrap(int frame) => ((frame % FrameCount) + FrameCount) % FrameCount;
}
