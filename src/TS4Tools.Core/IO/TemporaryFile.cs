// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 64-79 (Save writes to Path.GetTempFileName()
//   in the system temp folder and copies back). Planned difference from legacy: TS4Tools writes beside the output and
//   renames, so that a failure never destroys the output; the rename needs the same folder. The name is the one of
//   release 0.5.0, "<output>.tmp-xxxxxxxx", with the output part cut when the whole name would not fit in a file name.

namespace TS4Tools.IO;

/// <summary>
/// A temporary file beside an output, for a write that ends with a rename into place. Its name is
/// <c>&lt;output file name&gt;.tmp-xxxxxxxx</c> (8 random hex digits), so a file that a killed run leaves shows the
/// output that it belongs to. When that name would have more than 255 UTF-8 bytes, the part of the output name is cut
/// at a character so that the whole name has 255 bytes.
/// </summary>
public static class TemporaryFile
{
    /// <summary>The longest file name in UTF-8 bytes (Linux, macOS); on Windows it is 255 UTF-16 units, which is not
    /// less than the bytes.</summary>
    private const int MaxNameBytes = 255;

    /// <summary>The length of ".tmp-" and 8 digits.</summary>
    private const int SuffixLength = 13;

    /// <summary>How many names <see cref="CreateBeside"/> tries when a file has the name already.</summary>
    private const int Attempts = 8;

    /// <summary>A new temporary name beside <paramref name="path"/> (a full path). The file is not created.</summary>
    /// <param name="path">The output.</param>
    public static string Beside(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string full = Path.GetFullPath(path);
        string folder = Path.GetDirectoryName(full) ?? Path.GetPathRoot(full)!;
        string name = Path.GetFileName(full);
        return Path.Combine(folder, Cut(name, MaxNameBytes - SuffixLength) + ".tmp-" + Guid.NewGuid().ToString("N")[..8]);
    }

    /// <summary>
    /// Creates an empty temporary file beside <paramref name="path"/> and returns its full path. The file is created
    /// as a new file, so a file or link that has the name already is never written over: another name is tried. The
    /// caller owns the file from here on, and deletes it when its write fails (<see cref="TryDelete"/>).
    /// </summary>
    /// <param name="path">The output.</param>
    /// <exception cref="IOException">No new file could be made in the folder.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder takes no new file.</exception>
    public static string CreateBeside(string path)
    {
        for (int attempt = 1; ; attempt++)
        {
            string temp = Beside(path);
            try
            {
                using (new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1))
                {
                }
                return temp;
            }
            catch (IOException) when (attempt < Attempts && File.Exists(temp))
            {
                // Another file has this name: try another one.
            }
        }
    }

    /// <summary>Deletes <paramref name="temp"/> when it exists. A failure is ignored: the file is only a leftover.</summary>
    /// <param name="temp">A temporary file that this run created, or null.</param>
    public static void TryDelete(string? temp)
    {
        if (temp is null)
            return;
        try
        {
            File.Delete(temp);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: a leftover beside the output.
        }
    }

    /// <summary><paramref name="name"/> with at most <paramref name="maxBytes"/> UTF-8 bytes, cut after a whole
    /// character (never inside a UTF-8 sequence or a surrogate pair).</summary>
    internal static string Cut(string name, int maxBytes)
    {
        if (Encoding.UTF8.GetByteCount(name) <= maxBytes)
            return name;
        int bytes = 0;
        int end = 0;
        foreach (var rune in name.EnumerateRunes())
        {
            if (bytes + rune.Utf8SequenceLength > maxBytes)
                break;
            bytes += rune.Utf8SequenceLength;
            end += rune.Utf16SequenceLength;
        }
        return name[..end];
    }
}
