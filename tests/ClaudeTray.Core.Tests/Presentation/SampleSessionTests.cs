using ClaudeTray.Core.Presentation;
using ClaudeTray.Core.Settings;

namespace ClaudeTray.Core.Tests.Presentation;

public sealed class SampleSessionTests
{
    [Fact]
    public void The_preview_session_has_something_for_every_setting_to_show()
    {
        var now = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
        var (state, extras) = SampleSession.Create(now);
        var settings = new AppSettings();

        Assert.Equal(
            [DetailKind.PermissionMode, DetailKind.WorkingFolder, DetailKind.GitBranch, DetailKind.Subagents, DetailKind.BackgroundTasks],
            SessionPresentation.Details(state, settings, extras).Select(d => d.Kind));
        Assert.Equal("412 MB", SessionPresentation.MemoryText(settings, extras));
        Assert.Equal("3 changes", SessionPresentation.GitChangesText(settings, extras));
        Assert.Equal("00:41", SessionPresentation.StepClock(state, now));
        Assert.Equal("12:05", SessionPresentation.SessionClock(state, now));
    }
}
