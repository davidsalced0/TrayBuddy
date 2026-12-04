using System.Text.Json;
using ClaudeTray.Core.Events;

namespace ClaudeTray.Core.Tests.Events;

public class ToolSummaryTests
{
    [Theory]
    [InlineData("Bash", """{"command":"npm test\nnpm run lint"}""", "npm test")]
    [InlineData("PowerShell", """{"command":"  \n Get-ChildItem  "}""", "Get-ChildItem")]
    [InlineData("Write", """{"file_path":"C:\\repo\\src\\Foo.cs","content":"secret"}""", "Foo.cs")]
    [InlineData("Edit", """{"file_path":"/home/u/bar.ts"}""", "bar.ts")]
    [InlineData("Glob", """{"pattern":"**/*.ps1"}""", "**/*.ps1")]
    [InlineData("WebSearch", """{"query":"winui tray icon"}""", "winui tray icon")]
    [InlineData("WebFetch", """{"url":"https://learn.microsoft.com/a/b?c=d"}""", "learn.microsoft.com")]
    [InlineData("Agent", """{"description":"Count files","prompt":"long"}""", "Count files")]
    [InlineData("Skill", """{"skill":"docs"}""", "docs")]
    [InlineData("AskUserQuestion", """{"questions":[{"question":"Which color?","header":"Color"}]}""", "Which color?")]
    [InlineData("ExitPlanMode", """{"plan":"# Plan\nsecret"}""", null)]
    [InlineData("mcp__x__y", """{"description":"does y"}""", "does y")]
    [InlineData("Unknown", """{"foo":"bar"}""", null)]
    public void Summarizes_tool_input(string tool, string inputJson, string? expected)
    {
        using var doc = JsonDocument.Parse(inputJson);
        Assert.Equal(expected, ToolSummary.From(tool, doc.RootElement));
    }

    [Fact]
    public void Truncates_long_lines()
    {
        using var doc = JsonDocument.Parse($$"""{"command":"{{new string('a', 200)}}"}""");

        var summary = ToolSummary.From("Bash", doc.RootElement)!;

        Assert.Equal(ToolSummary.MaxLength, summary.Length);
        Assert.EndsWith("…", summary, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("mcp__claude_ai_Claude_Docs__batch", "claude_ai_Claude_Docs: batch")]
    [InlineData("Bash", "Bash")]
    [InlineData("mcp__weird", "mcp__weird")]
    public void Display_tool_name(string name, string expected) => Assert.Equal(expected, ToolSummary.DisplayToolName(name));
}
