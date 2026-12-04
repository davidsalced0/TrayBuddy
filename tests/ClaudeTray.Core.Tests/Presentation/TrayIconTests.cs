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
    public void The_typing_dots_jump_one_after_another()
    {
        Assert.All([0, 1, 2], dot => Assert.Equal(0f, TrayAnimation.DotLift(0, dot), 3));
        Assert.Equal(1f, TrayAnimation.DotLift(2, 0), 3);
        Assert.True(TrayAnimation.DotLift(2, 1) < TrayAnimation.DotLift(2, 0));
        Assert.True(TrayAnimation.DotLift(2, 2) < TrayAnimation.DotLift(2, 1));
        Assert.Equal(TrayAnimation.DotLift(3, 1), TrayAnimation.DotLift(3 + TrayAnimation.BeatFrames, 1), 3);
    }

    [Fact]
    public void Looking_around_goes_to_both_sides_stops_there_and_comes_back()
    {
        var cycle = Enumerable.Range(0, TrayAnimation.FrameCount).Select(TrayAnimation.LookAround).ToList();

        Assert.Equal(0f, cycle[0]);
        Assert.True(cycle.Count(x => x == -1) > 1);
        Assert.True(cycle.Count(x => x == 1) > 1);
        Assert.True(cycle.IndexOf(-1) < cycle.IndexOf(1));
        Assert.Equal(0f, cycle[^1]);
        Assert.Equal(cycle[0], TrayAnimation.LookAround(TrayAnimation.FrameCount));
    }

    [Fact]
    public void A_beat_turns_the_spinner_once_pulses_once_and_fits_the_cycle()
    {
        Assert.Equal(0, TrayAnimation.FrameCount % TrayAnimation.BeatFrames);
        Assert.Equal(0f, TrayAnimation.SpinnerDegrees(0));
        Assert.Equal(180f, TrayAnimation.SpinnerDegrees(TrayAnimation.BeatFrames / 2));
        Assert.Equal(0f, TrayAnimation.SpinnerDegrees(TrayAnimation.BeatFrames));
        Assert.Equal(0f, TrayAnimation.Pulse(0), 3);
        Assert.Equal(1f, TrayAnimation.Pulse(TrayAnimation.BeatFrames / 2), 3);
        Assert.Equal(TrayAnimation.Pulse(1), TrayAnimation.Pulse(TrayAnimation.BeatFrames - 1), 3);
    }
}
