using System.Drawing.Imaging;
using TrayBuddy.IconGen;

// Usage: TrayBuddy.IconGen [output.ico]
// Without an argument it writes src/TrayBuddy.App/Assets/AppIcon.ico, found from the solution folder.
// Beside the .ico it also writes a 256 px .png of the same name, for pictures inside the app,
// and it writes the installer's splash to tools/dev/InstallerSplash.png.
int[] sizes = [16, 20, 24, 32, 40, 48, 64, 256];
const int PictureSize = 256;

var output = args.Length > 0 ? args[0] : Path.Combine(FindRepositoryRoot(), "src", "TrayBuddy.App", "Assets", "AppIcon.ico");
IconFile.Write(output, sizes, AppIconArt.Draw);
Console.WriteLine($"Wrote {Path.GetFullPath(output)} ({string.Join(", ", sizes)} px)");

var picture = Path.ChangeExtension(output, ".png");
using (var bitmap = AppIconArt.Draw(PictureSize))
{
    bitmap.Save(picture, ImageFormat.Png);
}

Console.WriteLine($"Wrote {Path.GetFullPath(picture)} ({PictureSize} px)");

// The installer's splash, which tools/dev/pack.ps1 gives to vpk pack.
var splash = Path.Combine(FindRepositoryRoot(), "tools", "dev", "InstallerSplash.png");
using (var bitmap = SplashArt.Draw())
{
    bitmap.Save(splash, ImageFormat.Png);
}

Console.WriteLine($"Wrote {splash} ({SplashArt.Width} x {SplashArt.Height} px, progress bar {SplashArt.ProgressColor})");

static string FindRepositoryRoot()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "TrayBuddy.slnx")))
        {
            return dir.FullName;
        }
    }

    throw new InvalidOperationException("Run this from inside the repository, or pass the output path.");
}
