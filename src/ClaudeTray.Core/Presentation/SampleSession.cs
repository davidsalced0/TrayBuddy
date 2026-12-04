using ClaudeTray.Core.State;

namespace ClaudeTray.Core.Presentation;

/// <summary>
/// A made-up session with something in every detail, for the settings preview: whatever is
/// switched on or off there shows on its row.
/// </summary>
public static class SampleSession
{
    public static (SessionState State, SessionPresentation.SessionExtras Extras) Create(DateTimeOffset now)
    {
        var state = new SessionState("preview", now)
        {
            Status = SessionStatus.RunningTool,
            StatusSince = now - TimeSpan.FromSeconds(41),
            Detail = "Bash: npm test",
            LaunchCwd = @"C:\projects\my-app",
            Cwd = @"C:\projects\my-app\src\api",
            ClaudeStart = now - new TimeSpan(0, 12, 5),
            PermissionMode = "plan",
            Terminal = TerminalBinding.Attached,
            RunningShells = 1,
        };
        state.AddSubagent("one");
        state.AddSubagent("two");

        const long Mb = 1024 * 1024;
        return (state, new SessionPresentation.SessionExtras("feature/login", 3, new MemoryUsage(412 * Mb, 0, 0)));
    }
}
