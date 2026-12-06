using System.Drawing;
using System.Drawing.Imaging;

namespace ClaudeTray.IconGen;

/// <summary>Writes several sizes of one drawing as a single .ico, each stored as a PNG.</summary>
internal static class IconFile
{
    public static void Write(string path, IReadOnlyList<int> sizes, Func<int, Bitmap> draw)
    {
        var images = new List<byte[]>();
        foreach (var size in sizes)
        {
            using var bitmap = draw(size);
            using var stream = new MemoryStream();
            bitmap.Save(stream, ImageFormat.Png);
            images.Add(stream.ToArray());
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var file = File.Create(path);
        using var writer = new BinaryWriter(file);

        // ICONDIR: reserved, type 1 (icon), count.
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)sizes.Count);

        var offset = 6 + (16 * sizes.Count);
        for (var i = 0; i < sizes.Count; i++)
        {
            // ICONDIRENTRY: a width or height of 256 is stored as 0.
            writer.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            writer.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(images[i].Length);
            writer.Write(offset);
            offset += images[i].Length;
        }

        foreach (var image in images)
        {
            writer.Write(image);
        }
    }
}
