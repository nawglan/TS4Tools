// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 239 (a package file is opened once, with
//   FileShare.ReadWrite, and read through that stream). Legacy has no record of a file between two runs. Here the
//   source package of 'unpack --type' is opened once with FileShare.Read, hashed and read through that one handle,
//   and its length and write time are compared again before a result is written. This planned difference from legacy
//   makes sure that the hash in the manifest describes the bytes that were read, and that 'pack' copies the bytes of
//   the file that 'unpack' read.

using TS4Tools.Cli.Commands;
using TS4Tools.Package;

namespace TS4Tools.Cli;

/// <summary>
/// A package file that is hashed and read through one handle: the source package of <c>unpack --type</c> and of the
/// <c>pack</c> of its directory. Other programs may not open it for writing while it is open (on Windows; Linux and
/// macOS do not enforce that), and <see cref="ChangedSinceOpen"/> tells if its length or write time changed.
/// </summary>
internal sealed class SourcePackage : IAsyncDisposable
{
    private readonly FileStream _stream;
    private readonly FileStamp? _stamp;

    private SourcePackage(string path, FileStream stream, FileStamp? stamp, DbpfPackage package, string sha256)
    {
        Path = path;
        _stream = stream;
        _stamp = stamp;
        Package = package;
        Sha256 = sha256;
    }

    /// <summary>The path of the file, as the user or the manifest gave it.</summary>
    public string Path { get; }

    /// <summary>The package, read through the same handle as the hash.</summary>
    public DbpfPackage Package { get; }

    /// <summary>The length of the file in bytes when it was opened.</summary>
    public long Size => _stamp?.Length ?? _stream.Length;

    /// <summary>SHA-256 of the whole file, lowercase hex.</summary>
    public string Sha256 { get; }

    /// <summary>
    /// Opens <paramref name="path"/>, takes its length and write time, calls <paramref name="checkSize"/> with the
    /// length (so that a caller can stop before the hash, which reads the whole file), hashes the file and opens the
    /// package from the same handle.
    /// </summary>
    /// <exception cref="CliException">The file is missing or is not a valid package, or <paramref name="checkSize"/>
    /// refused the length.</exception>
    /// <exception cref="IOException">The file cannot be opened, for example because another program writes it.</exception>
    public static async Task<SourcePackage> OpenAsync(string path, Action<long>? checkSize, CancellationToken ct)
    {
        if (!File.Exists(path))
            throw new CliException($"package not found: {path}");
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.Asynchronous);
        try
        {
            var stamp = FileStamp.Of(stream.SafeFileHandle);
            checkSize?.Invoke(stamp?.Length ?? stream.Length);
            byte[] hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
            stream.Position = 0;
            var package = await PackageFiles.OpenReadAsync(stream, path, ct).ConfigureAwait(false);
            return new SourcePackage(path, stream, stamp, package, Convert.ToHexStringLower(hash));
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// True when the length or the write time of the open file is not what it was at <see cref="OpenAsync"/>: another
    /// program wrote the file, and what was read from it is not the file of the hash.
    /// </summary>
    public bool ChangedSinceOpen() => FileStamp.Of(_stream.SafeFileHandle) != _stamp;

    public async ValueTask DisposeAsync()
    {
        await Package.DisposeAsync().ConfigureAwait(false);
        await _stream.DisposeAsync().ConfigureAwait(false);
    }
}
