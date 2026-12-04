namespace ClaudeTray.App.Interop;

/// <summary>
/// Runs code while attached to another process's console (to find its terminal window, or read
/// and set its title). A process has one console at a time, so every attach goes through one lock.
/// </summary>
internal static class AttachedConsole
{
    private static readonly Lock Gate = new();
    private static bool _ctrlHandlerInstalled;

    /// <summary>Runs <paramref name="body"/> attached to the console of <paramref name="pid"/>, or returns <paramref name="fallback"/> when it can't attach. Blocking.</summary>
    public static T Run<T>(int pid, T fallback, Func<T> body)
    {
        lock (Gate)
        {
            if (!_ctrlHandlerInstalled)
            {
                // While attached we'd receive that console's Ctrl+C; ignore it.
                NativeMethods.SetConsoleCtrlHandler(0, true);
                _ctrlHandlerInstalled = true;
            }

            NativeMethods.FreeConsole();
            if (!NativeMethods.AttachConsole((uint)pid))
            {
                return fallback;
            }

            try
            {
                return body();
            }
            finally
            {
                NativeMethods.FreeConsole();
            }
        }
    }

    /// <summary>The attached console's title, which Windows Terminal shows as the tab's name. Null when it can't be read.</summary>
    public static unsafe string? Title()
    {
        const int Size = 2048;
        char* buffer = stackalloc char[Size];
        var length = NativeMethods.GetConsoleTitle(buffer, Size);
        return length > 0 ? new string(buffer, 0, (int)Math.Min(length, Size - 1)) : null;
    }

    /// <summary>Sets the attached console's title; ConPTY passes it on to the terminal tab.</summary>
    public static bool SetTitle(string title) => NativeMethods.SetConsoleTitle(title);
}
