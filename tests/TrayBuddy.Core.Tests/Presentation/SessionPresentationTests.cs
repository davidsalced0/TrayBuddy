using TrayBuddy.Core.Settings;
using TrayBuddy.Core.Events;
using TrayBuddy.Core.Presentation;
using TrayBuddy.Core.State;
using TrayBuddy.Core.Tests.State;
using static TrayBuddy.Core.State.SessionStatus;

namespace TrayBuddy.Core.Tests.Presentation;

public class SessionPresentationTests
{
    private static SessionState S(string id, SessionStatus status, string cwd = @"C:\repo\app", int firstSeenMinute = 0, int sinceMinute = 0) =>
        new(id, Ev.T0.AddMinutes(firstSeenMinute)) { Status = status, Cwd = cwd, StatusSince = Ev.T0.AddMinutes(sinceMinute) };

    [Theory]
    [InlineData(Error, StatusGroup.NeedsYou)]
    [InlineData(NeedsPermission, StatusGroup.NeedsYou)]
    [InlineData(NeedsAnswer, StatusGroup.NeedsYou)]
    [InlineData(PlanReady, StatusGroup.NeedsYou)]
    [InlineData(Thinking, StatusGroup.Working)]
    [InlineData(RunningTool, StatusGroup.Working)]
    [InlineData(WaitingOnSubagents, StatusGroup.Working)]
    [InlineData(Compacting, StatusGroup.Working)]
    [InlineData(Done, StatusGroup.Done)]
    [InlineData(Ready, StatusGroup.Idle)]
    [InlineData(Idle, StatusGroup.Idle)]
    [InlineData(Unresponsive, StatusGroup.Problems)]
    public void Every_status_maps_to_its_group(SessionStatus status, StatusGroup expected) =>
        Assert.Equal(expected, SessionPresentation.GroupOf(status));

    [Fact]
    public void Every_status_has_a_group()
    {
        foreach (var status in Enum.GetValues<SessionStatus>())
        {
            Assert.True(Enum.IsDefined(SessionPresentation.GroupOf(status)));
        }
    }

    [Fact]
    public void Groups_are_ordered_empty_ones_dropped_and_ended_sessions_left_out()
    {
        var groups = SessionPresentation.Group(
        [
            S("idle", Idle),
            S("done", Done),
            S("ended", Ended),
            S("old-working", Thinking, sinceMinute: 1),
            S("asks", NeedsAnswer),
            S("new-working", RunningTool, sinceMinute: 5),
        ]);

        Assert.Equal([StatusGroup.NeedsYou, StatusGroup.Working, StatusGroup.Done, StatusGroup.Idle], groups.Select(g => g.Group));
        Assert.Equal(["new-working", "old-working"], groups[1].Sessions.Select(s => s.SessionId));
    }

    [Fact]
    public void Duplicate_project_names_are_numbered_by_first_seen()
    {
        var names = SessionPresentation.DisplayNames(
        [
            S("late", Idle, @"C:\work\api", firstSeenMinute: 9),
            S("early", Idle, @"C:\work\api", firstSeenMinute: 1),
            S("other", Idle, @"C:\work\web"),
            S("case", Idle, @"C:\work\API", firstSeenMinute: 5),
        ]);

        Assert.Equal("api", names["early"]);
        Assert.Equal("API (2)", names["case"]);
        Assert.Equal("api (3)", names["late"]);
        Assert.Equal("web", names["other"]);
    }

    [Fact]
    public void Status_line_joins_status_and_detail()
    {
        var s = S("a", NeedsPermission);
        s.Detail = "Bash: npm test";

        Assert.Equal("Needs permission · Bash: npm test", SessionPresentation.StatusLine(s));
        s.Detail = null;
        Assert.Equal("Needs permission", SessionPresentation.StatusLine(s));
    }

    [Fact]
    public void Done_shows_how_long_the_turn_took()
    {
        var s = S("a", Done);
        Assert.Equal("Finished", SessionPresentation.StatusLine(s));

        s.LastTurnDuration = TimeSpan.FromSeconds(192);
        Assert.Equal("Finished in 3m 12s", SessionPresentation.StatusLine(s));
    }

    private static readonly AppSettings All = TestSettings.AllDetails;

