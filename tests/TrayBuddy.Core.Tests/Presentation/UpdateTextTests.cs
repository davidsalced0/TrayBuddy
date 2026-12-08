using TrayBuddy.Core.Presentation;
using TrayBuddy.Core.Settings;

namespace TrayBuddy.Core.Tests.Presentation;

public sealed class UpdateTextTests
{
    // Noon local time, so "an hour ago" is still today in every time zone.
    private static readonly DateTimeOffset Now = new(new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Local));

    [Fact]
    public void A_ready_version_says_when_it_installs_for_each_mode()
    {
        var automatic = UpdateText.Card(UpdateStatus.Ready, UpdateMode.Automatic, "0.3.0", 100, Now, Now);
        var download = UpdateText.Card(UpdateStatus.Ready, UpdateMode.DownloadOnly, "0.3.0", 100, Now, Now);
        var off = UpdateText.Card(UpdateStatus.Ready, UpdateMode.Off, "0.3.0", 100, Now, Now);

        Assert.Equal("Version 0.3.0 is ready", automatic.Title);
        Assert.Equal("It installs when Tray Buddy exits.", automatic.Description);
        Assert.Equal("Select Restart to update when you're ready.", download.Description);
        Assert.Equal("Select Restart to update when you're ready.", off.Description);
    }

    [Fact]
    public void Up_to_date_says_when_it_last_checked()
    {
        var card = UpdateText.Card(UpdateStatus.Idle, UpdateMode.Automatic, null, 0, Now.AddHours(-1), Now);

        Assert.Equal("You're up to date", card.Title);
        Assert.StartsWith("Last checked today at ", card.Description, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(UpdateMode.Automatic, "Not checked yet")]
    [InlineData(UpdateMode.DownloadOnly, "Not checked yet")]
    [InlineData(UpdateMode.Off, "Updates are off")]
    public void Never_checked_depends_on_whether_it_checks_on_its_own(UpdateMode mode, string title) =>
        Assert.Equal(title, UpdateText.Card(UpdateStatus.Idle, mode, null, 0, null, Now).Title);

    [Fact]
    public void Downloading_shows_the_version_and_the_percent_within_range()
    {
        Assert.Equal(new UpdateCard("Downloading version 0.3.0…", "42 %"), UpdateText.Card(UpdateStatus.Downloading, UpdateMode.Automatic, "0.3.0", 42, null, Now));
        Assert.Equal("100 %", UpdateText.Card(UpdateStatus.Downloading, UpdateMode.Automatic, null, 140, null, Now).Description);
        Assert.Equal("Downloading the new version…", UpdateText.Card(UpdateStatus.Downloading, UpdateMode.Automatic, null, 0, null, Now).Title);
    }

    [Theory]
    [InlineData(UpdateStatus.Checking, "Checking for updates…")]
    [InlineData(UpdateStatus.Failed, "Couldn't check for updates")]
    [InlineData(UpdateStatus.Unavailable, "Updates come with the installed app")]
    public void Other_states_have_their_title(UpdateStatus status, string title) =>
        Assert.Equal(title, UpdateText.Card(status, UpdateMode.Automatic, null, 0, null, Now).Title);

    [Fact]
    public void The_last_check_is_said_relative_to_today()
    {
        Assert.Equal(string.Empty, UpdateText.LastChecked(null, Now));
        Assert.StartsWith("Last checked today at ", UpdateText.LastChecked(Now.AddMinutes(-5), Now), StringComparison.Ordinal);
        Assert.StartsWith("Last checked yesterday at ", UpdateText.LastChecked(Now.AddDays(-1), Now), StringComparison.Ordinal);
        Assert.StartsWith("Last checked on ", UpdateText.LastChecked(Now.AddDays(-3), Now), StringComparison.Ordinal);
    }
}
