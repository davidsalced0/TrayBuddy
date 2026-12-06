using ClaudeTray.IconGen;

// Usage: ClaudeTray.IconGen [output.ico]
// Without an argument it writes src/ClaudeTray.App/Assets/AppIcon.ico, found from the solution folder.
int[] sizes = [16, 20, 24, 32, 40, 48, 64, 256];

var output = args.Length > 0 ? args[0] : Path.Combine(FindRepositoryRoot(), "src", "ClaudeTray.App", "Assets", "AppIcon.ico");
IconFile.Write(output, sizes, AppIconArt.Draw);
Console.WriteLine($"Wrote {Path.GetFullPath(output)} ({string.Join(", ", sizes)} px)");

static string FindRepositoryRoot()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "ClaudeTrayStatus.slnx")))
        {
            return dir.FullName;
        }
    }

    throw new InvalidOperationException("Run this from inside the repository, or pass the output path.");
}
