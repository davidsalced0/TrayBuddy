using ClaudeTray.Core.Events;

namespace ClaudeTray.Core.Ipc;

/// <summary>Reads session journals back, so the app can rebuild its state after starting late.</summary>
public static class JournalReader
{
    /// <summary>
    /// Parses envelope lines from any number of journals into one stream, oldest first.
    /// Unreadable lines (for example a half-written last one) are skipped.
    /// </summary>
    public static IReadOnlyList<HookEvent> ReadEvents(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines
            .Select(HookEventParser.ParseEnvelope)
            .OfType<HookEvent>()
            .Select((e, i) => (e, i))
            .OrderBy(x => x.e.Timestamp)
            .ThenBy(x => x.i)
            .Select(x => x.e)
            .ToList();
    }
}
