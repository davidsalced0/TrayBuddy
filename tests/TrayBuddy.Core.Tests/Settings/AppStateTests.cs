using System.Text.Json.Nodes;
using TrayBuddy.Core.Settings;

namespace TrayBuddy.Core.Tests.Settings;

public sealed class AppStateTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "TrayBuddyTests-" + Guid.NewGuid().ToString("N"));

    private string StatePath => Path.Combine(_dir, "state.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void The_first_run_is_recorded_as_the_first_and_last_version()
    {
        var change = AppStateStore.RecordRun(StatePath, "0.1.0");

        Assert.True(change.IsFirstRun);
        Assert.False(change.IsChanged);
        var state = AppStateStore.Load(StatePath);
        Assert.Equal("0.1.0", state.LastRunVersion);
        Assert.Equal("0.1.0", state.FirstInstalledVersion);
    }

    [Fact]
    public void Running_the_same_version_again_is_no_change_and_writes_nothing()
    {
        AppStateStore.RecordRun(StatePath, "0.1.0");
        var written = File.GetLastWriteTimeUtc(StatePath);
        File.SetLastWriteTimeUtc(StatePath, written.AddMinutes(-5));

        var change = AppStateStore.RecordRun(StatePath, "0.1.0");

        Assert.False(change.IsFirstRun);
        Assert.False(change.IsChanged);
        Assert.Equal(written.AddMinutes(-5), File.GetLastWriteTimeUtc(StatePath));
    }

    [Fact]
    public void Another_version_is_a_change_from_the_last_one_and_keeps_the_first()
    {
        AppStateStore.RecordRun(StatePath, "0.1.0");
        AppStateStore.RecordRun(StatePath, "0.2.0");

        var change = AppStateStore.RecordRun(StatePath, "0.3.0-beta.1");

        Assert.True(change.IsChanged);
        Assert.Equal("0.2.0", change.Previous);
        Assert.Equal("0.3.0-beta.1", change.Current);
        Assert.Equal("0.1.0", AppStateStore.Load(StatePath).FirstInstalledVersion);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ broken")]
    [InlineData("[]")]
    public void A_broken_file_is_an_empty_state(string json)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(StatePath, json);

        Assert.Equal(new AppState().LastRunVersion, AppStateStore.Load(StatePath).LastRunVersion);
        Assert.True(AppStateStore.RecordRun(StatePath, "0.1.0").IsFirstRun);
    }

    [Fact]
    public void Keys_from_a_newer_version_are_written_back()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(StatePath, """{ "lastRunVersion": "0.9.0", "skippedVersion": "0.8.0", "lastCheck": { "at": 1 } }""");

        AppStateStore.RecordRun(StatePath, "0.5.0");

        var saved = JsonNode.Parse(File.ReadAllText(StatePath))!.AsObject();
        Assert.Equal("0.5.0", (string?)saved["lastRunVersion"]);
        Assert.Equal("0.8.0", (string?)saved["skippedVersion"]);
        Assert.Equal("""{"at":1}""", saved["lastCheck"]!.ToJsonString());
    }

    [Fact]
    public void The_last_update_check_is_recorded_without_touching_the_rest()
    {
        AppStateStore.RecordRun(StatePath, "0.2.0");
        var when = new DateTimeOffset(2026, 12, 8, 14, 2, 0, TimeSpan.FromHours(1));

        AppStateStore.RecordUpdateCheck(StatePath, when);

        var state = AppStateStore.Load(StatePath);
        Assert.Equal(when, state.LastUpdateCheck);
        Assert.Equal("0.2.0", state.LastRunVersion);
        Assert.Equal("0.2.0", state.FirstInstalledVersion);
        Assert.Contains("\"lastUpdateCheck\"", File.ReadAllText(StatePath), StringComparison.Ordinal);
    }

    [Fact]
    public void The_version_is_the_one_minver_set_without_the_commit()
    {
        Assert.DoesNotContain('+', AppVersion.Current);
        Assert.Matches(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$", AppVersion.Current);
    }
}
