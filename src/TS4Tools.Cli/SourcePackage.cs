// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 239 (a package file is opened once, with
//   FileShare.ReadWrite, and read through that stream). Legacy has no record of a file between two runs. Here the
//   source package of 'unpack --type' is opened once with FileShare.Read, hashed and read through that one handle,
//   and its length and write time are compared again before a result is written. This planned difference from legacy
//   makes sure that the hash in the manifest describes the bytes that were read, and that 'pack' copies the bytes of
//   the file that 'unpack' read.

using TS4Tools.Cli.Commands;
using TS4Tools.Package;
using TS4Tools.Privacy;

namespace TS4Tools.Cli;

/// <summary>
/// A package file that is hashed and read through one handle: the source package of <c>unpack --type</c> and of the
/// <c>pack</c> of its directory. Other programs may not open it for writing while it is open (on Windows; Linux and
/// macOS do not enforce that), and <see cref="ChangedSinceOpen"/> tells if its length or write time changed.
/// </summary>
internal sealed class SourcePackage : IAsyncDisposable
{
    private readonly FileStream _stream;
    private readonly FileStamp _stamp;
    private readonly Func<Microsoft.Win32.SafeHandles.SafeFileHandle, FileStamp?> _readStamp;

    private SourcePackage(string path, FileStream stream, FileStamp stamp,
        Func<Microsoft.Win32.SafeHandles.SafeFileHandle, FileStamp?> readStamp, DbpfPackage package, string sha256)
    {
        Path = path;
        _stream = stream;
        _stamp = stamp;
        _readStamp = readStamp;
        Package = package;
        Sha256 = sha256;
    }

    /// <summary>The path of the file, as the user or the manifest gave it.</summary>
    public string Path { get; }

    /// <summary>The package, read through the same handle as the hash.</summary>
    public DbpfPackage Package { get; }

    /// <summary>The length of the file in bytes when it was opened.</summary>
    public long Size => _stamp.Length;

    /// <summary>SHA-256 of the whole file, lowercase hex.</summary>
    public string Sha256 { get; }

