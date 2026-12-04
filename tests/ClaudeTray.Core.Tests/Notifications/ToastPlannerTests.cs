using ClaudeTray.Core.Events;
using ClaudeTray.Core.Notifications;
using ClaudeTray.Core.Settings;
using ClaudeTray.Core.State;
using ClaudeTray.Core.Tests.State;

namespace ClaudeTray.Core.Tests.Notifications;

public sealed class ToastPlannerTests
{
    private readonly Ev _ev = new();
    private readonly SessionTracker _tracker = new();
    private readonly ToastPlanner _planner = new();
    private readonly List<string> _withdrawn = [];
    private AppSettings _settings = new();
    private Func<SessionState, bool> _suppress = _ => false;

    [Fact]
    public void A_permission_is_notified_only_after_the_delay()
    {
        Feed(_ev.Start(), _ev.Prompt(), _ev.Pre("Bash", "t1"), _ev.Permission("Bash"));
        var since = Session.StatusSince;

        Assert.True(_planner.HasPending);
        Assert.Empty(DueAt(since.AddSeconds(4.9)));

        var toast = Assert.Single(DueAt(since.AddSeconds(5)));
        Assert.Equal(new ToastRequest("s1", ToastKind.NeedsPermission, Silent: false), toast);
        Assert.False(_planner.HasPending);
    }

    [Fact]
    public void A_permission_answered_within_the_delay_is_never_notified()
    {
        Feed(_ev.Start(), _ev.Prompt(), _ev.Pre("Bash", "t1"), _ev.Permission("Bash"), _ev.Post("Bash", "t1"));

        Assert.Empty(DueAt(_ev.Now.AddMinutes(1)));
    }

    [Fact]
    public void A_permission_left_and_entered_again_waits_the_full_delay_again()
    {
        Feed(_ev.Start(), _ev.Prompt(), _ev.Pre("Bash", "t1"), _ev.Permission("Bash"), _ev.Post("Bash", "t1"));
        Feed(_ev.Pre("Bash", "t2"), _ev.Permission("Bash"));
        var since = Session.StatusSince;

        Assert.Empty(DueAt(since.AddSeconds(4)));
        Assert.Single(DueAt(since.AddSeconds(5)));
    }

    [Theory]
    [InlineData(HookValues.Tools.AskUserQuestion, ToastKind.NeedsAnswer)]
    [InlineData(HookValues.Tools.ExitPlanMode, ToastKind.PlanReady)]
    public void Questions_and_plans_have_their_own_kind(string tool, ToastKind kind)
    {
        Feed(_ev.Start(), _ev.Prompt(), _ev.Permission(tool));

        Assert.Equal(kind, Assert.Single(DueAt(_ev.Now.AddSeconds(10))).Kind);
    }

    [Fact]
    public void An_error_is_notified_at_once()
    {
        Feed(_ev.Start(), _ev.Prompt(), _ev.Failure("rate limited"));

        Assert.Equal(ToastKind.Error, Assert.Single(DueAt(Session.StatusSince)).Kind);
    }

    [Fact]
    public void A_short_turn_is_not_notified_when_done()
    {
        Feed(_ev.Start(), _ev.Prompt(), _ev.Stopped());

        Assert.Equal(SessionStatus.Done, Session.Status);
        Assert.False(_planner.HasPending);
    }

    [Fact]
    public void A_long_turn_is_notified_when_done()
    {
        _settings = new AppSettings { DoneNotificationMinSeconds = 3 };
        Feed(_ev.Start(), _ev.Prompt(), _ev.Pre("Bash", "t1"), _ev.Post("Bash", "t1"), _ev.Stopped());

        Assert.Equal(ToastKind.Done, Assert.Single(DueAt(Session.StatusSince)).Kind);
    }

    [Fact]
    public void Disabled_kinds_are_not_notified()
    {
        _settings = new AppSettings { NotifyNeedsYou = false, NotifyErrors = false };
        Feed(_ev.Start(), _ev.Prompt(), _ev.Permission("Bash"));
        Assert.Empty(DueAt(_ev.Now.AddMinutes(1)));

        Feed(_ev.Prompt(), _ev.Failure("boom"));
        Assert.Empty(DueAt(_ev.Now.AddMinutes(1)));
    }

