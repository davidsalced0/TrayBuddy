using TrayBuddy.Core.Ipc;

namespace TrayBuddy.Core.Presentation;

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
                "TrayBuddy.Hook.exe wasn't found beside the app or where it is installed. Reinstall Tray Buddy to get it back.", null)
            : state switch
            {
                HookInstallState.NotInstalled => new(HookHealth.Warning, "Claude Code hooks aren't set up",
                    "Add Tray Buddy's hooks to your Claude Code settings so your sessions show up here.", "Add hooks"),
                HookInstallState.NeedsRepair => new(HookHealth.Warning, "The hooks need repair",
                    "Some entries are missing or point to another copy of Tray Buddy.", "Repair"),
                _ => new(HookHealth.Connected, "Claude Code hooks are set up",
                    "Every Claude Code session on this computer reports to Tray Buddy.", null),
            };
}
