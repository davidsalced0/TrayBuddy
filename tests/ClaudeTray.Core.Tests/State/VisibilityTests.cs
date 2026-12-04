using ClaudeTray.Core.Events;
using ClaudeTray.Core.State;

namespace ClaudeTray.Core.Tests.State;

public class VisibilityTests
{
    private readonly SessionTracker _tracker = new();

    private SessionState StartWorking(string id, int pid)
    {
        var ev = new Ev(id);
        _tracker.Apply(ev.Start() with { ClaudePid = pid });
        _tracker.Apply(ev.Prompt() with { ClaudePid = pid });
        return _tracker.Find(id)!;
    }

    [Fact]
    public void Sessions_are_hidden_until_a_terminal_window_is_found()
    {
        var s = StartWorking("a", 100);

        Assert.Equal(TerminalBinding.Unknown, s.Terminal);
        Assert.Empty(_tracker.VisibleSessions);
        Assert.Null(_tracker.Aggregate().Top);
        Assert.Same(s, Assert.Single(_tracker.PendingTerminalLookups));

        _tracker.SetTerminalWindow(100, null, 0x60194);

        Assert.Equal(0x60194, s.TerminalWindow);
        Assert.Same(s, Assert.Single(_tracker.VisibleSessions));
        Assert.Equal(SessionStatus.Thinking, _tracker.Aggregate().Top);
        Assert.Empty(_tracker.PendingTerminalLookups);
    }

    [Fact]
    public void Headless_sessions_stay_hidden_unless_show_all_is_on()
    {
        StartWorking("headless", 100);
        _tracker.SetTerminalWindow(100, null, null);

        Assert.Empty(_tracker.VisibleSessions);
        Assert.Equal(0, _tracker.Aggregate().Live);

        _tracker.ShowAllSessions = true;

        Assert.Single(_tracker.VisibleSessions);
        Assert.Equal(1, _tracker.Aggregate().Working);
    }

    [Fact]
    public void Lookup_result_applies_only_to_the_matching_process()
    {
        var a = StartWorking("a", 100);
        var b = StartWorking("b", 200);

        Assert.Single(_tracker.SetTerminalWindow(200, null, 5));

        Assert.Equal(TerminalBinding.Unknown, a.Terminal);
        Assert.Equal(TerminalBinding.Attached, b.Terminal);
    }

    [Fact]
    public void Resuming_in_a_new_process_requires_a_new_lookup()
    {
        var ev = new Ev("a");
        _tracker.Apply(ev.Start() with { ClaudePid = 100 });
        _tracker.SetTerminalWindow(100, null, 5);
        _tracker.Apply(ev.End("prompt_input_exit"));

        _tracker.Apply(ev.Start(HookValues.Source.Resume) with { ClaudePid = 300 });
        var s = _tracker.Find("a")!;

        Assert.Equal(TerminalBinding.Unknown, s.Terminal);
        Assert.Null(s.TerminalWindow);
    }

    [Fact]
    public void Events_from_the_same_process_keep_its_start_time_and_window()
    {
        var start = Ev.T0.AddHours(-1);
        var ev = new Ev("a");
        _tracker.Apply(ev.Start() with { ClaudePid = 100, ClaudeStart = start });
        _tracker.SetTerminalWindow(100, start, 5);

        _tracker.Apply(ev.Prompt() with { ClaudePid = 100, ClaudeStart = null });
        var s = _tracker.Find("a")!;

        Assert.Equal(start, s.ClaudeStart);
        Assert.Equal(TerminalBinding.Attached, s.Terminal);
    }
}
