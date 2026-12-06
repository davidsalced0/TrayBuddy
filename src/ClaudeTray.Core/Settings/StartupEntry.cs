namespace ClaudeTray.Core.Settings;

/// <summary>
/// "Start with Windows" for the unpackaged app: a value under the user's
/// <c>Software\Microsoft\Windows\CurrentVersion\Run</c> key. The registry holds the truth, not the
/// settings file, so a change made in Task Manager or Windows Settings shows up in the app too.
/// </summary>
public static class StartupEntry
{
    /// <summary>The user's Run key, under HKEY_CURRENT_USER.</summary>
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>
    /// Where Task Manager and Windows Settings record that an entry of the Run key is turned off,
    /// under HKEY_CURRENT_USER, in a value of the same name.
    /// </summary>
    public const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    /// <summary>The name of our value in both keys.</summary>
    public const string ValueName = "ClaudeTray";

    /// <summary>The command written to the Run key: the executable's full path, quoted.</summary>
    public static string CommandFor(string exePath) => $"\"{Path.GetFullPath(exePath)}\"";

    /// <summary>
    /// Whether Windows starts this executable at sign-in: the Run value starts it, and it isn't
    /// turned off in Task Manager. A value that starts another copy (an older build folder, say) doesn't count.
    /// </summary>
    public static bool IsEnabled(string? runValue, byte[]? approvedValue, string exePath) =>
        StartsExecutable(runValue, exePath) && IsApproved(approvedValue);

    /// <summary>Whether a Run value starts this executable, whatever arguments follow it.</summary>
    public static bool StartsExecutable(string? runValue, string exePath)
    {
        if (ExecutableOf(runValue) is not { } path)
        {
            return false;
        }

        try
        {
            return string.Equals(Path.GetFullPath(path), Path.GetFullPath(exePath), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>
    /// No StartupApproved value means on. Otherwise its first byte is even when on (2 or 6) and odd
    /// when turned off (3 or 7); the rest of the value is the time it was changed.
    /// </summary>
    public static bool IsApproved(byte[]? approvedValue) =>
        approvedValue is not { Length: > 0 } || (approvedValue[0] & 1) == 0;

    private static string? ExecutableOf(string? command)
    {
        var text = command?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (text[0] == '"')
        {
            var end = text.IndexOf('"', 1);
            return end > 1 ? text[1..end] : null;
        }

        // Unquoted: the path ends at ".exe" followed by a space or the end (it may hold spaces),
        // or else at the first space.
        for (var exe = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); exe >= 0;
             exe = text.IndexOf(".exe", exe + 1, StringComparison.OrdinalIgnoreCase))
        {
            var after = exe + 4;
            if (after == text.Length || char.IsWhiteSpace(text[after]))
            {
                return text[..after];
            }
        }

        var space = text.IndexOf(' ');
        return space < 0 ? text : text[..space];
    }
}
