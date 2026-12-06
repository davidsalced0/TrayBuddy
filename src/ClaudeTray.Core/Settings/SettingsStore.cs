using System.Text.Json;

namespace ClaudeTray.Core.Settings;

/// <summary>Reads and writes <see cref="AppSettings"/>. Never throws on a bad file: defaults are used instead.</summary>
public static class SettingsStore
{
    /// <summary>Parses settings JSON; empty, broken or non-object JSON gives the defaults.</summary>
    public static AppSettings Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new AppSettings();
        }

        try
        {
            return JsonSerializer.Deserialize(json, AppSettingsJsonContext.Default.AppSettings) ?? new AppSettings();
        }
        catch (JsonException)
        {
            return new AppSettings();
        }
    }

    // Written for people to read and edit: "Ctrl+Alt+Shift+K", not "Ctrl+Alt…". The file is local, never put in HTML.
    private static readonly AppSettingsJsonContext Writer = new(new JsonSerializerOptions(AppSettingsJsonContext.Default.Options)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    public static string Serialize(AppSettings settings) =>
        JsonSerializer.Serialize(settings, Writer.AppSettings);

    /// <summary>
    /// Reads the file for a live reload. A missing file gives the defaults; one that can't be read or
    /// parsed (half written, or a typo while editing by hand) gives false, so the current settings stay.
    /// </summary>
    public static bool TryLoad(string path, out AppSettings settings)
    {
        settings = new AppSettings();
        try
        {
            if (!File.Exists(path))
            {
                return true;
            }

            if (JsonSerializer.Deserialize(File.ReadAllText(path), AppSettingsJsonContext.Default.AppSettings) is not { } read)
            {
                return false;
            }

            settings = read;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static AppSettings Load(string path)
    {
        try
        {
            return File.Exists(path) ? Parse(File.ReadAllText(path)) : new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    /// <summary>Writes through a temp file so a crash never leaves half a settings file.</summary>
    public static void Save(string path, AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, Serialize(settings));
        File.Move(temp, path, overwrite: true);
    }
}
