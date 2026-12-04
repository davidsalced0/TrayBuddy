using ClaudeTray.Core.State;

namespace ClaudeTray.Core.Presentation;

/// <summary>What the tray icon looks like for each aggregate state.</summary>
public enum TrayLook
{
    NoSessions,
    Idle,
    Working,
    NeedsYou,
    Done,
    Error,
    Unresponsive,
}

public static class TrayLooks
{
    public static TrayLook For(SessionStatus? top) => top switch
    {
        null => TrayLook.NoSessions,
        SessionStatus.Error => TrayLook.Error,
        SessionStatus.NeedsPermission or SessionStatus.NeedsAnswer or SessionStatus.PlanReady => TrayLook.NeedsYou,
        SessionStatus.Done => TrayLook.Done,
        SessionStatus.Thinking or SessionStatus.RunningTool or SessionStatus.WaitingOnSubagents or SessionStatus.Compacting => TrayLook.Working,
        SessionStatus.Unresponsive => TrayLook.Unresponsive,
        _ => TrayLook.Idle,
    };

    /// <summary>The short name of a look, for the settings preview.</summary>
    public static string Label(this TrayLook look) => look switch
    {
        TrayLook.NoSessions => "No sessions",
        TrayLook.Idle => "Idle",
        TrayLook.Working => "Working",
        TrayLook.NeedsYou => "Needs you",
        TrayLook.Done => "Done",
        TrayLook.Error => "Error",
        TrayLook.Unresponsive => "Not responding",
        _ => throw new ArgumentOutOfRangeException(nameof(look), look, null),
    };

    public static bool IsAnimated(this TrayLook look) => look is TrayLook.Working or TrayLook.NeedsYou;
}
