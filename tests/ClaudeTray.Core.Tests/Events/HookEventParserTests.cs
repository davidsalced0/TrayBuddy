using System.Text.Json;
using ClaudeTray.Core.Events;

namespace ClaudeTray.Core.Tests.Events;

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
