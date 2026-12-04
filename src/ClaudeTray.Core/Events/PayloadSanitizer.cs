using System.Buffers;
using System.Text.Json;

namespace ClaudeTray.Core.Events;

/// <summary>
/// Reduces a raw hook payload to an allow-list of fields before it leaves the hook process.
/// Prompts, tool input/output, assistant messages and summaries are never forwarded; a short
/// <see cref="ToolSummaryField"/> and a <see cref="SyntheticPromptField"/> flag are added instead.
/// </summary>
public static class PayloadSanitizer
{
    public const string ToolSummaryField = "tool_summary";
    public const string SyntheticPromptField = "synthetic_prompt";

    private const int MaxFieldLength = 300;

    private static readonly string[] AllowedStrings =
    [
        "session_id", "hook_event_name", "cwd", "transcript_path", "permission_mode", "prompt_id",
        "source", "reason", "model",
        "tool_name", "tool_use_id", "agent_id", "agent_type",
        "notification_type", "message", "trigger", "error_details",
    ];

    /// <summary>Prompts Claude Code injects itself (subagent hand-backs, task notifications).</summary>
    public static bool IsSyntheticPrompt(string prompt)
    {
        var p = prompt.AsSpan().TrimStart();
        return p.StartsWith("<agent-message", StringComparison.Ordinal)
            || p.StartsWith("<task-notification", StringComparison.Ordinal);
    }

    /// <summary>Returns the sanitized payload as UTF-8 JSON.</summary>
    public static byte[] Sanitize(JsonElement raw)
    {
        var buffer = new ArrayBufferWriter<byte>(1024);
        using (var w = new Utf8JsonWriter(buffer))
        {
            WriteSanitized(w, raw);
        }

        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>Writes the sanitized payload object to <paramref name="w"/>.</summary>
    public static void WriteSanitized(Utf8JsonWriter w, JsonElement raw)
    {
        w.WriteStartObject();
        if (raw.ValueKind == JsonValueKind.Object)
        {
            foreach (var name in AllowedStrings)
            {
                if (HookEventParser.Str(raw, name) is { } value)
                {
                    w.WriteString(name, Truncate(value));
                }
            }

            // StopFailure "error" can be a string or an object; keep it as a short string.
            if (raw.TryGetProperty("error", out var err) && err.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
            {
                var text = err.ValueKind == JsonValueKind.String ? err.GetString() : err.GetRawText();
                w.WriteString("error", Truncate(text ?? ""));
            }

            if (raw.TryGetProperty("tool_input", out var toolInput)
                && ToolSummary.From(HookEventParser.Str(raw, "tool_name"), toolInput) is { } summary)
            {
                w.WriteString(ToolSummaryField, summary);
            }

            if (HookEventParser.Str(raw, "prompt") is { } prompt && IsSyntheticPrompt(prompt))
            {
                w.WriteBoolean(SyntheticPromptField, true);
            }

            if (raw.TryGetProperty("background_tasks", out var tasks))
            {
                WriteTasks(w, tasks);
            }
        }

        w.WriteEndObject();
    }

    private static void WriteTasks(Utf8JsonWriter w, JsonElement tasks)
    {
        w.WritePropertyName("background_tasks");
        w.WriteStartArray();
        IEnumerable<JsonElement> items = tasks.ValueKind switch
        {
            JsonValueKind.Array => tasks.EnumerateArray(),
            JsonValueKind.Object => [tasks],
            _ => [],
        };
        foreach (var t in items)
        {
            if (t.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            w.WriteStartObject();
            foreach (var field in (ReadOnlySpan<string>)["id", "type", "status", "agent_type"])
            {
                if (HookEventParser.Str(t, field) is { } v)
                {
                    w.WriteString(field, Truncate(v));
                }
            }

            if (ToolSummary.Clean(HookEventParser.Str(t, "description")) is { } d)
            {
                w.WriteString("description", d);
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static string Truncate(string s) => s.Length <= MaxFieldLength ? s : s[..MaxFieldLength];
}
