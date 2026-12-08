using System.Text.Json;
using System.Text.Json.Nodes;
using TrayBuddy.Core.Events;
using TrayBuddy.Core.Ipc;

namespace TrayBuddy.Core.Tests.Ipc;

public class HookInstallerTests
{
    private const string Exe = @"C:\Users\u\AppData\Local\TrayBuddy\hook\TrayBuddy.Hook.exe";

    private const string ExistingSettings = """
        {
          "model": "opus",
          "permissions": { "allow": ["Bash(git:*)"] },
          "hooks": {
            "Stop": [ { "hooks": [ { "type": "command", "command": "notify-send done" } ] } ],
            "PreToolUse": [ { "matcher": "Bash", "hooks": [ { "type": "command", "command": "guard.sh" } ] } ]
          }
        }
        """;

    [Fact]
    public void Install_registers_every_subscribed_event()
    {
        var hooks = JsonNode.Parse(HookInstaller.Install(null, Exe))!["hooks"]!.AsObject();

        Assert.Equal(HookEventNames.Subscribed.Order(), hooks.Select(h => h.Key).Order());
        var pre = hooks["PreToolUse"]![0]!;
        Assert.Equal("*", (string?)pre["matcher"]);
        Assert.Equal("\"C:/Users/u/AppData/Local/TrayBuddy/hook/TrayBuddy.Hook.exe\"", (string?)pre["hooks"]![0]!["command"]);
        Assert.Null(hooks["Stop"]![0]!["matcher"]);
    }

    [Fact]
    public void Install_keeps_other_settings_and_hooks()
    {
        var root = JsonNode.Parse(HookInstaller.Install(ExistingSettings, Exe))!;

        Assert.Equal("opus", (string?)root["model"]);
        Assert.Equal("Bash(git:*)", (string?)root["permissions"]!["allow"]![0]);
        var stop = root["hooks"]!["Stop"]!.AsArray();
        Assert.Equal(2, stop.Count);
        Assert.Equal("notify-send done", (string?)stop[0]!["hooks"]![0]!["command"]);
        Assert.Equal("guard.sh", (string?)root["hooks"]!["PreToolUse"]![0]!["hooks"]![0]!["command"]);
    }

    [Fact]
    public void Installing_twice_does_not_duplicate()
    {
        var once = HookInstaller.Install(ExistingSettings, Exe);

        Assert.Equal(once, HookInstaller.Install(once, Exe));
    }

    [Fact]
    public void Uninstall_restores_the_original_hooks()
    {
        var roundTrip = HookInstaller.Uninstall(HookInstaller.Install(ExistingSettings, Exe));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(ExistingSettings), JsonNode.Parse(roundTrip)));
    }

    [Fact]
    public void Uninstall_removes_an_empty_hooks_object()
    {
        var root = JsonNode.Parse(HookInstaller.Uninstall(HookInstaller.Install("""{"model":"opus"}""", Exe)))!.AsObject();

        Assert.False(root.ContainsKey("hooks"));
    }

    [Fact]
    public void Check_reports_install_state()
    {
        Assert.Equal(HookInstallState.NotInstalled, HookInstaller.Check(ExistingSettings, Exe));
        Assert.Equal(HookInstallState.NotInstalled, HookInstaller.Check(null, Exe));
        Assert.Equal(HookInstallState.NotInstalled, HookInstaller.Check("not json", Exe));

        var installed = HookInstaller.Install(ExistingSettings, Exe);
        Assert.Equal(HookInstallState.Installed, HookInstaller.Check(installed, Exe));
        Assert.Equal(HookInstallState.NeedsRepair, HookInstaller.Check(installed, @"D:\moved\TrayBuddy.Hook.exe"));

        var partial = JsonNode.Parse(installed)!;
        partial["hooks"]!.AsObject().Remove("Stop");
        Assert.Equal(HookInstallState.NeedsRepair, HookInstaller.Check(partial.ToJsonString(), Exe));
    }

    [Fact]
    public void Tolerates_comments_and_trailing_commas()
    {
        var installed = HookInstaller.Install("""{ // mine\n "model": "opus", }""".Replace("\\n", "\n", StringComparison.Ordinal), Exe);

        Assert.Equal("opus", (string?)JsonNode.Parse(installed)!["model"]);
    }

    [Fact]
    public void Rejects_non_object_settings_without_changing_anything()
    {
        Assert.ThrowsAny<JsonException>(() => HookInstaller.Install("[1,2]", Exe));
    }

    [Fact]
    public void File_install_writes_a_backup_and_uninstall_restores()
    {
        var dir = Directory.CreateTempSubdirectory("traybuddy-test-");
        try
        {
            var path = Path.Combine(dir.FullName, ".claude", "settings.json");
            var backups = Path.Combine(dir.FullName, "TrayBuddy", "backups");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, ExistingSettings);

            var backup = HookInstaller.InstallToFile(path, Exe, backups);

            Assert.NotNull(backup);
            Assert.Equal(backups, Path.GetDirectoryName(backup));
            Assert.Equal(ExistingSettings, File.ReadAllText(backup));
            Assert.Equal(["settings.json"], Directory.GetFiles(Path.GetDirectoryName(path)!).Select(Path.GetFileName));
            Assert.Equal(HookInstallState.Installed, HookInstaller.Check(File.ReadAllText(path), Exe));

            HookInstaller.UninstallFromFile(path, backups);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(ExistingSettings), JsonNode.Parse(File.ReadAllText(path))));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void File_install_creates_missing_settings()
    {
        var dir = Directory.CreateTempSubdirectory("traybuddy-test-");
        try
        {
            var path = Path.Combine(dir.FullName, ".claude", "settings.json");

            Assert.Null(HookInstaller.InstallToFile(path, Exe, Path.Combine(dir.FullName, "backups")));
            Assert.False(Directory.Exists(Path.Combine(dir.FullName, "backups")));
            Assert.Equal(HookInstallState.Installed, HookInstaller.Check(File.ReadAllText(path), Exe));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
