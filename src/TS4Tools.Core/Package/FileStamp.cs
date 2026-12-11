// No legacy equivalent: s4pi keeps nothing about a file between two runs
// (legacy_references/Sims4Tools/s4pi/Package/Package.cs opens a package and reads its index each time). A cache that
// describes a file (the tuning cache of TS4Tools.Wrappers, GitHub issue 270) needs a cheap test for "the file did not
// change": its length and its write time.

namespace TS4Tools.Package;

/// <summary>
/// The length and the write time of a file. A cache record of a file is valid only while the file has the same
/// stamp.
/// </summary>
/// <param name="Length">The length of the file in bytes.</param>
/// <param name="WriteTimeUtcTicks">The last write time of the file (UTC ticks).</param>
public readonly record struct FileStamp(long Length, long WriteTimeUtcTicks)
{
    /// <summary>
    /// The time for which a file must be unchanged before a cache keeps a record of it. A file system stores a
    /// write time in steps (2 seconds on FAT), so a second write in the same step leaves the stamp as it was.
    /// </summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(2);

    /// <summary>
    /// True when a file with this stamp was unchanged for <see cref="SettleTime"/> at the moment
    /// <paramref name="lookedUtc"/>. Each write after that moment gives the file another write time. So what a
    /// caller reads after that moment from a file that still has this stamp are the bytes that the stamp stands for.
    /// </summary>
    /// <param name="lookedUtc">
    /// A moment that is not later than the read of the stamp: take the time first, then the stamp.
    /// </param>
    public bool IsSettledAt(DateTime lookedUtc) => lookedUtc.Ticks - WriteTimeUtcTicks >= SettleTime.Ticks;

    /// <summary>The stamp of a file now, or null when the file does not exist or cannot be looked at.</summary>
    /// <param name="path">The path of the file.</param>
    public static FileStamp? Of(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? new FileStamp(info.Length, info.LastWriteTimeUtc.Ticks) : null;
        }
        catch (Exception ex) when (IsFileProblem(ex) || ex is ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// The stamp of an open file now, read through its handle, or null when it cannot be read. The handle names the
    /// file that was opened, also after another program put a new file under the same path. The call does not
    /// touch a stream on the handle, so it is safe while another thread reads through such a stream.
    /// </summary>
    internal static FileStamp? Of(Microsoft.Win32.SafeHandles.SafeFileHandle handle)
    {
        try
        {
            return new FileStamp(RandomAccess.GetLength(handle), File.GetLastWriteTimeUtc(handle).Ticks);
        }
        catch (Exception ex) when (IsFileProblem(ex) || ex is ObjectDisposedException)
        {
            return null;
        }
    }

    private static bool IsFileProblem(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException;
}
