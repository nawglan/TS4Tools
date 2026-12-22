using TS4Tools.Compression;
using TS4Tools.IO;
using TS4Tools.Resources;

namespace TS4Tools.Package;

/// <summary>
/// Implementation of a DBPF package file.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs
///
/// Header format (96 bytes):
/// - Offset 0: Magic "DBPF" (lines 593)
/// - Offset 4: Major version = 2 (lines 594)
/// - Offset 8: Minor version = 1 (lines 595)
/// - Offset 36: Index count (line 601)
/// - Offset 40: Index position low (line 604)
/// - Offset 44: Index size (line 602)
/// - Offset 60: Unused4 = 3 (lines 596, 603)
/// - Offset 64: Index position (line 604)
/// - Offset 68: Unused5 (28 bytes, line 338)
///
/// Wrapper resolution: <see cref="GetResourceAsync(IResourceIndexEntry, bool, CancellationToken)"/> routes through
/// <see cref="ResourceHandlers"/> (default <see cref="ResourceHandlerRegistry.Shared"/>), mirroring
/// legacy WrapperDealer.GetResource (WrapperDealer.cs lines 53-67).
///
/// Thread safety: all reads of the shared backing stream are serialised with a semaphore, so concurrent
/// <see cref="GetResourceDataAsync"/> calls do not race on <see cref="Stream.Position"/>. Index mutation
/// (add/replace/delete/sort) is not thread-safe, as in legacy.
///
/// Reading flow: constructor → CheckHeader() → Index property (lines 547-636)
/// Saving flow: SavePackage() → SaveAs() (lines 54-174)
/// </remarks>
public sealed class DbpfPackage : IMutablePackage
{
    private readonly Stream? _stream;
    private readonly bool _leaveOpen;
    private readonly List<ResourceIndexEntry> _resources = [];
    private readonly SemaphoreSlim _streamLock = new(1, 1);
    private IResourceHandlerRegistry? _resourceHandlers;
    private uint _indexType;
    private bool _disposed;

    // The handle of the package file, taken once before the first read: ReadFileStamp asks the system about the
    // handle and does not touch _stream, which another thread can be reading through. Null without a file.
    private readonly Microsoft.Win32.SafeHandles.SafeFileHandle? _fileHandle;

    // Set when an in-place save failed after it started overwriting the backing file: the file then no longer
    // matches the in-memory index, so reading or saving from it would produce garbage. Holds the full path of the
    // package file and the recovery copy. One field, so that the guard (ThrowIfBackingDamaged) cannot see a half-set
    // state.
    private (string PackagePath, string RecoveryPath)? _damage;

    /// <summary>
    /// Test seam: invoked by <see cref="SaveAsync(IProgress{PackageSaveProgress}?, CancellationToken)"/> just before it starts overwriting the backing file, so tests can
    /// simulate a failure there (an <see cref="IOException"/> thrown here is handled like a failed overwrite).
    /// </summary>
    internal Action? BeforeOverwriteForTesting { get; set; }

    // Header data
    private byte[] _header = new byte[PackageLimits.HeaderSize];

    /// <summary>The file path this package was loaded from, if any.</summary>
    public string? FilePath { get; }
    /// <summary>Whether the package has unsaved changes.</summary>
    public bool IsDirty { get; private set; }
    /// <summary>Whether the package is read-only.</summary>
    public bool IsReadOnly { get; }

    /// <summary>
    /// The stamp of the package file when its index was last read (at open, and after a save to its file), or null:
    /// for a package that was not opened from a file, when the file changed while the index was read, after a save
    /// that failed while it overwrote the file, after a save that did not give the file a later write time, and
    /// after <see cref="TrustedFileStamp"/> found another index in the file than the one that was read.
    /// </summary>
    internal FileStamp? IndexFileStamp => _indexLook?.Stamp;

    /// <summary>
    /// The stamp of the open package file now, read through the open handle, or null for a package that was not
    /// opened from a file. The handle names the file that this package reads, also when another program put a new
    /// file under <see cref="FilePath"/>.
    /// </summary>
    internal FileStamp? ReadFileStamp() => _fileHandle is { } handle ? FileStamp.Of(handle) : null;

    /// <summary>
    /// The stamp of the package file, when the index in memory is proven to be the index of that file and the file
    /// cannot change any more without a new stamp. Else null.
    /// </summary>
    /// <remarks>
    /// <para>Legacy has no counterpart. A cache that describes the package file (<c>AsmTuningCache</c> of
    /// <c>TS4Tools.Wrappers</c>) uses it: what a caller reads through this package after a call that gave a stamp
    /// is what the file with that stamp holds, as long as later calls give the same stamp.</para>
    /// <para>The method gives a stamp only when all of this holds. The file that the open handle reads has the
    /// stamp that it had when the index was read, so no other program changed it in place. The file under
    /// <see cref="FilePath"/> has that stamp too, so no other program put a new file there. The last write is
    /// older than <see cref="FileStamp.SettleTime"/>, so a later write must change the stamp. And the index was
    /// read after that settle time, or the index of the file now has the same bytes as the index that was read.
    /// The last test covers a package that was opened or saved right after a write: another write in the same
    /// step of the write time would leave the stamp as it was.</para>
    /// <para>The method reads the file through the handle and not through the stream of the package, so it is
    /// safe on any thread while another thread reads resources.</para>
    /// </remarks>
    public FileStamp? TrustedFileStamp()
    {
        if (FilePath is not { } path || _fileHandle is not { } handle || _indexLook is not { } look)
            return null;
        var lookedUtc = DateTime.UtcNow;
        if (FileStamp.Of(handle) is not { } open || open != look.Stamp
            || FileStamp.Of(path) is not { } named || named != look.Stamp
            || !look.Stamp.IsSettledAt(lookedUtc))
            return null;
        if (look.Proven)
            return look.Stamp;

        // The index was read less than the settle time after the last write. The file is settled now, so one
        // comparison of the index bytes decides for as long as the stamp stays.
        if (!IndexOfFileIs(handle, look))
        {
            Interlocked.CompareExchange(ref _indexLook, null, look);
            return null;
        }
        Interlocked.CompareExchange(ref _indexLook, look with { Digest = null }, look);
        return look.Stamp;
    }

    /// <summary>
    /// What the package knows about its file from the last read of the index. An object that is replaced as a
    /// whole, so that a reader on another thread never sees half of a change.
    /// </summary>
    /// <param name="Stamp">The stamp of the file, the same before and after the read.</param>
    /// <param name="IndexPosition">The position of the index that was read.</param>
    /// <param name="IndexSize">The size of the index that was read, in bytes.</param>
    /// <param name="Digest">
    /// Null when the index in memory is proven to be the index of a file with this stamp (see <see cref="Proven"/>).
    /// Else the SHA-256 of the header and the index as read (<see cref="DigestOf"/>), which
    /// <see cref="TrustedFileStamp"/> compares with the file after the settle time. A digest and not the bytes,
    /// because the index of a large package is several megabytes.
    /// </param>
    private sealed record IndexLook(FileStamp Stamp, int IndexPosition, int IndexSize, byte[]? Digest)
    {
        /// <summary>
        /// True when the index in memory is proven to be the index of a file with this stamp: the file was settled
        /// when the index was read, or <see cref="TrustedFileStamp"/> compared the index bytes after the settle
        /// time. The one sign of it is that no digest is left to compare.
        /// </summary>
        public bool Proven => Digest is null;
    }

    private IndexLook? _indexLook;

    private static byte[] DigestOf(ReadOnlySpan<byte> header, ReadOnlySpan<byte> index)
    {
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        hash.AppendData(header);
        hash.AppendData(index);
        return hash.GetHashAndReset();
    }

    /// <summary>
    /// Reads the header and the index of the file again, through the handle, and compares them with the digest of
    /// what the package read.
    /// </summary>
    private static bool IndexOfFileIs(Microsoft.Win32.SafeHandles.SafeFileHandle handle, IndexLook look)
    {
        if (look.Digest is not { } digest)
            return false;
        try
        {
            var header = new byte[PackageLimits.HeaderSize];
            var index = new byte[look.IndexSize];
            return ReadFully(handle, header, 0) && ReadFully(handle, index, look.IndexPosition)
                && DigestOf(header, index).AsSpan().SequenceEqual(digest);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ObjectDisposedException)
        {
            return false;
        }
    }

