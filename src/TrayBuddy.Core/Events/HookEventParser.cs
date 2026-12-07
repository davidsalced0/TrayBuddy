using System.Globalization;
using System.Text.Json;

namespace TrayBuddy.Core.Events;

/// <summary>
/// Parses hook payloads into <see cref="HookEvent"/>. Accepts both the raw JSON Claude Code
/// writes to a hook's stdin and the sanitized payload produced by <see cref="PayloadSanitizer"/>.
/// Uses only <see cref="JsonDocument"/>, so it is safe under Native AOT.
/// </summary>
public static class HookEventParser
{
    /// <summary>
    /// Parses one envelope line: <c>{ v, ts, claudePid, claudeStart, shellPid, payload }</c>. Fields it
    /// doesn't know are ignored and missing ones are null. A line from a newer envelope format than
    /// <see cref="HookEnvelope.Version"/> gives null: this build can't know what it means.
    /// </summary>
    public static HookEvent? ParseEnvelope(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(Envelope.Payload, out var payload))
            {
                return null;
            }

            if ((Int(root, Envelope.Version) ?? 1) > HookEnvelope.Version)
            {
                return null;
            }

            return ParsePayload(
                payload,
                Date(root, Envelope.Timestamp) ?? DateTimeOffset.Now,
                Int(root, Envelope.ClaudePid),
                Date(root, Envelope.ClaudeStart),
                Int(root, Envelope.ShellPid));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Parses a hook payload. Returns null when required fields are missing.</summary>
    public static HookEvent? ParsePayload(
        JsonElement payload,
        DateTimeOffset timestamp,
        int? claudePid = null,
        DateTimeOffset? claudeStart = null,
        int? shellPid = null)
    {
        if (payload.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var sessionId = Str(payload, "session_id");
        var name = Str(payload, "hook_event_name");
        if (string.IsNullOrEmpty(sessionId) || string.IsNullOrEmpty(name))
        {
            return null;
        }

        var toolName = Str(payload, "tool_name");
        var toolSummary = Str(payload, PayloadSanitizer.ToolSummaryField);
        if (toolSummary is null && payload.TryGetProperty("tool_input", out var toolInput))
        {
            toolSummary = ToolSummary.From(toolName, toolInput);
        }

        bool synthetic = payload.TryGetProperty(PayloadSanitizer.SyntheticPromptField, out var syn) && syn.ValueKind == JsonValueKind.True;
        if (!synthetic && Str(payload, "prompt") is { } prompt)
        {
            synthetic = PayloadSanitizer.IsSyntheticPrompt(prompt);
        }

        return new HookEvent
        {
            Timestamp = timestamp,
            SessionId = sessionId,
            Name = name,
            ClaudePid = claudePid,
            ClaudeStart = claudeStart,
            ShellPid = shellPid,
            Cwd = Str(payload, "cwd"),
            TranscriptPath = Str(payload, "transcript_path"),
            PermissionMode = Str(payload, "permission_mode"),
            PromptId = Str(payload, "prompt_id"),
            Source = Str(payload, "source"),
            Reason = Str(payload, "reason"),
            Model = Str(payload, "model"),
            ToolName = toolName,
            ToolUseId = Str(payload, "tool_use_id"),
            ToolSummary = toolSummary,
            AgentId = Str(payload, "agent_id"),
            AgentType = Str(payload, "agent_type"),
            NotificationType = Str(payload, "notification_type"),
            Message = Str(payload, "message"),
            Trigger = Str(payload, "trigger"),
            Error = ErrorText(payload),
            IsSyntheticPrompt = synthetic,
            BackgroundTasks = Tasks(payload),
        };
    }

    /// <summary>Field names of the envelope the hook sends to the tray app.</summary>
    public static class Envelope
    {
        public const string Version = "v";
        public const string Timestamp = "ts";
        public const string ClaudePid = "claudePid";
        public const string ClaudeStart = "claudeStart";
        public const string ShellPid = "shellPid";
        public const string Payload = "payload";
    }

    internal static string? Str(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? Int(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

    private static DateTimeOffset? Date(JsonElement obj, string name) =>
        Str(obj, name) is { } s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : null;

    private static string? ErrorText(JsonElement payload)
    {
        if (!payload.TryGetProperty("error", out var e))
        {
            return Str(payload, "error_details");
        }

        var main = e.ValueKind switch
        {
            JsonValueKind.String => e.GetString(),
            JsonValueKind.Object => Str(e, "message") ?? Str(e, "type") ?? e.GetRawText(),
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => e.GetRawText(),
        };
        var details = Str(payload, "error_details");
        return details is null ? main : main is null ? details : $"{main}: {details}";
    }

    private static List<BackgroundTask>? Tasks(JsonElement payload)
    {
        if (!payload.TryGetProperty("background_tasks", out var bt))
        {
            return null;
        }

        var list = new List<BackgroundTask>();
        void Add(JsonElement t)
        {
            if (t.ValueKind == JsonValueKind.Object && Str(t, "id") is { } id)
            {
                list.Add(new BackgroundTask(id, Str(t, "type") ?? "", Str(t, "status") ?? "", Str(t, "description")));
            }
        }

        switch (bt.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var t in bt.EnumerateArray())
                {
                    Add(t);
                }

                break;
            case JsonValueKind.Object: // tolerate a single unwrapped task
                Add(bt);
                break;
        }

        return list;
    }
}
