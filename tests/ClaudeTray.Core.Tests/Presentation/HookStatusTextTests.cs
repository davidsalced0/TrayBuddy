using ClaudeTray.Core.Ipc;
using ClaudeTray.Core.Presentation;

namespace ClaudeTray.Core.Tests.Presentation;

public sealed class HookStatusTextTests
{
    [Theory]
    [InlineData(HookInstallState.NotInstalled, HookHealth.Warning, "Install")]
    [InlineData(HookInstallState.NeedsRepair, HookHealth.Warning, "Repair")]
    [InlineData(HookInstallState.Installed, HookHealth.Connected, null)]
    public void Each_state_has_its_health_and_action(HookInstallState state, HookHealth health, string? action)
    {
        var text = HookStatusText.For(state, executableMissing: false);
        Assert.Equal(health, text.Health);
        Assert.Equal(action, text.Action);
        Assert.False(string.IsNullOrWhiteSpace(text.Title));
        Assert.False(string.IsNullOrWhiteSpace(text.Message));
    }

    [Theory]
    [InlineData(HookInstallState.NotInstalled)]
    [InlineData(HookInstallState.NeedsRepair)]
    [InlineData(HookInstallState.Installed)]
    public void A_missing_program_wins_and_offers_nothing_to_click(HookInstallState state)
    {
        var text = HookStatusText.For(state, executableMissing: true);
        Assert.Equal(HookHealth.Error, text.Health);
        Assert.Null(text.Action);
    }
}
