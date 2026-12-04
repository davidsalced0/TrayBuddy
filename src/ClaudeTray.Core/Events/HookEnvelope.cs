using System.Buffers;
using System.Globalization;
using System.Text.Json;
using static ClaudeTray.Core.Events.HookEventParser;

namespace ClaudeTray.Core.Events;

/// <summary>
/// Writes the line the hook sends to the tray app (and appends to the session journal):
/// <c>{ ts, claudePid, claudeStart, shellPid, payload }</c>, with the payload sanitized.
/// <see cref="HookEventParser.ParseEnvelope"/> reads it back.
/// </summary>
public static class HookEnvelope
{
    /// <summary>Returns the envelope as UTF-8 JSON followed by a newline.</summary>
    public static byte[] Create(JsonElement rawPayload, DateTimeOffset timestamp, int? claudePid, DateTimeOffset? claudeStart, int? shellPid)
    {
        var buffer = new ArrayBufferWriter<byte>(1024);
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteString(Envelope.Timestamp, timestamp.ToString("o", CultureInfo.InvariantCulture));
            if (claudePid is { } pid)
            {
                w.WriteNumber(Envelope.ClaudePid, pid);
            }

            if (claudeStart is { } start)
            {
                w.WriteString(Envelope.ClaudeStart, start.ToString("o", CultureInfo.InvariantCulture));
            }

            if (shellPid is { } shell)
            {
                w.WriteNumber(Envelope.ShellPid, shell);
            }

            w.WritePropertyName(Envelope.Payload);
            PayloadSanitizer.WriteSanitized(w, rawPayload);
            w.WriteEndObject();
        }

        buffer.Write("\n"u8);
        return buffer.WrittenSpan.ToArray();
    }
}
