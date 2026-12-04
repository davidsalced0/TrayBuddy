using ClaudeTray.Core.Settings;

namespace ClaudeTray.Core.Tests.Settings;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ClaudeTrayTests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{ not json")]
    [InlineData("[1, 2]")]
    [InlineData("null")]
    public void Empty_or_broken_json_gives_the_defaults(string? json) =>
        Assert.Equal(new AppSettings(), SettingsStore.Parse(json));

    [Fact]
    public void Missing_keys_keep_their_defaults_and_known_keys_apply()
    {
        var s = SettingsStore.Parse("""{ "showMemory": false, "confirmExit": false, "somethingNew": 1 }""");

        Assert.False(s.ShowMemory);
        Assert.False(s.ConfirmExit);
        Assert.True(s.ShowPermissionMode);
        Assert.True(s.ShowGitChanges);
    }

    [Fact]
    public void Comments_and_trailing_commas_are_tolerated()
    {
        var s = SettingsStore.Parse("{ // hide it\n \"showGitBranch\": false, }");

        Assert.False(s.ShowGitBranch);
    }

    [Fact]
    public void Settings_round_trip_through_a_file()
    {
        var path = Path.Combine(_dir, "nested", "settings.json");
        var wanted = new AppSettings { ShowPermissionMode = false, ShowMemory = false, ConfirmExit = false };

        SettingsStore.Save(path, wanted);

        Assert.Equal(wanted, SettingsStore.Load(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Notification_settings_and_row_click_action_are_read_and_written_as_documented()
    {
        var s = SettingsStore.Parse("""{ "rowClickAction": "window", "markSeenOnTerminalFocus": true, "notifyDone": false, "doneNotificationMinSeconds": 90, "doNotDisturbUntil": "2026-12-04T08:00:00+01:00" }""");

        Assert.Equal(RowClickAction.Window, s.RowClickAction);
        Assert.True(s.MarkSeenOnTerminalFocus);
        Assert.False(new AppSettings().MarkSeenOnTerminalFocus);
        Assert.False(s.NotifyDone);
        Assert.True(s.NotifyNeedsYou);
        Assert.Equal(90, s.DoneNotificationMinSeconds);
        Assert.Equal(new DateTimeOffset(2026, 12, 4, 8, 0, 0, TimeSpan.FromHours(1)), s.DoNotDisturbUntil);

        var json = SettingsStore.Serialize(new AppSettings { RowClickAction = RowClickAction.None });
        Assert.Contains("\"rowClickAction\": \"none\"", json, StringComparison.Ordinal);
        Assert.Equal(RowClickAction.Tab, new AppSettings().RowClickAction);
    }

    [Fact]
    public void Loading_a_missing_file_gives_the_defaults() =>
        Assert.Equal(new AppSettings(), SettingsStore.Load(Path.Combine(_dir, "nope.json")));

    [Fact]
    public void Git_is_only_needed_when_a_git_setting_is_on()
    {
        Assert.True(new AppSettings().NeedsGit);
        Assert.False(new AppSettings { ShowGitBranch = false, ShowGitChanges = false }.NeedsGit);
    }
}
