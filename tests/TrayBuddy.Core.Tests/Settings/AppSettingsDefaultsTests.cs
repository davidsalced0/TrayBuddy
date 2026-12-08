using TrayBuddy.Core.Settings;

namespace TrayBuddy.Core.Tests.Settings;

public sealed class AppSettingsDefaultsTests
{
    [Fact]
    public void A_session_row_shows_only_the_basics_by_default()
    {
        var settings = new AppSettings();

        Assert.True(settings.ShowCurrentDirectory);
        Assert.True(settings.ShowBackgroundWork);
        Assert.True(settings.ShowStepTimer);

        Assert.False(settings.ShowPermissionMode);
        Assert.False(settings.ShowGitBranch);
        Assert.False(settings.ShowGitChanges);
        Assert.False(settings.ShowMemory);
        Assert.False(settings.ShowDetailIcons);
        Assert.False(settings.NeedsGit);
    }

    [Fact]
    public void A_finished_session_counts_as_seen_when_its_terminal_comes_to_the_front_by_default()
    {
        Assert.True(new AppSettings().MarkSeenOnTerminalFocus);
    }

    [Fact]
    public void Settings_saved_by_an_earlier_version_keep_their_values()
    {
        var settings = SettingsStore.Parse("""{ "showMemory": true, "showDetailIcons": true, "markSeenOnTerminalFocus": false }""");

        Assert.True(settings.ShowMemory);
        Assert.True(settings.ShowDetailIcons);
        Assert.False(settings.MarkSeenOnTerminalFocus);
    }
}
