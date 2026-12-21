using TS4Tools.Compression;

namespace TS4Tools.Package;

/// <summary>
/// Writes a package to a stream.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs
///
/// Saving logic - SaveAs(Stream) (lines 96-174):
/// - Write header first (line 99)
/// - Write all resource data with updated offsets (lines 102-147)
/// - Write index at current position (lines 149-156)
/// - Update header fields: indexcount, indexsize, indexposition (lines 158-166)
///
/// Index type optimization (lines 101-111):
/// - Analyzes unique Type/Group/InstanceHigh values
/// - Sets flags to store common values in index header
/// - 0x01: Type shared, 0x02: Group shared, 0x04: InstanceHigh shared
///
/// FileSize bit 31 must always be set when writing (ResourceIndexEntry.cs line 99).
/// </remarks>
internal sealed class PackageWriter
{
    private readonly DbpfPackage _package;
    private readonly List<ResourceIndexEntry> _resources;
    private readonly Stream? _sourceStream;
    private readonly SemaphoreSlim? _sourceLock;
    private readonly IProgress<PackageSaveProgress>? _progress;

    /// <summary>
    /// Converts a long value to uint with overflow checking for DBPF 4GB limit.
    /// </summary>
    internal static uint ToUInt32Checked(long value, string fieldName)
    {
        if (value < 0 || value > uint.MaxValue)
            throw new PackageFormatException(
                $"{fieldName} ({value:N0}) exceeds 32-bit limit. DBPF format is limited to 4GB.");
        return (uint)value;
    }

    /// <param name="package">The package whose header is written.</param>
    /// <param name="resources">The index entries to write; deleted entries are skipped.</param>
    /// <param name="sourceStream">The package's backing stream, from which unchanged chunks are copied.</param>
    /// <param name="sourceLock">Serializes access to <paramref name="sourceStream"/>.</param>
    /// <param name="progress">
    /// Receives <see cref="PackageSavePhase.WritingResources"/> reports. No legacy counterpart: progress reporting is
    /// purely additive and does not change what is written.
    /// </param>
    public PackageWriter(DbpfPackage package, List<ResourceIndexEntry> resources, Stream? sourceStream, SemaphoreSlim? sourceLock = null,
        IProgress<PackageSaveProgress>? progress = null)
    {
        _package = package;
        _resources = resources;
        _sourceStream = sourceStream;
        _sourceLock = sourceLock;
        _progress = progress;
    }

