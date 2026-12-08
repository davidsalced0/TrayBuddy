using TrayBuddy.Core.Ipc;

namespace TrayBuddy.Core.Tests.Ipc;

public sealed class ClaudeSettingsBackupTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("traybuddy-test-");

    private string Settings => Path.Combine(_dir.FullName, "settings.json");

    private string Backups => Path.Combine(_dir.FullName, "backups");

    public void Dispose() => _dir.Delete(recursive: true);

    [Fact]
    public void A_backup_is_a_copy_named_after_the_time_in_its_own_folder()
    {
        File.WriteAllText(Settings, """{ "model": "opus" }""");

        var backup = ClaudeSettingsBackup.Write(Settings, Backups, new DateTime(2026, 12, 8, 14, 2, 5, 123));

        Assert.Equal(Path.Combine(Backups, "claude-settings-20261208-140205-123.json"), backup);
        Assert.Equal("""{ "model": "opus" }""", File.ReadAllText(backup));
    }

    [Fact]
    public void Only_the_newest_backups_are_kept()
    {
        File.WriteAllText(Settings, "{}");
        var start = new DateTime(2026, 12, 1, 9, 0, 0);
        for (var i = 0; i < ClaudeSettingsBackup.Kept + 3; i++)
        {
            ClaudeSettingsBackup.Write(Settings, Backups, start.AddDays(i));
        }

        var kept = Directory.GetFiles(Backups).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(ClaudeSettingsBackup.Kept, kept.Length);
        Assert.Equal("claude-settings-20261204-090000-000.json", kept[0]);
        Assert.Equal("claude-settings-20261208-090000-000.json", kept[^1]);
    }

    [Fact]
    public void Other_files_in_the_folder_are_left_alone()
    {
        File.WriteAllText(Settings, "{}");
        Directory.CreateDirectory(Backups);
        File.WriteAllText(Path.Combine(Backups, "notes.txt"), "mine");
        File.WriteAllText(Path.Combine(Backups, "settings.json.bak-20261201-090000"), "{}");

        for (var i = 0; i < ClaudeSettingsBackup.Kept + 1; i++)
        {
            ClaudeSettingsBackup.Write(Settings, Backups, new DateTime(2026, 12, 8, 9, 0, i));
        }

        Assert.True(File.Exists(Path.Combine(Backups, "notes.txt")));
        Assert.True(File.Exists(Path.Combine(Backups, "settings.json.bak-20261201-090000")));
        Assert.Equal(ClaudeSettingsBackup.Kept, Directory.GetFiles(Backups, "claude-settings-*.json").Length);
    }
}
