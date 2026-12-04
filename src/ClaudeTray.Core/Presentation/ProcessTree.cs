using System.Globalization;

namespace ClaudeTray.Core.Presentation;

/// <summary>What a session costs in memory: its claude.exe plus everything it started (shells, MCP servers…).</summary>
/// <param name="OwnBytes">claude.exe itself.</param>
/// <param name="ChildBytes">All its descendant processes together.</param>
/// <param name="ChildCount">How many descendant processes.</param>
public sealed record MemoryUsage(long OwnBytes, long ChildBytes, int ChildCount)
{
    public long TotalBytes => OwnBytes + ChildBytes;

    /// <summary>"claude 231 MB + 16 child processes 410 MB".</summary>
    public string Breakdown => ChildCount == 0
        ? string.Create(CultureInfo.InvariantCulture, $"claude {SessionPresentation.Memory(OwnBytes)} (no child processes)")
        : string.Create(
            CultureInfo.InvariantCulture,
            $"claude {SessionPresentation.Memory(OwnBytes)} + {(ChildCount == 1 ? "1 child process" : $"{ChildCount} child processes")} {SessionPresentation.Memory(ChildBytes)}");
}

/// <summary>Walks a process list (pid and parent pid) to find what belongs to one process. Pure, so it is unit-tested.</summary>
public static class ProcessTree
{
    /// <summary>The root first, then all its descendants; empty when the root isn't in the list. Safe against parent loops.</summary>
    public static IReadOnlyList<int> SubtreeOf(IEnumerable<(int Pid, int ParentPid)> processes, int rootPid)
    {
        ArgumentNullException.ThrowIfNull(processes);
        var all = processes.ToList();
        if (all.All(p => p.Pid != rootPid))
        {
            return [];
        }

        var children = all.Where(p => p.Pid != p.ParentPid).ToLookup(p => p.ParentPid, p => p.Pid);
        var result = new List<int> { rootPid };
        var seen = new HashSet<int> { rootPid };
        for (var i = 0; i < result.Count; i++)
        {
            foreach (var child in children[result[i]])
            {
                if (seen.Add(child))
                {
                    result.Add(child);
                }
            }
        }

        return result;
    }
}