    /// <summary>
    /// Opens <paramref name="path"/>, takes its length and write time, calls <paramref name="checkSize"/> with the
    /// length (so that a caller can stop before the hash, which reads the whole file), hashes the file and opens the
    /// package from the same handle.
    /// </summary>
    /// <exception cref="CliException">The file is missing or is not a valid package, or <paramref name="checkSize"/>
    /// refused the length.</exception>
    /// <exception cref="CliException">The file cannot be opened, for example because another program has it open for
    /// writing; the message ends with a hint.</exception>
    /// <exception cref="CliException">The length and the write time of the open file cannot be read. Without them
    /// <see cref="ChangedSinceOpen"/> cannot tell a change, so the file is not used.</exception>
    /// <param name="readStamp">Reads the length and the write time of the open file (replaceable for tests); null
    /// for <see cref="FileStamp.Of(Microsoft.Win32.SafeHandles.SafeFileHandle)"/>.</param>
    public static async Task<SourcePackage> OpenAsync(string path, Action<long>? checkSize, PathRedactor redactor,
        CancellationToken ct, Func<Microsoft.Win32.SafeHandles.SafeFileHandle, FileStamp?>? readStamp = null)
    {
        readStamp ??= FileStamp.Of;
        if (!File.Exists(path))
            throw new CliException($"package not found: {path}");
        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.Asynchronous);
        }
        catch (IOException ex) when (ex is not FileNotFoundException and not DirectoryNotFoundException)
        {
            // FileShare.Read refuses a file that another program has open for writing (Windows enforces it). Only
            // Windows tells that case apart (ERROR_SHARING_VIOLATION); elsewhere the hint follows the original text.
            const int SharingViolation = unchecked((int)0x80070020);
            string hint = "If another program has the package open for writing, close it, or copy the package and use the copy.";
            if (ex.HResult == SharingViolation)
                throw new CliException($"{path} is open for writing in another program. Close it, or copy the package and use the copy.");
            throw new CliException($"{path}: {redactor.RedactMessage(ex)} {hint}");
        }
        try
        {
            // The check for a change fails closed: two stamps that cannot be read would compare as equal, and the
            // run would go on with a file that it cannot watch.
            if (readStamp(stream.SafeFileHandle) is not { } stamp)
                throw new CliException(
                    $"{path}: the length and the write time of the open file cannot be read, so a change of the file during the run cannot be seen. Copy the package to another folder and use the copy.");
            checkSize?.Invoke(stamp.Length);
            byte[] hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
            stream.Position = 0;
            var package = await PackageFiles.OpenReadAsync(stream, path, ct).ConfigureAwait(false);
            return new SourcePackage(path, stream, stamp, readStamp, package, Convert.ToHexStringLower(hash));
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// True when the length or the write time of the open file is not what it was at <see cref="OpenAsync"/>: another
    /// program wrote the file, and what was read from it is not the file of the hash. Also true when the length and
    /// the write time can no longer be read: the file then counts as changed, because nothing shows that it is not.
    /// </summary>
    public bool ChangedSinceOpen() => _readStamp(_stream.SafeFileHandle) != _stamp;

    /// <summary>
    /// True when <see cref="ChangedSinceOpen"/>, or when the file that the path names now has another length or write
    /// time than the open file: another program moved or copied a new file to the path, or a link of the path now
    /// leads to another file. The path is followed to its final target (a link, a chain of links, a relative link and
    /// a link in a parent folder), so a package given through a link is no change. A hard link names the open file
    /// itself.
    /// </summary>
    public bool ChangedOrReplacedSinceOpen() => ChangedSinceOpen() || StampOfTarget(Path) != _stamp;

    /// <summary>
    /// True when the file that the path names now holds the bytes that were hashed at <see cref="OpenAsync"/>. It
    /// reads the whole file. With <see cref="ChangedOrReplacedSinceOpen"/> it also sees a file with the same length
    /// and write time that took the place of the open file.
    /// </summary>
    public async Task<bool> PathHoldsTheReadBytesAsync(CancellationToken ct)
    {
        try
        {
            var stream = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.Asynchronous);
            await using (stream.ConfigureAwait(false))
            {
                byte[] hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
                return Convert.ToHexStringLower(hash) == Sha256;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The stamp of the file that <paramref name="path"/> names after all its links, or null when there is none.</summary>
    private static FileStamp? StampOfTarget(string path)
    {
        try
        {
            // The full path: for a relative path whose link has a relative target, .NET 10 resolves the final target
            // against the root folder, not against the folder of the link.
            path = System.IO.Path.GetFullPath(path);
            if (new FileInfo(path).LinkTarget is null)
                return FileStamp.Of(path);
            return File.ResolveLinkTarget(path, returnFinalTarget: true) is { Exists: true } target ? FileStamp.Of(target.FullName) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Copies the bytes of the open file (the bytes that were read, also when another file was moved to the path) to
    /// a new file <paramref name="destination"/>. The copy reads through the handle by offset, so it does not move the
    /// stream of the package.
    /// </summary>
    /// <exception cref="CliException">The file became shorter during the copy.</exception>
    public async Task CopyToAsync(string destination, CancellationToken ct)
    {
        var handle = _stream.SafeFileHandle;
        var target = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.Asynchronous);
        await using (target.ConfigureAwait(false))
        {
            var buffer = new byte[1 << 16];
            long offset = 0;
            while (offset < _stamp.Length)
            {
                int count = (int)Math.Min(buffer.Length, _stamp.Length - offset);
                int read = await RandomAccess.ReadAsync(handle, buffer.AsMemory(0, count), offset, ct).ConfigureAwait(false);
                if (read == 0)
                    throw new CliException($"{Path} became shorter while the tool copied it. Nothing was written.");
                await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                offset += read;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Package.DisposeAsync().ConfigureAwait(false);
        await _stream.DisposeAsync().ConfigureAwait(false);
    }
}
