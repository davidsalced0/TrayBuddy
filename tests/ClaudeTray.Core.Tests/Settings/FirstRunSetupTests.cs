using ClaudeTray.Core.Ipc;
using ClaudeTray.Core.Settings;

namespace ClaudeTray.Core.Tests.Settings;

public sealed class FirstRunSetupTests
{
    [Theory]
    [InlineData(HookInstallState.NotInstalled)]
    [InlineData(HookInstallState.Installed)]
    public void A_new_user_sees_the_setup(HookInstallState hook) =>
        Assert.Equal(SetupDecision.Show, FirstRunSetup.Decide(null, settingsFileExists: false, hook));

    [Fact]
    public void An_existing_user_who_is_connected_never_sees_it() =>
        Assert.Equal(SetupDecision.MarkDone, FirstRunSetup.Decide(null, settingsFileExists: true, HookInstallState.Installed));

    [Theory]
    [InlineData(HookInstallState.NotInstalled)]
    [InlineData(HookInstallState.NeedsRepair)]
    public void An_existing_user_who_isnt_connected_sees_it(HookInstallState hook) =>
        Assert.Equal(SetupDecision.Show, FirstRunSetup.Decide(null, settingsFileExists: true, hook));

    [Theory]
    [InlineData(HookInstallState.NotInstalled)]
    [InlineData(HookInstallState.Installed)]
    public void A_setup_closed_before_the_end_comes_back(HookInstallState hook) =>
        Assert.Equal(SetupDecision.Show, FirstRunSetup.Decide(0, settingsFileExists: true, hook));

    [Theory]
    [InlineData(FirstRunSetup.Version, HookInstallState.NotInstalled)]
    [InlineData(FirstRunSetup.Version, HookInstallState.Installed)]
    [InlineData(FirstRunSetup.Version + 1, HookInstallState.NotInstalled)]
    public void A_finished_setup_isnt_shown_again(int completed, HookInstallState hook) =>
        Assert.Equal(SetupDecision.None, FirstRunSetup.Decide(completed, settingsFileExists: true, hook));

    [Fact]
    public void The_setting_is_missing_from_old_files_and_kept_when_written()
    {
        Assert.Null(SettingsStore.Parse("""{ "showMemory": false }""").SetupCompleted);
        Assert.Equal(0, SettingsStore.Parse("""{ "setupCompleted": 0 }""").SetupCompleted);

        var json = SettingsStore.Serialize(new AppSettings { SetupCompleted = FirstRunSetup.Version });
        Assert.Contains("\"setupCompleted\": 1", json, StringComparison.Ordinal);
        Assert.Equal(FirstRunSetup.Version, SettingsStore.Parse(json).SetupCompleted);
    }
}
