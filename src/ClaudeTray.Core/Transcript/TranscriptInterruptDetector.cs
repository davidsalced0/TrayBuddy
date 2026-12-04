using System.Text.Json;

namespace ClaudeTray.Core.Transcript;

/// <summary>
/// Recognizes the transcript line Claude Code writes when the user interrupts a turn:
/// Esc while working, or denying a permission. Neither fires a hook (Phase 0 finding).
/// </summary>
/// <remarks>
/// The transcript format is internal to Claude Code. Matching is deliberately narrow and fails
/// safe: anything unexpected is "not an interrupt", which leaves the session state unchanged.
/// </remarks>
public static class TranscriptInterruptDetector
{
    private const string Marker = "[Request interrupted by user";

    /// <summary>True if <paramref name="line"/> is a harness-written user interrupt.</summary>
    public static bool IsInterrupt(string line)
    {
        // Cheap pre-filter: almost every line is skipped without parsing.
        if (string.IsNullOrEmpty(line) || !line.Contains(Marker, StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !IsString(root, "type", "user")
                || !IsString(root, "rowSource", "harness") // written by Claude Code, not typed by the user
                || root.TryGetProperty("isSidechain", out var side) && side.ValueKind == JsonValueKind.True
                || !root.TryGetProperty("message", out var message)
                || message.ValueKind != JsonValueKind.Object
                || !message.TryGetProperty("content", out var content))
            {
                return false;
            }

            return StartsWithMarker(content);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool StartsWithMarker(JsonElement content)
    {
        switch (content.ValueKind)
        {
            case JsonValueKind.String:
                return content.GetString()!.StartsWith(Marker, StringComparison.Ordinal);
            case JsonValueKind.Array:
                foreach (var block in content.EnumerateArray())
                {
                    if (block.ValueKind == JsonValueKind.Object
                        && IsString(block, "type", "text")
                        && block.TryGetProperty("text", out var text)
                        && text.ValueKind == JsonValueKind.String
                        && text.GetString()!.StartsWith(Marker, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }

                return false;
            default:
                return false;
        }
    }

    private static bool IsString(JsonElement obj, string name, string value) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.ValueEquals(value);
}
