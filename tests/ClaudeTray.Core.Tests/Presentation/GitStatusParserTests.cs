using ClaudeTray.Core.Presentation;

namespace ClaudeTray.Core.Tests.Presentation;

public class GitStatusParserTests
{
    [Fact]
    public void Clean_tracking_branch()
    {
        var s = GitStatusParser.Parse("## main...origin/main\n");

        Assert.Equal(new GitSnapshot("main", 0), s);
    }

    [Fact]
    public void Counts_modified_staged_and_untracked_files()
    {
        var s = GitStatusParser.Parse("## feature/x...origin/feature/x [ahead 2]\r\n M a.cs\r\nA  b.cs\r\n?? c.txt\r\nR  old -> new\r\n");

        Assert.Equal(new GitSnapshot("feature/x", 4), s);
    }

    [Theory]
    [InlineData("## main\n", "main")]
    [InlineData("## No commits yet on main\n", "main")]
    [InlineData("## Initial commit on master\n", "master")]
    [InlineData("## HEAD (no branch)\n", "HEAD")]
    public void Branch_forms(string output, string branch) => Assert.Equal(branch, GitStatusParser.Parse(output).Branch);

    [Fact]
    public void Empty_output_has_no_branch_and_no_changes() => Assert.Equal(new GitSnapshot(null, 0), GitStatusParser.Parse(string.Empty));
}
