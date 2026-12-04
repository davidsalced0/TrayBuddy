using ClaudeTray.Core.Presentation;

namespace ClaudeTray.Core.Tests.Presentation;

public class TerminalTabsTests
{
    private static readonly string[] Tabs = ["◐ Fix the build", "✳ Claude Code", "repo - Lazygit", "✳ Claude Code"];

    [Fact]
    public void A_title_only_one_tab_has_picks_that_tab()
    {
        Assert.Equal(0, TerminalTabs.UniqueMatch(Tabs, "◐ Fix the build"));
        Assert.Equal(2, TerminalTabs.UniqueMatch(Tabs, "repo - Lazygit"));
    }

    [Fact]
    public void A_title_several_tabs_share_picks_none() => Assert.Null(TerminalTabs.UniqueMatch(Tabs, "✳ Claude Code"));

    [Fact]
    public void An_unknown_title_picks_none() => Assert.Null(TerminalTabs.UniqueMatch(Tabs, "Something else"));

    [Fact]
    public void Matching_is_exact() => Assert.Null(TerminalTabs.UniqueMatch(Tabs, "◐ fix the build"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void A_blank_title_picks_none(string? title) => Assert.Null(TerminalTabs.UniqueMatch(["", "  "], title));

    [Fact]
    public void Marker_titles_differ_per_id() =>
        Assert.NotEqual(TerminalTabs.MarkerTitle(Guid.NewGuid()), TerminalTabs.MarkerTitle(Guid.NewGuid()));
}
