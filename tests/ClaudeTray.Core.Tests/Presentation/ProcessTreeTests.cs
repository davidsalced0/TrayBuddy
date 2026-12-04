using ClaudeTray.Core.Presentation;

namespace ClaudeTray.Core.Tests.Presentation;

public class ProcessTreeTests
{
    private static readonly (int, int)[] Processes =
    [
        (1, 0), (10, 1), (11, 10), (12, 10), (13, 12), // claude 10 and its tree
        (20, 1), (21, 20),                              // another session
    ];

    [Fact]
    public void Subtree_is_the_root_and_all_descendants()
    {
        Assert.Equal([10, 11, 12, 13], ProcessTree.SubtreeOf(Processes, 10).Order());
        Assert.Equal(10, ProcessTree.SubtreeOf(Processes, 10)[0]);
        Assert.Equal([20, 21], ProcessTree.SubtreeOf(Processes, 20).Order());
    }

    [Fact]
    public void A_missing_root_gives_nothing() => Assert.Empty(ProcessTree.SubtreeOf(Processes, 99));

    [Fact]
    public void Parent_loops_and_self_parents_terminate() =>
        Assert.Equal([5, 6], ProcessTree.SubtreeOf([(5, 6), (6, 5), (7, 7)], 5).Order());

    [Fact]
    public void Memory_usage_adds_up_and_explains_itself()
    {
        const long Mb = 1024 * 1024;
        var usage = new MemoryUsage(231 * Mb, 410 * Mb, 16);

        Assert.Equal(641 * Mb, usage.TotalBytes);
        Assert.Equal("claude 231 MB + 16 child processes 410 MB", usage.Breakdown);
        Assert.Equal("claude 231 MB + 1 child process 5 MB", new MemoryUsage(231 * Mb, 5 * Mb, 1).Breakdown);
        Assert.Equal("claude 231 MB (no child processes)", new MemoryUsage(231 * Mb, 0, 0).Breakdown);
    }
}
