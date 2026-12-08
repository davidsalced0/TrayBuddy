using TrayBuddy.Core.Settings;

namespace TrayBuddy.Core.Tests.Settings;

public sealed class UpdateSettingsTests
{
    [Fact]
    public void Updates_are_automatic_and_stable_by_default()
    {
        var s = SettingsStore.Parse("{}");

        Assert.Equal(UpdateMode.Automatic, s.UpdateMode);
        Assert.Equal(UpdateChannel.Stable, s.UpdateChannel);
        Assert.Equal(new AppSettings(), s);
    }

    [Theory]
    [InlineData("automatic", UpdateMode.Automatic)]
    [InlineData("download", UpdateMode.DownloadOnly)]
    [InlineData("off", UpdateMode.Off)]
    [InlineData("Download", UpdateMode.DownloadOnly)]
    public void The_update_mode_is_read_by_name(string name, UpdateMode expected) =>
        Assert.Equal(expected, SettingsStore.Parse($$"""{ "updateMode": "{{name}}" }""").UpdateMode);

    [Theory]
    [InlineData(UpdateMode.Automatic, "automatic")]
    [InlineData(UpdateMode.DownloadOnly, "download")]
    [InlineData(UpdateMode.Off, "off")]
    public void The_update_mode_is_written_by_name(UpdateMode mode, string name) =>
        Assert.Contains($"\"updateMode\": \"{name}\"", SettingsStore.Serialize(new AppSettings { UpdateMode = mode }), StringComparison.Ordinal);

    [Theory]
    [InlineData(UpdateChannel.Stable, "stable")]
    [InlineData(UpdateChannel.Beta, "beta")]
    public void The_update_channel_is_read_and_written_by_name(UpdateChannel channel, string name)
    {
        var json = SettingsStore.Serialize(new AppSettings { UpdateChannel = channel });

        Assert.Contains($"\"updateChannel\": \"{name}\"", json, StringComparison.Ordinal);
        Assert.Equal(channel, SettingsStore.Parse(json).UpdateChannel);
    }

    [Theory]
    [InlineData("""{ "updateMode": "sometimes", "updateChannel": "nightly", "showMemory": false }""")]
    [InlineData("""{ "updateMode": 2, "updateChannel": null, "showMemory": false }""")]
    public void A_value_that_is_not_known_reads_as_the_default_without_losing_other_settings(string json)
    {
        var s = SettingsStore.Parse(json);

        Assert.Equal(UpdateMode.Automatic, s.UpdateMode);
        Assert.Equal(UpdateChannel.Stable, s.UpdateChannel);
        Assert.False(s.ShowMemory);
    }
}
