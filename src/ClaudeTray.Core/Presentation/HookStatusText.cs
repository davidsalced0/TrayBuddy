using ClaudeTray.Core.Ipc;

namespace ClaudeTray.Core.Presentation;

public enum HookHealth
{
    Connected,
    Warning,
    Error,
}

/// <summary>
/// The hook's state in words, the same wherever it is shown: the session window's empty state,
/// the Claude Code hooks settings page and the setup. <see cref="Action"/> is the button's text,
/// or null when there is nothing to do.
/// </summary>
public sealed record HookStatusText(HookHealth Health, string Title, string Message, string? Action)
{
    public static HookStatusText For(HookInstallState state, bool executableMissing) =>
        executableMissing
            ? new(HookHealth.Error, "Hook program missing",
                "ClaudeTray.Hook.exe wasn't found beside the app or where it is installed. Reinstall Claude Tray to get it back.", null)
            : state switch
            {
                HookInstallState.NotInstalled => new(HookHealth.Warning, "Claude Code isn't connected",
                    "Install the hook so your sessions show up here.", "Install"),
                HookInstallState.NeedsRepair => new(HookHealth.Warning, "The hook needs repair",
                    "Some hook entries are missing or point to another copy of the hook.", "Repair"),
                _ => new(HookHealth.Connected, "Connected to Claude Code",
                    "Every Claude Code session on this computer reports to Claude Tray.", null),
            };
}
