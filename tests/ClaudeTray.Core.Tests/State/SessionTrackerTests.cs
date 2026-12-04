using ClaudeTray.Core.Events;
using ClaudeTray.Core.State;
using static ClaudeTray.Core.State.SessionStatus;

namespace ClaudeTray.Core.Tests.State;

public class SessionTrackerTests
{
    private readonly SessionTracker _tracker = new();

    [Fact]
    public void Only_permissions_waiting_long_enough_are_assumed_answered()
    {
        var a = new Ev("a");
        var b = new Ev("b");
        _tracker.Apply(a.Start());
        _tracker.Apply(b.Make(HookEventNames.SessionStart, e => e with { Source = HookValues.Source.Startup, ClaudePid = 200 }));
        foreach (var e in new[] { a.Prompt(), a.Pre("Bash", "x"), a.Permission("Bash") })
        {
            _tracker.Apply(e);
        }

        var at = _tracker.Find("a")!.StatusSince + _tracker.PermissionAnsweredAfter;
        foreach (var e in new[] { b.Prompt(), b.Pre("Bash", "y"), b.Permission("Bash") })
        {
            _tracker.Apply(e with { ClaudePid = 200, Timestamp = at.AddSeconds(-1) });
        }

        var update = Assert.Single(_tracker.AssumePermissionsAnswered(at));

        Assert.Equal("a", update.Session.SessionId);
        Assert.Equal(RunningTool, update.Transition.To);
        Assert.Equal(NeedsPermission, _tracker.Find("b")!.Status);
    }

    [Fact]
    public void With_no_retention_an_ended_session_is_removed_at_once()
    {
        _tracker.EndedRetention = TimeSpan.Zero;
        var a = new Ev("a");
        _tracker.Apply(a.Start());

        var updates = _tracker.Apply(a.End("prompt_input_exit"));

        Assert.True(Assert.Single(updates).Removed);
        Assert.Equal(0, _tracker.Count);
    }

    [Fact]
    public void Clear_replaces_the_session_without_an_ended_row()
    {
        var a = new Ev("old");
        _tracker.Apply(a.Start());
        _tracker.Apply(a.Prompt());

        var endUpdates = _tracker.Apply(a.End(HookValues.EndReason.Clear));
        _tracker.Apply(new Ev("new").Start(HookValues.Source.Clear));

        Assert.True(Assert.Single(endUpdates).Removed);
        Assert.Equal(["new"], _tracker.Sessions.Select(s => s.SessionId));
    }

    [Fact]
    public void New_session_in_the_same_process_replaces_one_that_never_ended()
    {
        _tracker.Apply(new Ev("old").Start());

        var updates = _tracker.Apply(new Ev("new").Start(HookValues.Source.Clear));

        Assert.Contains(updates, u => u.Session.SessionId == "old" && u.Removed);
        Assert.Equal(1, _tracker.Count);
    }

    [Fact]
    public void Sessions_in_different_processes_coexist()
    {
        _tracker.Apply(new Ev("a").Start());
        _tracker.Apply(new Ev("b").Start() with { ClaudePid = 200 });

        Assert.Equal(2, _tracker.Count);
    }

    [Fact]
    public void Reused_pid_with_a_different_start_time_is_another_process()
    {
        var t1 = Ev.T0;
        _tracker.Apply(new Ev("a").Start() with { ClaudeStart = t1 });

        _tracker.Apply(new Ev("b").Start() with { ClaudeStart = t1.AddHours(1) });
        var exited = _tracker.ReportProcessExited(100, t1, Ev.T0.AddMinutes(1));

        Assert.Equal(2, _tracker.Count);
        Assert.Equal("a", Assert.Single(exited).Session.SessionId);
    }

    [Fact]
    public void Ended_and_unresponsive_sessions_are_pruned_after_their_retention()
    {
        var ended = new Ev("ended");
        _tracker.Apply(ended.Start());
        _tracker.Apply(ended.End("prompt_input_exit"));
        _tracker.Apply(new Ev("crashed").Start() with { ClaudePid = 300 });
        _tracker.ReportProcessExited(300, null, Ev.T0);
        var endedAt = _tracker.Find("ended")!.StatusSince;

        Assert.Empty(_tracker.Prune(endedAt + TimeSpan.FromSeconds(29)));
        Assert.Equal("ended", Assert.Single(_tracker.Prune(endedAt + TimeSpan.FromSeconds(30))).Session.SessionId);
        Assert.Equal("crashed", Assert.Single(_tracker.Prune(Ev.T0 + TimeSpan.FromMinutes(2))).Session.SessionId);
        Assert.Equal(0, _tracker.Count);
    }

