using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrayBuddy.Core.Settings;

/// <summary>
/// What the app records about itself in <c>state.json</c> (PLAN.md §10.4): not choices the user
/// makes, so it's kept out of <c>settings.json</c>. Kept when the app is uninstalled, like the settings.
/// </summary>
public sealed record AppState
{
    /// <summary>The version that ran last; null until a version that records it has run.</summary>
    public string? LastRunVersion { get; set; }

    /// <summary>The first version that recorded a run for this user.</summary>
    public string? FirstInstalledVersion { get; set; }

    /// <summary>When the app last finished looking for a new version, found or not (PLAN.md §10.6).</summary>
    public DateTimeOffset? LastUpdateCheck { get; set; }

    /// <summary>Keys from a newer version, written back unchanged.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; set; }
}

/// <summary>How the running version relates to the one that ran before it.</summary>
/// <param name="Previous">The version that ran last; null when none was recorded.</param>
/// <param name="Current">The running version.</param>
public sealed record VersionChange(string? Previous, string Current)
{
    /// <summary>No version was recorded: a new install, or an install from before <c>state.json</c>.</summary>
    public bool IsFirstRun => Previous is null;

    /// <summary>Another version ran last: an update, or going back to an older version.</summary>
    public bool IsChanged => Previous is not null && Previous != Current;
}

/// <summary>Reads and writes <see cref="AppState"/>. A missing or broken file gives an empty state.</summary>
public static class AppStateStore
{
    public static AppState Load(string path)
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize(File.ReadAllText(path), AppStateJsonContext.Default.AppState) ?? new AppState()
                : new AppState();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new AppState();
        }
    }

    /// <summary>Writes through a temp file so a crash never leaves half a file.</summary>
    /// <exception cref="IOException">The file can't be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be written.</exception>
    public static void Save(string path, AppState state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(state, AppStateJsonContext.Default.AppState));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>
    /// Records that <paramref name="version"/> is running and says what ran before it. Called once at
    /// startup, before anything that depends on the version change.
    /// </summary>
    /// <exception cref="IOException">The file can't be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be written.</exception>
    public static VersionChange RecordRun(string path, string version)
    {
        var state = Load(path);
        var change = new VersionChange(state.LastRunVersion, version);
        var updated = state with { LastRunVersion = version, FirstInstalledVersion = state.FirstInstalledVersion ?? version };
        if (updated.LastRunVersion != state.LastRunVersion || updated.FirstInstalledVersion != state.FirstInstalledVersion)
        {
            Save(path, updated);
        }

        return change;
    }

    /// <summary>Records when the app last looked for a new version, keeping everything else in the file.</summary>
    /// <exception cref="IOException">The file can't be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The file can't be written.</exception>
    public static void RecordUpdateCheck(string path, DateTimeOffset when) =>
        Save(path, Load(path) with { LastUpdateCheck = when });
}

/// <summary>The app's version.</summary>
public static class AppVersion
{
    /// <summary>
    /// This build's version, which MinVer takes from the latest git tag (PLAN.md §10.3): "0.2.0", or
    /// "0.2.1-alpha.0.3" between releases. The "+commit" part is left out.
    /// </summary>
    public static string Current { get; } =
        typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppState))]
internal sealed partial class AppStateJsonContext : JsonSerializerContext;
