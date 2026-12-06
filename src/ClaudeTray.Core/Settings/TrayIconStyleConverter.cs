using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClaudeTray.Core.Settings;

/// <summary>
/// Reads and writes the tray icon style by name. The buddy style was called "dynamic" before, so
/// that name still reads as the buddy, and so does any value that is not known: a typo here must
/// not drop all the other settings.
/// </summary>
internal sealed class TrayIconStyleConverter : JsonConverter<TrayIconStyle>
{
    public override TrayIconStyle Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            reader.Skip();
            return TrayIconStyle.Buddy;
        }

        return reader.GetString() == "simple" ? TrayIconStyle.Simple : TrayIconStyle.Buddy;
    }

    public override void Write(Utf8JsonWriter writer, TrayIconStyle value, JsonSerializerOptions options)
        => writer.WriteStringValue(value == TrayIconStyle.Simple ? "simple" : "buddy");
}
