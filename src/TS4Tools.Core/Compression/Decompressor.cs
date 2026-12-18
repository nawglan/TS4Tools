
namespace TS4Tools.Compression;

/// <summary>
/// Handles decompression of resource data.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pi/Package/Compression.cs
///
/// Compression detection (lines 49-60):
/// - byte[0] == 0x78: ZLIB/DEFLATE (Sims 4 primary format)
/// - byte[1] == 0xFB: RefPack/QFS (legacy EA format)
///
/// ZLIB decompression (lines 62-75):
/// - Uses InflaterInputStream from SharpZipLib
/// - New implementation uses .NET ZLibStream, and DeflateStream for streams it rejects (see InflateLenient)
///
/// RefPack decompression - OldDecompress() (lines 92-168):
/// - Size encoding: compressionType != 0x80 → 3-byte size, else 4-byte size (lines 96-104)
/// - Control byte ranges:
///   - 0x00-0x7F: 2-byte command (lines 110-121)
///   - 0x80-0xBF: 3-byte command (lines 123-135)
///   - 0xC0-0xDF: 4-byte command (lines 136-149)
///   - 0xE0-0xFB: Plain text run (lines 150-156)
///   - 0xFC-0xFF: End marker (lines 158-164)
/// </remarks>
internal static class Decompressor
{
    /// <summary>
    /// Decompresses resource data.
    /// </summary>
    /// <param name="compressedData">The compressed data.</param>
    /// <param name="expectedSize">The expected uncompressed size.</param>
    /// <returns>The decompressed data.</returns>
    public static byte[] Decompress(byte[] compressedData, int expectedSize) =>
        Decompress(compressedData, expectedSize, out _);

    /// <summary>
    /// Decompresses resource data and reports whether the data came from a damaged ZLIB stream.
    /// </summary>
    /// <param name="compressedData">The compressed data.</param>
    /// <param name="expectedSize">The expected uncompressed size.</param>
    /// <param name="repair">What <see cref="InflateLenient"/> did, or the default value for a clean read.</param>
    /// <returns>The decompressed data.</returns>
    public static byte[] Decompress(byte[] compressedData, int expectedSize, out ResourceReadRepair repair)
    {
        repair = default;
        if (compressedData.Length < 2)
            throw new PackageFormatException("Compressed data too short.");

        // Detect compression type from header bytes
        byte byte0 = compressedData[0];
        byte byte1 = compressedData[1];

        if (byte0 == ZlibCmf)
        {
            // ZLIB/DEFLATE compression (most common in Sims 4)
            return DecompressZlib(compressedData, expectedSize, out repair);
        }
        else if (byte1 == 0xFB)
        {
            // RefPack/QFS compression (legacy EA format)
            return DecompressRefPack(compressedData, byte0);
        }
        else
        {
            throw new PackageFormatException(
                $"Unknown compression format: header bytes 0x{byte0:X2} 0x{byte1:X2}");
        }
    }

