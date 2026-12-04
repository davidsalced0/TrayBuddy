using System.Text.Json;
using ClaudeTray.Core.Events;

namespace ClaudeTray.Core.Tests;

/// <summary>Loads the hook recordings from Phase 0 (tests/fixtures).</summary>
internal static class Fixtures
{
    public const string InteractiveMixed = "interactive-mixed";
    public const string PlanModeWebSearch = "plan-mode-websearch";
    public const string SimpleTurnIdle = "simple-turn-idle";
    public const string ClearResumeExit = "clear-resume-exit";

    public static IEnumerable<string> AllHookFixtures => [InteractiveMixed, PlanModeWebSearch, SimpleTurnIdle, ClearResumeExit];

    public static string[] HookLines(string name) =>
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "fixtures", "hooks", name + ".jsonl"))
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .ToArray();

    public static List<HookEvent> HookEvents(string name) =>
        HookLines(name).Select(l => HookEventParser.ParseEnvelope(l) ?? throw new InvalidDataException($"Unparsable fixture line in {name}: {l}")).ToList();

    /// <summary>The raw <c>payload</c> objects of a fixture, for sanitizer tests.</summary>
    public static IEnumerable<JsonElement> RawPayloads(string name)
    {
        foreach (var line in HookLines(name))
        {
            using var doc = JsonDocument.Parse(line);
            yield return doc.RootElement.GetProperty("payload").Clone();
        }
    }

    public static string[] TranscriptLines(string name) =>
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "fixtures", "transcripts", name + ".jsonl"));
}
