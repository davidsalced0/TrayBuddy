namespace ClaudeTray.Core.Presentation;

/// <summary>
/// The timing of the animated tray looks: one cycle of <see cref="FrameCount"/> frames (about 3.6 s),
/// long enough for the buddy that needs you to look around and rest. The shorter movements repeat
/// every <see cref="BeatFrames"/> frames (about 1.2 s). Frame 0 is also the still picture.
/// </summary>
public static class TrayAnimation
{
    public const int FrameCount = 24;

    public const int BeatFrames = 8;

    public static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(150);

    /// <summary>Where the spinner arc starts, in degrees clockwise from the top: one turn a beat.</summary>
    public static float SpinnerDegrees(int frame) => 360f * (Wrap(frame) % BeatFrames) / BeatFrames;

    // Ahead, left and hold, across to the right and hold, back ahead and rest.
    private static readonly float[] Looking =
    [
        0, 0, 0, 0,
        -0.6f, -1, -1, -1, -1, -1,
        -0.35f, 0.35f, 1, 1, 1, 1, 1,
        0.5f, 0, 0, 0, 0, 0, 0,
    ];

    /// <summary>Which way the eyes of a buddy that needs you look: -1 all the way left, 1 all the way right.</summary>
    public static float LookAround(int frame) => Looking[Wrap(frame)];

    /// <summary>
    /// How high one of the three typing dots (0 to 2, left to right) has jumped: 0 on the line,
    /// 1 at the top. Each starts a little after the one before.
    /// </summary>
    public static float DotLift(int frame, int dot) =>
        (float)Math.Max(0, Math.Sin(2 * Math.PI * (((double)Wrap(frame) / BeatFrames) - (dot * 0.2))));

    /// <summary>How far into the pulse a frame is: 0 at rest, 1 half way through the beat.</summary>
    public static float Pulse(int frame) => (float)((1 - Math.Cos(2 * Math.PI * Wrap(frame) / BeatFrames)) / 2);

    private static int Wrap(int frame) => ((frame % FrameCount) + FrameCount) % FrameCount;
}