    /// <summary>
    /// Tries to inflate <paramref name="stored"/> as one complete ZLIB stream that holds exactly
    /// <paramref name="expectedSize"/> bytes. Never throws for bad data.
    /// </summary>
    /// <param name="stored">The stored chunk bytes.</param>
    /// <param name="expectedSize">The index MemorySize.</param>
    /// <param name="inflated">The inflated bytes when the method returns true.</param>
    /// <returns>
    /// True only when all of these hold: the first two bytes are a ZLIB header that
    /// <see cref="IsZlibHeader"/> accepts (CMF = 0x78, no preset dictionary, (CMF * 256 + FLG) % 31 == 0); the stream inflates to exactly
    /// <paramref name="expectedSize"/> bytes and then ends; and the last four stored bytes are the Adler-32 of
    /// the output, so the stream also ends at the last stored byte.
    /// </returns>
    /// <remarks>
    /// Used for index entries whose FileSize equals MemorySize but whose compression type is ZLIB (0x5A42).
    /// Legacy treats every equal-size entry as stored (legacy_references/Sims4Tools/s4pi/Package/Package.cs
    /// lines 659-666) and has no such check. Some mods hold zlib streams exactly as long as their data, and the
    /// game reads them (GitHub issue 149), so the reader uses this check to tell them apart from raw data.
    /// The ZLIB layout is RFC 1950 (2-byte header, deflate data, big-endian Adler-32 trailer).
    /// </remarks>
    public static bool TryInflateExact(byte[] stored, int expectedSize, [NotNullWhen(true)] out byte[]? inflated)
    {
        inflated = null;
        // Header + at least 1 byte of deflate data + Adler-32 trailer.
        if (stored.Length < ZlibHeaderSize + 1 + AdlerTrailerSize || expectedSize < 0 || expectedSize > PackageLimits.MaxResourceSize)
            return false;

        if (!IsZlibHeader(stored[0], stored[1]) || !TryReadAdlerTrailer(stored, out uint storedAdler))
            return false;

        var result = new byte[expectedSize];
        try
        {
            using var compressedStream = new MemoryStream(stored, writable: false);
            using var zlibStream = new ZLibStream(compressedStream, CompressionMode.Decompress);
            int total = 0;
            while (total < expectedSize)
            {
                int read = zlibStream.Read(result, total, expectedSize - total);
                if (read == 0) return false; // stream ended early
                total += read;
            }

            // The stream must end here: one more read returns nothing.
            Span<byte> probe = stackalloc byte[1];
            if (zlibStream.Read(probe) != 0) return false;
        }
        catch (InvalidDataException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }

        if (Adler32(result) != storedAdler)
            return false;

        inflated = result;
        return true;
    }

    /// <summary>The CMF byte of every ZLIB stream this class reads: deflate (CM = 8) with a 32K window (CINFO = 7).</summary>
    private const byte ZlibCmf = 0x78;

    /// <summary>Size of the ZLIB header: CMF and FLG (RFC 1950).</summary>
    private const int ZlibHeaderSize = 2;

    /// <summary>Size of the Adler-32 trailer of a ZLIB stream (RFC 1950).</summary>
    private const int AdlerTrailerSize = 4;

    /// <summary>
    /// The one test for "these two bytes start a ZLIB stream", used by every read path.
    /// </summary>
    /// <remarks>
    /// CMF must be 0x78, as in legacy's format detection (legacy_references/Sims4Tools/s4pi/Package/Compression.cs
    /// lines 49-60), so an entry reads the same way whether its index sizes are equal or not. FLG must pass the
    /// checks of legacy Inflater.DecodeHeader (Inflater.cs lines 251-258): (CMF * 256 + FLG) % 31 == 0, and no
    /// preset dictionary (DECODE_DICT, which InflaterInputStream.Read rejects at lines 670-673).
    /// </remarks>
    private static bool IsZlibHeader(byte cmf, byte flg) =>
        cmf == ZlibCmf && (flg & 0x20) == 0 && ((cmf << 8) | flg) % 31 == 0;

    /// <summary>
    /// Reads the last four stored bytes as the big-endian Adler-32 trailer. False when the data is too short to
    /// hold a header and a trailer.
    /// </summary>
    private static bool TryReadAdlerTrailer(ReadOnlySpan<byte> stored, out uint adler)
    {
        if (stored.Length < ZlibHeaderSize + AdlerTrailerSize)
        {
            adler = 0;
            return false;
        }
        adler = BinaryPrimitives.ReadUInt32BigEndian(stored[^AdlerTrailerSize..]);
        return true;
    }

    /// <summary>Adler-32 checksum (RFC 1950 section 9).</summary>
    private static uint Adler32(ReadOnlySpan<byte> data)
    {
        const uint Mod = 65521;
        uint a = 1, b = 0;
        while (!data.IsEmpty)
        {
            // 5552 is the largest block for which b cannot overflow a uint before the modulo.
            int n = Math.Min(data.Length, 5552);
            foreach (byte x in data[..n])
            {
                a += x;
                b += a;
            }
            a %= Mod;
            b %= Mod;
            data = data[n..];
        }
        return (b << 16) | a;
    }

