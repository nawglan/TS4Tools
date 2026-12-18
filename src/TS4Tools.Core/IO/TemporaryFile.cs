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

    /// <summary>How many names <see cref="CreateBeside(string, FileAccess, FileOptions)"/> tries when a file has the name already.</summary>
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
    /// Creates a new temporary file beside <paramref name="path"/> and returns it open: the only open of the file. Its
    /// full path is <see cref="FileStream.Name"/>. The file is made with <see cref="FileMode.CreateNew"/>, so a file or
    /// symbolic link that has the name already is never opened (another name is tried). Write and read the file through
    /// this stream: a second open by its path can go through a link that another user of the folder put there in the
    /// meantime. The caller owns the file, and deletes it when its write fails (<see cref="TryDelete"/>).
    /// On Linux and macOS the file is created private (<see cref="PrivateMode"/>, read and write for the owner only),
    /// because it can hold a copy of a package that others must not read. A file that is renamed into place gets its
    /// final mode with <see cref="SetFinalMode"/> just before the rename.
    /// </summary>
    /// <param name="path">The output.</param>
    /// <param name="access">Write, or ReadWrite for a file that is read back.</param>
    /// <param name="options">For example <see cref="FileOptions.Asynchronous"/>.</param>
    /// <exception cref="IOException">No new file could be made in the folder.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder takes no new file.</exception>
    public static FileStream CreateBeside(string path, FileAccess access = FileAccess.Write,
        FileOptions options = FileOptions.None) =>
        CreateBeside(path, access, options, PrivateMode, Beside);

    /// <summary>The mode of a temporary file on Linux and macOS: read and write for the owner only.</summary>
    public const UnixFileMode PrivateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>
    /// Gives <paramref name="temp"/> (a stream of <see cref="CreateBeside(string, FileAccess, FileOptions)"/>) its final
    /// mode on Linux and macOS, through its handle. Call it just before the rename into place. With
    /// <paramref name="mode"/> null, the mode is the one that a plain create of a new file in that folder gives: the
    /// tool finds it with an empty probe file, so it follows the umask of the moment and a default ACL of the folder,
    /// as the released tool did when it created the file with that mode. Nothing happens on Windows.
    /// </summary>
    /// <param name="temp">The open temporary file.</param>
    /// <param name="mode">The exact mode, or null for the mode of a plain create.</param>
    public static void SetFinalMode(FileStream temp, UnixFileMode? mode = null)
    {
        ArgumentNullException.ThrowIfNull(temp);
        if (OperatingSystem.IsWindows())
            return;
        File.SetUnixFileMode(temp.SafeFileHandle, mode ?? PlainCreateMode(temp.Name));
    }

    /// <summary>The mode of a new file of a plain create beside <paramref name="path"/>: an empty probe that is
    /// created with the default mode and deleted when it closes. It never holds data.</summary>
    [UnsupportedOSPlatform("windows")]
    internal static UnixFileMode PlainCreateMode(string path)
    {
        using var probe = CreateBeside(path, FileAccess.Write, FileOptions.DeleteOnClose, null, Beside);
        return File.GetUnixFileMode(probe.SafeFileHandle);
    }

    /// <summary><see cref="CreateBeside(string, FileAccess, FileOptions)"/> with the mode
    /// <paramref name="unixCreateMode"/> (null: the default of a plain create) and the names of
    /// <paramref name="names"/>: a test gives a name that it planted a link at.</summary>
    internal static FileStream CreateBeside(string path, FileAccess access, FileOptions options,
        UnixFileMode? unixCreateMode, Func<string, string> names)
    {
        var settings = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = access,
            Share = FileShare.None,
            Options = options,
            BufferSize = 4096,
        };
        if (unixCreateMode is { } mode && !OperatingSystem.IsWindows())
            settings.UnixCreateMode = mode;
        for (int attempt = 1; ; attempt++)
        {
            string temp = names(path);
            try
            {
                return new FileStream(temp, settings);
            }
            catch (IOException) when (attempt < Attempts && Taken(temp))
            {
                // Another file, folder or link has this name: try another one.
            }
        }
    }

    /// <summary>True when something has the name <paramref name="temp"/>: a file, a folder, or a link (also one
    /// whose target does not exist).</summary>
    private static bool Taken(string temp) =>
        File.Exists(temp) || Directory.Exists(temp) || new FileInfo(temp).LinkTarget is not null;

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
