using System.Text;
using System.Text.Json;
using TrayBuddy.Core.Events;
using TrayBuddy.Core.Ipc;
using TrayBuddy.Hook;

// Claude Code runs this for every subscribed hook event, with the event JSON on stdin.
//
// Rules for a hook that must never get in Claude Code's way:
//   * Write NOTHING to stdout or stderr. For SessionStart and UserPromptSubmit, stdout is
//     added to Claude's context.
//   * Always exit 0, quickly, whatever happens. Failures go to %LOCALAPPDATA%\TrayBuddy\hook-errors.log.
//
// --dry-run prints the envelope to stdout instead of delivering it (for testing only).
//
// Management commands (run by a person or the tray app, never by Claude Code):
//   --install [settings.json]    register this exe for every subscribed event (default: ~/.claude/settings.json)
//   --uninstall [settings.json]  remove our entries
//   --status [settings.json]     print NotInstalled / Installed / NeedsRepair

if (args.Length > 0 && args[0] is "--install" or "--uninstall" or "--status")
{
    return Management.Run(args[0], args.Length > 1 ? args[1] : HookInstaller.UserSettingsPath);
}

var dryRun = args.Contains("--dry-run", StringComparer.Ordinal);

try
{
    using var stdin = Console.OpenStandardInput();
    using var buffer = new MemoryStream();
    stdin.CopyTo(buffer);
    if (buffer.Length == 0)
    {
        return 0;
    }

    using var doc = JsonDocument.Parse(buffer.GetBuffer().AsMemory(0, (int)buffer.Length));
    var payload = doc.RootElement;
    var now = DateTimeOffset.Now;
    var claude = ProcessLocator.FindClaude();

    var envelope = HookEnvelope.Create(payload, now, claude?.Pid, claude?.Start, claude?.ShellPid);

    if (dryRun)
    {
        using var stdout = Console.OpenStandardOutput();
        stdout.Write(envelope);
        return 0;
    }

    if (HookEventParser.ParsePayload(payload, now) is { } e)
    {
        try
        {
            Delivery.WriteJournal(e.SessionId, JournalPolicy.For(e), envelope);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write("journal", ex);
        }
    }

    Delivery.SendToTray(envelope);
}
catch (Exception ex)
{
    ErrorLog.Write("hook", ex);
}

return 0;

internal static class Management
{
    public static int Run(string command, string settingsPath)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot determine the hook's own path.");
        try
        {
            switch (command)
            {
                case "--install":
                    var backup = HookInstaller.InstallToFile(settingsPath, exe, AppPaths.BackupsDirectory);
                    Console.WriteLine($"Registered {exe}");
                    Console.WriteLine($"  for {HookEventNames.Subscribed.Count} events in {settingsPath}");
                    if (backup is not null)
                    {
                        Console.WriteLine($"  backup: {backup}");
                    }

                    return 0;
                case "--uninstall":
                    var removedBackup = HookInstaller.UninstallFromFile(settingsPath, AppPaths.BackupsDirectory);
                    Console.WriteLine(removedBackup is null ? $"Nothing to remove: {settingsPath} doesn't exist." : $"Removed Tray Buddy hooks from {settingsPath}\n  backup: {removedBackup}");
                    return 0;
                default:
                    var json = File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null;
                    Console.WriteLine(HookInstaller.Check(json, exe));
                    return 0;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine($"Failed: {ex.Message}");
            return 1;
        }
    }
}

internal static class ErrorLog
{
    private const long MaxBytes = 64 * 1024;

    public static void Write(string where, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            var info = new FileInfo(AppPaths.HookErrorLog);
            if (info.Exists && info.Length > MaxBytes)
            {
                info.Delete();
            }

            var message = ex.Message.ReplaceLineEndings(" ");
            File.AppendAllText(AppPaths.HookErrorLog, $"{DateTimeOffset.Now:o} [{where}] {ex.GetType().Name}: {message}{Environment.NewLine}", Encoding.UTF8);
        }
        catch (IOException)
        {
            // Nowhere left to report; stay silent.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