    /// <summary>
    /// Decompresses ZLIB/DEFLATE data.
    /// </summary>
    /// <remarks>
    /// The fast path reads the stream with <see cref="ZLibStream"/> into a buffer of exactly
    /// <paramref name="expectedSize"/> bytes. When that path fails (corrupt data or a bad Adler-32), or the stream
    /// ends before the buffer is full, <see cref="InflateLenient"/> decodes the deflate data again and decides.
    /// Output past <paramref name="expectedSize"/> is never read: the buffer stays fixed size and the extra output is
    /// dropped, as in legacy.
    /// </remarks>
    private static byte[] DecompressZlib(byte[] compressedData, int expectedSize, out ResourceReadRepair repair)
    {
        repair = default;
        // ZLIB format has 2-byte header, then DEFLATE data
        using var compressedStream = new EndTrackingStream(new MemoryStream(compressedData, writable: false));

        // Skip ZLIB header (2 bytes) - ZLibStream handles this automatically
        using var zlibStream = new ZLibStream(compressedStream, CompressionMode.Decompress);

        var result = new byte[expectedSize];
        int totalRead = 0;

        while (totalRead < expectedSize)
        {
            int bytesRead;
            try
            {
                bytesRead = zlibStream.Read(result, totalRead, expectedSize - totalRead);
            }
            catch (InvalidDataException)
            {
                // Either the deflate data is corrupt or only the Adler-32 trailer is wrong; ZLibStream reports both
                // the same way, and not always where the output stops. Decode again to tell them apart.
                return InflateLenient(compressedData, expectedSize, out repair);
            }
            if (bytesRead == 0)
            {
                // The output ended early. ZLibStream returns 0 without an error both after a good trailer and
                // when the trailer is missing or cut short. In the first case it has all it needs and asks its
                // source for nothing more; in the second it asks for the missing bytes and gets none.
                if (compressedStream.ReachedEnd)
                    return InflateLenient(compressedData, expectedSize, out repair);

                // A complete stream with a good checksum that is shorter than expectedSize. The output is
                // already in result and the rest of result is still zero (legacy's zero padding, see
                // InflateLenient), so no second decode is needed. Only the padding is reported.
                repair = ResourceReadRepair.Create(checksumIgnored: false, paddedBytes: expectedSize - totalRead);
                return result;
            }
            totalRead += bytesRead;
        }

        return result;
    }

