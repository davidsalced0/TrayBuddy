
namespace ClaudeTray.Core.State;

/// <summary>What the tray icon shows for all sessions together (PLAN.md §2.3).</summary>
public sealed record AggregateStatus
{
    /// <summary>The most urgent status, or null when there are no live sessions.</summary>
    public SessionStatus? Top { get; init; }

    public int NeedYou { get; init; }
    public int Errors { get; init; }
    public int Working { get; init; }
    public int Done { get; init; }
    public int Idle { get; init; }
    public int Unresponsive { get; init; }

    public int Live => NeedYou + Errors + Working + Done + Idle + Unresponsive;

    /// <summary>The counts without a prefix, e.g. "1 needs you · 2 working · 1 done". Empty when there are no sessions.</summary>
    public string Details
    {
        get
        {
            var parts = new List<string>(6);
            if (Errors > 0) parts.Add($"{Errors} error{(Errors == 1 ? "" : "s")}");
            if (NeedYou > 0) parts.Add($"{NeedYou} need{(NeedYou == 1 ? "s" : "")} you");
            if (Done > 0) parts.Add($"{Done} done");
            if (Working > 0) parts.Add($"{Working} working");
            if (Unresponsive > 0) parts.Add($"{Unresponsive} unresponsive");
            if (Idle > 0) parts.Add($"{Idle} idle");
            return string.Join(" · ", parts);
        }
    }

    /// <summary>Tooltip text, e.g. "Claude: 1 needs you · 2 working · 1 done".</summary>
    public string Summary => Live == 0 ? "Claude: no sessions" : "Claude: " + Details;

    public static AggregateStatus From(IEnumerable<SessionState> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        var live = sessions.Where(s => s.Status != SessionStatus.Ended).ToList();

        return new AggregateStatus
        {
            Top = live.Count == 0 ? null : live.MaxBy(s => s.Status.Priority())!.Status,
            NeedYou = live.Count(s => s.Status.IsWaitingForUser()),
            Errors = live.Count(s => s.Status == SessionStatus.Error),
            Working = live.Count(s => s.Status.IsWorking()),
            Done = live.Count(s => s.Status == SessionStatus.Done),
            Idle = live.Count(s => s.Status.Category() == StatusCategory.Idle),
            Unresponsive = live.Count(s => s.Status == SessionStatus.Unresponsive),
        };
    }
}
