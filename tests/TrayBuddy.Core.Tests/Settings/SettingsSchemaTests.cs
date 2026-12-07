using System.Text.Json.Nodes;
using TrayBuddy.Core.Settings;

namespace TrayBuddy.Core.Tests.Settings;

public sealed class SettingsSchemaTests : IDisposable
{
    // A made-up version 2: version 1 called the done notification "notifyWhenDone".
    private static readonly SettingsSchema RenameInVersion2 = new([
        json =>
        {
            if (json.TryGetPropertyValue("notifyWhenDone", out var value))
            {
                json.Remove("notifyWhenDone");
                json["notifyDone"] = value;
            }
        },
    ]);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "TrayBuddyTests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Theory]
    [InlineData("""{ }""", 1)]
    [InlineData("""{ "schemaVersion": 3 }""", 3)]
    [InlineData("""{ "schemaVersion": 0 }""", 1)]
    [InlineData("""{ "schemaVersion": -2 }""", 1)]
    [InlineData("""{ "schemaVersion": "2" }""", 1)]
    [InlineData("""{ "schemaVersion": null }""", 1)]
    public void A_file_without_a_usable_version_is_version_1(string json, int version) =>
        Assert.Equal(version, SettingsSchema.VersionOf(JsonNode.Parse(json)!.AsObject()));

    [Fact]
    public void The_current_version_counts_the_steps()
    {
        Assert.Equal(1, new SettingsSchema([]).Current);
        Assert.Equal(2, RenameInVersion2.Current);
        Assert.Equal(1, SettingsSchema.Default.Current);
    }

    [Fact]
    public void Steps_run_in_order_from_the_file_version()
    {
        var ran = new List<int>();
        var schema = new SettingsSchema([_ => ran.Add(2), _ => ran.Add(3), _ => ran.Add(4)]);

        var fromOne = new JsonObject();
        schema.Migrate(fromOne);
        Assert.Equal([2, 3, 4], ran);
        Assert.Equal(4, SettingsSchema.VersionOf(fromOne));

        ran.Clear();
        var fromThree = new JsonObject { ["schemaVersion"] = 3 };
        schema.Migrate(fromThree);
        Assert.Equal([4], ran);
        Assert.Equal(4, SettingsSchema.VersionOf(fromThree));
    }

    [Fact]
    public void A_current_or_newer_file_is_left_alone()
    {
        var newer = new JsonObject { ["schemaVersion"] = 9, ["notifyWhenDone"] = false };

        RenameInVersion2.Migrate(newer);

        Assert.Equal(9, SettingsSchema.VersionOf(newer));
        Assert.True(newer.ContainsKey("notifyWhenDone"));
    }

    [Fact]
    public void Settings_are_written_with_the_current_version_first()
    {
        var json = SettingsStore.Serialize(new AppSettings());

        Assert.StartsWith("{\r\n  \"schemaVersion\": 1,", json.ReplaceLineEndings("\r\n"), StringComparison.Ordinal);
        Assert.Contains("\"schemaVersion\": 2", SettingsStore.Serialize(new AppSettings(), RenameInVersion2), StringComparison.Ordinal);
    }

    [Fact]
    public void An_older_file_is_migrated_before_it_is_read()
    {
        Assert.False(SettingsStore.Parse("""{ "notifyWhenDone": false }""", RenameInVersion2).NotifyDone);
        Assert.False(SettingsStore.Parse("""{ "NotifyWhenDone": false }""", RenameInVersion2).NotifyDone);
        Assert.True(SettingsStore.Parse("""{ "schemaVersion": 2, "notifyWhenDone": false }""", RenameInVersion2).NotifyDone);
    }

    [Fact]
    public void Loading_an_older_file_backs_it_up_and_rewrites_it_in_the_current_format()
    {
        var path = Write("""{ "notifyWhenDone": false, "showMemory": false }""");

        var settings = SettingsStore.Load(path, RenameInVersion2);

        Assert.False(settings.NotifyDone);
        Assert.False(settings.ShowMemory);
        Assert.Equal("""{ "notifyWhenDone": false, "showMemory": false }""", File.ReadAllText(SettingsStore.BackupPath(path, 1)));
        var rewritten = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        Assert.Equal(2, SettingsSchema.VersionOf(rewritten));
        Assert.False(rewritten.ContainsKey("notifyWhenDone"));
        Assert.False((bool)rewritten["notifyDone"]!);
        Assert.Equal(Path.Combine(_dir, "settings.v1.bak.json"), SettingsStore.BackupPath(path, 1));
    }