    /// <summary>
    /// Decodes the deflate data of a ZLIB stream without checking its Adler-32 trailer. Used only after
    /// <see cref="ZLibStream"/> rejected the stream in <see cref="DecompressZlib"/>, or ended early and asked for
    /// input that is not there.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Legacy (legacy_references/Sims4Tools/s4pi/Package/Compression.cs lines 62-75) allocates
    /// <c>new byte[memsize]</c> and makes one <c>Read</c> of <c>memsize</c> bytes through SharpZipLib's
    /// InflaterInputStream. That Read (s4pi/Package/Compression/Streams/InflaterInputStream.cs lines 668-693) loops
    /// until the buffer is full or the inflater has finished. The return value is ignored, so the result is always
    /// <c>memsize</c> long and the size check in Compression.cs lines 83-86 never fires.
    /// </para>
    /// <para>
    /// The Inflater (s4pi/Package/Compression/Inflater.cs) checks the Adler-32 only after the last block: Decode
    /// (lines 461-470) moves to DECODE_CHKSUM, Inflate (lines 755-776) gives out no more output in that mode, and
    /// DecodeChksum (lines 420-438) throws "Adler chksum doesn't match" on a mismatch. Inflate returns as soon as the
    /// caller's buffer is full (lines 771-773), so the trailer is read only when the output is shorter than memsize.
    /// What legacy does, then:
    /// </para>
    /// <list type="bullet">
    /// <item>Output of exactly memsize (or more), bad Adler-32: the buffer fills first, the trailer is never read,
    /// and legacy returns the data. The fast path in <see cref="DecompressZlib"/> does the same for good streams;
    /// .NET checks the trailer when its output ends with the buffer, so a bad one comes here.</item>
    /// <item>Output shorter than memsize, good Adler-32: the inflater finishes, Read returns early, and legacy
    /// returns the output followed by zeros up to memsize.</item>
    /// <item>Output shorter than memsize, bad Adler-32: legacy throws "Adler chksum doesn't match".</item>
    /// <item>Input ends before the last block ends: InflaterInputStream.Fill (lines 503-513) throws
    /// "Unexpected EOF". Corrupt deflate data throws in Decode/DecodeHuffman.</item>
    /// </list>
    /// <para>
    /// Deliberate difference: a stream whose deflate data decodes to its end is returned whatever its Adler-32,
    /// also when the output is shorter than memsize (zero-padded as above). A mod CLIP had such a stream (output 39
    /// bytes short of MemorySize, bad Adler-32), and the game was observed to play the animation from it (GitHub
    /// issue 149): the game does not reject the checksum. Input that ends inside the deflate data and deflate data
    /// that cannot be decoded still throw, as in legacy.
    /// </para>
    /// <para>
    /// The same holds when the trailer is missing or cut short and the output is shorter than memsize: legacy waits
    /// for the four trailer bytes and throws "Unexpected EOF" (InflaterInputStream.Fill, lines 503-513), and this
    /// method returns the data. It is the same decision as for a wrong trailer: the deflate data decoded to its
    /// end, and only the checksum cannot be confirmed. The repair value reports it as an ignored checksum.
    /// </para>
    /// <para>
    /// .NET's <see cref="DeflateStream"/> does not check a trailer, but it also does not report input that ends
    /// before the last block: Read just returns 0. <see cref="EndTrackingStream"/> tells the two apart. After the
    /// last block DeflateStream asks its source for nothing more; with input missing, it asks once more and gets 0.
    /// </para>
    /// </remarks>
    /// <param name="compressedData">The stored ZLIB stream.</param>
    /// <param name="expectedSize">The index MemorySize.</param>
    /// <param name="repair">What this method did to return data.</param>
    private static byte[] InflateLenient(byte[] compressedData, int expectedSize, out ResourceReadRepair repair)
    {
        repair = default;
        // ZLibStream gives a bad header the same error as bad data, so the header is checked here.
        if (!IsZlibHeader(compressedData[0], compressedData[1]))
            throw new PackageFormatException(
                $"Corrupt ZLIB data: invalid header 0x{compressedData[0]:X2} 0x{compressedData[1]:X2}.");

        var result = new byte[expectedSize];
        int totalRead = 0;
        var source = new EndTrackingStream(
            new MemoryStream(compressedData, ZlibHeaderSize, compressedData.Length - ZlibHeaderSize, writable: false));
        using (var deflateStream = new DeflateStream(source, CompressionMode.Decompress))
        {
            while (totalRead < expectedSize)
            {
                int bytesRead;
                try
                {
                    bytesRead = deflateStream.Read(result, totalRead, expectedSize - totalRead);
                }
                catch (InvalidDataException ex)
                {
                    throw new PackageFormatException(
                        $"Corrupt ZLIB data after {totalRead} of {expectedSize} bytes: {ex.Message}", ex);
                }
                if (bytesRead == 0)
                    break;
                totalRead += bytesRead;
            }
        }

        // The output ended early and the decoder asked for input that is not there: the deflate data is cut off.
        if (totalRead < expectedSize && source.ReachedEnd)
            throw new PackageFormatException(
                $"Unexpected end of compressed data. Expected {expectedSize} bytes, got {totalRead}.");

        // From here the deflate data decoded to its end, or it filled the buffer (then only the trailer was
        // wrong). The rest of result is still zero: legacy's zero padding. The caller gets no other sign of
        // either repair, so report both.
        // ZLibStream did not confirm the checksum (DecompressZlib returns such a read itself), so it is checked
        // here: confirmed when the Adler-32 of the decoded bytes is in the last four stored bytes. A trailer that
        // is wrong, missing or cut short is not confirmed.
        bool checksumConfirmed = TryReadAdlerTrailer(compressedData, out uint storedAdler)
            && Adler32(result.AsSpan(0, totalRead)) == storedAdler;
        repair = ResourceReadRepair.Create(checksumIgnored: !checksumConfirmed, paddedBytes: expectedSize - totalRead);
        return result;
    }

