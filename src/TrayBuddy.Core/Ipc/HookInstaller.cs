using System.Text.Json;
using System.Text.Json.Nodes;
using TrayBuddy.Core.Events;

namespace TrayBuddy.Core.Ipc;

public enum HookInstallState
{
    /// <summary>None of our entries are present.</summary>
    NotInstalled,

    /// <summary>Every subscribed event points at the expected executable.</summary>
    Installed,

    /// <summary>Some entries are missing or point at another path: run install again (repair).</summary>
    NeedsRepair,
}

/// <summary>
/// Registers TrayBuddy.Hook.exe in a Claude Code settings file (normally the user's
/// <c>~/.claude/settings.json</c>, so it applies to every session on the machine).
/// Merges: other settings and other hooks are left exactly as they are. Our entries are
/// recognized by the executable name in their command.
/// </summary>
public static class HookInstaller
{
    public const string ExecutableName = "TrayBuddy.Hook.exe";
    public const int TimeoutSeconds = 5;

    private static readonly JsonDocumentOptions ReadOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    /// <summary>~/.claude/settings.json</summary>
    public static string UserSettingsPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json");

    /// <summary>
    /// The hook command for <paramref name="exePath"/>. Claude Code runs hook commands through
    /// Git Bash on Windows, so the path uses forward slashes inside double quotes.
    /// </summary>
    public static string CommandFor(string exePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        return "\"" + Path.GetFullPath(exePath).Replace('\\', '/') + "\"";
    }

    /// <summary>Returns <paramref name="settingsJson"/> with our hook registered for every subscribed event.</summary>
    public static string Install(string? settingsJson, string exePath)
    {
        var root = Parse(settingsJson);
        var hooks = RemoveOurs(root);
        var command = CommandFor(exePath);

        foreach (var evt in HookEventNames.Subscribed)
        {
            var entry = new JsonObject
            {
                ["type"] = "command",
                ["command"] = command,
                ["timeout"] = TimeoutSeconds,
            };
            var group = new JsonObject();
            if (HookEventNames.WithToolMatcher.Contains(evt))
            {
                group["matcher"] = "*";
            }

            group["hooks"] = new JsonArray(entry);

            if (hooks[evt] is not JsonArray groups)
            {
                groups = [];
                hooks[evt] = groups;
            }

            groups.Add((JsonNode)group);
        }

        return root.ToJsonString(WriteOptions);
    }

    /// <summary>Returns <paramref name="settingsJson"/> without any of our hook entries.</summary>
    public static string Uninstall(string? settingsJson)
    {
        var root = Parse(settingsJson);
        var hooks = RemoveOurs(root);
        if (hooks.Count == 0)
        {
            root.Remove("hooks");
        }

        return root.ToJsonString(WriteOptions);
    }

    public static HookInstallState Check(string? settingsJson, string exePath)
    {
        JsonObject root;
        try
        {
            root = Parse(settingsJson);
        }
        catch (JsonException)
        {
            return HookInstallState.NotInstalled;
        }

        var expected = CommandFor(exePath);
        var ours = 0;
        var correct = 0;
        if (root["hooks"] is JsonObject hooks)
        {
            foreach (var (evt, groups) in hooks)
            {
                foreach (var cmd in Commands(groups).Where(IsOurs))
                {
                    ours++;
                    if (string.Equals(cmd, expected, StringComparison.OrdinalIgnoreCase) && HookEventNames.Subscribed.Contains(evt))
                    {
                        correct++;
                    }
                }
            }
        }

        if (ours == 0)
        {
            return HookInstallState.NotInstalled;
        }

        return ours == correct && correct == HookEventNames.Subscribed.Count ? HookInstallState.Installed : HookInstallState.NeedsRepair;
    }

    /// <summary>
    /// Installs into a settings file, first copying it into <paramref name="backupDirectory"/>
    /// (<see cref="ClaudeSettingsBackup"/>). Returns the backup path, if any.
    /// </summary>
    public static string? InstallToFile(string settingsPath, string exePath, string backupDirectory) =>
        Rewrite(settingsPath, backupDirectory, json => Install(json, exePath));

    /// <summary>
    /// Uninstalls from a settings file, first copying it into <paramref name="backupDirectory"/>
    /// (<see cref="ClaudeSettingsBackup"/>). Returns the backup path, if any.
    /// </summary>
    public static string? UninstallFromFile(string settingsPath, string backupDirectory) =>
        File.Exists(settingsPath) ? Rewrite(settingsPath, backupDirectory, Uninstall) : null;

    private static string? Rewrite(string settingsPath, string backupDirectory, Func<string?, string> change)
    {
        string? current = File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null;
        var updated = change(current); // throws on invalid JSON before anything is touched

        string? backup = null;
        if (current is not null)
        {
            backup = ClaudeSettingsBackup.Write(settingsPath, backupDirectory, DateTime.Now);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!);
        var tmp = settingsPath + ".tmp";
        File.WriteAllText(tmp, updated + Environment.NewLine);
        File.Move(tmp, settingsPath, overwrite: true);
        return backup;
    }

    private static JsonObject Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        return JsonNode.Parse(json, documentOptions: ReadOptions) as JsonObject
            ?? throw new JsonException("Claude Code settings must be a JSON object.");
    }

    /// <summary>Removes our entries (and groups/events left empty). Returns the "hooks" object.</summary>
    private static JsonObject RemoveOurs(JsonObject root)
    {
        if (root["hooks"] is not JsonObject hooks)
        {
            hooks = [];
            root["hooks"] = hooks;
        }

        foreach (var evt in hooks.Select(p => p.Key).ToList())
        {
            if (hooks[evt] is not JsonArray groups)
            {
                continue;
            }

            for (var g = groups.Count - 1; g >= 0; g--)
            {
                if (groups[g] is not JsonObject group || group["hooks"] is not JsonArray entries)
                {
                    continue;
                }

                for (var i = entries.Count - 1; i >= 0; i--)
                {
                    if (entries[i] is JsonObject e && e["command"] is JsonValue v && v.TryGetValue<string>(out var cmd) && IsOurs(cmd))
                    {
                        entries.RemoveAt(i);
                    }
                }

                if (entries.Count == 0)
                {
                    groups.RemoveAt(g);
                }
            }

            if (groups.Count == 0)
            {
                hooks.Remove(evt);
            }
        }

        return hooks;
    }

    private static IEnumerable<string> Commands(JsonNode? groups)
    {
        if (groups is not JsonArray array)
        {
            yield break;
        }

        foreach (var group in array.OfType<JsonObject>())
        {
            if (group["hooks"] is not JsonArray entries)
            {
                continue;
            }

            foreach (var e in entries.OfType<JsonObject>())
            {
                if (e["command"] is JsonValue v && v.TryGetValue<string>(out var cmd))
                {
                    yield return cmd;
                }
            }
        }
    }

    private static bool IsOurs(string command) => command.Contains(ExecutableName, StringComparison.OrdinalIgnoreCase);
}