    [Fact]
    public void Mark_all_seen_only_reports_sessions_that_changed()
    {
        var a = new Ev("a");
        _tracker.Apply(a.Start());
        _tracker.Apply(a.Prompt());
        _tracker.Apply(a.Stopped());
        var b = new Ev("b");
        _tracker.Apply(b.Start() with { ClaudePid = 200 });

        var updates = _tracker.MarkAllSeen(Ev.T0.AddMinutes(1));

        Assert.Equal("a", Assert.Single(updates).Session.SessionId);
        Assert.Equal(Idle, _tracker.Find("a")!.Status);
    }

    [Fact]
    public void Bringing_a_terminal_window_up_marks_only_its_finished_sessions_seen()
    {
        Ev[] sessions = [new("a"), new("b"), new("c")];
        int[] pids = [100, 200, 300];
        for (var i = 0; i < sessions.Length; i++)
        {
            _tracker.Apply(sessions[i].Start() with { ClaudePid = pids[i] });
            _tracker.Apply(sessions[i].Prompt() with { ClaudePid = pids[i] });
        }

        _tracker.Apply(sessions[0].Stopped() with { ClaudePid = 100 }); // a: Done, window 1
        _tracker.Apply(sessions[2].Stopped() with { ClaudePid = 300 }); // c: Done, window 2
        _tracker.SetTerminalWindow(100, null, 1);
        _tracker.SetTerminalWindow(200, null, 1); // b: still working, window 1
        _tracker.SetTerminalWindow(300, null, 2);

        var updates = _tracker.MarkSeenInWindow(1, Ev.T0.AddMinutes(1));

        Assert.Equal("a", Assert.Single(updates).Session.SessionId);
        Assert.Equal(Idle, _tracker.Find("a")!.Status);
        Assert.Equal(Thinking, _tracker.Find("b")!.Status);
        Assert.Equal(Done, _tracker.Find("c")!.Status);
    }

    [Fact]
    public void Interrupt_for_an_unknown_session_returns_null()
    {
        Assert.Null(_tracker.ReportInterrupt("nope", Ev.T0));
        Assert.Null(_tracker.MarkSeen("nope", Ev.T0));
    }

    [Fact]
    public void Sessions_are_ordered_by_urgency()
    {
        var idle = new Ev("idle");
        _tracker.Apply(idle.Start());
        var asking = new Ev("asking");
        _tracker.Apply(asking.Start() with { ClaudePid = 200 });
        _tracker.Apply(asking.Prompt());
        _tracker.Apply(asking.Permission("Bash"));
        var working = new Ev("working");
        _tracker.Apply(working.Start() with { ClaudePid = 300 });
        _tracker.Apply(working.Prompt());

        Assert.Equal(["asking", "working", "idle"], _tracker.Sessions.Select(s => s.SessionId));
    }

    [Fact]
    public void Replaying_all_fixtures_leaves_no_live_sessions()
    {
        foreach (var e in Fixtures.AllHookFixtures.SelectMany(Fixtures.HookEvents).OrderBy(e => e.Timestamp))
        {
            _tracker.Apply(e);
        }

        Assert.Null(_tracker.Aggregate().Top);
    }
}

public class AggregateStatusTests
{
    private static SessionState S(SessionStatus status) => new("x" + Guid.NewGuid(), Ev.T0) { Status = status };

    [Fact]
    public void No_sessions()
    {
        var a = AggregateStatus.From([]);

        Assert.Null(a.Top);
        Assert.Equal("Claude: no sessions", a.Summary);
    }

    [Fact]
    public void Ended_sessions_do_not_count()
    {
        var a = AggregateStatus.From([S(Ended)]);

        Assert.Null(a.Top);
        Assert.Equal(0, a.Live);
    }

    [Theory]
    [InlineData(new[] { Idle, Thinking }, Thinking)]
    [InlineData(new[] { Thinking, Done }, Done)]
    [InlineData(new[] { Done, PlanReady }, PlanReady)]
    [InlineData(new[] { NeedsAnswer, Error }, Error)]
    [InlineData(new[] { Unresponsive, Idle }, Unresponsive)]
    [InlineData(new[] { Unresponsive, Compacting }, Compacting)]
    public void Top_is_the_most_urgent(SessionStatus[] statuses, SessionStatus expected) =>
        Assert.Equal(expected, AggregateStatus.From(statuses.Select(S)).Top);

    [Fact]
    public void Summary_counts_in_urgency_order()
    {
        var a = AggregateStatus.From([S(NeedsPermission), S(Thinking), S(RunningTool), S(Done), S(Ready), S(Error)]);

        Assert.Equal("Claude: 1 error · 1 needs you · 1 done · 2 working · 1 idle", a.Summary);
    }

    [Fact]
    public void Summary_plurals()
    {
        Assert.Equal("Claude: 2 need you", AggregateStatus.From([S(NeedsAnswer), S(PlanReady)]).Summary);
    }
}
