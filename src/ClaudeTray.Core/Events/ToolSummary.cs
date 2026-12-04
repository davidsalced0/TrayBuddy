using System.Text.Json;

namespace ClaudeTray.Core.Events;

/// <summary>Builds a short, single-line description of a tool call for display ("npm test", "Foo.cs").</summary>
public static class ToolSummary
{
    public const int MaxLength = 80;

    public static string? From(string? toolName, JsonElement toolInput)
    {
        if (toolInput.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string? text = toolName switch
        {
            "Bash" or "PowerShell" => Str(toolInput, "command"),
            "Write" or "Edit" or "MultiEdit" or "Read" or "NotebookEdit" => FileName(Str(toolInput, "file_path") ?? Str(toolInput, "notebook_path")),
            "Glob" or "Grep" => Str(toolInput, "pattern"),
            "WebSearch" or "ToolSearch" => Str(toolInput, "query"),
            "WebFetch" => Host(Str(toolInput, "url")),
            "Agent" or "Task" => Str(toolInput, "description"),
            "Skill" => Str(toolInput, "skill"),
            HookValues.Tools.AskUserQuestion => FirstQuestion(toolInput),
            HookValues.Tools.ExitPlanMode => null,
            _ => Str(toolInput, "description"),
        };

        return Clean(text);
    }

    /// <summary>"mcp__claude_ai_Claude_Docs__batch" → "claude_ai_Claude_Docs: batch"; other names unchanged.</summary>
    public static string DisplayToolName(string toolName)
    {
        if (toolName.StartsWith("mcp__", StringComparison.Ordinal))
        {
            var rest = toolName["mcp__".Length..];
            var split = rest.LastIndexOf("__", StringComparison.Ordinal);
            if (split > 0)
            {
                return $"{rest[..split]}: {rest[(split + 2)..]}";
            }
        }

        return toolName;
    }

    internal static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        // First non-empty line only; never multi-line content.
        var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        if (string.IsNullOrEmpty(line))
        {
            return null;
        }

        return line.Length <= MaxLength ? line : string.Concat(line.AsSpan(0, MaxLength - 1), "…");
    }

    private static string? Str(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? FileName(string? path) =>
        string.IsNullOrEmpty(path) ? null : path[(path.LastIndexOfAny(['\\', '/']) + 1)..];

    private static string? Host(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : url;

    private static string? FirstQuestion(JsonElement input)
    {
        if (input.TryGetProperty("questions", out var qs))
        {
            var first = qs.ValueKind switch
            {
                JsonValueKind.Array when qs.GetArrayLength() > 0 => qs[0],
                JsonValueKind.Object => qs,
                _ => default,
            };
            if (first.ValueKind == JsonValueKind.Object)
            {
                return Str(first, "question");
            }
        }

        return null;
    }
}
