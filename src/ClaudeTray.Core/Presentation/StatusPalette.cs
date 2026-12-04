namespace ClaudeTray.Core.Presentation;

public readonly record struct Rgb(byte R, byte G, byte B);

public enum StatusColor
{
    Working,
    NeedsYou,
    Done,
    Error,
    Idle,
}

/// <summary>
/// The status colors shared by the tray icon and the session window rows. Each has a variant for
/// dark backgrounds and a darker one for light backgrounds, where bright orange and green are hard to see.
/// </summary>
public static class StatusPalette
{
    public static Rgb Get(StatusColor color, bool lightBackground) => (color, lightBackground) switch
    {
        (StatusColor.Working, false) => new(59, 130, 246),
        (StatusColor.Working, true) => new(37, 99, 235),
        (StatusColor.NeedsYou, false) => new(245, 158, 11),
        (StatusColor.NeedsYou, true) => new(217, 119, 6),
        (StatusColor.Done, false) => new(34, 197, 94),
        (StatusColor.Done, true) => new(21, 128, 61),
        (StatusColor.Error, false) => new(239, 68, 68),
        (StatusColor.Error, true) => new(220, 38, 38),
        (StatusColor.Idle, false) => new(150, 150, 150),
        (StatusColor.Idle, true) => new(107, 107, 107),
        _ => throw new ArgumentOutOfRangeException(nameof(color), color, null),
    };
}