    public async Task WriteAsync(Stream output, CancellationToken cancellationToken)
    {
        // Write header (will update index fields later)
        var header = (byte[])_package.Header.Clone();
        await output.WriteAsync(header, cancellationToken).ConfigureAwait(false);

        // Collect unique values to determine optimal index type
        var types = new HashSet<uint>();
        var groups = new HashSet<uint>();
        var instanceHighs = new HashSet<uint>();
        int resourcesToWrite = 0;

        foreach (var entry in _resources)
        {
            if (entry.IsDeleted) continue;
            resourcesToWrite++;
            types.Add(entry.Key.ResourceType);
            groups.Add(entry.Key.ResourceGroup);
            instanceHighs.Add((uint)(entry.Key.Instance >> 32));
        }

        // Calculate index type flags
        uint indexType = 0;
        if (types.Count <= 1) indexType |= 0x01;
        if (groups.Count <= 1) indexType |= 0x02;
        if (instanceHighs.Count <= 1) indexType |= 0x04;

        // Prepare new entries with updated offsets. Only the entries are kept: the data of each resource is written and
        // then dropped, so a save holds one chunk at a time beyond what the package holds in memory.
        var newEntries = new List<ResourceIndexEntry>();

        // No legacy counterpart: progress is reported after each resource is written (thinned out by the throttle).
        var progress = new SaveProgressThrottle(_progress, PackageSavePhase.WritingResources, resourcesToWrite);
        progress.Report(0);

        foreach (var entry in _resources)
        {
            if (entry.IsDeleted) continue;

            var newEntry = entry.Clone();
            newEntry.ChunkOffset = ToUInt32Checked(output.Position, "Chunk offset");
            byte[] dataToWrite;

            if (entry.ChunkSource is { } chunkSource && !entry.IsDirty && !entry.ResourceData.HasValue)
            {
                // A stored copy of a chunk of another package (DbpfPackage.AddStoredCopy): copied as it is, like a
                // clean chunk of the own file below, with its sizes and label.
                // A failed read is marked, so that a caller can tell it from a failed write of the output.
                try
                {
                    dataToWrite = await chunkSource.ReadStoredChunkAsync(entry, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is PackageFormatException or IOException or ObjectDisposedException
                                               or UnauthorizedAccessException)
                {
                    throw new StoredCopyReadException(entry.Key, ex);
                }
            }
            else if (entry.IsDirty || entry.ResourceData.HasValue || _sourceStream == null)
            {
                // Dirty (new/modified/compression-changed) resource. Legacy only compresses when
                // the entry's Compressed flag is non-zero, and keeps the result only if smaller;
                // the stored label then becomes 0x5A42 (compressed) or 0x0000 (stored).
                // Source: s4pi/Package/Package.cs packedChunk() lines 559-573, SaveAs() lines 127-138
                byte[] resourceData = await GetDirtyResourceDataAsync(entry, cancellationToken).ConfigureAwait(false);
                bool isCompressed = false;
                dataToWrite = resourceData;
                if (entry.CompressionType != Compressor.NoCompression)
                    (dataToWrite, isCompressed) = Compressor.Compress(resourceData);

                newEntry.MemorySize = ToUInt32Checked(resourceData.Length, "Memory size");
                newEntry.FileSize = ToUInt32Checked(dataToWrite.Length, "File size");
                // An empty entry labelled 0xFFE0 is a deletion record (Delta packages use them to remove base-game
                // resources); keep that label rather than relabelling it as an empty 0x0000 resource. Legacy
                // relabels it (SaveAs lines 127-138), which would turn a deletion into an empty override.
                newEntry.SetCompressionTypeRaw(
                    isCompressed ? Compressor.ZlibCompressionType
                    : resourceData.Length == 0 && entry.CompressionType == Compressor.DeletedRecordCompressionType
                        ? Compressor.DeletedRecordCompressionType
                        : Compressor.NoCompression);
            }
            else
            {
                // Clean resource: copy the stored chunk verbatim (no decompress/recompress).
                // Sizes and the compression label are kept, so RefPack (0xFFFF) chunks stay
                // correctly labelled. Legacy relabels every smaller chunk as 0x5A42
                // (SaveAs lines 127-138); preserving the original label is the faithful choice
                // for bytes we did not change.
                // Source: s4pi/Package/Package.cs packedChunk() lines 574-583
                dataToWrite = await ReadChunkAsync(_sourceStream, _sourceLock, entry, cancellationToken).ConfigureAwait(false);
            }

            // Write resource data
            await output.WriteAsync(dataToWrite, cancellationToken).ConfigureAwait(false);
            newEntries.Add(newEntry);
            progress.Report(newEntries.Count);
        }

        // Reuse a single buffer for all 4-byte writes to reduce allocations
        var buffer = new byte[4];

        // Write index
        long indexPosition = output.Position;
        int indexSize = await WriteIndexAsync(output, indexType, newEntries, buffer, cancellationToken).ConfigureAwait(false);

        // Record final file length before seeking back to update header
        long finalLength = output.Position;

        // Update header with final values
        output.Position = 36; // Index count
        BinaryPrimitives.WriteInt32LittleEndian(buffer, newEntries.Count);
        await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);

        output.Position = 44; // Index size
        BinaryPrimitives.WriteInt32LittleEndian(buffer, indexSize);
        await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);

