using System.Text;
using System.Text.Json;
using ClaudeTray.Core.Events;

namespace ClaudeTray.Core.Tests.Events;

public class PayloadSanitizerTests
{
    public static TheoryData<string> AllFixtures => new(Fixtures.AllHookFixtures);

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Sanitized_payload_parses_to_the_same_event_as_the_raw_one(string fixture)
    {
        var ts = DateTimeOffset.Now;
        foreach (var raw in Fixtures.RawPayloads(fixture))
        {
            using var sanitized = JsonDocument.Parse(PayloadSanitizer.Sanitize(raw));

            var expected = HookEventParser.ParsePayload(raw, ts)!;
            var actual = HookEventParser.ParsePayload(sanitized.RootElement, ts)!;

            // Records compare lists by reference, so compare tasks separately.
            Assert.Equal(expected with { BackgroundTasks = null }, actual with { BackgroundTasks = null });
            Assert.Equal(expected.BackgroundTasks, actual.BackgroundTasks);
        }
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Sanitized_payload_contains_no_content_fields(string fixture)
    {
        string[] forbidden = ["\"prompt\"", "\"tool_input\"", "\"tool_response\"", "\"last_assistant_message\"",
            "\"compact_summary\"", "\"custom_instructions\"", "\"tool_calls\"", "\"permission_suggestions\""];

        foreach (var raw in Fixtures.RawPayloads(fixture))
        {
            var json = Encoding.UTF8.GetString(PayloadSanitizer.Sanitize(raw));
            Assert.All(forbidden, f => Assert.DoesNotContain(f, json, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Prompt_text_never_leaks_but_synthetic_flag_does()
    {
        using var typed = JsonDocument.Parse("""{"session_id":"s","hook_event_name":"UserPromptSubmit","prompt":"my secret plan"}""");
        using var handBack = JsonDocument.Parse("""{"session_id":"s","hook_event_name":"UserPromptSubmit","prompt":" <agent-message from=\"a1\">done"}""");

        var typedJson = Encoding.UTF8.GetString(PayloadSanitizer.Sanitize(typed.RootElement));
        var handBackJson = Encoding.UTF8.GetString(PayloadSanitizer.Sanitize(handBack.RootElement));

        Assert.DoesNotContain("secret", typedJson, StringComparison.Ordinal);
        Assert.DoesNotContain(PayloadSanitizer.SyntheticPromptField, typedJson, StringComparison.Ordinal);
        Assert.Contains($"\"{PayloadSanitizer.SyntheticPromptField}\":true", handBackJson, StringComparison.Ordinal);
    }

    [Fact]
    public void Long_values_are_truncated()
    {
        var longMessage = new string('x', 5000);
        using var doc = JsonDocument.Parse($$"""{"session_id":"s","hook_event_name":"Notification","message":"{{longMessage}}"}""");

        using var sanitized = JsonDocument.Parse(PayloadSanitizer.Sanitize(doc.RootElement));

        Assert.True(sanitized.RootElement.GetProperty("message").GetString()!.Length <= 300);
    }

    [Fact]
    public void Non_object_input_gives_empty_object()
    {
        using var doc = JsonDocument.Parse("[1,2]");
        Assert.Equal("{}", Encoding.UTF8.GetString(PayloadSanitizer.Sanitize(doc.RootElement)));
    }
}