    [Fact]
    public void Details_show_only_what_is_notable()
    {
        Assert.Empty(SessionPresentation.Details(S("a", Idle), All));

        var s = S("a", Thinking);
        s.PermissionMode = "plan";
        s.RunningShells = 2;
        s.AddSubagentForTest("x");
        s.AddSubagentForTest("y");
        s.Terminal = TerminalBinding.None;

        Assert.Equal(
            [
                new(DetailKind.PermissionMode, "plan mode"),
                new(DetailKind.Subagents, "2 subagents"),
                new(DetailKind.BackgroundTasks, "2 background tasks"),
                new SessionDetail(DetailKind.Headless, "headless"),
            ],
            SessionPresentation.Details(s, All));
    }

    [Theory]
    [InlineData("default", null)]
    [InlineData(null, null)]
    [InlineData("auto", "auto mode")]
    [InlineData("acceptEdits", "accept edits")]
    [InlineData("bypassPermissions", "bypass permissions")]
    public void Mode_label(string? mode, string? expected) => Assert.Equal(expected, SessionPresentation.ModeLabel(mode));

    [Fact]
    public void Details_follow_the_settings()
    {
        var s = S("a", Thinking, @"C:\work\api");
        s.LaunchCwd = @"C:\work\api";
        s.Cwd = @"C:\work\api\src";
        s.PermissionMode = "auto";
        s.RunningShells = 1;
        var extras = new SessionPresentation.SessionExtras("main", 3, new MemoryUsage(231L * 1024 * 1024, 181L * 1024 * 1024, 4));

        Assert.Equal(
            [
                new(DetailKind.PermissionMode, "auto mode"),
                new(DetailKind.WorkingFolder, "src"),
                new(DetailKind.GitBranch, "main"),
                new SessionDetail(DetailKind.BackgroundTasks, "1 background task"),
            ],
            SessionPresentation.Details(s, All, extras));

        var quiet = new AppSettings
        {
            ShowPermissionMode = false,
            ShowCurrentDirectory = false,
            ShowGitBranch = false,
            ShowGitChanges = false,
            ShowMemory = false,
            ShowBackgroundWork = false,
        };
        Assert.Empty(SessionPresentation.Details(s, quiet, extras));
        Assert.Equal("231 MB", SessionPresentation.MemoryText(All, extras)); // claude.exe only
        Assert.Equal("412 MB", SessionPresentation.TotalMemoryText(All, extras.Memory));
        Assert.Equal(string.Empty, SessionPresentation.TotalMemoryText(quiet, extras.Memory));
        Assert.Equal(string.Empty, SessionPresentation.TotalMemoryText(All, null));
        Assert.Equal(string.Empty, SessionPresentation.MemoryText(quiet, extras));
        Assert.Equal(string.Empty, SessionPresentation.MemoryText(All, new()));
    }

    [Fact]
    public void Git_text_covers_clean_single_and_unknown()
    {
        var s = S("a", Idle);

        Assert.Equal("clean", SessionPresentation.GitChangesText(All, new(GitChanges: 0)));
        Assert.Equal("1 change", SessionPresentation.GitChangesText(All, new(GitChanges: 1)));
        Assert.Equal("12 changes", SessionPresentation.GitChangesText(All, new(GitChanges: 12)));
        Assert.Equal(string.Empty, SessionPresentation.GitChangesText(All, new()));
        Assert.Equal(string.Empty, SessionPresentation.GitChangesText(All with { ShowGitChanges = false }, new(GitChanges: 3)));
        Assert.Empty(SessionPresentation.Details(s, All, new(GitChanges: 3)));
    }

    [Theory]
    [InlineData(DetailKind.PermissionMode, "plan mode", "Permission mode: plan mode")]
    [InlineData(DetailKind.GitBranch, "main", "Git branch: main")]
    [InlineData(DetailKind.GitChanges, "clean", "Uncommitted changes: clean")]
    [InlineData(DetailKind.Subagents, "2 subagents", "2 subagents")]
    [InlineData(DetailKind.Headless, "headless", "Headless: no terminal window")]
    public void Details_are_described_in_words(DetailKind kind, string text, string expected) =>
        Assert.Equal(expected, SessionPresentation.Describe(kind, text));