    /// <summary>
    /// A read-only stream that records whether a reader asked it for bytes after its end.
    /// </summary>
    private sealed class EndTrackingStream(Stream inner) : Stream
    {
        /// <summary>True once a read of at least one byte returned 0.</summary>
        public bool ReachedEnd { get; private set; }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            int read = inner.Read(buffer);
            if (read == 0 && !buffer.IsEmpty)
                ReachedEnd = true;
            return read;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                inner.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Decompresses RefPack/QFS data (legacy EA compression).
    /// </summary>
    private static byte[] DecompressRefPack(byte[] compressed, byte compressionType)
    {
        // Legacy reads the 2-byte header (type byte + 0xFB marker) before calling
        // OldDecompress, so the size field starts at byte 2.
        // Source: legacy_references/Sims4Tools/s4pi/Package/Compression.cs lines 41, 78, 101-102
        int offset = 2;
        bool isLargeSize = compressionType != 0x80;

        // Validate we have enough bytes for the header
        int headerBytesNeeded = isLargeSize ? 5 : 6; // 2 header bytes + 3 or 4 size bytes
        if (compressed.Length < headerBytesNeeded)
            throw new PackageFormatException(
                $"RefPack data too short for header. Need {headerBytesNeeded} bytes, got {compressed.Length}.");

        // Read uncompressed size (big-endian, 3 or 4 bytes depending on type)
        int uncompressedSize;
        if (isLargeSize)
        {
            // 3-byte size (compression type encodes high bits)
            uncompressedSize =
                (compressed[offset] << 16) |
                (compressed[offset + 1] << 8) |
                compressed[offset + 2];
            offset += 3;
        }
        else
        {
            // 4-byte size
            uncompressedSize =
                (compressed[offset] << 24) |
                (compressed[offset + 1] << 16) |
                (compressed[offset + 2] << 8) |
                compressed[offset + 3];
            offset += 4;
        }

        // Validate uncompressed size before allocation to prevent OOM attacks
        if (uncompressedSize < 0 || uncompressedSize > PackageLimits.MaxResourceSize)
            throw new PackageFormatException(
                $"RefPack uncompressed size {uncompressedSize} exceeds maximum allowed {PackageLimits.MaxResourceSize}.");

        // Planned difference from legacy: legacy OldDecompress (legacy_references/Sims4Tools/s4pi/Package/
        // Compression.cs lines 92-168) allocates new byte[size] from the size in the stream header (line 104) before
        // it reads a command. Here a size that the stored bytes cannot hold is refused before the buffer is
        // allocated, so that a few stored bytes cannot claim a large buffer (review of issue 268: index entries can
        // all point at one such stream, and the name read of the application reads each of them). A command copies
        // at most 1,028 bytes for its 4 bytes, so a stream cannot give more than MaxRefPackExpansion bytes for each
        // byte after its header. Such a stream always ended short and failed the size check below after the
        // allocation, so no result changes. A size that differs from the index size is refused by the caller before
        // this method runs, with the text of the check after the decompression, when LibrarySettings.Checking is on
        // (DbpfPackage.ReadResourceAsync). With Checking off, this method allocates the size of the header: at most
        // MaxRefPackExpansion times the stored bytes, and at most PackageLimits.MaxResourceSize.
        if (uncompressedSize > MaxRefPackExpansion * (long)(compressed.Length - offset))
            throw new PackageFormatException(
                $"RefPack data of {compressed.Length} bytes cannot hold {uncompressedSize} bytes.");

        var result = new byte[uncompressedSize];
        int resultPos = 0;

        while (resultPos < uncompressedSize && offset < compressed.Length)
        {
            byte controlByte = compressed[offset++];

            if (controlByte <= 0x7F)
            {
                // 2-byte command: copy 0-3 plain + 3-10 back-reference
                if (offset >= compressed.Length) break;
                byte byte1 = compressed[offset++];

                int plainCount = controlByte & 0x03;
                int copyCount = ((controlByte >> 2) & 0x07) + 3;
                int copyOffset = ((controlByte & 0x60) << 3) + byte1 + 1;

                CopyPlain(compressed, ref offset, result, ref resultPos, plainCount);
                CopyBackReference(result, ref resultPos, copyOffset, copyCount);
            }
            else if (controlByte <= 0xBF)
            {
                // 3-byte command: copy 0-3 plain + 4-67 back-reference
                if (offset + 1 >= compressed.Length) break;
                byte byte1 = compressed[offset++];
                byte byte2 = compressed[offset++];

                int plainCount = (byte1 >> 6) & 0x03;
                int copyCount = (controlByte & 0x3F) + 4;
                int copyOffset = ((byte1 & 0x3F) << 8) + byte2 + 1;

                CopyPlain(compressed, ref offset, result, ref resultPos, plainCount);
                CopyBackReference(result, ref resultPos, copyOffset, copyCount);
            }
            else if (controlByte <= 0xDF)
            {
                // 4-byte command: copy 0-3 plain + 5-1028 back-reference
                if (offset + 2 >= compressed.Length) break;
                byte byte1 = compressed[offset++];
                byte byte2 = compressed[offset++];
                byte byte3 = compressed[offset++];

                int plainCount = controlByte & 0x03;
                int copyCount = ((controlByte & 0x0C) << 6) + byte3 + 5;
                int copyOffset = ((controlByte & 0x10) << 12) + (byte1 << 8) + byte2 + 1;

                CopyPlain(compressed, ref offset, result, ref resultPos, plainCount);
                CopyBackReference(result, ref resultPos, copyOffset, copyCount);
            }
            else if (controlByte <= 0xFB)
            {
                // Plain text run: 4-112 bytes
                int plainCount = ((controlByte & 0x1F) << 2) + 4;
                CopyPlain(compressed, ref offset, result, ref resultPos, plainCount);
            }
            else
            {
                // End marker: 0-3 final bytes
                int plainCount = controlByte & 0x03;
                CopyPlain(compressed, ref offset, result, ref resultPos, plainCount);
            }
        }

        if (resultPos != uncompressedSize)
            throw new PackageFormatException(
                $"RefPack decompression size mismatch. Expected {uncompressedSize}, got {resultPos}.");

        return result;
    }

