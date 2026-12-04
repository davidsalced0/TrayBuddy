using System.Text;

namespace ClaudeTray.Core.Transcript;

/// <summary>
/// Follows a growing JSONL file: remembers how far it has read and turns each chunk of new bytes
/// into complete lines, holding back a half-written last line until its newline arrives.
/// The caller does the file I/O, so this stays pure.
/// </summary>
public sealed class TranscriptTail
{
    private readonly List<byte> _partial = [];

    /// <summary>Bytes of the file consumed so far; the next read starts here.</summary>
    public long Offset { get; private set; }

    /// <summary>Starts at the current end of a file, so lines written before watching began are ignored.</summary>
    public static TranscriptTail StartingAt(long length) => new() { Offset = length };

    /// <summary>The file shrank or was replaced: read it again from the start.</summary>
    public void Reset()
    {
        Offset = 0;
        _partial.Clear();
    }

    /// <summary>Adds newly read bytes and returns the lines they completed (without line endings).</summary>
    public IReadOnlyList<string> Append(ReadOnlySpan<byte> chunk)
    {
        Offset += chunk.Length;
        var lines = new List<string>();
        foreach (var b in chunk)
        {
            if (b == (byte)'\n')
            {
                var line = Encoding.UTF8.GetString(_partial.ToArray()).TrimEnd('\r');
                _partial.Clear();
                if (line.Length > 0)
                {
                    lines.Add(line);
                }
            }
            else
            {
                _partial.Add(b);
            }
        }

        return lines;
    }
}
