using TrayBuddy.Core.Settings;

namespace TrayBuddy.Core.Tests;

internal static class TestSettings
{
    /// <summary>Every detail a session row can show switched on (most are off by default).</summary>
    public static AppSettings AllDetails => new()
    {
        ShowPermissionMode = true,
        ShowCurrentDirectory = true,
        ShowGitBranch = true,
        ShowGitChanges = true,
        ShowMemory = true,
        ShowBackgroundWork = true,
        ShowStepTimer = true,
    };
}
