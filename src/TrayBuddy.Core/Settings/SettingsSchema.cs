using System.Text.Json.Nodes;

namespace TrayBuddy.Core.Settings;

/// <summary>
/// The format of <c>settings.json</c> (PLAN.md §10.4): an integer in the file's <c>schemaVersion</c> key,
/// separate from the app version and raised only when the format changes. A file without one is
/// version 1. Older files are brought up to date on the raw JSON, one step at a time, before they
/// are read.
/// </summary>
internal sealed class SettingsSchema
{
    public const string VersionKey = "schemaVersion";

    private readonly IReadOnlyList<Action<JsonObject>> _steps;

    /// <param name="steps">In order: the first turns a version 1 file into version 2, and so on.</param>
    public SettingsSchema(IReadOnlyList<Action<JsonObject>> steps) => _steps = steps;

    /// <summary>
    /// The real steps. To change the format, add a step here (it raises <see cref="Current"/>), and a
    /// test that runs it on a file written by the previous version (tests/fixtures/settings).
    /// </summary>
    public static SettingsSchema Default { get; } = new([]);

    /// <summary>The version this build writes.</summary>
    public int Current => _steps.Count + 1;

    /// <summary>The version a file says it has; 1 when it says nothing usable.</summary>
    public static int VersionOf(JsonObject json) =>
        json.TryGetPropertyValue(VersionKey, out var node)
        && node is JsonValue value
        && value.TryGetValue<int>(out var version)
        && version >= 1
            ? version
            : 1;

    /// <summary>Brings an older file up to <see cref="Current"/> in place. A newer file is left as it is.</summary>
    public void Migrate(JsonObject json)
    {
        for (var version = VersionOf(json); version < Current; version++)
        {
            _steps[version - 1](json);
            json[VersionKey] = version + 1;
        }
    }
}
