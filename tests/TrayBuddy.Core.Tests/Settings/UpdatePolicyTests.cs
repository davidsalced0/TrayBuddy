using TrayBuddy.Core.Settings;

namespace TrayBuddy.Core.Tests.Settings;

public sealed class UpdatePolicyTests
{
    [Theory]
    [InlineData(UpdateMode.Automatic, true, true, true)]
    [InlineData(UpdateMode.DownloadOnly, true, false, false)]
    [InlineData(UpdateMode.Off, false, false, false)]
    public void Each_mode_checks_and_installs_on_its_own_only_as_documented(UpdateMode mode, bool checks, bool onExit, bool atStartup)
    {
        Assert.Equal(checks, UpdatePolicy.ChecksOnItsOwn(mode));
        Assert.Equal(onExit, UpdatePolicy.InstallsOnExit(mode));
        Assert.Equal(atStartup, UpdatePolicy.InstallsAtStartup(mode));
    }

    [Theory]
    [InlineData(UpdateMode.Automatic, "0.3.0", false)]
    [InlineData(UpdateMode.DownloadOnly, "0.3.0", true)]
    [InlineData(UpdateMode.Off, "0.3.0", true)]
    [InlineData(UpdateMode.DownloadOnly, null, false)]
    [InlineData(UpdateMode.Off, null, false)]
    public void The_dot_shows_only_while_a_downloaded_version_waits_for_the_user(UpdateMode mode, string? ready, bool shown) =>
        Assert.Equal(shown, UpdatePolicy.ShowsReadyDot(mode, ready));

    [Fact]
    public void Only_the_beta_channel_includes_betas()
    {
        Assert.True(UpdatePolicy.IncludesBetas(UpdateChannel.Beta));
        Assert.False(UpdatePolicy.IncludesBetas(UpdateChannel.Stable));
    }

    [Theory]
    [InlineData("0.4.0-beta.1", true)]
    [InlineData("0.4.0-beta.12", true)]
    [InlineData("0.4.0", false)]
    [InlineData("0.4.1-alpha.0.3", false)]
    [InlineData("1.0.0-rc.1", false)]
    public void A_beta_is_a_prerelease_named_beta(string version, bool beta) =>
        Assert.Equal(beta, UpdatePolicy.IsBeta(version));
}
