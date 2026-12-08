using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrayBuddy.Core.Settings;

/// <summary>
/// Reads and writes an enum setting by name. A value that isn't known reads as the default, so a
/// typo in <c>settings.json</c> loses only that setting, not all of them (like
/// <see cref="TrayIconStyleConverter"/>).
/// </summary>
internal abstract class NamedEnumConverter<T> : JsonConverter<T>
    where T : struct, Enum
{
    private readonly (string Name, T Value)[] _names;
    private readonly T _fallback;

    protected NamedEnumConverter(T fallback, params (string Name, T Value)[] names)
    {
        _fallback = fallback;
        _names = names;
    }

    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            reader.Skip();
            return _fallback;
        }

        var text = reader.GetString();
        foreach (var (name, value) in _names)
        {
            if (string.Equals(name, text, StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }
        }

        return _fallback;
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        foreach (var (name, known) in _names)
        {
            if (EqualityComparer<T>.Default.Equals(known, value))
            {
                writer.WriteStringValue(name);
                return;
            }
        }

        writer.WriteStringValue(_names[0].Name);
    }
}

/// <summary>Reads and writes <see cref="UpdateMode"/>: "automatic", "download" or "off".</summary>
internal sealed class UpdateModeConverter() : NamedEnumConverter<UpdateMode>(
    UpdateMode.Automatic,
    ("automatic", UpdateMode.Automatic),
    ("download", UpdateMode.DownloadOnly),
    ("off", UpdateMode.Off));

/// <summary>Reads and writes <see cref="UpdateChannel"/>: "stable" or "beta".</summary>
internal sealed class UpdateChannelConverter() : NamedEnumConverter<UpdateChannel>(
    UpdateChannel.Stable,
    ("stable", UpdateChannel.Stable),
    ("beta", UpdateChannel.Beta));

/// <summary>Reads and writes <see cref="AppTheme"/>: "system", "light" or "dark".</summary>
internal sealed class AppThemeConverter() : NamedEnumConverter<AppTheme>(
    AppTheme.System,
    ("system", AppTheme.System),
    ("light", AppTheme.Light),
    ("dark", AppTheme.Dark));
