using ClaudeTray.Core.Transcript;

namespace ClaudeTray.Core.Tests.Transcript;

public class TranscriptInterruptDetectorTests
{
    [Fact]
    public void Finds_exactly_the_denial_and_the_esc_interrupt_in_the_recording()
    {
        var lines = Fixtures.TranscriptLines("denial-and-interrupt");

        var hits = lines.Select((l, i) => (l, i)).Where(x => TranscriptInterruptDetector.IsInterrupt(x.l)).Select(x => x.i).ToList();

        // Lines: tool_use, rejected tool_result, [interrupted for tool use], prompt, assistant, [interrupted], prompt
        Assert.Equal([2, 5], hits);
    }

    [Theory]
    [InlineData("""{"type":"user","rowSource":"harness","message":{"role":"user","content":"[Request interrupted by user]"}}""")]
    [InlineData("""{"type":"user","rowSource":"harness","message":{"role":"user","content":[{"type":"text","text":"[Request interrupted by user for tool use]"}]}}""")]
    public void Recognizes_both_content_shapes(string line) => Assert.True(TranscriptInterruptDetector.IsInterrupt(line));

    [Theory]
    [InlineData("")]
    [InlineData("{not json [Request interrupted by user")]
    [InlineData("""{"type":"user","message":{"role":"user","content":"[Request interrupted by user]"}}""")] // typed by the user: no rowSource
    [InlineData("""{"type":"user","rowSource":"harness","isSidechain":true,"message":{"content":"[Request interrupted by user]"}}""")]
    [InlineData("""{"type":"assistant","rowSource":"harness","message":{"content":"[Request interrupted by user]"}}""")]
    [InlineData("""{"type":"user","rowSource":"harness","message":{"content":"Please note: [Request interrupted by user]"}}""")]
    [InlineData("""{"type":"user","rowSource":"harness","message":{"content":[{"type":"tool_result","content":"[Request interrupted by user]"}]}}""")]
    [InlineData("""{"type":"user","rowSource":"harness","message":{"content":"create a file"}}""")]
    public void Rejects_everything_else(string line) => Assert.False(TranscriptInterruptDetector.IsInterrupt(line));
}
