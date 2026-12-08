using TrayBuddy.Core.Settings;

namespace TrayBuddy.Core.Tests.Settings;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "TrayBuddyTests-" + Guid.NewGuid().ToString("N"));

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
        var s = SettingsStore.Parse("""{ "showMemory": true, "confirmExit": false, "somethingNew": 1 }""");

        Assert.True(s.ShowMemory);
        Assert.False(s.ConfirmExit);
        Assert.False(s.ShowPermissionMode);
        Assert.True(s.ShowCurrentDirectory);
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
        var s = SettingsStore.Parse("""{ "rowClickAction": "window", "markSeenOnTerminalFocus": false, "notifyDone": false, "doneNotificationMinSeconds": 90, "doNotDisturbUntil": "2026-12-04T08:00:00+01:00" }""");

        Assert.Equal(RowClickAction.Window, s.RowClickAction);
        Assert.False(s.MarkSeenOnTerminalFocus);
        Assert.True(new AppSettings().MarkSeenOnTerminalFocus);
        Assert.False(s.NotifyDone);
        Assert.True(s.NotifyNeedsYou);
        Assert.Equal(90, s.DoneNotificationMinSeconds);
        Assert.Equal(new DateTimeOffset(2026, 12, 4, 8, 0, 0, TimeSpan.FromHours(1)), s.DoNotDisturbUntil);

        var json = SettingsStore.Serialize(new AppSettings { RowClickAction = RowClickAction.None });
        Assert.Contains("\"rowClickAction\": \"none\"", json, StringComparison.Ordinal);
        Assert.Equal(RowClickAction.Tab, new AppSettings().RowClickAction);
    }

    [Fact]
    public void The_tray_icon_style_is_written_by_name()
    {
        Assert.Equal(TrayIconStyle.Buddy, SettingsStore.Parse("{}").TrayIconStyle);
        Assert.Equal(TrayIconStyle.Buddy, SettingsStore.Parse("""{ "trayIconStyle": "buddy" }""").TrayIconStyle);
        Assert.Equal(TrayIconStyle.Simple, SettingsStore.Parse("""{ "trayIconStyle": "simple" }""").TrayIconStyle);

        var json = SettingsStore.Serialize(new AppSettings { TrayIconStyle = TrayIconStyle.Simple });
        Assert.Contains("\"trayIconStyle\": \"simple\"", json, StringComparison.Ordinal);
        Assert.Contains("\"trayIconStyle\": \"buddy\"", SettingsStore.Serialize(new AppSettings()), StringComparison.Ordinal);
    }

    [Fact]
    public void The_old_dynamic_name_and_unknown_styles_read_as_the_buddy_without_losing_other_settings()
    {
        var old = SettingsStore.Parse("""{ "trayIconStyle": "dynamic", "animateIcon": false }""");
        Assert.Equal(TrayIconStyle.Buddy, old.TrayIconStyle);
        Assert.False(old.AnimateIcon);

        var odd = SettingsStore.Parse("""{ "trayIconStyle": "nonsense", "animateIcon": false }""");
        Assert.Equal(TrayIconStyle.Buddy, odd.TrayIconStyle);
        Assert.False(odd.AnimateIcon);
    }

    [Fact]
    public void New_settings_have_their_defaults()
    {
        var s = SettingsStore.Parse("{}");

        Assert.True(s.AnimateIcon);
        Assert.Equal(30, s.EndedRetentionSeconds);
        Assert.Equal(30, s.DoneNotificationMinSeconds);
        Assert.Equal(5, s.NotificationDelaySeconds);
    }

    [Theory]
    [InlineData(-5, 0, 0, 0)]
    [InlineData(100000, 60, 600, 600)]
    [InlineData(45, 45, 45, 45)]
    public void Numbers_are_kept_within_their_ranges(int written, int delay, int done, int retention)
    {
        var s = SettingsStore.Parse($$"""{ "notificationDelaySeconds": {{written}}, "doneNotificationMinSeconds": {{written}}, "endedRetentionSeconds": {{written}} }""");

        Assert.Equal((delay, done, retention), (s.NotificationDelaySeconds, s.DoneNotificationMinSeconds, s.EndedRetentionSeconds));
        Assert.Equal(delay, (new AppSettings() with { NotificationDelaySeconds = written }).NotificationDelaySeconds);
    }

    [Fact]
    public void A_live_reload_rejects_a_file_it_cannot_parse()
    {
        var path = Path.Combine(_dir, "settings.json");
        Assert.True(SettingsStore.TryLoad(path, out var missing));
        Assert.Equal(new AppSettings(), missing);

        Directory.CreateDirectory(_dir);
        foreach (var broken in new[] { "", "{ \"showMemory\": fal", "null" })
        {
            File.WriteAllText(path, broken);
            Assert.False(SettingsStore.TryLoad(path, out _));
        }

        File.WriteAllText(path, "{ \"showMemory\": false }");
        Assert.True(SettingsStore.TryLoad(path, out var read));
        Assert.False(read.ShowMemory);
    }

    [Fact]
    public void Loading_a_missing_file_gives_the_defaults() =>
        Assert.Equal(new AppSettings(), SettingsStore.Load(Path.Combine(_dir, "nope.json")));

    [Fact]
    public void Git_is_only_needed_when_a_git_setting_is_on()
    {
        Assert.False(new AppSettings().NeedsGit);
        Assert.True(new AppSettings { ShowGitBranch = true }.NeedsGit);
        Assert.True(new AppSettings { ShowGitChanges = true }.NeedsGit);
    }
}
