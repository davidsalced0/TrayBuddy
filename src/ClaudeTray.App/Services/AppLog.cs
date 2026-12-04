using System.Text;
using ClaudeTray.Core.Ipc;

namespace ClaudeTray.App.Services;

/// <summary>Minimal file log at %LOCALAPPDATA%\ClaudeTray\app.log (a tray app has no console).</summary>
internal static class AppLog
{
    private const long MaxBytes = 256 * 1024;
    private static readonly Lock Gate = new();
    private static readonly string FilePath = Path.Combine(AppPaths.DataDirectory, "app.log");

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string message)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.DataDirectory);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > MaxBytes)
                {
                    File.Move(FilePath, FilePath + ".1", overwrite: true);
                }

                File.AppendAllText(FilePath, $"{DateTimeOffset.Now:o} {level} {message.ReplaceLineEndings(" ")}{Environment.NewLine}", Encoding.UTF8);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
