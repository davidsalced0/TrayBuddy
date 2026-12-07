using System.Text.Json;
using TrayBuddy.Core.Events;

namespace TrayBuddy.Core.Tests.Events;

public class HookEventParserTests
{
    public static TheoryData<string> AllFixtures => new(Fixtures.AllHookFixtures);

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Every_fixture_line_parses(string fixture)
    {
        var events = Fixtures.HookEvents(fixture);

        Assert.NotEmpty(events);
        Assert.All(events, e =>
        {
            Assert.False(string.IsNullOrEmpty(e.SessionId));
            Assert.False(string.IsNullOrEmpty(e.Name));
            Assert.NotNull(e.ClaudePid);
            Assert.NotNull(e.ShellPid);
        });
    }

    [Fact]
    public void Reads_envelope_fields()
    {
        const string line = """
            {"ts":"2026-12-03T10:00:00+01:00","claudePid":42,"claudeStart":"2026-12-03T09:00:00+01:00","shellPid":7,
             "payload":{"session_id":"s1","hook_event_name":"PreToolUse","tool_name":"Bash","tool_use_id":"t1",
                        "tool_input":{"command":"npm test\nsecond line"},"permission_mode":"auto","agent_id":"a1"}}
            """;

        var e = HookEventParser.ParseEnvelope(line)!;

        Assert.Equal(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.FromHours(1)), e.Timestamp);
        Assert.Equal(42, e.ClaudePid);
        Assert.Equal(new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.FromHours(1)), e.ClaudeStart);
        Assert.Equal(7, e.ShellPid);
        Assert.Equal("s1", e.SessionId);
        Assert.Equal(HookEventNames.PreToolUse, e.Name);
        Assert.Equal("Bash", e.ToolName);
        Assert.Equal("t1", e.ToolUseId);
        Assert.Equal("npm test", e.ToolSummary);
        Assert.Equal("auto", e.PermissionMode);
        Assert.True(e.IsFromSubagent);
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Lines_from_before_the_version_field_read_as_version_1(string fixture)
    {
        // The Phase 0 recordings predate "v": they stand for the journals already on disk.
        Assert.All(Fixtures.HookLines(fixture), l => Assert.DoesNotContain("\"v\":", l, StringComparison.Ordinal));
        Assert.Equal(Fixtures.HookLines(fixture).Length, Fixtures.HookEvents(fixture).Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public void A_line_of_this_or_an_older_version_parses(int version) =>
        Assert.Equal("s", HookEventParser.ParseEnvelope($$$"""{"v":{{{version}}},"payload":{"session_id":"s","hook_event_name":"Stop"}}""")?.SessionId);

    [Fact]
    public void A_line_from_a_newer_envelope_format_is_skipped() =>
        Assert.Null(HookEventParser.ParseEnvelope($$$"""{"v":{{{HookEnvelope.Version + 1}}},"payload":{"session_id":"s","hook_event_name":"Stop"}}"""));

    [Fact]
    public void Fields_it_does_not_know_are_ignored()
    {
        const string line = """
            {"v":1,"ts":"2026-12-03T10:00:00+01:00","claudePid":42,"addedLater":{"x":[1]},"hostName":"pc",
             "payload":{"session_id":"s1","hook_event_name":"Stop","new_claude_field":true}}
            """;

        var e = HookEventParser.ParseEnvelope(line)!;

        Assert.Equal(("s1", HookEventNames.Stop, (int?)42), (e.SessionId, e.Name, e.ClaudePid));
    }

    [Fact]
    public void A_version_that_is_not_a_number_reads_as_version_1() =>
        Assert.NotNull(HookEventParser.ParseEnvelope("""{"v":"2","payload":{"session_id":"s","hook_event_name":"Stop"}}"""));

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"ts":"x"}""")]
    [InlineData("""{"payload":{"hook_event_name":"Stop"}}""")]
    [InlineData("""{"payload":{"session_id":"s"}}""")]
    public void Invalid_lines_return_null(string line) => Assert.Null(HookEventParser.ParseEnvelope(line));

    [Fact]
    public void Stop_with_running_subagent_lists_background_task()
    {
        var stop = Fixtures.HookEvents(Fixtures.InteractiveMixed)
            .First(e => e.Name == HookEventNames.Stop && e.BackgroundTasks is { Count: > 0 } t && t[0].IsSubagent);

        var task = Assert.Single(stop.BackgroundTasks!);
        Assert.True(task.IsRunning);
        Assert.Equal("Count .ps1 files in repo", task.Description);
    }

    [Fact]
    public void Subagent_hand_back_prompt_is_synthetic()
    {
        var prompts = Fixtures.HookEvents(Fixtures.InteractiveMixed).Where(e => e.Name == HookEventNames.UserPromptSubmit).ToList();

        Assert.Single(prompts, p => p.IsSyntheticPrompt);
        Assert.Contains(prompts, p => !p.IsSyntheticPrompt);
    }

    [Theory]
    [InlineData("\"rate_limit\"", null, "rate_limit")]
    [InlineData("\"rate_limit\"", "retry in 30s", "rate_limit: retry in 30s")]
    [InlineData("""{"type":"overloaded_error","message":"Overloaded"}""", null, "Overloaded")]
    [InlineData(null, "only details", "only details")]
    public void StopFailure_error_text(string? errorJson, string? details, string expected)
    {
        var json = "{\"session_id\":\"s\",\"hook_event_name\":\"StopFailure\""
            + (errorJson is null ? "" : ",\"error\":" + errorJson)
            + (details is null ? "" : ",\"error_details\":\"" + details + "\"")
            + "}";
        using var doc = JsonDocument.Parse(json);

        var e = HookEventParser.ParsePayload(doc.RootElement, DateTimeOffset.Now)!;

        Assert.Equal(expected, e.Error);
    }
}
