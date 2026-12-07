using System.Text;
using System.Text.Json;
using TrayBuddy.Core.Events;
using TrayBuddy.Core.Ipc;
using TrayBuddy.Core.State;

namespace TrayBuddy.Core.Tests.Ipc;

public class JournalTests
{
    public static TheoryData<string> AllFixtures => new(Fixtures.AllHookFixtures);

    [Fact]
    public void Envelope_round_trips_through_the_parser()
    {
        using var raw = JsonDocument.Parse("""{"session_id":"s","hook_event_name":"PreToolUse","tool_name":"Bash","tool_input":{"command":"ls"},"prompt_id":"p"}""");
        var ts = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.FromHours(1));
        var start = ts.AddHours(-1);

        var bytes = HookEnvelope.Create(raw.RootElement, ts, 42, start, 7);
        var line = Encoding.UTF8.GetString(bytes);
        var e = HookEventParser.ParseEnvelope(line)!;

        Assert.StartsWith($$"""{"v":{{HookEnvelope.Version}},""", line, StringComparison.Ordinal);
        Assert.EndsWith("\n", line, StringComparison.Ordinal);
        Assert.Single(line.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal((ts, (int?)42, (DateTimeOffset?)start, (int?)7, "ls"), (e.Timestamp, e.ClaudePid, e.ClaudeStart, e.ShellPid, e.ToolSummary));
    }

    [Fact]
    public void Envelope_without_process_info_still_parses()
    {
        using var raw = JsonDocument.Parse("""{"session_id":"s","hook_event_name":"Stop"}""");

        var e = HookEventParser.ParseEnvelope(Encoding.UTF8.GetString(HookEnvelope.Create(raw.RootElement, DateTimeOffset.Now, null, null, null)))!;

        Assert.Null(e.ClaudePid);
        Assert.Null(e.ClaudeStart);
    }

    [Theory]
    [InlineData("SessionStart", "startup", JournalAction.Replace)]
    [InlineData("SessionStart", "resume", JournalAction.Replace)]
    [InlineData("SessionStart", "clear", JournalAction.Replace)]
    [InlineData("SessionStart", "compact", JournalAction.Append)]
    [InlineData("Stop", null, JournalAction.Replace)]
    [InlineData("SessionEnd", null, JournalAction.Delete)]
    [InlineData("PreToolUse", null, JournalAction.Append)]
    public void Policy(string name, string? source, JournalAction expected) =>
        Assert.Equal(expected, JournalPolicy.For(new HookEvent { Timestamp = default, SessionId = "s", Name = name, Source = source }));

    [Fact]
    public void Stop_with_running_subagents_appends()
    {
        var stop = new HookEvent { Timestamp = default, SessionId = "s", Name = "Stop", BackgroundTasks = [new("a", "subagent", "running", null)] };

        Assert.Equal(JournalAction.Append, JournalPolicy.For(stop));
    }

    /// <summary>
    /// The key property: replaying what the journal would hold after any prefix of a recording
    /// gives the same state as replaying the whole prefix.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Replaying_the_journal_gives_the_same_state_as_the_full_history(string fixture)
    {
        var events = Fixtures.HookEvents(fixture);
        var full = new SessionState(events[0].SessionId, events[0].Timestamp);
        var journal = new List<HookEvent>();

        foreach (var e in events)
        {
            SessionStateMachine.Apply(full, e);
            switch (JournalPolicy.For(e))
            {
                case JournalAction.Replace: journal.Clear(); journal.Add(e); break;
                case JournalAction.Append: journal.Add(e); break;
                case JournalAction.Delete: journal.Clear(); break;
            }

            if (journal.Count == 0)
            {
                Assert.Equal(SessionStatus.Ended, full.Status);
                continue;
            }

            var replayed = new SessionState(journal[0].SessionId, journal[0].Timestamp);
            foreach (var j in journal)
            {
                SessionStateMachine.Apply(replayed, j);
            }

            Assert.Equal((full.Status, full.Detail), (replayed.Status, replayed.Detail));
        }
    }

    [Theory]
    [InlineData("abc-123", "abc-123")]
    [InlineData(@"..\..\evil", "....evil")]
    [InlineData("", "unknown")]
    public void Names_are_sanitized(string input, string expected) => Assert.Equal(expected, AppPaths.Sanitize(input));
}

public class JournalReaderTests
{
    private static string Line(string ts, string name, string session = "s1") =>
        "{\"ts\":\"" + ts + "\",\"claudePid\":7,\"payload\":{\"session_id\":\"" + session + "\",\"hook_event_name\":\"" + name + "\",\"cwd\":\"/repo\"}}";

    [Fact]
    public void Events_from_several_journals_come_out_oldest_first_and_bad_lines_are_skipped()
    {
        var events = JournalReader.ReadEvents(
        [
            Line("2026-12-03T10:00:05+00:00", "Stop", "b"),
            Line("2026-12-03T10:00:01+00:00", "SessionStart", "a"),
            "{ half a line",
            Line("2026-12-03T10:00:03+00:00", "UserPromptSubmit", "a"),
        ]);

        Assert.Equal(["SessionStart", "UserPromptSubmit", "Stop"], events.Select(e => e.Name));
        Assert.All(events, e => Assert.Equal(7, e.ClaudePid));
    }
}