    /// <summary>
    /// The size that the header of a RefPack stream gives (the bytes that <see cref="Decompress(byte[], int)"/> would
    /// allocate for it), or false when <paramref name="stored"/> is not a RefPack stream with a complete header. The
    /// header layout is the one of <see cref="DecompressRefPack"/>.
    /// </summary>
    internal static bool TryReadRefPackSize(ReadOnlySpan<byte> stored, out int size)
    {
        size = 0;
        if (stored.Length < 2 || stored[0] == ZlibCmf || stored[1] != 0xFB)
            return false;
        bool isLargeSize = stored[0] != 0x80;
        if (stored.Length < (isLargeSize ? 5 : 6))
            return false;
        size = isLargeSize
            ? (stored[2] << 16) | (stored[3] << 8) | stored[4]
            : (stored[2] << 24) | (stored[3] << 16) | (stored[4] << 8) | stored[5];
        return true;
    }

    /// <summary>The most bytes that RefPack gives for one stored byte: a command of 4 bytes copies at most 1,028.</summary>
    internal const int MaxRefPackExpansion = 257;

    private static void CopyPlain(
        byte[] source, ref int sourceOffset,
        byte[] dest, ref int destOffset,
        int count)
    {
        for (int i = 0; i < count && sourceOffset < source.Length && destOffset < dest.Length; i++)
        {
            dest[destOffset++] = source[sourceOffset++];
        }
    }

    private static void CopyBackReference(
        byte[] buffer, ref int position,
        int offset, int count)
    {
        int sourcePos = position - offset;
        // A back-reference may only point into output already written.
        // Legacy (Compression.cs OldDecompress) indexes the array the same way and fails on a bad offset.
        if (sourcePos < 0)
            throw new PackageFormatException(
                $"Corrupt RefPack data: back-reference offset {offset} at output position {position}.");
        for (int i = 0; i < count && position < buffer.Length; i++)
        {
            buffer[position++] = buffer[sourcePos + i];
        }
    }
}