    [Fact]
    public void Loading_a_current_file_changes_nothing_on_disk()
    {
        var path = Write("""{ "schemaVersion": 2, "showMemory": false }""");

        Assert.False(SettingsStore.Load(path, RenameInVersion2).ShowMemory);

        Assert.Equal("""{ "schemaVersion": 2, "showMemory": false }""", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public void A_live_reload_migrates_in_memory_only()
    {
        var path = Write("""{ "notifyWhenDone": false }""");

        Assert.True(SettingsStore.TryLoad(path, RenameInVersion2, out var settings));

        Assert.False(settings.NotifyDone);
        Assert.Equal("""{ "notifyWhenDone": false }""", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public void Saving_keeps_keys_this_version_does_not_know()
    {
        var path = Write("""{ "schemaVersion": 2, "fromANewerVersion": { "a": [1, 2] }, "ShowMemory": true, "notifyDone": true }""");

        Assert.True(SettingsStore.Save(path, new AppSettings { ShowMemory = false }, RenameInVersion2));

        var saved = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        Assert.Equal("""{"a":[1,2]}""", saved["fromANewerVersion"]!.ToJsonString());
        Assert.False((bool)saved["showMemory"]!);
        Assert.False(saved.ContainsKey("ShowMemory"));
        Assert.Equal(2, SettingsSchema.VersionOf(saved));
        Assert.False(SettingsStore.Load(path, RenameInVersion2).ShowMemory);
    }

    [Fact]
    public void Saving_over_an_older_file_migrates_it_first()
    {
        var path = Write("""{ "notifyWhenDone": false, "extra": 1 }""");

        Assert.True(SettingsStore.Save(path, new AppSettings { NotifyDone = true }, RenameInVersion2));

        var saved = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        Assert.False(saved.ContainsKey("notifyWhenDone"));
        Assert.True((bool)saved["notifyDone"]!);
        Assert.Equal(1, (int)saved["extra"]!);
    }

    [Fact]
    public void A_file_from_a_newer_schema_is_read_but_never_written()
    {
        const string newer = """{ "schemaVersion": 3, "showMemory": false, "somethingNew": true }""";
        var path = Write(newer);

        Assert.False(SettingsStore.Load(path, RenameInVersion2).ShowMemory);
        Assert.False(SettingsStore.Save(path, new AppSettings(), RenameInVersion2));

        Assert.Equal(newer, File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public void A_broken_file_is_replaced_when_saving()
    {
        var path = Write("{ \"showMemory\": fal");

        Assert.True(SettingsStore.Save(path, new AppSettings { ShowMemory = false }));

        Assert.False(SettingsStore.Load(path).ShowMemory);
    }

    [Fact]
    public void A_file_written_by_version_1_reads_as_written()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "settings", "settings.v1.json");

        var s = SettingsStore.Parse(File.ReadAllText(path));

        var expected = new AppSettings
        {
            ShowPermissionMode = false,
            ShowCurrentDirectory = false,
            ShowGitBranch = false,
            ShowGitChanges = false,
            ShowMemory = false,
            ShowBackgroundWork = false,
            ShowStepTimer = false,
            ShowDetailIcons = false,
            EndedRetentionSeconds = 120,
            ConfirmExit = false,
            MarkSeenOnTerminalFocus = true,
            RowClickAction = RowClickAction.Window,
            ShortcutEnabled = false,
            Shortcut = "Win+Alt+K",
            TrayIconStyle = TrayIconStyle.Simple,
            AnimateIcon = false,
            NotifyNeedsYou = false,
            NotifyErrors = false,
            NotifyDone = false,
            DoneNotificationMinSeconds = 90,
            NotificationDelaySeconds = 10,
            DoNotDisturbUntil = new DateTimeOffset(2026, 12, 4, 8, 0, 0, TimeSpan.FromHours(1)),
            SetupCompleted = 1,
        };
        Assert.Equal(expected, s);
    }

    private string Write(string json)
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, json);
        return path;
    }
}
