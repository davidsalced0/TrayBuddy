using ClaudeTray.Core.Events;
using ClaudeTray.Core.State;
using static ClaudeTray.Core.State.SessionStatus;

namespace ClaudeTray.Core.Tests.State;

/// <summary>
/// Replays the real Phase 0 recordings and checks every status change. The expected sequences
/// were reviewed by hand against the recorded scenarios (docs/phase0-spike.md).
/// </summary>
public class FixtureReplayTests
{
    [Fact]
    public void Interactive_mixed_session()
    {
        SessionStatus[] expected =
        [
            Thinking, Done,                                              // What is 2+2?
            Thinking, RunningTool, NeedsPermission, Thinking, Done,      // test.txt, allowed
            Thinking, RunningTool, NeedsPermission,                      // test2.txt, denied (no hook: stays until next prompt)
            Thinking, RunningTool, NeedsPermission, Thinking, Done,      // test3.txt, allowed after 222 s
            Thinking, NeedsAnswer, Thinking, Done,                       // AskUserQuestion
            Thinking, Done,                                              // Start-Sleep blocked by validation
            Thinking, RunningTool, Thinking, Done,                       // background Start-Sleep
            Thinking, Done,                                              // "is it done yet?"
            Thinking, NeedsAnswer, Thinking, RunningTool, Thinking,      // essay: question, skill
            RunningTool, NeedsPermission, Thinking,                      // docs batch, asked
            RunningTool, NeedsPermission, Thinking,                      // docs guide, answered fast; then Esc (no hook)
            Done,                                                        // "Don't finish it."
            Thinking, RunningTool, Thinking, WaitingOnSubagents,         // subagent launched, main turn stops
            Thinking, Done,                                              // hand-back turn
            Compacting, Idle,                                            // /compact
            Ended,                                                       // /clear
        ];

        Assert.Equal(expected, Replay(Fixtures.InteractiveMixed));
    }

    [Fact]
    public void Plan_mode_with_parallel_web_searches()
    {
        SessionStatus[] expected =
        [
            Thinking, NeedsAnswer, Thinking,
            RunningTool, Thinking,                  // Write plan file
            RunningTool, Thinking,                  // ToolSearch
            RunningTool, PlanReady, Thinking,       // ExitPlanMode approved
            RunningTool, Thinking,                  // ToolSearch
            RunningTool, Thinking,                  // 6 parallel WebSearch calls: one RunningTool span
            RunningTool, Thinking,                  // 3 parallel WebSearch calls
            Ended,
        ];

        Assert.Equal(expected, Replay(Fixtures.PlanModeWebSearch));
    }

    [Fact]
    public void Simple_turn_then_idle_notification() =>
        Assert.Equal([Thinking, Done, Ended], Replay(Fixtures.SimpleTurnIdle));

    [Fact]
    public void Clear_then_resume_three_times() =>
        Assert.Equal([Ended, Idle, Ended, Idle, Ended, Idle, Ended], Replay(Fixtures.ClearResumeExit));

    [Fact]
    public void Resume_rebinds_to_the_new_claude_process()
    {
        var events = Fixtures.HookEvents(Fixtures.ClearResumeExit);
        var s = new SessionState(events[0].SessionId, events[0].Timestamp);
        var pids = new List<int?>();
        foreach (var e in events.Where(e => e.Name == HookEventNames.SessionStart))
        {
            SessionStateMachine.Apply(s, e);
            pids.Add(s.ClaudePid);
        }

        Assert.Equal(4, pids.Distinct().Count());
    }

    [Fact]
    public void Denied_permission_becomes_idle_with_the_transcript_interrupt()
    {
        var events = Fixtures.HookEvents(Fixtures.InteractiveMixed);
        var s = new SessionState(events[0].SessionId, events[0].Timestamp);
        var deniedPrompt = events.FindIndex(e => e.Name == HookEventNames.PreToolUse && e.ToolSummary == "test2.txt");
        var nextPrompt = events.FindIndex(deniedPrompt, e => e.Name == HookEventNames.UserPromptSubmit);

        foreach (var e in events.Take(nextPrompt))
        {
            SessionStateMachine.Apply(s, e);
        }

        Assert.Equal(NeedsPermission, s.Status);
        Assert.Equal(new Transition(NeedsPermission, Idle), SessionStateMachine.ApplyInterrupt(s, events[nextPrompt].Timestamp));
    }

    private static List<SessionStatus> Replay(string fixture)
    {
        var events = Fixtures.HookEvents(fixture);
        var s = new SessionState(events[0].SessionId, events[0].Timestamp);
        var changes = new List<SessionStatus>();
        foreach (var e in events)
        {
            var t = SessionStateMachine.Apply(s, e);
            if (t.Changed)
            {
                changes.Add(t.To);
            }
        }

        return changes;
    }
}
