using TrayBuddy.Core.Settings;

namespace TrayBuddy.Core.Ipc;

/// <summary>What happens to the hook's registration when another version of the app starts (PLAN.md §10.5).</summary>
public static class HookUpgrade
{
    /// <summary>
    /// True when the app's version changed and our entries are in Claude Code's settings but don't match
    /// this build (it subscribes to other events, or the hook moved): the update caused it, so the
    /// entries are rewritten without asking. Nothing is added for someone who never connected the hook
    /// or removed it, and with the same version a hook that needs repair is left for the user to repair.
    /// </summary>
    public static bool ShouldRepair(VersionChange? change, HookInstallState state) =>
        change is not null && change.Previous != change.Current && state == HookInstallState.NeedsRepair;
}
