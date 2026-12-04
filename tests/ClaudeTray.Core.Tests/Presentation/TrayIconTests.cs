using ClaudeTray.Core.Presentation;
using ClaudeTray.Core.State;

namespace ClaudeTray.Core.Tests.Presentation;

public class TrayIconTests
{
    [Theory]
    [InlineData(null, TrayLook.NoSessions)]
    [InlineData(SessionStatus.Ready, TrayLook.Idle)]
    [InlineData(SessionStatus.Compacting, TrayLook.Working)]
    [InlineData(SessionStatus.PlanReady, TrayLook.NeedsYou)]
    [InlineData(SessionStatus.Done, TrayLook.Done)]
    [InlineData(SessionStatus.Error, TrayLook.Error)]
    [InlineData(SessionStatus.Unresponsive, TrayLook.Unresponsive)]
    public void Each_aggregate_state_has_a_look(SessionStatus? top, TrayLook look) =>
        Assert.Equal(look, TrayLooks.For(top));

    [Fact]
    public void Every_look_has_its_own_name() =>
        Assert.Equal(Enum.GetValues<TrayLook>().Length, Enum.GetValues<TrayLook>().Select(l => l.Label()).Distinct().Count());

    [Fact]
    public void Only_working_and_needs_you_are_animated() =>
        Assert.Equal([TrayLook.Working, TrayLook.NeedsYou], Enum.GetValues<TrayLook>().Where(l => l.IsAnimated()));

    [Fact]
    public void A_cycle_glances_both_ways_and_pulses_once()
    {
        Assert.Equal(0f, TrayAnimation.Glance(0), 3);
        Assert.Equal(1f, TrayAnimation.Glance(TrayAnimation.FrameCount / 4), 3);
        Assert.Equal(-1f, TrayAnimation.Glance(TrayAnimation.FrameCount * 3 / 4), 3);
        Assert.Equal(0f, TrayAnimation.Glance(TrayAnimation.FrameCount), 3);
        Assert.Equal(0f, TrayAnimation.Pulse(0), 3);
        Assert.Equal(1f, TrayAnimation.Pulse(TrayAnimation.FrameCount / 2), 3);
        Assert.Equal(TrayAnimation.Pulse(1), TrayAnimation.Pulse(TrayAnimation.FrameCount - 1), 3);
    }
}
