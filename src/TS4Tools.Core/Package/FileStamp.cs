// No legacy equivalent: s4pi keeps nothing about a file between two runs
// (legacy_references/Sims4Tools/s4pi/Package/Package.cs opens a package and reads its index each time). A cache that
// describes a file (the tuning cache of TS4Tools.Wrappers, GitHub issue 270) needs a cheap test for "the file did not
// change": its length and its write time.

namespace TS4Tools.Package;

/// <summary>
/// The length and the write time of a file when the tool looked at it. A cache record of a file is valid only while
/// the file has the same stamp.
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

    /// <summary>When the stamp was taken (UTC ticks). Not part of the comparison of two stamps.</summary>
    public long TakenUtcTicks { get; init; }

    /// <summary>
    /// True when the file was unchanged for <see cref="SettleTime"/> when the stamp was taken. Each write after that
    /// moment gives the file another write time, so a record with this stamp cannot describe older bytes.
    /// </summary>
    public bool IsSettled => TakenUtcTicks - WriteTimeUtcTicks >= SettleTime.Ticks;

    /// <summary>Two stamps are equal when the length and the write time are equal.</summary>
    public bool Equals(FileStamp other) => Length == other.Length && WriteTimeUtcTicks == other.WriteTimeUtcTicks;

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Length, WriteTimeUtcTicks);

    /// <summary>The stamp of a file now, or null when the file does not exist or cannot be looked at.</summary>
    /// <param name="path">The path of the file.</param>
    public static FileStamp? Of(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        try
        {
            long taken = DateTime.UtcNow.Ticks;
            var info = new FileInfo(path);
            if (!info.Exists)
                return null;
            return new FileStamp(info.Length, info.LastWriteTimeUtc.Ticks) { TakenUtcTicks = taken };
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
            long taken = DateTime.UtcNow.Ticks;
            return new FileStamp(RandomAccess.GetLength(handle), File.GetLastWriteTimeUtc(handle).Ticks) { TakenUtcTicks = taken };
        }
        catch (Exception ex) when (IsFileProblem(ex) || ex is ObjectDisposedException)
        {
            return null;
        }
    }

    private static bool IsFileProblem(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException;
}
