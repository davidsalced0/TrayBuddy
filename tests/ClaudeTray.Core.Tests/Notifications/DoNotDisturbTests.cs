using ClaudeTray.Core.Notifications;
using ClaudeTray.Core.Settings;
using ClaudeTray.Core.State;
using ClaudeTray.Core.Tests.State;

namespace ClaudeTray.Core.Tests.Notifications;

public sealed class DoNotDisturbTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 14, 10, 0, TimeSpan.Zero);

    [Fact]
    public void Choices_end_at_the_expected_time()
    {
        Assert.Null(DoNotDisturb.Until(DoNotDisturbChoice.Off, Now, Utc));
        Assert.Equal(Now.AddMinutes(30), DoNotDisturb.Until(DoNotDisturbChoice.ThirtyMinutes, Now, Utc));
        Assert.Equal(Now.AddHours(1), DoNotDisturb.Until(DoNotDisturbChoice.OneHour, Now, Utc));
        Assert.Equal(new DateTimeOffset(2026, 12, 4, 8, 0, 0, TimeSpan.Zero), DoNotDisturb.Until(DoNotDisturbChoice.UntilTomorrow, Now, Utc));
    }

    [Fact]
    public void Until_tomorrow_is_always_the_next_day_even_after_midnight()
    {
        var earlyMorning = new DateTimeOffset(2026, 12, 3, 1, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateTimeOffset(2026, 12, 4, 8, 0, 0, TimeSpan.Zero), DoNotDisturb.Until(DoNotDisturbChoice.UntilTomorrow, earlyMorning, Utc));
    }

    [Fact]
    public void It_is_active_only_before_its_end()
    {
        var settings = new AppSettings { DoNotDisturbUntil = Now.AddMinutes(5) };

        Assert.True(DoNotDisturb.IsActive(settings, Now));
        Assert.False(DoNotDisturb.IsActive(settings, Now.AddMinutes(5)));
        Assert.False(DoNotDisturb.IsActive(new AppSettings(), Now));
    }

    [Fact]
    public void Describe_names_the_end_time()
    {
        Assert.Null(DoNotDisturb.Describe(new AppSettings(), Now, Utc));
        Assert.Equal("Notifications paused until 14:40", DoNotDisturb.Describe(new AppSettings { DoNotDisturbUntil = Now.AddMinutes(30) }, Now, Utc));
        Assert.Equal("Notifications paused until tomorrow 08:00", DoNotDisturb.Describe(new AppSettings { DoNotDisturbUntil = DoNotDisturb.Until(DoNotDisturbChoice.UntilTomorrow, Now, Utc) }, Now, Utc));
    }
}

public sealed class ToastTextTests
{
    [Fact]
    public void Texts_name_the_session_and_what_it_needs()
    {
        var ev = new Ev();
        var s = new SessionState("s1", Ev.T0);
        SessionStateMachine.Apply(s, ev.Start());
        SessionStateMachine.Apply(s, ev.Prompt());
        SessionStateMachine.Apply(s, ev.Permission("Bash"));

        Assert.Equal(("api needs your permission", "Bash: sum"), ToastText.For(ToastKind.NeedsPermission, "api", s));
        Assert.Equal("api has a plan ready", ToastText.For(ToastKind.PlanReady, "api", s).Title);

        SessionStateMachine.Apply(s, ev.Stopped());
        Assert.Equal(("api is done", "Finished in 2s"), ToastText.For(ToastKind.Done, "api", s));
    }
}
