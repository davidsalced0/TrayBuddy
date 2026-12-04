using ClaudeTray.App.Interop;

namespace ClaudeTray.App.Services;

/// <summary>
/// Finds the Windows Terminal window hosting a claude.exe process (Phase 0 finding):
/// AttachConsole(pid) → GetConsoleWindow() is a hidden PseudoConsoleWindow whose root owner
/// is the Windows Terminal window. The tab inside it is found at click time by <see cref="TerminalTabSelector"/>.
/// </summary>
internal static class TerminalWindowLocator
{
    public const string WindowsTerminalClass = "CASCADIA_HOSTING_WINDOW_CLASS";

    /// <summary>
    /// Returns the Windows Terminal window of <paramref name="claudePid"/>, or null when it has
    /// none (headless run, editor terminal, process gone). Blocking; call off the UI thread.
    /// </summary>
    public static long? Find(int claudePid) => AttachedConsole.Run<long?>(claudePid, null, () =>
    {
        var console = NativeMethods.GetConsoleWindow();
        if (console == 0)
        {
            return null;
        }

        var owner = NativeMethods.GetAncestor(console, NativeMethods.GA_ROOTOWNER);
        return owner != 0 && NativeMethods.ClassNameOf(owner) == WindowsTerminalClass ? owner : null;
    });
}
