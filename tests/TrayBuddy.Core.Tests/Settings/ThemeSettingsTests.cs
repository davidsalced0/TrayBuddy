using TrayBuddy.Core.Settings;

namespace TrayBuddy.Core.Tests.Settings;

public sealed class ThemeSettingsTests
{
    [Fact]
    public void The_windows_follow_Windows_by_default()
    {
        Assert.Equal(AppTheme.System, new AppSettings().Theme);
    }

    [Theory]
    [InlineData("system", AppTheme.System)]
    [InlineData("light", AppTheme.Light)]
    [InlineData("Dark", AppTheme.Dark)]
    [InlineData("purple", AppTheme.System)]
    public void The_theme_is_read_by_name_and_an_unknown_one_follows_Windows(string name, AppTheme expected)
    {
        Assert.Equal(expected, SettingsStore.Parse($$"""{ "theme": "{{name}}" }""").Theme);
    }

    [Fact]
    public void The_theme_is_written_by_name()
    {
        Assert.Contains("\"theme\": \"dark\"", SettingsStore.Serialize(new AppSettings { Theme = AppTheme.Dark }), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AppTheme.System, true, true)]
    [InlineData(AppTheme.System, false, false)]
    [InlineData(AppTheme.Light, false, true)]
    [InlineData(AppTheme.Dark, true, false)]
    public void Light_or_dark_follows_the_setting_and_otherwise_Windows(AppTheme theme, bool windowsIsLight, bool light)
    {
        Assert.Equal(light, ThemePolicy.IsLight(theme, windowsIsLight));
    }
}
