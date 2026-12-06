using System.Security.Cryptography;

namespace ClaudeTray.Core.Ipc;

public enum HookDeployResult
{
    /// <summary>The app has no copy of the hook beside it (a development build): nothing was done.</summary>
    NoBundledCopy,

    /// <summary>The deployed copy is already the same file.</summary>
    AlreadyCurrent,

    /// <summary>The bundled copy was copied to the fixed place.</summary>
    Copied,
}

/// <summary>
/// Puts the hook executable where Claude Code's settings point (PLAN.md §5, decision 5): the app
/// carries a copy beside it (<c>hook\ClaudeTray.Hook.exe</c>) and copies it to
/// <see cref="AppPaths.HookExecutablePath"/>, which stays the same when the app moves or updates.
/// </summary>
public static class HookDeployment
{
    /// <summary>Claude Code may be running the hook (it lives about 50 ms), so a locked file is retried.</summary>
    private const int Attempts = 20;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(100);

    /// <summary>The copy the app carries, in a <c>hook</c> folder beside its own executable.</summary>
    public static string BundledPath(string appDirectory) => Path.Combine(appDirectory, "hook", HookInstaller.ExecutableName);

    /// <summary>Copies <paramref name="source"/> over <paramref name="target"/> unless it's missing or the files are the same.</summary>
    /// <exception cref="IOException">The target stayed locked, or can't be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The target can't be written.</exception>
    public static HookDeployResult Deploy(string source, string target, Action<TimeSpan>? wait = null)
    {
        if (!File.Exists(source))
        {
            return HookDeployResult.NoBundledCopy;
        }

        if (AreSame(source, target))
        {
            return HookDeployResult.AlreadyCurrent;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target))!);
        wait ??= Thread.Sleep;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Copy(source, target, overwrite: true);
                return HookDeployResult.Copied;
            }
            catch (IOException) when (attempt < Attempts)
            {
                wait(RetryDelay);
            }
        }
    }

    /// <summary>Same length and same SHA-256. A missing file is never the same.</summary>
    public static bool AreSame(string a, string b)
    {
        var first = new FileInfo(a);
        var second = new FileInfo(b);
        if (!first.Exists || !second.Exists || first.Length != second.Length)
        {
            return false;
        }

        return Hash(a).AsSpan().SequenceEqual(Hash(b));
    }

    private static byte[] Hash(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return SHA256.HashData(stream);
    }
}
