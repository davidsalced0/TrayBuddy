using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TrayBuddy.Core.Settings;

/// <summary>
/// Reads and writes <see cref="AppSettings"/>. Never throws on a bad file: defaults are used instead.
/// Files from older versions are migrated before they are read (<see cref="SettingsSchema"/>).
/// </summary>
public static class SettingsStore
{
    // Keys are read case-insensitively, as AppSettings is, so migration steps find "NotifyDone" too.
    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    // Written for people to read and edit: "Ctrl+Alt+Shift+K", not "Ctrl+Alt…". The file is local, never put in HTML.
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Parses settings JSON; empty, broken or non-object JSON gives the defaults.</summary>
    public static AppSettings Parse(string? json) => Parse(json, SettingsSchema.Default);

    internal static AppSettings Parse(string? json, SettingsSchema schema)
    {
        try
        {
            if (ParseObject(json) is not { } obj)
            {
                return new AppSettings();
            }

            schema.Migrate(obj);
            return ToSettings(obj);
        }
        catch (JsonException)
        {
            return new AppSettings();
        }
    }

    public static string Serialize(AppSettings settings) => Serialize(settings, SettingsSchema.Default);

    /// <param name="keep">The file being replaced, already migrated: its keys this version doesn't know are kept.</param>
    internal static string Serialize(AppSettings settings, SettingsSchema schema, JsonObject? keep = null)
    {
        var json = new JsonObject(NodeOptions) { [SettingsSchema.VersionKey] = schema.Current };
        foreach (var (key, value) in JsonSerializer.SerializeToNode(settings, AppSettingsJsonContext.Default.AppSettings)!.AsObject())
        {
            json[key] = value?.DeepClone();
        }

        // Written by a newer version, or by hand: not ours to drop.
        foreach (var (key, value) in keep ?? [])
        {
            if (!json.ContainsKey(key))
            {
                json[key] = value?.DeepClone();
            }
        }

        return Write(json);
    }

    /// <summary>
    /// Reads the file for a live reload. A missing file gives the defaults; one that can't be read or
    /// parsed (half written, or a typo while editing by hand) gives false, so the current settings stay.
    /// An older file is migrated in memory only; the next save writes it in the current format.
    /// </summary>
    public static bool TryLoad(string path, out AppSettings settings) => TryLoad(path, SettingsSchema.Default, out settings);

    internal static bool TryLoad(string path, SettingsSchema schema, out AppSettings settings)
    {
        settings = new AppSettings();
        try
        {
            if (!File.Exists(path))
            {
                return true;
            }

            if (ParseObject(File.ReadAllText(path)) is not { } obj)
            {
                return false;
            }

            schema.Migrate(obj);
            settings = ToSettings(obj);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Reads the file at startup. A file from an older version is copied to
    /// <c>settings.v{n}.bak.json</c> and rewritten in the current format; if that fails, the migrated
    /// settings are still used.
    /// </summary>
    public static AppSettings Load(string path) => Load(path, SettingsSchema.Default);

    internal static AppSettings Load(string path, SettingsSchema schema)
    {
        JsonObject? obj;
        try
        {
            obj = File.Exists(path) ? ParseObject(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            obj = null;
        }

        if (obj is null)
        {
            return new AppSettings();
        }

        var version = SettingsSchema.VersionOf(obj);
        schema.Migrate(obj);
        if (version < schema.Current)
        {
            try
            {
                File.Copy(path, BackupPath(path, version), overwrite: true);
                WriteAtomically(path, Write(obj));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The old file stays as it was and is migrated again next time.
            }
        }

        try
        {
            return ToSettings(obj);
        }
        catch (JsonException)
        {
            return new AppSettings();
        }
    }

    /// <summary>Where <see cref="Load(string)"/> keeps a file from schema <paramref name="version"/> before migrating it.</summary>
    public static string BackupPath(string path, int version) =>
        Path.Combine(Path.GetDirectoryName(path)!, $"{Path.GetFileNameWithoutExtension(path)}.v{version}.bak{Path.GetExtension(path)}");

    /// <summary>
    /// Writes through a temp file so a crash never leaves half a settings file. Keys this version
    /// doesn't know (from a newer version, or added by hand) are kept. A file from a newer schema is
    /// never written over, because this version can't know what its format means: then nothing is
    /// written and the result is false.
    /// </summary>
    /// <exception cref="IOException">The file can't be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be read or written.</exception>
    public static bool Save(string path, AppSettings settings) => Save(path, settings, SettingsSchema.Default);

    internal static bool Save(string path, AppSettings settings, SettingsSchema schema)
    {
        JsonObject? existing;
        try
        {
            existing = File.Exists(path) ? ParseObject(File.ReadAllText(path)) : null;
        }
        catch (JsonException)
        {
            existing = null; // a broken file is replaced
        }

        if (existing is not null)
        {
            if (SettingsSchema.VersionOf(existing) > schema.Current)
            {
                return false;
            }

            schema.Migrate(existing);
        }

        WriteAtomically(path, Serialize(settings, schema, existing));
        return true;
    }

    /// <summary>The JSON object in <paramref name="json"/>; null when it's empty or not an object.</summary>
    /// <exception cref="JsonException">The JSON is broken.</exception>
    private static JsonObject? ParseObject(string? json) =>
        string.IsNullOrWhiteSpace(json) ? null : JsonNode.Parse(json, NodeOptions, DocumentOptions) as JsonObject;

    /// <exception cref="JsonException">A value has the wrong type.</exception>
    private static AppSettings ToSettings(JsonObject obj) =>
        obj.Deserialize(AppSettingsJsonContext.Default.AppSettings) ?? new AppSettings();

    private static string Write(JsonObject json)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            json.WriteTo(writer);
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static void WriteAtomically(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: true);
    }
}