    private static bool ReadFully(Microsoft.Win32.SafeHandles.SafeFileHandle handle, Span<byte> buffer, long offset)
    {
        int done = 0;
        while (done < buffer.Length)
        {
            int read = RandomAccess.Read(handle, buffer[done..], offset + done);
            if (read == 0)
                return false;
            done += read;
        }
        return true;
    }

    /// <summary>
    /// Records the state of the file for the index that was just read. <paramref name="before"/> and
    /// <paramref name="lookedUtc"/> were taken before the read of the header.
    /// </summary>
    /// <param name="before">The stamp of the file before the read, or null.</param>
    /// <param name="lookedUtc">The time before <paramref name="before"/> was taken.</param>
    /// <param name="index">The index that was read: its position and its bytes (none for a package with no index).</param>
    /// <param name="replaces">
    /// The stamp that the file had before a save wrote it, or null at open. A save must give the file a later
    /// write time, or it gives no look: a stamp with a write time that did not move forward does not tell the new
    /// bytes from older ones (those before this save, or those of an earlier save with the same length). A file
    /// system that sets the write time only when the writing handle closes leaves it as it was for each save of
    /// an open package.
    /// </param>
    private void RecordIndexLook(FileStamp? before, DateTime lookedUtc, (int Position, byte[] Bytes) index, FileStamp? replaces = null)
    {
        if (before is not { } first || ReadFileStamp() is not { } after || first != after
            || (replaces is { } old && first.WriteTimeUtcTicks <= old.WriteTimeUtcTicks))
        {
            _indexLook = null;
            return;
        }
        // The digest is needed only for a file that was not settled at the read: TrustedFileStamp compares it later.
        _indexLook = new IndexLook(first, index.Position, index.Bytes.Length,
            first.IsSettledAt(lookedUtc) ? null : DigestOf(_header, index.Bytes));
    }

    /// <summary>
    /// Gets or sets the registry used to resolve resource wrappers in <see cref="GetResourceAsync(IResourceIndexEntry, CancellationToken)"/>.
    /// Defaults to <see cref="ResourceHandlerRegistry.Shared"/>.
    /// </summary>
    [AllowNull]
    public IResourceHandlerRegistry ResourceHandlers
    {
        get => _resourceHandlers ?? ResourceHandlerRegistry.Shared;
        set => _resourceHandlers = value;
    }

    /// <summary>Package header: "DBPF" magic bytes (offset 0).</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 263</remarks>
    public ReadOnlyMemory<byte> Magic => _header.AsSpan(0, 4).ToArray();

