using static ClaudeTray.Hook.NativeMethods;

namespace ClaudeTray.Hook;

internal readonly record struct ClaudeProcess(int Pid, DateTimeOffset? Start, int ShellPid);

/// <summary>
/// Finds the claude.exe process that ran this hook. Hooks run through Git Bash, so it is a few
/// levels up: hook ← bash ← bash ← claude.exe ← pwsh ← WindowsTerminal (Phase 0).
/// </summary>
internal static unsafe class ProcessLocator
{
    private const int MaxDepth = 16;

    public static ClaudeProcess? FindClaude()
    {
        var parents = SnapshotParents();
        if (parents is null)
        {
            return null;
        }

        var pid = (uint)Environment.ProcessId;
        for (var depth = 0; depth < MaxDepth && parents.TryGetValue(pid, out var entry); depth++)
        {
            if (string.Equals(entry.Name, "claude.exe", StringComparison.OrdinalIgnoreCase))
            {
                return new ClaudeProcess((int)pid, StartTime(pid), (int)entry.Parent);
            }

            if (entry.Parent == pid || entry.Parent == 0)
            {
                break;
            }

            pid = entry.Parent;
        }

        return null;
    }

    /// <summary>One snapshot of every process: pid → (parent pid, exe name).</summary>
    private static Dictionary<uint, (uint Parent, string Name)>? SnapshotParents()
    {
        var snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snapshot == INVALID_HANDLE_VALUE)
        {
            return null;
        }

        try
        {
            var map = new Dictionary<uint, (uint, string)>(512);
            var entry = new PROCESSENTRY32W { dwSize = (uint)sizeof(PROCESSENTRY32W) };
            if (!Process32FirstW(snapshot, &entry))
            {
                return null;
            }

            do
            {
                map[entry.th32ProcessID] = (entry.th32ParentProcessID, new string(entry.szExeFile));
            }
            while (Process32NextW(snapshot, &entry));

            return map;
        }
        finally
        {
            CloseHandle(snapshot);
        }
    }

    private static DateTimeOffset? StartTime(uint pid)
    {
        var handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == 0)
        {
            return null;
        }

        try
        {
            return GetProcessTimes(handle, out var created, out _, out _, out _) ? DateTimeOffset.FromFileTime(created) : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }
}
