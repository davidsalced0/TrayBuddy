using TrayBuddy.Core.Ipc;
using TrayBuddy.Core.Settings;

namespace TrayBuddy.Core.Tests.Ipc;

public class HookUpgradeTests
{
    [Theory]
    [InlineData("0.1.0", "0.2.0", HookInstallState.NeedsRepair, true)]
    [InlineData("0.2.0", "0.1.0", HookInstallState.NeedsRepair, true)] // going back to an older version
    [InlineData(null, "0.2.0", HookInstallState.NeedsRepair, true)] // entries left by a version from before state.json
    [InlineData("0.2.0", "0.2.0", HookInstallState.NeedsRepair, false)] // broken by hand: the user repairs it
    [InlineData("0.1.0", "0.2.0", HookInstallState.NotInstalled, false)] // never connected, or removed
    [InlineData("0.1.0", "0.2.0", HookInstallState.Installed, false)]
    public void Only_a_version_change_repairs_entries_that_are_there(string? previous, string current, HookInstallState state, bool repair) =>
        Assert.Equal(repair, HookUpgrade.ShouldRepair(new VersionChange(previous, current), state));

    [Fact]
    public void Nothing_is_repaired_when_the_version_could_not_be_recorded() =>
        Assert.False(HookUpgrade.ShouldRepair(null, HookInstallState.NeedsRepair));

    [Fact]
    public void A_new_subscribed_event_makes_the_old_entries_need_repair()
    {
        // What an update that subscribes to one more event looks like: the old registration lacks it.
        var exe = Path.Combine(Path.GetTempPath(), HookInstaller.ExecutableName);
        var installed = System.Text.Json.Nodes.JsonNode.Parse(HookInstaller.Install(null, exe))!.AsObject();
        var hooks = installed["hooks"]!.AsObject();
        hooks.Remove(hooks.First().Key);

        Assert.Equal(HookInstallState.NeedsRepair, HookInstaller.Check(installed.ToJsonString(), exe));
        Assert.Equal(HookInstallState.Installed, HookInstaller.Check(HookInstaller.Install(installed.ToJsonString(), exe), exe));
    }
}