        output.Position = 40; // Index position low (set to 0)
        BinaryPrimitives.WriteInt32LittleEndian(buffer, 0);
        await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);

        output.Position = 64; // Index position
        if (indexPosition > int.MaxValue)
            throw new PackageFormatException(
                $"Index position ({indexPosition:N0}) exceeds 32-bit limit. DBPF format is limited to 4GB.");
        BinaryPrimitives.WriteInt32LittleEndian(buffer, (int)indexPosition);
        await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);

        // Truncate stream to prevent trailing garbage when re-saved package is smaller
        // Source: s4pi/Package/Package.cs line 75
        // Note: Only truncate if the stream supports seeking (FileStream, MemoryStream)
        // Use finalLength (recorded after index write) not current position (which is in header area)
        if (output.CanSeek)
        {
            output.SetLength(finalLength);
        }

        await output.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<byte[]> GetDirtyResourceDataAsync(ResourceIndexEntry entry, CancellationToken cancellationToken)
    {
        if (entry.ResourceData.HasValue)
            return entry.ResourceData.Value.ToArray();

        // Dirty entry without replacement data (e.g. compression type changed on a clean entry):
        // read and decompress the stored chunk, as legacy packedChunk does via GetResource(ie).
        // Source: s4pi/Package/Package.cs lines 561-565, 649-673
        // A stored copy of another package: the package reads the chunk from the file of that package.
        if (entry.ChunkSource is null && (_sourceStream == null || entry.ChunkOffset == 0xFFFFFFFF))
            return [];
        try
        {
            return (await _package.ReadResourceDataAsync(entry, cancellationToken).ConfigureAwait(false)).ToArray();
        }
        catch (Exception ex) when (entry.ChunkSource is not null &&
                                   ex is PackageFormatException or IOException or ObjectDisposedException
                                       or UnauthorizedAccessException)
        {
            throw new StoredCopyReadException(entry.Key, ex);
        }
    }

    /// <summary>Reads the stored chunk of <paramref name="entry"/> from <paramref name="sourceStream"/>, as it is.</summary>
    internal static async Task<byte[]> ReadChunkAsync(Stream sourceStream, SemaphoreSlim? sourceLock,
        ResourceIndexEntry entry, CancellationToken cancellationToken)
    {
        if (entry.FileSize > PackageLimits.MaxResourceSize)
            throw new PackageFormatException(
                $"Resource file size ({entry.FileSize:N0}) exceeds maximum ({PackageLimits.MaxResourceSize:N0}).");

        if (sourceLock != null)
            await sourceLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if ((ulong)entry.ChunkOffset + entry.FileSize > (ulong)sourceStream.Length)
                throw new PackageFormatException(
                    $"Resource at 0x{entry.ChunkOffset:X8} extends beyond end of file.");

            sourceStream.Position = entry.ChunkOffset;
            var data = new byte[entry.FileSize];
            try
            {
                await sourceStream.ReadExactlyAsync(data, cancellationToken).ConfigureAwait(false);
            }
            catch (EndOfStreamException ex)
            {
                throw new PackageFormatException(
                    $"Unexpected end of file reading resource at offset 0x{entry.ChunkOffset:X8}.", ex);
            }
            return data;
        }
        finally
        {
            sourceLock?.Release();
        }
    }

    private static async Task<int> WriteIndexAsync(
        Stream output,
        uint indexType,
        List<ResourceIndexEntry> entries,
        byte[] buffer,
        CancellationToken cancellationToken)
    {
        long startPosition = output.Position;

        // Get shared header values
        uint headerType = entries.Count > 0 ? entries[0].Key.ResourceType : 0;
        uint headerGroup = entries.Count > 0 ? entries[0].Key.ResourceGroup : 0;
        uint headerInstanceHigh = entries.Count > 0 ? (uint)(entries[0].Key.Instance >> 32) : 0;

        // Write index type
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, indexType);
        await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);

        // Write header fields based on index type
        if ((indexType & 0x01) != 0)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, headerType);
            await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        if ((indexType & 0x02) != 0)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, headerGroup);
            await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        if ((indexType & 0x04) != 0)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, headerInstanceHigh);
            await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        }

        // Write entries
        foreach (var entry in entries)
        {
            await WriteEntryAsync(output, entry, indexType, buffer, cancellationToken).ConfigureAwait(false);
        }

        return (int)(output.Position - startPosition);
    }

    private static async Task WriteEntryAsync(
        Stream output,
        ResourceIndexEntry entry,
        uint indexType,
        byte[] buffer,
        CancellationToken cancellationToken)
    {
        // Write Type if not in header
        if ((indexType & 0x01) == 0)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, entry.Key.ResourceType);
            await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        }

        // Write Group if not in header
        if ((indexType & 0x02) == 0)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, entry.Key.ResourceGroup);
            await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        }

        // Write InstanceHigh if not in header
        if ((indexType & 0x04) == 0)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, (uint)(entry.Key.Instance >> 32));
            await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        }

        // InstanceLow (always in entry)
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, (uint)(entry.Key.Instance & 0xFFFFFFFF));
        await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);

        // ChunkOffset
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, entry.ChunkOffset);
        await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);

        // FileSize (with bit 31 set)
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, entry.FileSize | 0x80000000);
        await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);

        // MemSize
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, entry.MemorySize);
        await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);

        // Compressed + Unknown2 (reuse buffer for 2 uint16 values)
        BinaryPrimitives.WriteUInt16LittleEndian(buffer, entry.CompressionType);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(2), entry.Unknown2);
        await output.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
    }
}
