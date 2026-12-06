using ClaudeTray.Core.Ipc;

namespace ClaudeTray.Core.Settings;

public enum SetupDecision
{
    /// <summary>The setup was finished: nothing to do.</summary>
    None,

    /// <summary>Show the setup.</summary>
    Show,

    /// <summary>Someone who used the app before the setup existed, already connected: mark it finished without showing it.</summary>
    MarkDone,
}

/// <summary>When the app shows its first-run setup on its own (PLAN.md §4.6).</summary>
public static class FirstRunSetup
{
    /// <summary>
    /// The setup's version. Raise it when a step is added that people who finished an older setup
    /// should see.
    /// </summary>
    public const int Version = 1;

    /// <param name="setupCompleted"><see cref="AppSettings.SetupCompleted"/>.</param>
    /// <param name="settingsFileExists">Whether the settings file was there when the app started.</param>
    /// <param name="hookState">Whether Claude Code is connected.</param>
    public static SetupDecision Decide(int? setupCompleted, bool settingsFileExists, HookInstallState hookState) =>
        setupCompleted switch
        {
            >= Version => SetupDecision.None,

            // A settings file from before the setup, with the hook installed: an existing user.
            null when settingsFileExists && hookState == HookInstallState.Installed => SetupDecision.MarkDone,

            // A new user, an existing one who never connected, or a setup closed before the end.
            _ => SetupDecision.Show,
        };
}
