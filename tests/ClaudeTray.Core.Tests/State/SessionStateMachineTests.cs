using ClaudeTray.Core.Events;
using ClaudeTray.Core.State;
using static ClaudeTray.Core.State.SessionStatus;

namespace ClaudeTray.Core.Tests.State;

public class SessionStateMachineTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(8);

    private readonly Ev _ev = new();
    private readonly SessionState _s = new("s1", Ev.T0);

    private SessionStatus Apply(params HookEvent[] events)
    {
        foreach (var e in events)
        {
            SessionStateMachine.Apply(_s, e);
        }

        return _s.Status;
    }

    [Fact]
    public void New_session_is_ready_and_a_prompt_starts_thinking()
    {
        Assert.Equal(Ready, Apply(_ev.Start()));
        Assert.Equal(Thinking, Apply(_ev.Prompt()));
        Assert.Equal(_ev.Now, _s.TurnStartedAt);
    }

    [Fact]
    public void Parallel_tools_stay_running_until_all_finish()
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.Pre("WebSearch", "a"), _ev.Pre("WebSearch", "b"));

        Assert.Equal(RunningTool, Apply(_ev.Post("WebSearch", "a")));
        Assert.Equal(Thinking, Apply(_ev.Post("WebSearch", "b")));
    }

    [Theory]
    [InlineData("Bash", NeedsPermission)]
    [InlineData("AskUserQuestion", NeedsAnswer)]
    [InlineData("ExitPlanMode", PlanReady)]
    public void Permission_request_maps_by_tool(string tool, SessionStatus expected)
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.Pre(tool, "t"));

        Assert.Equal(expected, Apply(_ev.Permission(tool)));
        Assert.Equal(tool, _s.PendingToolName);
    }

    [Fact]
    public void Ask_user_question_needs_an_answer_as_soon_as_the_tool_starts()
    {
        Apply(_ev.Start(), _ev.Prompt());

        Assert.Equal(NeedsAnswer, Apply(_ev.Pre("AskUserQuestion", "q")));
    }

    [Fact]
    public void A_parallel_tool_finishing_does_not_answer_the_dialog()
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.Pre("Read", "r"), _ev.Pre("Bash", "b"), _ev.Permission("Bash"));

        Assert.Equal(NeedsPermission, Apply(_ev.Post("Read", "r")));
        Assert.Equal(Thinking, Apply(_ev.Post("Bash", "b")));
        Assert.Null(_s.PendingToolName);
    }

    [Fact]
    public void A_subagent_tool_can_need_and_resolve_a_permission()
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.Pre("Agent", "ag"), _ev.Post("Agent", "ag"), _ev.SubStart("a1"),
            _ev.Pre("Bash", "sb", agent: "a1"), _ev.Permission("Bash"));
        Assert.Equal(NeedsPermission, _s.Status);

        Assert.Equal(Thinking, Apply(_ev.Post("Bash", "sb", agent: "a1")));
    }

    [Fact]
    public void Subagent_tool_events_only_change_the_detail()
    {
        Apply(_ev.Start(), _ev.Prompt());

        Assert.Equal(Thinking, Apply(_ev.Pre("Glob", "g", agent: "a1")));
        Assert.StartsWith("Subagent", _s.Detail, StringComparison.Ordinal);
        Assert.Equal(Thinking, Apply(_ev.Post("Glob", "g", agent: "a1")));
    }

    [Fact]
    public void Notification_after_permission_request_only_marks_it_notified()
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.Pre("Bash", "b"), _ev.Permission("Bash"));
        var detail = _s.Detail;

        Assert.Equal(NeedsPermission, Apply(_ev.Notify(HookValues.NotificationType.PermissionPrompt, "Claude needs your permission")));
        Assert.True(_s.AttentionNotified);
        Assert.Equal(detail, _s.Detail);
    }

    [Fact]
    public void A_permission_never_reported_waiting_is_assumed_approved_after_the_delay()
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.Pre("Bash", "b"), _ev.Permission("Bash"));
        var since = _s.StatusSince;

        Assert.False(SessionStateMachine.AssumePermissionAnswered(_s, since.AddSeconds(7.9), Wait).Changed);
        Assert.Equal(new Transition(NeedsPermission, RunningTool), SessionStateMachine.AssumePermissionAnswered(_s, since.AddSeconds(8), Wait));
        Assert.Equal(_s.OpenTools["b"], _s.Detail);
        Assert.Null(_s.PendingToolName);

        Assert.Equal(Thinking, Apply(_ev.Post("Bash", "b")));
    }

    [Fact]
    public void A_permission_reported_waiting_is_never_assumed_approved()
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.Pre("Bash", "b"), _ev.Permission("Bash"),
            _ev.Notify(HookValues.NotificationType.PermissionPrompt));

        Assert.False(SessionStateMachine.AssumePermissionAnswered(_s, _ev.Now.AddHours(1), Wait).Changed);
        Assert.Equal(NeedsPermission, _s.Status);
    }

    [Theory]
    [InlineData("AskUserQuestion")]
    [InlineData("ExitPlanMode")]
    public void Questions_and_plans_are_never_assumed_answered(string tool)
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.Pre(tool, "t"), _ev.Permission(tool));
        var status = _s.Status;

        Assert.False(SessionStateMachine.AssumePermissionAnswered(_s, _ev.Now.AddHours(1), Wait).Changed);
        Assert.Equal(status, _s.Status);
    }

    [Fact]
    public void A_late_report_brings_the_assumed_approved_permission_back_as_it_was()
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.Pre("Bash", "b"), _ev.Permission("Bash"));
        var (since, detail) = (_s.StatusSince, _s.Detail);
        SessionStateMachine.AssumePermissionAnswered(_s, since.AddSeconds(8), Wait);

        Assert.Equal(NeedsPermission, Apply(_ev.Notify(HookValues.NotificationType.PermissionPrompt, "Claude needs your permission")));
        Assert.Equal(since, _s.StatusSince);
        Assert.Equal(detail, _s.Detail);
        Assert.Equal("Bash", _s.PendingToolName);
        Assert.True(_s.AttentionNotified);

        Assert.Equal(Thinking, Apply(_ev.Post("Bash", "b")));
    }

    [Fact]
    public void A_subagent_tool_assumed_approved_ends_when_it_finishes()
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.SubStart("a1"), _ev.Pre("Bash", "sb", agent: "a1"), _ev.Permission("Bash"));
        SessionStateMachine.AssumePermissionAnswered(_s, _ev.Now.AddSeconds(8), Wait);
        Assert.Equal(RunningTool, _s.Status);

        Assert.Equal(Thinking, Apply(_ev.Post("Bash", "sb", agent: "a1")));
    }

    [Fact]
    public void A_report_after_the_assumed_approved_tool_finished_is_treated_as_a_new_dialog()
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.Pre("Bash", "b"), _ev.Permission("Bash"));
        SessionStateMachine.AssumePermissionAnswered(_s, _ev.Now.AddSeconds(8), Wait);
        Apply(_ev.Post("Bash", "b"));

        Assert.Equal(NeedsPermission, Apply(_ev.Notify(HookValues.NotificationType.PermissionPrompt, "Claude needs your permission")));
        Assert.Equal("Claude needs your permission", _s.Detail);
    }

    [Fact]
    public void Permission_notification_without_a_request_still_needs_permission()
    {
        Apply(_ev.Start(), _ev.Prompt());

        Assert.Equal(NeedsPermission, Apply(_ev.Notify(HookValues.NotificationType.PermissionPrompt, "Claude needs your permission")));
        Assert.Equal("Claude needs your permission", _s.Detail);
        Assert.Equal(Thinking, Apply(_ev.Post("Bash", "x")));
    }

    [Fact]
    public void Elicitation_needs_an_answer_and_idle_prompt_changes_nothing()
    {
        Apply(_ev.Start(), _ev.Prompt());
        Assert.Equal(NeedsAnswer, Apply(_ev.Notify(HookValues.NotificationType.ElicitationDialog)));

        Apply(_ev.Stopped());
        Assert.Equal(Done, Apply(_ev.Notify(HookValues.NotificationType.IdlePrompt)));
    }

    [Fact]
    public void Stop_finishes_the_turn_and_records_its_duration()
    {
        Apply(_ev.Start(), _ev.Prompt());
        var started = _ev.Now;

        Assert.Equal(Done, Apply(_ev.Pre("Bash", "b"), _ev.Post("Bash", "b"), _ev.Stopped()));
        Assert.Equal(_ev.Now - started, _s.LastTurnDuration);
        Assert.Null(_s.TurnStartedAt);
    }

    [Fact]
    public void Stop_with_running_subagents_waits_for_them()
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.SubStart("a1"));

        Assert.Equal(WaitingOnSubagents, Apply(_ev.Stopped(Ev.RunningSubagent("a1"))));
        Assert.Equal(Thinking, Apply(_ev.Prompt(synthetic: true)));
        Assert.Equal(Thinking, Apply(_ev.SubStop("a1")));
        Assert.Equal(Done, Apply(_ev.Stopped()));
    }

    [Fact]
    public void Stale_background_task_list_after_subagent_stop_is_ignored()
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.SubStart("a1"), _ev.Stopped(Ev.RunningSubagent("a1")),
            _ev.Prompt(synthetic: true), _ev.SubStop("a1"));

        Assert.Equal(Done, Apply(_ev.Stopped(Ev.RunningSubagent("a1"))));
        Assert.Empty(_s.RunningSubagents);
    }

    [Fact]
    public void Subagent_stopping_without_a_hand_back_finishes_the_wait()
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.SubStart("a1"), _ev.Stopped(Ev.RunningSubagent("a1")));

        Assert.Equal(Done, Apply(_ev.SubStop("a1")));
    }

    [Fact]
    public void Unmatched_subagent_stop_from_internal_helpers_is_ignored()
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.Stopped());

        Assert.Equal(Done, Apply(_ev.SubStop("helper", type: "")));
        Assert.Empty(_s.RunningSubagents);
    }

    [Fact]
    public void Background_shells_are_counted_but_the_turn_is_done()
    {
        Apply(_ev.Start(), _ev.Prompt());

        Assert.Equal(Done, Apply(_ev.Stopped(Ev.RunningShell("sh1"))));
        Assert.Equal(1, _s.RunningShells);
    }

    [Theory]
    [InlineData(HookValues.Trigger.Manual, Idle)]
    [InlineData(HookValues.Trigger.Auto, Thinking)]
    public void Compaction(string trigger, SessionStatus after)
    {
        Apply(_ev.Start(), _ev.Prompt());

        Assert.Equal(Compacting, Apply(_ev.PreCompactEv(trigger)));
        Assert.Equal(Compacting, Apply(_ev.Start(HookValues.Source.Compact)));
        Assert.Equal(after, Apply(_ev.PostCompactEv(trigger)));
    }

    [Fact]
    public void Stop_failure_is_an_error_until_the_next_prompt()
    {
        Apply(_ev.Start(), _ev.Prompt());

        Assert.Equal(Error, Apply(_ev.Failure("rate_limit")));
        Assert.Equal("rate_limit", _s.Detail);
        Assert.Equal(Thinking, Apply(_ev.Prompt()));
    }

    [Fact]
    public void Ended_session_ignores_events_until_resumed()
    {
        Apply(_ev.Start(), _ev.End("prompt_input_exit"));

        Assert.Equal(Ended, Apply(_ev.Prompt()));
        Assert.Equal("prompt_input_exit", _s.EndReason);
        Assert.Equal(Idle, Apply(_ev.Start(HookValues.Source.Resume)));
        Assert.Null(_s.EndReason);
    }

    [Fact]
    public void Status_since_changes_only_with_the_status()
    {
        Apply(_ev.Start(), _ev.Prompt(), _ev.Pre("Bash", "a"));
        var since = _s.StatusSince;

        Apply(_ev.Pre("Bash", "b"));

        Assert.Equal(since, _s.StatusSince);
    }

    [Fact]
    public void Context_fields_follow_the_latest_event()
    {
        Apply(_ev.Make(HookEventNames.UserPromptSubmit, e => e with { PermissionMode = "plan", Cwd = @"C:\repo\other\", ClaudePid = 5 }));

        Assert.Equal("plan", _s.PermissionMode);
        Assert.Equal("other", _s.DisplayName);
        Assert.Equal(5, _s.ClaudePid);
    }

    [Fact]
    public void Name_follows_the_launch_directory_not_the_current_one()
    {
        Apply(_ev.Start());
        Apply(_ev.Make(HookEventNames.CwdChanged, e => e with { Cwd = @"C:\repo\app\src\deep" }));
        Apply(_ev.Pre("Edit", "a") with { Cwd = @"C:\repo\app\src\deep" });

        Assert.Equal(@"C:\repo\app\src\deep", _s.Cwd);
        Assert.Equal(@"C:\repo\app", _s.LaunchCwd);
        Assert.Equal("app", _s.DisplayName);
    }

    [Fact]
    public void Resuming_in_another_folder_renames_the_session()
    {
        Apply(_ev.Start());
        Apply(_ev.Start(HookValues.Source.Resume) with { Cwd = @"C:\repo\other" });

        Assert.Equal("other", _s.DisplayName);
    }

    [Fact]
    public void Clear_keeps_the_launch_directory()
    {
        Apply(_ev.Start());
        Apply(_ev.Start(HookValues.Source.Clear) with { Cwd = @"C:\repo\app\sub" });

        Assert.Equal("app", _s.DisplayName);
    }

    public class ExternalSignals
    {
        private readonly Ev _ev = new();
        private readonly SessionState _s = new("s1", Ev.T0);

        [Theory]
        [InlineData(Thinking)]
        [InlineData(RunningTool)]
        [InlineData(NeedsPermission)]
        [InlineData(WaitingOnSubagents)]
        public void Interrupt_from_working_or_waiting_goes_idle(SessionStatus status)
        {
            _s.Status = status;
            _s.TurnStartedAt = Ev.T0;

            Assert.Equal(new Transition(status, Idle), SessionStateMachine.ApplyInterrupt(_s, Ev.T0));
            Assert.Null(_s.TurnStartedAt);
        }

        [Theory]
        [InlineData(Done)]
        [InlineData(Idle)]
        [InlineData(Ended)]
        public void Interrupt_elsewhere_changes_nothing(SessionStatus status)
        {
            _s.Status = status;

            Assert.False(SessionStateMachine.ApplyInterrupt(_s, Ev.T0).Changed);
        }

        [Fact]
        public void Seeing_a_done_session_makes_it_idle()
        {
            _s.Status = Done;

            Assert.Equal(new Transition(Done, Idle), SessionStateMachine.MarkSeen(_s, Ev.T0));
            Assert.False(SessionStateMachine.MarkSeen(_s, Ev.T0).Changed);
        }

        [Fact]
        public void Seeing_a_waiting_session_changes_nothing()
        {
            _s.Status = NeedsPermission;

            Assert.False(SessionStateMachine.MarkSeen(_s, Ev.T0).Changed);
        }

        [Fact]
        public void Process_exit_makes_the_session_unresponsive_unless_ended()
        {
            SessionStateMachine.Apply(_s, _ev.Prompt());

            Assert.Equal(new Transition(Thinking, Unresponsive), SessionStateMachine.MarkProcessExited(_s, Ev.T0));

            _s.Status = Ended;
            Assert.False(SessionStateMachine.MarkProcessExited(_s, Ev.T0).Changed);
        }
    }
}