    [Fact]
    public void Nothing_is_notified_during_do_not_disturb_nor_queued_for_later()
    {
        Feed(_ev.Start(), _ev.Prompt(), _ev.Permission("Bash"));
        var due = Session.StatusSince.AddSeconds(5);
        _settings = new AppSettings { DoNotDisturbUntil = due.AddMinutes(30) };

        Assert.Empty(DueAt(due));
        Assert.False(_planner.HasPending);
        _settings = new AppSettings();
        Assert.Empty(DueAt(due.AddHours(1)));
    }

    [Fact]
    public void The_callers_suppression_applies_when_due()
    {
        _suppress = _ => true; // e.g. the terminal is in front
        Feed(_ev.Start(), _ev.Prompt(), _ev.Failure("boom"));

        Assert.Empty(DueAt(_ev.Now));
    }

    [Fact]
    public void A_shown_notification_is_withdrawn_when_the_user_acts()
    {
        Feed(_ev.Start(), _ev.Prompt(), _ev.Pre("Bash", "t1"), _ev.Permission("Bash"));
        Assert.Single(DueAt(_ev.Now.AddSeconds(10)));

        Feed(_ev.Post("Bash", "t1"));

        Assert.Equal(["s1"], _withdrawn);
    }

    [Fact]
    public void A_done_notification_is_withdrawn_when_the_session_is_seen()
    {
        _settings = new AppSettings { DoneNotificationMinSeconds = 0 };
        Feed(_ev.Start(), _ev.Prompt(), _ev.Stopped());
        Assert.Single(DueAt(_ev.Now));

        Observe(_tracker.MarkSeen("s1", _ev.Now)!);

        Assert.Equal(["s1"], _withdrawn);
    }

    [Fact]
    public void A_removed_session_withdraws_its_notification_and_drops_pending_ones()
    {
        Feed(_ev.Start(), _ev.Prompt(), _ev.Failure("boom"));
        Assert.Single(DueAt(_ev.Now));
        Feed(_ev.Prompt(), _ev.Permission("Bash"));

        Feed(_ev.End(HookValues.EndReason.Clear));

        Assert.Contains("s1", _withdrawn);
        Assert.False(_planner.HasPending);
    }

    [Fact]
    public void A_second_notification_within_the_cooldown_is_silent()
    {
        Feed(_ev.Start(), _ev.Prompt(), _ev.Pre("Bash", "t1"), _ev.Permission("Bash"));
        var first = Session.StatusSince.AddSeconds(5);
        Assert.False(Assert.Single(DueAt(first)).Silent);

        Feed(_ev.Post("Bash", "t1"), _ev.Pre("Bash", "t2"), _ev.Permission("Bash"));
        Assert.True(Assert.Single(DueAt(first.AddSeconds(10))).Silent);

        Feed(_ev.Post("Bash", "t2"), _ev.Pre("Bash", "t3"), _ev.Permission("Bash"));
        Assert.False(Assert.Single(DueAt(first.AddSeconds(30))).Silent);
    }

    [Fact]
    public void Sessions_are_planned_independently()
    {
        var other = new Ev("s2");
        Feed(_ev.Start(), _ev.Prompt(), _ev.Permission("Bash"));
        // Another claude.exe: a SessionStart from the same PID would replace s1 (as /clear does).
        Feed(other.Make(HookEventNames.SessionStart, e => e with { Source = HookValues.Source.Startup, ClaudePid = 200 }), other.Prompt(), other.Failure("boom"));

        var due = DueAt(_ev.Now.AddSeconds(10));

        Assert.Equal(["s1", "s2"], due.Select(t => t.SessionId).Order());
    }

    private SessionState Session => _tracker.Find("s1")!;

    private void Feed(params HookEvent[] events)
    {
        foreach (var e in events)
        {
            foreach (var update in _tracker.Apply(e))
            {
                Observe(update);
            }
        }
    }

    private void Observe(SessionUpdate update)
    {
        if (_planner.Observe(update, _settings))
        {
            _withdrawn.Add(update.Session.SessionId);
        }
    }

    private IReadOnlyList<ToastRequest> DueAt(DateTimeOffset now) => _planner.Due(now, _settings, _tracker.Find, _suppress);
}