    [Theory]
    [InlineData(@"C:\work\api", @"C:\work\api", null)]
    [InlineData(@"C:\work\api", @"C:\work\api\", null)]
    [InlineData(@"C:\work\api", @"c:\WORK\api", null)]
    [InlineData(@"C:\work\api", @"C:\work\api\src\deep", @"src\deep")]
    [InlineData(@"C:\work\api", @"C:\work\api2", @"C:\work\api2")]
    [InlineData(@"C:\work\api", @"C:\other", @"C:\other")]
    [InlineData(null, @"C:\work", null)]
    [InlineData(@"C:\work", null, null)]
    public void Relative_directory(string? launch, string? current, string? expected) =>
        Assert.Equal(expected, SessionPresentation.RelativeDirectory(launch, current));

    [Theory]
    [InlineData(0L, "0 MB")]
    [InlineData(85L * 1024 * 1024, "85 MB")]
    [InlineData(1023L * 1024 * 1024, "1023 MB")]
    [InlineData(1536L * 1024 * 1024, "1.5 GB")]
    public void Memory(long bytes, string expected) => Assert.Equal(expected, SessionPresentation.Memory(bytes));

    [Fact]
    public void Session_clock_counts_from_when_the_process_started_and_step_clock_from_the_status()
    {
        var s = S("a", Thinking, firstSeenMinute: 5, sinceMinute: 8);
        var now = Ev.T0.AddMinutes(10);

        Assert.Equal("05:00", SessionPresentation.SessionClock(s, now)); // first seen at minute 5
        Assert.Equal("02:00", SessionPresentation.StepClock(s, now));

        s.ClaudeStart = Ev.T0.AddMinutes(-50);
        Assert.Equal("1:00:00", SessionPresentation.SessionClock(s, now)); // the process is older than the tracker
    }

    [Theory]
    [InlineData(Thinking, true)]
    [InlineData(RunningTool, true)]
    [InlineData(NeedsPermission, true)]
    [InlineData(Done, false)]
    [InlineData(Idle, false)]
    [InlineData(Ready, false)]
    public void Step_clock_only_runs_while_there_is_a_step(SessionStatus status, bool shown) =>
        Assert.Equal(shown, SessionPresentation.StepClock(S("a", status), Ev.T0.AddMinutes(1)).Length > 0);

    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(41, "00:41")]
    [InlineData(134, "02:14")]
    [InlineData(3599, "59:59")]
    [InlineData(3723, "1:02:03")]
    [InlineData(-5, "00:00")]
    public void Clock(int seconds, string expected) => Assert.Equal(expected, SessionPresentation.Clock(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(45, "45s")]
    [InlineData(60, "1m 0s")]
    [InlineData(192, "3m 12s")]
    [InlineData(3900, "1h 5m")]
    public void Words(int seconds, string expected) => Assert.Equal(expected, SessionPresentation.Words(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(0, false, 0, "")]
    [InlineData(1, false, 0, "1 hidden session")]
    [InlineData(3, false, 0, "3 hidden sessions")]
    [InlineData(0, true, 2, "Showing headless sessions")]
    [InlineData(0, true, 0, "")]
    public void Hidden_sessions_text(int hidden, bool showingAll, int headlessShown, string expected) =>
        Assert.Equal(expected, SessionPresentation.HiddenSessionsText(hidden, showingAll, headlessShown));
}

public class AggregateAndTrackerAdditionsTests
{
    [Fact]
    public void Details_is_the_summary_without_its_prefix()
    {
        var a = AggregateStatus.From([new SessionState("a", Ev.T0) { Status = NeedsPermission }, new SessionState("b", Ev.T0) { Status = Thinking }]);

        Assert.Equal("1 needs you · 1 working", a.Details);
        Assert.Equal("Claude: 1 needs you · 1 working", a.Summary);
        Assert.Equal(string.Empty, AggregateStatus.From([]).Details);
    }

    [Fact]
    public void Hidden_count_only_counts_sessions_known_to_have_no_terminal()
    {
        var tracker = new SessionTracker();
        var a = new Ev("a");
        var b = new Ev("b");
        var c = new Ev("c");
        tracker.Apply(a.Start() with { ClaudePid = 1 });
        tracker.Apply(b.Start() with { ClaudePid = 2 });
        tracker.Apply(c.Start() with { ClaudePid = 3 });
        tracker.SetTerminalWindow(1, null, null);
        tracker.SetTerminalWindow(2, null, 99);

        Assert.Equal(1, tracker.HiddenCount); // a is headless, b is attached, c is still being looked up

        tracker.ShowAllSessions = true;
        Assert.Equal(0, tracker.HiddenCount);
    }
}