    /// <summary>Package header: unused (offset 0x14).</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 288</remarks>
    public int Unused1
    {
        get => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(0x14));
        set => SetHeaderInt32(0x14, value);
    }

    /// <summary>Package header: unused (offset 0x20).</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 303</remarks>
    public int Unused2
    {
        get => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(0x20));
        set => SetHeaderInt32(0x20, value);
    }

    /// <summary>Package header: index record position low (offset 40; 0 when the position is at offset 64).</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 313</remarks>
    public int IndexRecordPositionLow => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(40));

    /// <summary>Package header: unused (first int of the 12 bytes at offset 48).</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 323</remarks>
    public int Unused3
    {
        get => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(48));
        set => SetHeaderInt32(48, value);
    }

    /// <summary>Package header: offset 60, always 3.</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 328</remarks>
    public int Unused4
    {
        get => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(60));
        set => SetHeaderInt32(60, value);
    }

    /// <summary>Package header: unused 28 bytes at offset 68.</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 338</remarks>
    /// <exception cref="ArgumentException">Setting a value that is not exactly 28 bytes.</exception>
    public ReadOnlyMemory<byte> Unused5
    {
        get => _header.AsSpan(68, 28).ToArray();
        set
        {
            if (value.Length != Unused5Length)
                throw new ArgumentException($"Unused5 must be exactly {Unused5Length} bytes, got {value.Length}.", nameof(value));
            ThrowIfNotWritable();
            value.Span.CopyTo(_header.AsSpan(68, Unused5Length));
            IsDirty = true;
        }
    }

    /// <summary>Length in bytes of <see cref="Unused5"/>.</summary>
    public const int Unused5Length = 28;

    /// <summary>Package index: the index type flags read from the index (0 for a new package).</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 352; PackageIndex.cs lines 35-36, 57</remarks>
    public uint IndexType => _indexType;

    /// <summary>Package major version (usually 2).</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 268</remarks>
    public int MajorVersion => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(4));

    /// <summary>Package minor version (usually 1).</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 273</remarks>
    public int MinorVersion => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(8));

    /// <summary>User version major (typically 0).</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 278</remarks>
    public int UserVersionMajor
    {
        get => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(0x0C));
        set => SetHeaderInt32(0x0C, value);
    }

    /// <summary>User version minor (typically 0).</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 283</remarks>
    public int UserVersionMinor
    {
        get => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(0x10));
        set => SetHeaderInt32(0x10, value);
    }

    /// <summary>Creation timestamp (typically not set).</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 293</remarks>
    public int CreationTime
    {
        get => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(0x18));
        set => SetHeaderInt32(0x18, value);
    }

    /// <summary>Last update timestamp (typically not set).</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 298</remarks>
    public int UpdatedTime
    {
        get => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(0x1C));
        set => SetHeaderInt32(0x1C, value);
    }

    /// <summary>Number of entries in the package index.</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 308</remarks>
    public int HeaderIndexCount => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(36));

    /// <summary>Index size on disk in bytes.</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 318</remarks>
    public int HeaderIndexSize => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(44));

    /// <summary>Index position in file.</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 333</remarks>
    public int HeaderIndexPosition
    {
        get
        {
            int pos = BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(64));
            return pos != 0 ? pos : BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(40));
        }
    }

    /// <summary>
    /// Writes a 32-bit header field (user version, unused fields, timestamps) and marks the package dirty.
    /// The index fields (count, size, positions) are not settable: the writer always recomputes them.
    /// </summary>
    /// <remarks>
    /// Legacy exposes these fields read-only (legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 278-338)
    /// but SaveAs writes the in-memory header verbatim (line 99), so values carried in the header survive a save.
    /// The setters let a rebuilt package (e.g. the CLI <c>pack</c> command) restore them on a new package.
    /// </remarks>
    private void SetHeaderInt32(int offset, int value)
    {
        ThrowIfNotWritable();
        BinaryPrimitives.WriteInt32LittleEndian(_header.AsSpan(offset), value);
        IsDirty = true;
    }

    private void ThrowIfNotWritable()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsReadOnly) throw new InvalidOperationException("Package is read-only.");
    }

    private int IndexCount => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(36));
    private int IndexSize => BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(44));
    private int IndexPosition
    {
        get
        {
            int pos = BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(64));
            return pos != 0 ? pos : BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(40));
        }
    }

    /// <summary>The number of resources in the package.</summary>
    public int ResourceCount => _resources.Count;
    /// <summary>The resource index entries in the package.</summary>
    public IReadOnlyList<IResourceIndexEntry> Resources => _resources;

    /// <summary>Raised when the resource index is invalidated.</summary>
    public event EventHandler? ResourceIndexInvalidated;

    /// <summary>
    /// Raises the ResourceIndexInvalidated event.
    /// </summary>
    private void OnResourceIndexInvalidated()
    {
        ResourceIndexInvalidated?.Invoke(this, EventArgs.Empty);
    }

    private DbpfPackage(Stream? stream, string? filePath, bool isReadOnly, bool leaveOpen)
    {
        _stream = stream;
        FilePath = filePath;
        IsReadOnly = isReadOnly;
        _leaveOpen = leaveOpen;
        _fileHandle = filePath is not null && stream is FileStream file ? file.SafeFileHandle : null;
    }

    /// <summary>
    /// Creates a new empty package.
    /// </summary>
    /// <param name="major">DBPF major version; legacy only supports 2.</param>
    /// <exception cref="PackageFormatException"><paramref name="major"/> is not a supported version.</exception>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 169-183, 527-545, 594</remarks>
    public static DbpfPackage CreateNew(int major = 2)
    {
        if (!SupportedMajors.Contains(major))
            throw new PackageFormatException(
                $"Expected major version(s) '{string.Join(", ", SupportedMajors)}'.  Found '{major}'.");

        var package = new DbpfPackage(null, null, false, false);
        package.InitializeHeader(major, 1);
        return package;
    }

    // Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 594
    private static readonly int[] SupportedMajors = [2];

    /// <summary>
    /// Opens a package from a file.
    /// </summary>
    public static async Task<DbpfPackage> OpenAsync(
        string path,
        bool readWrite = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);

        var fileAccess = readWrite ? FileAccess.ReadWrite : FileAccess.Read;
        // Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 239 (FileShare.ReadWrite)
        var stream = new FileStream(path, FileMode.Open, fileAccess, FileShare.ReadWrite, 4096, FileOptions.Asynchronous);

        try
        {
            var package = new DbpfPackage(stream, path, !readWrite, leaveOpen: false);
            await package.LoadAsync(cancellationToken).ConfigureAwait(false);
            return package;
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Opens a package from a stream.
    /// </summary>
    public static async Task<DbpfPackage> OpenAsync(
        Stream stream,
        bool leaveOpen = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var package = new DbpfPackage(stream, null, !stream.CanWrite, leaveOpen);
        await package.LoadAsync(cancellationToken).ConfigureAwait(false);
        return package;
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (_stream == null) return;

        var lookedUtc = DateTime.UtcNow;
        var before = ReadFileStamp();
        _stream.Position = 0;

        // Read header
        await ReadExactlyAsync(_stream, _header, "header", cancellationToken).ConfigureAwait(false);

        ValidateHeader();

        // Read index
        var index = await ReadIndexAsync(cancellationToken).ConfigureAwait(false);
        RecordIndexLook(before, lookedUtc, index);
        OnResourceIndexInvalidated();
    }

    /// <summary>
    /// Reads exactly <paramref name="buffer"/>.Length bytes, translating a short stream into a format error.
    /// </summary>
    private static async Task ReadExactlyAsync(Stream stream, Memory<byte> buffer, string what, CancellationToken cancellationToken)
    {
        try
        {
            await stream.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (EndOfStreamException ex)
        {
            throw new PackageFormatException($"Unexpected end of file reading {what}.", ex);
        }
    }

    private void ValidateHeader()
    {
        // Magic/version checks are legacy CheckHeader, which only runs when Settings.Checking is on.
        // Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 83, 553, 607-620
        if (LibrarySettings.Checking)
        {
            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(_header);
            if (magic != PackageLimits.Magic)
                throw new PackageFormatException(
                    $"Invalid magic: expected 0x{PackageLimits.Magic:X8} (DBPF), got 0x{magic:X8}");

            if (!SupportedMajors.Contains(MajorVersion))
                throw new PackageFormatException($"Unsupported major version: {MajorVersion}. Expected 2.");

            if (MinorVersion != 1)
                throw new PackageFormatException($"Unsupported minor version: {MinorVersion}. Expected 1.");
        }

        // Security bounds are always enforced.

        // Validate index count
        int indexCount = IndexCount;
        if (indexCount < 0 || indexCount > PackageLimits.MaxResourceCount)
            throw new PackageFormatException(
                $"Invalid index count: {indexCount}. Max allowed: {PackageLimits.MaxResourceCount}");
    }

    /// <returns>The position and the bytes of the index that was read: no bytes for a package with no index.</returns>
    private async Task<(int Position, byte[] Bytes)> ReadIndexAsync(CancellationToken cancellationToken)
    {
        if (_stream == null) return (0, []);

        // Always start from an empty index: this is also used to re-sync after an
        // in-place save, where an empty package must not keep stale entries.
        _resources.Clear();
        _indexType = 0;

        int indexPosition = IndexPosition;
        int indexSize = IndexSize;
        int indexCount = IndexCount;

        // Source: legacy_references/Sims4Tools/s4pi/Package/PackageIndex.cs lines 52-53
        if (indexPosition == 0)
            return (0, []);

        // Validate index position
        if (indexPosition < PackageLimits.HeaderSize || indexPosition > _stream.Length)
            throw new PackageFormatException($"Invalid index position: {indexPosition}");

        // Validate index size to prevent OOM from malformed files
        if (indexSize < 0 || indexSize > PackageLimits.MaxResourceSize)
            throw new PackageFormatException(
                $"Invalid index size: {indexSize}. Must be between 0 and {PackageLimits.MaxResourceSize:N0} bytes.");

        // Verify index doesn't extend beyond file
        long maxPossibleIndexSize = _stream.Length - indexPosition;
        if (indexSize > maxPossibleIndexSize)
            throw new PackageFormatException(
                $"Index size ({indexSize:N0}) exceeds remaining file length ({maxPossibleIndexSize:N0}).");

        // An index with no entries may legitimately be empty on disk.
        if (indexSize < 4)
        {
            if (indexCount == 0) return (0, []);
            throw new PackageFormatException($"Invalid index size: {indexSize} for {indexCount} entries.");
        }

        // Read entire index into memory
        _stream.Position = indexPosition;
        var indexData = new byte[indexSize];
        await ReadExactlyAsync(_stream, indexData, "index", cancellationToken).ConfigureAwait(false);

        // Parse index
        var span = indexData.AsSpan();
        int offset = 0;

        // Read index type
        // Source: legacy_references/Sims4Tools/s4pi/Package/PackageIndex.cs line 57
        uint indexType = BinaryPrimitives.ReadUInt32LittleEndian(span[offset..]);
        offset += 4;
        _indexType = indexType;

        int headerBytes = (ResourceIndexEntrySerializer.GetHeaderFieldCount(indexType) - 1) * 4;
        if (offset + headerBytes > span.Length)
            throw new PackageFormatException("Unexpected end of index reading index header.");

        // Read header fields based on index type
        uint headerType = 0, headerGroup = 0, headerInstanceHigh = 0;

        if ((indexType & 0x01) != 0)
        {
            headerType = BinaryPrimitives.ReadUInt32LittleEndian(span[offset..]);
            offset += 4;
        }
        if ((indexType & 0x02) != 0)
        {
            headerGroup = BinaryPrimitives.ReadUInt32LittleEndian(span[offset..]);
            offset += 4;
        }
        if ((indexType & 0x04) != 0)
        {
            headerInstanceHigh = BinaryPrimitives.ReadUInt32LittleEndian(span[offset..]);
            offset += 4;
        }

        // Calculate entry size
        int entrySize = ResourceIndexEntrySerializer.GetEntrySize(indexType);

        // Read entries
        _resources.Capacity = indexCount;

        for (int i = 0; i < indexCount; i++)
        {
            if (offset + entrySize > span.Length)
                throw new PackageFormatException($"Unexpected end of index at entry {i}");

            var entry = ResourceIndexEntrySerializer.Read(
                span[offset..],
                indexType,
                headerType,
                headerGroup,
                headerInstanceHigh);

            entry.ElementChanged = OnEntryChanged;
            _resources.Add(entry);
            offset += entrySize;
        }
        return (indexPosition, indexData);
    }

    private void InitializeHeader(int major, int minor)
    {
        Array.Clear(_header);

        // Magic: "DBPF"
        BinaryPrimitives.WriteUInt32LittleEndian(_header.AsSpan(0), PackageLimits.Magic);

        // Version
        BinaryPrimitives.WriteInt32LittleEndian(_header.AsSpan(4), major);
        BinaryPrimitives.WriteInt32LittleEndian(_header.AsSpan(8), minor);

        // Index size of an empty index: legacy setIndexsize(bw, new PackageIndex().Size).
        // PackageIndex.Size = (Count * (numFields - Hdrsize) + Hdrsize) * 4 = (0 + 1) * 4 = 4
        // Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 539; PackageIndex.cs lines 38-46, 89
        BinaryPrimitives.WriteInt32LittleEndian(_header.AsSpan(44), EmptyIndexSize);

        // Index version / Unused4 = 3 (Package.cs lines 540, 542, 603, 605)
        BinaryPrimitives.WriteInt32LittleEndian(_header.AsSpan(60), 3);

        // Index position: 40 = 0, 64 = header size (Package.cs lines 541, 604)
        BinaryPrimitives.WriteInt32LittleEndian(_header.AsSpan(40), 0);
        BinaryPrimitives.WriteInt32LittleEndian(_header.AsSpan(64), PackageLimits.HeaderSize);
    }

    /// <summary>Size in bytes of an empty package index (index type only).</summary>
    internal const int EmptyIndexSize = 4;

    /// <summary>
    /// Marks the package dirty when an entry's Key/IsDeleted/CompressionType changes.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/ResourceIndexEntry.cs (OnElementChanged in every setter)</remarks>
    private void OnEntryChanged(ResourceIndexEntry entry) => IsDirty = true;

    /// <summary>Finds a resource by its key.</summary>
    /// <param name="key">The resource key to find.</param>
    /// <returns>The resource entry, or null if not found.</returns>
    public IResourceIndexEntry? Find(ResourceKey key)
    {
        return _resources.Find(e => !e.IsDeleted && e.Key == key);
    }

    /// <summary>Finds a resource by type, group and instance.</summary>
    /// <remarks>
    /// Equivalent of the legacy TGI indexer (PackageIndex.cs lines 132-143); like <see cref="Find(ResourceKey)"/>,
    /// entries marked deleted are skipped (as legacy AddResource does when checking duplicates, Package.cs line 466).
    /// </remarks>
    public IResourceIndexEntry? Find(uint resourceType, uint resourceGroup, ulong instance) =>
        Find(new ResourceKey(resourceType, resourceGroup, instance));

    /// <summary>
    /// Sorts the index in place by a named field.
    /// </summary>
    /// <param name="field">
    /// A legacy field name (ResourceType, ResourceGroup, Instance, Chunkoffset, Filesize, Memsize, Compressed,
    /// Unknown2) or modern name (Key, ChunkOffset, FileSize, MemorySize, CompressionType, IsDeleted); case-insensitive.
    /// </param>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi/Package/PackageIndex.cs line 123 (Sort(string) using
    /// AApiVersionedFields.Comparer). The sort is stable. Sorting changes save order but not content, so it does not
    /// mark the package dirty (as in legacy).
    /// </remarks>
    /// <exception cref="ArgumentException">Unknown field name.</exception>
    public void SortResources(string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        Func<ResourceIndexEntry, IComparable> selector = field.ToUpperInvariant() switch
        {
            "RESOURCETYPE" => e => e.Key.ResourceType,
            "RESOURCEGROUP" => e => e.Key.ResourceGroup,
            "INSTANCE" => e => e.Key.Instance,
            "KEY" => e => (e.Key.ResourceType, e.Key.ResourceGroup, e.Key.Instance),
            "CHUNKOFFSET" => e => e.ChunkOffset,
            "FILESIZE" => e => e.FileSize,
            "MEMSIZE" or "MEMORYSIZE" => e => e.MemorySize,
            "COMPRESSED" or "COMPRESSIONTYPE" => e => e.CompressionType,
            "UNKNOWN2" => e => e.Unknown2,
            "ISDELETED" => e => e.IsDeleted,
            _ => throw new ArgumentException($"Unknown index field: {field}", nameof(field)),
        };
        var sorted = _resources.OrderBy(selector).ToList();
        _resources.Clear();
        _resources.AddRange(sorted);
        OnResourceIndexInvalidated();
    }

    /// <summary>Finds a resource matching the predicate.</summary>
    /// <param name="predicate">The predicate to match.</param>
    /// <returns>The first matching resource entry, or null if not found.</returns>
    public IResourceIndexEntry? Find(Func<IResourceIndexEntry, bool> predicate)
    {
        return _resources.Find(e => !e.IsDeleted && predicate(e));
    }

    /// <summary>Finds all resources matching the predicate.</summary>
    /// <param name="predicate">The predicate to match.</param>
    /// <returns>All matching resource entries.</returns>
    public IEnumerable<IResourceIndexEntry> FindAll(Func<IResourceIndexEntry, bool> predicate)
    {
        return _resources.Where(e => !e.IsDeleted && predicate(e));
    }

    /// <summary>Gets the raw data for a resource.</summary>
    /// <param name="entry">The resource entry.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The resource data.</returns>
    public async ValueTask<ReadOnlyMemory<byte>> GetResourceDataAsync(
        IResourceIndexEntry entry,
        CancellationToken cancellationToken = default)
    {
        var rie = OwnEntry(entry);
        if (rie.ResourceData.HasValue)
            return rie.ResourceData.Value;

        // Awaits the reader directly, and not GetResourceDataWithRepairAsync: one async layer fewer per read.
        return (await ReadResourceAsync(rie, cancellationToken).ConfigureAwait(false)).Data;
    }

    /// <summary>
    /// Tells if a resource differs in memory from what the package file holds at the place of its index entry: its
    /// data is held in memory (it was added or replaced and not saved yet), or it was given another key and not saved yet. A
    /// change of the compression type or of the deleted mark does not count: the key and the data are still those
    /// of the file.
    /// </summary>
    /// <remarks>
    /// Legacy has no counterpart. A cache that describes the package file (<c>AsmTuningCache</c> of
    /// <c>TS4Tools.Wrappers</c>) holds a record for each resource by the key that the file gives it. A caller must
    /// read a resource for which this method gives true itself, and must not ask the cache about it.
    /// </remarks>
    /// <param name="entry">The resource entry.</param>
    /// <exception cref="ArgumentException">The entry is not from this package.</exception>
    public bool IsChangedInMemory(IResourceIndexEntry entry)
    {
        var own = OwnEntry(entry);
        return own.ResourceData.HasValue || own.StoredKey != own.Key;
    }

    /// <summary>
    /// Tells if the data of a resource is held in memory (it was added or replaced and not saved yet), so that a read
    /// of it does not read the package file. An entry whose only change is its key is still read from the file.
    /// </summary>
    /// <remarks>Legacy has no counterpart. The name read of the application counts only the data that it reads from
    /// the file against its limits (issue 268).</remarks>
    /// <param name="entry">The resource entry, from <see cref="Resources"/> of this package.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="entry"/> is not an entry of <c>TS4Tools.Core</c> (it is an
    /// <see cref="IResourceIndexEntry"/> of another implementation). As for the other members that take an entry, an
    /// entry of another <see cref="DbpfPackage"/> is not detected: the answer is then about that entry.</exception>
    /// <exception cref="ObjectDisposedException">The package was disposed.</exception>
    public bool HasDataInMemory(IResourceIndexEntry entry) => OwnEntry(entry).ResourceData.HasValue;

    /// <summary>
    /// The stamp (length and last write time) of the open package file now, read through its open handle. The handle
    /// names the file that this package reads, also when another program put a new file under
    /// <see cref="FilePath"/>; after a save to the file it gives the stamp of the saved file. Unlike
    /// <see cref="TrustedFileStamp"/>, it makes no claim that the index in memory is the index of that file.
    /// </summary>
    /// <remarks>Legacy has no counterpart. The name read of the application bounds its reads by the length of the
    /// stamp (issue 268).</remarks>
    /// <returns>The stamp, or null: for a package that was not opened from a file (a stream or
    /// <see cref="CreateNew"/>), and when the system cannot read the length or the write time of the file.</returns>
    /// <exception cref="ObjectDisposedException">The package was disposed.</exception>
    public FileStamp? OpenFileStamp()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return ReadFileStamp();
    }

    /// <summary>
    /// Gets the raw data for a resource, and what the reader did to get it from a damaged ZLIB stream.
    /// </summary>
    /// <param name="entry">The resource entry.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The same data as <see cref="GetResourceDataAsync"/>. <see cref="ResourceReadResult.Repair"/> tells when
    /// the stored stream had a wrong checksum or held fewer bytes than the index size (GitHub issue 149).
    /// Data that was replaced or added in memory is never repaired.
    /// </returns>
    public async ValueTask<ResourceReadResult> GetResourceDataWithRepairAsync(
        IResourceIndexEntry entry,
        CancellationToken cancellationToken = default)
    {
        var rie = OwnEntry(entry);
        if (rie.ResourceData.HasValue)
            return new ResourceReadResult(rie.ResourceData.Value, default);

        return await ReadResourceAsync(rie, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The checks every data read makes first. Replaced or added data is held in memory
    /// (<see cref="ResourceIndexEntry.ResourceData"/>); clean data is read on demand and never cached (legacy only
    /// keeps ResourceStream for replaced data, ResourceIndexEntry.cs lines 252-256).
    /// </summary>
    private ResourceIndexEntry OwnEntry(IResourceIndexEntry entry)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(entry);

        return entry as ResourceIndexEntry
            ?? throw new ArgumentException("Entry is not from this package.", nameof(entry));
    }

    /// <summary>Reads the stored data for an entry; see <see cref="ReadResourceAsync"/>.</summary>
    internal async ValueTask<ReadOnlyMemory<byte>> ReadResourceDataAsync(ResourceIndexEntry rie, CancellationToken cancellationToken) =>
        (await ReadResourceAsync(rie, cancellationToken).ConfigureAwait(false)).Data;

    /// <summary>
    /// Reads (and decompresses) the stored data for an entry from the backing stream.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 649-673</remarks>
    private async ValueTask<ResourceReadResult> ReadResourceAsync(ResourceIndexEntry rie, CancellationToken cancellationToken)
    {
        // An entry of AddStoredCopy: its chunk is in the file of the other package.
        if (rie.ChunkSource is { } chunkSource && !ReferenceEquals(chunkSource, this))
            return await chunkSource.ReadResourceAsync(rie, cancellationToken).ConfigureAwait(false);

        ThrowIfBackingDamaged();

        // Check for invalid offset (new resource not yet written)
        if (rie.ChunkOffset == 0xFFFFFFFF)
            return new ResourceReadResult(ReadOnlyMemory<byte>.Empty, default);

        // Special case: deleted marker
        if (rie.FileSize == 1 && rie.MemorySize == 0xFFFFFFFF)
            return new ResourceReadResult(ReadOnlyMemory<byte>.Empty, default);

        if (_stream == null)
            throw new InvalidOperationException("Package has no backing stream.");

        // Validate resource size to prevent OOM from malformed files
        if (rie.FileSize > PackageLimits.MaxResourceSize)
            throw new PackageFormatException(
                $"Resource file size ({rie.FileSize:N0}) exceeds maximum ({PackageLimits.MaxResourceSize:N0}).");

        if (rie.IsCompressed && rie.MemorySize > PackageLimits.MaxResourceSize)
            throw new PackageFormatException(
                $"Resource uncompressed size ({rie.MemorySize:N0}) exceeds maximum ({PackageLimits.MaxResourceSize:N0}).");

        byte[] stored;
        await _streamLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Verify resource doesn't extend beyond file. The check comes before the buffer is allocated: an index
            // entry of a damaged file can claim up to MaxResourceSize bytes, and the zero-filled buffer for data that
            // is not there cost that much memory and time for nothing, on the thread of the caller (issue 268: the
            // application reads names in the background and met such entries with no action of the user). The
            // check is under the lock, because a save can change the length of the stream.
            if ((ulong)rie.ChunkOffset + rie.FileSize > (ulong)_stream.Length)
                throw new PackageFormatException(
                    $"Resource at 0x{rie.ChunkOffset:X8} extends beyond end of file.");

            stored = new byte[rie.FileSize];
            _stream.Position = rie.ChunkOffset;
            await ReadExactlyAsync(_stream, stored, $"resource at offset 0x{rie.ChunkOffset:X8}", cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _streamLock.Release();
        }

        if (!rie.IsCompressed)
        {
            // Deliberate difference from legacy. Legacy returns the stored bytes whenever FileSize == MemorySize
            // (legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 659-662). Some mods hold a ZLIB stream
            // that is exactly as long as the data it holds, labelled 0x5A42; legacy then hands the raw zlib
            // bytes to the wrapper (for example "Invalid STBL magic ... 0x0E0B9C78"). The game was observed to
            // read these resources correctly (GitHub issue 149), so it does not decide by size alone. Here an
            // equal-size entry labelled ZLIB is inflated when the bytes are one complete zlib stream of exactly
            // MemorySize bytes; anything else is returned stored, as in legacy. No game entry has equal sizes and
            // a non-zero label, so game data reads as before. MemorySize equals FileSize here, so the
            // MaxResourceSize check above already bounds the inflated size.
            // The label the chunk was stored with, not a label set since (SetCompression on a clean entry).
            if (rie.StoredCompressionType == Compressor.ZlibCompressionType &&
                Decompressor.TryInflateExact(stored, (int)rie.MemorySize, out var inflated))
                return new ResourceReadResult(inflated, default);
            return new ResourceReadResult(stored, default);
        }

        // Planned difference from legacy: legacy compares the size after the decompression (Compression.cs lines
        // 83-86), and its RefPack decoder first allocates the size of the stream header (line 104). A RefPack stream
        // whose header gives another size than the index is refused here before the decompression, with the same
        // text, so that a few stored bytes cannot claim a large buffer (review of issue 268). The exception type is
        // the same as before; the text differs for any stream that the decoder also refuses (cut short, a bad
        // back-reference), which the decoder refused first with its own text. A size that is negative or over PackageLimits.MaxResourceSize is left to the
        // decoder, which refuses it with "exceeds maximum allowed", as 0.6.0 did. A ZLIB buffer always has the index
        // size.
        if (LibrarySettings.Checking
            && Decompressor.TryReadRefPackHeader(stored, out int headerSize, out _)
            && headerSize >= 0 && headerSize <= PackageLimits.MaxResourceSize
            && headerSize != rie.MemorySize)
        {
            throw SizeMismatch(rie, headerSize);
        }

        var data = Decompressor.Decompress(stored, (int)rie.MemorySize, out var repair);

        // Source: legacy_references/Sims4Tools/s4pi/Package/Compression.cs lines 83-86
        if (LibrarySettings.Checking && data.Length != rie.MemorySize)
            throw SizeMismatch(rie, data.Length);

        return new ResourceReadResult(data, repair);
    }

    private static PackageFormatException SizeMismatch(ResourceIndexEntry rie, long size) =>
        new($"Resource data indicates size does not match index at 0x{rie.ChunkOffset:X8}. " +
            $"Read 0x{size:X8}. Expected 0x{rie.MemorySize:X8}.");

    /// <summary>Gets a resource wrapper, resolved through <see cref="ResourceHandlers"/>.</summary>
    /// <param name="entry">The resource entry.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The resource, wrapped by the registered (non-disabled) factory for its type, else the default.</returns>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/WrapperDealer/WrapperDealer.cs line 53</remarks>
    public ValueTask<IResource> GetResourceAsync(
        IResourceIndexEntry entry,
        CancellationToken cancellationToken = default) =>
        GetResourceAsync(entry, alwaysDefault: false, cancellationToken);

    /// <summary>Gets a resource wrapper, optionally forcing the default (raw bytes) wrapper.</summary>
    /// <param name="entry">The resource entry.</param>
    /// <param name="alwaysDefault">When true, always use the registry's default factory.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/WrapperDealer/WrapperDealer.cs lines 64-67</remarks>
    public async ValueTask<IResource> GetResourceAsync(
        IResourceIndexEntry entry,
        bool alwaysDefault,
        CancellationToken cancellationToken = default)
    {
        var data = await GetResourceDataAsync(entry, cancellationToken).ConfigureAwait(false);
        return ResourceHandlers.CreateResource(entry.Key, data, alwaysDefault);
    }

    /// <summary>Adds a resource to the package.</summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    /// <param name="rejectDuplicates">Whether to reject duplicate keys.</param>
    /// <returns>The new resource entry, or null if rejected as duplicate.</returns>
    public IResourceIndexEntry? AddResource(ResourceKey key, ReadOnlyMemory<byte> data, bool rejectDuplicates = true)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsReadOnly) throw new InvalidOperationException("Package is read-only.");

        if (rejectDuplicates && Find(key) != null)
            return null;

        // New entries start with Compressed = 0 (zeroed index entry, PackageIndex.cs lines 74-87), so they are
        // stored uncompressed unless the caller sets CompressionType (legacy packedChunk, Package.cs line 570).
        // Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 464-471
        var entry = new ResourceIndexEntry(key)
        {
            MemorySize = (uint)data.Length,
            ResourceData = data.ToArray(),
            IsDirty = true,
            ElementChanged = OnEntryChanged,
        };

        _resources.Add(entry);
        IsDirty = true;
        return entry;
    }

    /// <summary>
    /// Adds an entry that holds the stored chunk of <paramref name="sourceEntry"/>, an entry of the file of
    /// <paramref name="source"/>, as it is: the same compressed bytes, compression label, sizes and Unknown2. The
    /// chunk is not read now. A save reads it from the file of <paramref name="source"/>, so that package must stay
    /// open until the save ends.
    /// </summary>
    /// <remarks>
    /// Planned difference from legacy: s4pe imports a resource of another package as its decompressed data
    /// (s4pe/Import/Import.cs lines 418-424), and the save compresses it again (s4pi/Package/Package.cs lines 559-573).
    /// This copy keeps the bytes of the source, also a RefPack chunk, for which no compressor exists. The entry holds
    /// no data: the save reads each chunk when it writes it, and keeps only one chunk at a time.
    /// <c>ts4tools pack</c> uses it for the resources that <c>unpack --type</c> did not write. A failed read of the
    /// source during the save throws <see cref="StoredCopyReadException"/>.
    /// Only a package with no file (<see cref="CreateNew"/>) takes such an entry, because an in-place save of a
    /// package file does not know chunks of another file.
    /// </remarks>
    /// <param name="source">An open package with a file.</param>
    /// <param name="sourceEntry">An entry of <paramref name="source"/> that is not changed in memory.</param>
    /// <returns>The new entry, at the end of the index.</returns>
    /// <exception cref="InvalidOperationException">This package has a file, or it is read-only.</exception>
    /// <exception cref="ArgumentException">The source has no file, or the entry is changed in memory or deleted.</exception>
    internal IResourceIndexEntry AddStoredCopy(DbpfPackage source, IResourceIndexEntry sourceEntry)
    {
        ThrowIfNotWritable();
        ArgumentNullException.ThrowIfNull(source);
        if (_stream != null)
            throw new InvalidOperationException("A stored copy can only be added to a package that has no file.");
        var src = source.OwnEntry(sourceEntry);
        if (source._stream == null)
            throw new ArgumentException("The source package has no file.", nameof(source));
        if (src.IsDirty || src.ResourceData.HasValue || src.IsDeleted || src.ChunkSource != null ||
            src.ChunkOffset == 0xFFFFFFFF)
            throw new ArgumentException("The source entry is changed in memory, so its stored chunk is not its data.",
                nameof(sourceEntry));

        var entry = new ResourceIndexEntry(src.Key)
        {
            ChunkOffset = src.ChunkOffset,
            FileSize = src.FileSize,
            MemorySize = src.MemorySize,
            CompressionTypeInit = src.CompressionType,
            Unknown2 = src.Unknown2,
            ChunkSource = source,
            ElementChanged = OnEntryChanged,
        };
        _resources.Add(entry);
        IsDirty = true;
        return entry;
    }

    /// <summary>Reads the stored chunk of an entry whose chunk is in the file of this package, as it is.</summary>
    internal Task<byte[]> ReadStoredChunkAsync(ResourceIndexEntry entry, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfBackingDamaged();
        if (_stream == null)
            throw new InvalidOperationException("Package has no backing stream.");
        return PackageWriter.ReadChunkAsync(_stream, _streamLock, entry, cancellationToken);
    }

    /// <summary>Adds an empty resource (legacy <c>AddResource(rk, null, rejectDups)</c>).</summary>
    /// <param name="key">The resource key.</param>
    /// <param name="rejectDuplicates">Whether to reject duplicate keys.</param>
    /// <returns>The new resource entry, or null if rejected as duplicate.</returns>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 464-471</remarks>
    public IResourceIndexEntry? AddResource(ResourceKey key, bool rejectDuplicates = true) =>
        AddResource(key, ReadOnlyMemory<byte>.Empty, rejectDuplicates);

    /// <summary>Adds a resource using the data of a resource wrapper.</summary>
    /// <param name="key">The resource key.</param>
    /// <param name="resource">The resource whose <see cref="IResource.Data"/> is stored.</param>
    /// <param name="rejectDuplicates">Whether to reject duplicate keys.</param>
    /// <returns>The new resource entry, or null if rejected as duplicate.</returns>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 464-471 (stream = res.Stream)</remarks>
    public IResourceIndexEntry? AddResource(ResourceKey key, IResource resource, bool rejectDuplicates = true)
    {
        ArgumentNullException.ThrowIfNull(resource);
        return AddResource(key, resource.Data, rejectDuplicates);
    }

    /// <summary>Replaces the data for an existing resource with a wrapper's data.</summary>
    /// <param name="entry">The resource entry to replace.</param>
    /// <param name="resource">The source resource.</param>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs line 478</remarks>
    public void ReplaceResource(IResourceIndexEntry entry, IResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ReplaceResource(entry, resource.Data);
    }

    /// <summary>
    /// Sets the compression type of an entry; the resource is re-encoded on the next save.
    /// </summary>
    /// <param name="entry">The resource entry.</param>
    /// <param name="compressionType">0x0000 = store uncompressed; non-zero (e.g. 0x5A42) = compress if smaller.</param>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/ResourceIndexEntry.cs lines 116-120; Package.cs line 570</remarks>
    public void SetCompression(IResourceIndexEntry entry, ushort compressionType)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsReadOnly) throw new InvalidOperationException("Package is read-only.");
        if (entry is not ResourceIndexEntry rie)
            throw new ArgumentException("Entry is not from this package.", nameof(entry));
        rie.CompressionType = compressionType;
    }

    /// <summary>Gets an entry's Unknown2 field (normally 0x0001); the entry must come from a <see cref="DbpfPackage"/>.</summary>
    /// <param name="entry">An entry of this package.</param>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/ResourceIndexEntry.cs lines 123-130</remarks>
    public static ushort GetUnknown2(IResourceIndexEntry entry)
    {
        if (entry is not ResourceIndexEntry rie)
            throw new ArgumentException("Entry is not from this package.", nameof(entry));
        return rie.Unknown2;
    }

    /// <summary>
    /// Sets the index entry's Unknown2 field. It is written verbatim on save; the resource data is not re-encoded.
    /// </summary>
    /// <param name="entry">An entry of this package.</param>
    /// <param name="value">The new value.</param>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/ResourceIndexEntry.cs lines 123-130 (setter raises OnElementChanged)</remarks>
    public void SetUnknown2(IResourceIndexEntry entry, ushort value)
    {
        ThrowIfNotWritable();
        if (entry is not ResourceIndexEntry rie)
            throw new ArgumentException("Entry is not from this package.", nameof(entry));
        if (rie.Unknown2 == value) return;
        rie.Unknown2 = value;
        IsDirty = true;
    }

    /// <summary>Replaces the data for an existing resource.</summary>
    /// <param name="entry">The resource entry to replace.</param>
    /// <param name="data">The new resource data.</param>
    public void ReplaceResource(IResourceIndexEntry entry, ReadOnlyMemory<byte> data)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsReadOnly) throw new InvalidOperationException("Package is read-only.");

        if (entry is not ResourceIndexEntry rie)
            throw new ArgumentException("Entry is not from this package.", nameof(entry));

        rie.MemorySize = (uint)data.Length;
        rie.ResourceData = data.ToArray();
        rie.IsDirty = true;
        IsDirty = true;
    }

    /// <summary>Deletes a resource from the package.</summary>
    /// <param name="entry">The resource entry to delete.</param>
    public void DeleteResource(IResourceIndexEntry entry)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsReadOnly) throw new InvalidOperationException("Package is read-only.");

        if (entry is not ResourceIndexEntry rie)
            throw new ArgumentException("Entry is not from this package.", nameof(entry));

        // Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 483-487
        if (!rie.IsDeleted)
        {
            rie.IsDeleted = true;
            IsDirty = true;
        }
    }

    /// <summary>
    /// Saves the package to its original file: the new image is written to a temporary file next to it, then
    /// copied over the original.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 54-88
    ///
    /// Safety measures:
    /// - Save to temp file first (line 64, 67). The temp file sits next to the package (same volume, not a small
    ///   tmpfs) so it can serve as a recovery copy.
    /// - Lock header bytes on original stream (line 69)
    /// - Copy temp contents to original (lines 71-74). Once the original starts being overwritten the copy is not
    ///   cancellable: cancelling halfway would leave a half-written package.
    /// - Truncate stream to new length (line 75)
    /// - Delete temp file and unlock (line 79). If overwriting the original fails, the temp file is kept and its
    ///   path is reported in the thrown <see cref="IOException"/>.
    /// </remarks>
    public ValueTask SaveAsync(CancellationToken cancellationToken = default) => SaveAsync(null, cancellationToken);

    /// <summary>
    /// Saves the package to its original file like <see cref="SaveAsync(CancellationToken)"/>, and reports progress:
    /// first <see cref="PackageSavePhase.WritingResources"/> (resources written to the temporary file), then
    /// <see cref="PackageSavePhase.ReplacingFile"/> (bytes copied over the original file).
    /// </summary>
    /// <param name="progress">Receives progress reports; null reports nothing. Reports are made on the thread doing
    /// the save; use <see cref="Progress{T}"/> to receive them on a UI thread. The receiver must not call back into
    /// this package: reports of the second phase are made while the package's stream is locked.</param>
    /// <param name="cancellationToken">Cancels the save until the original file starts being overwritten.</param>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 54-88 (see <see cref="SaveAsync(CancellationToken)"/>).
    /// Progress has no legacy counterpart and does not change what is written. An exception thrown by
    /// <paramref name="progress"/> while the resources are written ends the save like a cancellation (the original
    /// file is untouched); one thrown while the original file is overwritten is ignored and no further reports are
    /// made, because that copy must not stop halfway.
    /// </remarks>
    public async ValueTask SaveAsync(IProgress<PackageSaveProgress>? progress, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(FilePath))
            throw new InvalidOperationException("Package was not opened from a file. Use SaveAsAsync instead.");

        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_stream == null)
            throw new InvalidOperationException("Package has no stream to save to.");

        if (!_stream.CanWrite)
            throw new InvalidOperationException("Package is read-only.");

        ThrowIfBackingDamaged();

        // Write to a temp file first, then copy back
        // Source: s4pi/Package/Package.cs lines 64-79
        string fullPath = Path.GetFullPath(FilePath);
        string tmpFile = TemporaryFile.Beside(fullPath);
        FileStream? fs = _stream as FileStream;
        bool locked = false;
        bool streamLocked = false;
        bool keepTemp = false;

        try
        {
            // Write to temp file first. Fall back to the system temp folder when the package's folder does not
            // allow creating files (the package itself may still be writable).
            FileStream tempStream;
            try
            {
                tempStream = new FileStream(tmpFile, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
            }
            catch (UnauthorizedAccessException)
            {
                tmpFile = Path.GetTempFileName();
                tempStream = new FileStream(tmpFile, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
            }
            await using (tempStream)
            {
                // The open above is synchronous, and on a share that does not answer it can block for minutes. A
                // caller can stop waiting for it and cancel the token (the application does, GitHub issue 316). Such
                // a save must end here, before it reads a resource or writes anything: the stream is disposed and the
                // finally below deletes the temporary file. The first write to the temporary file throws for a
                // cancelled token too. This check states the rule here, so that it does not depend on the order of
                // the steps of the writer.
                cancellationToken.ThrowIfCancellationRequested();
                await SaveToStreamAsync(tempStream, progress, cancellationToken).ConfigureAwait(false);
                await tempStream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            // Hold the stream lock while the backing stream is rewritten so no concurrent read sees it half-written.
            await _streamLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            streamLocked = true;

            // Lock the header on original stream to prevent concurrent modification
            // Source: s4pi/Package/Package.cs line 69
            // Note: File locking is not supported on macOS, so we only lock on Windows/Linux
            if (fs != null && OperatingSystem.IsWindows())
            {
                fs.Lock(0, PackageLimits.HeaderSize);
                locked = true;
            }

            // From here on the original file is being overwritten: no cancellation, and on failure keep the
            // complete new image in the temp file so the user can recover it.
            var replaced = ReadFileStamp();
            _indexLook = null;
            try
            {
                BeforeOverwriteForTesting?.Invoke();

                // Copy temp file contents back to original stream
                // Source: s4pi/Package/Package.cs lines 71-74
                _stream.Position = 0;
                await using (var tempReadStream = new FileStream(tmpFile, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan))
                {
                    await CopyWithProgressAsync(tempReadStream, _stream, progress).ConfigureAwait(false);
                }

                // Truncate to new length to prevent trailing garbage
                // Source: s4pi/Package/Package.cs line 75
                _stream.SetLength(_stream.Position);
                await _stream.FlushAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                keepTemp = true;
                _damage = (fullPath, tmpFile);
                // A type of its own (issue #157): the application shows this failure in a dialog, because the
                // message names the only file that holds the data of the user.
                throw new PackageSaveDamagedException(
                    $"Saving {fullPath} failed while overwriting it ({ex.Message}); the file may be damaged. " +
                    $"The complete saved package was kept at {tmpFile}.", fullPath, tmpFile, ex);
            }

            // Re-read header to sync internal state
            // Source: s4pi/Package/Package.cs lines 81-82
            var writtenUtc = DateTime.UtcNow;
            var written = ReadFileStamp();
            _stream.Position = 0;
            await ReadExactlyAsync(_stream, _header, "header after save", CancellationToken.None).ConfigureAwait(false);
            ValidateHeader();

            // Discard the in-memory index and re-read it from the saved file, so entries
            // carry their new offsets/sizes, deleted entries are dropped, and dirty flags
            // and cached data are cleared. Without this, later reads (and a second save)
            // would use stale offsets into the rewritten file.
            // Source: s4pi/Package/Package.cs lines 81-86 (index = null; re-read on demand)
            var savedIndex = await ReadIndexAsync(CancellationToken.None).ConfigureAwait(false);
            RecordIndexLook(written, writtenUtc, savedIndex, replaced);

            IsDirty = false;
            OnResourceIndexInvalidated();
        }
        finally
        {
            // Always unlock and delete temp file
            // Source: s4pi/Package/Package.cs line 79
            if (locked && fs != null && OperatingSystem.IsWindows())
            {
                fs.Unlock(0, PackageLimits.HeaderSize);
            }

            if (streamLocked)
                _streamLock.Release();

            if (!keepTemp)
            {
                try { File.Delete(tmpFile); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Ignore cleanup errors */ }
            }
        }
    }

    /// <summary>
    /// Saves the package to a new file path. The package keeps its original backing file and stays dirty
    /// (legacy SaveAs does not reset any state). Saving onto the package's own file is an in-place
    /// <see cref="SaveAsync(CancellationToken)"/> (which does clear <see cref="IsDirty"/>).
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 155-160
    /// </remarks>
    public ValueTask SaveAsAsync(string path, CancellationToken cancellationToken = default)
        => SaveAsAsync(path, null, cancellationToken);

    /// <summary>
    /// Saves the package to a new file path like <see cref="SaveAsAsync(string, CancellationToken)"/>, and reports
    /// progress (<see cref="PackageSavePhase.WritingResources"/>; also <see cref="PackageSavePhase.ReplacingFile"/>
    /// when <paramref name="path"/> is the package's own file and the save is done in place).
    /// </summary>
    /// <param name="path">The file to save to.</param>
    /// <param name="progress">Receives progress reports; null reports nothing.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 155-160. Progress has no legacy
    /// counterpart and does not change what is written; an exception thrown by <paramref name="progress"/> ends the
    /// save like a cancellation: an existing target file is kept. The receiver must not call back into this package.
    /// The package is written to a temporary file next to the target and moved into place. If the folder does not
    /// allow new files, the save throws <see cref="UnauthorizedAccessException"/> and writes nothing.
    /// </remarks>
    public ValueTask SaveAsAsync(string path, IProgress<PackageSaveProgress>? progress, CancellationToken cancellationToken = default)
        => SaveAsAsync(path, progress, beforeReplace: null, cancellationToken);

    /// <summary>
    /// <see cref="SaveAsAsync(string, IProgress{PackageSaveProgress}?, CancellationToken)"/>, and runs
    /// <paramref name="beforeReplace"/> after the temporary file is written and closed, and before it becomes
    /// <paramref name="path"/>. An exception of <paramref name="beforeReplace"/> ends the save like any other failure:
    /// the temporary file is removed, and an existing file at <paramref name="path"/> is kept. <c>ts4tools pack</c>
    /// checks there that the package it copies chunks from did not change. Legacy has no counterpart.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="beforeReplace"/> is given for a save onto the package's own
    /// file, which is done in place and has no temporary file to check.</exception>
    internal async ValueTask SaveAsAsync(string path, IProgress<PackageSaveProgress>? progress, Action? beforeReplace,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(path);

        ThrowIfBackingDamaged();

        // Saving onto the package's own file: writing a new file there would either truncate the file this package
        // still reads from or (on Linux/macOS, where the move is a rename) leave this package attached to the old,
        // unlinked file so that later saves never reach disk. Save in place instead.
        string fullPath = Path.GetFullPath(path);
        var match = FilePath != null && _stream != null ? FileIdentity.Compare(fullPath, FilePath) : FileMatch.Different;
        if (match == FileMatch.Unknown)
            throw new IOException(
                $"Cannot tell whether {fullPath} is this package's own file; not saving.");
        if (match == FileMatch.Same)
        {
            if (beforeReplace != null)
                throw new ArgumentException("A save onto the package's own file has no temporary file to check.", nameof(beforeReplace));
            if (!_stream!.CanWrite)
                throw new InvalidOperationException(
                    $"Cannot save over {fullPath}: the package is open read-only from that file.");
            await SaveAsync(progress, cancellationToken).ConfigureAwait(false);
            return;
        }

        // Write next to the target and move into place, so a failure or cancel never destroys an existing file
        // (legacy Package.cs lines 155-160 truncates the target first).
        string tmpFile = TemporaryFile.Beside(fullPath);
        FileStream tempStream;
        try
        {
            tempStream = new FileStream(tmpFile, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
        }
        catch (UnauthorizedAccessException ex)
        {
            // The folder does not allow new files. An existing target may still be writable, but writing it directly
            // would truncate it first, so a failure or cancel halfway would destroy it. Refuse before anything is
            // written.
            throw new UnauthorizedAccessException(
                $"Cannot save to {fullPath}: the folder does not allow new files, and the save needs a temporary " +
                "file there. Nothing was written.", ex);
        }

        try
        {
            await using (tempStream)
            {
                // As in SaveAsync: a caller that stopped waiting for the open above cancelled the token. The save ends
                // here, before it reads a resource or writes anything, and the finally below deletes the temporary
                // file. The check states the rule here, and does not leave it to the first write of the writer.
                cancellationToken.ThrowIfCancellationRequested();
                await SaveToStreamAsync(tempStream, progress, cancellationToken).ConfigureAwait(false);
            }
            beforeReplace?.Invoke();
            File.Move(tmpFile, fullPath, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(tmpFile)) File.Delete(tmpFile); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Ignore cleanup errors */ }
        }
    }

    /// <summary>Saves the package to a stream. Does not change <see cref="IsDirty"/> (legacy SaveAs(Stream)).</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 96-147</remarks>
    public ValueTask SaveToStreamAsync(Stream stream, CancellationToken cancellationToken = default)
        => SaveToStreamAsync(stream, null, cancellationToken);

    /// <summary>
    /// Saves the package to a stream like <see cref="SaveToStreamAsync(Stream, CancellationToken)"/>, and reports
    /// <see cref="PackageSavePhase.WritingResources"/> progress.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="progress">Receives progress reports; null reports nothing.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 96-147. Progress has no legacy counterpart
    /// and does not change what is written; an exception thrown by <paramref name="progress"/> ends the save like a
    /// cancellation, leaving <paramref name="stream"/> partly written.
    /// </remarks>
    public async ValueTask SaveToStreamAsync(Stream stream, IProgress<PackageSaveProgress>? progress, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(stream);
        if (ReferenceEquals(stream, _stream))
            throw new ArgumentException("Cannot save a package onto its own backing stream; use SaveAsync.", nameof(stream));
        ThrowIfBackingDamaged();

        var writer = new PackageWriter(this, _resources, _stream, _streamLock, progress);
        await writer.WriteAsync(stream, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Copies the saved image from the temporary file over the backing stream, reporting
    /// <see cref="PackageSavePhase.ReplacingFile"/> progress. Not cancellable, and a failing progress reporter cannot
    /// stop it: once the original starts being overwritten the copy must finish.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 71-74 (copy the temp file into the
    /// package stream). A buffered loop replaces Stream.CopyTo so the bytes copied can be reported; the bytes
    /// written are the same.
    /// </remarks>
    private static async Task CopyWithProgressAsync(Stream source, Stream destination, IProgress<PackageSaveProgress>? progress)
    {
        var report = new SaveProgressThrottle(progress, PackageSavePhase.ReplacingFile, source.Length, ignoreReporterErrors: true);
        report.Report(0);

        // Rented, not allocated: each save in place used to allocate 1 MiB here (issue #161 point 5). The pool can
        // return a larger array, so the reads use the first CopyBufferSize bytes only, and the steps of the progress
        // stay as they were.
        var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
        try
        {
            var chunk = buffer.AsMemory(0, CopyBufferSize);
            long copied = 0;
            int read;
            while ((read = await source.ReadAsync(chunk, CancellationToken.None).ConfigureAwait(false)) > 0)
            {
                await destination.WriteAsync(chunk[..read], CancellationToken.None).ConfigureAwait(false);
                copied += read;
                report.Report(copied);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    // Buffer of the copy-back loop in SaveAsync. No legacy counterpart (legacy uses Stream.CopyTo's own buffer).
    private const int CopyBufferSize = 1024 * 1024;

    private void ThrowIfBackingDamaged()
    {
        if (_damage is { } damage)
            throw new PackageSaveDamagedException(
                $"An earlier save of {damage.PackagePath} failed while overwriting it, so the file may be damaged " +
                $"and this package can no longer read from it. Close it and recover from {damage.RecoveryPath}.",
                damage.PackagePath, damage.RecoveryPath);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_stream != null && !_leaveOpen)
        {
            try
            {
                _stream.Dispose();
            }
            catch (IOException) when (_damage != null)
            {
                // See DisposeAsync.
            }
        }
        _streamLock.Dispose();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;

        if (_stream != null && !_leaveOpen)
        {
            try
            {
                await _stream.DisposeAsync().ConfigureAwait(false);
            }
            catch (IOException) when (_damage != null)
            {
                // The save that failed while it wrote over the file can leave bytes in the buffer of the stream. The
                // close then tries that write again and fails the same way. The save already reported the failure,
                // and the recovery file holds the data, so the close of the package must not fail too: a caller
                // that closes the package after the failed save would lose its own report of the recovery file.
            }
        }
        _streamLock.Dispose();
    }

    internal byte[] Header => _header;
}
