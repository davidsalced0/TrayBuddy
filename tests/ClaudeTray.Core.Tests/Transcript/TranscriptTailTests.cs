using System.Text;
using ClaudeTray.Core.Transcript;

namespace ClaudeTray.Core.Tests.Transcript;

public class TranscriptTailTests
{
    private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public void Returns_complete_lines_and_holds_back_a_partial_one()
    {
        var tail = new TranscriptTail();

        Assert.Equal(["a", "b"], tail.Append(B("a\nb\nc")));
        Assert.Equal(["cd"], tail.Append(B("d\r\n")));
        Assert.Equal(8, tail.Offset);
    }

    [Fact]
    public void A_multibyte_character_split_across_reads_survives()
    {
        var bytes = B("ñ\n");
        var tail = new TranscriptTail();

        Assert.Empty(tail.Append(bytes.AsSpan(0, 1)));
        Assert.Equal(["ñ"], tail.Append(bytes.AsSpan(1)));
    }

    [Fact]
    public void Starting_at_the_end_ignores_old_content_and_reset_rereads()
    {
        var tail = TranscriptTail.StartingAt(100);
        Assert.Equal(100, tail.Offset);

        tail.Append(B("half"));
        tail.Reset();

        Assert.Equal(0, tail.Offset);
        Assert.Equal(["x"], tail.Append(B("x\n")));
    }

    [Fact]
    public void Blank_lines_are_dropped() => Assert.Equal(["a"], new TranscriptTail().Append(B("\n\r\na\n")));
}
