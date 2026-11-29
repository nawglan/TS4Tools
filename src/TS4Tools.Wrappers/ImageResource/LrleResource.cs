using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// LRLE run-length image resource (magic <c>LRLE</c>): a mip chain of run-length encoded 32-bit images.
/// Type ID: 0x2BC04EDF
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. Neither
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt nor
/// legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/ImageResources.txt lists it, and the legacy RLE wrapper
/// (legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/RLEResource.cs) handles the unrelated DXT5-based
/// RLE2/RLES formats. The layout below was worked out from game data.</para>
/// <code>
/// char[4] "LRLE"
/// uint32  version          0, or "V002" (0x32303056)
/// uint16  width, uint16 height
/// uint32  mipCount
/// uint32  mipOffset[mipCount]   relative to the start of the mip data; mipOffset[0] = 0, never decreasing
///                               (strictly increasing in game data; equal offsets are empty mips)
/// V002 only: uint32 paletteCount, uint32 palette[paletteCount]   (4 bytes per colour, stored order)
/// byte    mipData[]        mip i runs from mipOffset[i] to mipOffset[i + 1] (the last one to the end)
/// </code>
/// <para>Verified against 8,974 game resources (2,769 version 0, 6,205 V002): parsing and re-serialising with the
/// offsets recomputed from the block lengths is byte-identical for all of them. In all of them the mip count is
/// log2(min(width, height)) - 1, so the smallest mip is 4 pixels on its short side.</para>
/// <para>Mip data is kept as opaque compressed blocks. <see cref="DecodeMip"/> (experimental, diagnostic
/// <c>TS4LRLE001</c>) decodes both versions; see its remarks for what is and is not verified. Other versions are
/// refused, on read and on write. The mip blocks are encoded for one version, so <see cref="Version"/> can only be
/// changed while <see cref="Mips"/> is empty.</para>
/// </remarks>
public sealed class LrleResource : TypedResource
{
    /// <summary>Type ID for LRLE image resources.</summary>
    public const uint TypeId = 0x2BC04EDF;

    /// <summary>The magic <c>LRLE</c>, read as a little-endian uint32.</summary>
    public const uint Magic = 0x454C524C;

    /// <summary>Version 0 (no palette; colours are stored inline in the mip data).</summary>
    public const uint VersionZero = 0;

    /// <summary>Version <c>V002</c>, read as a little-endian uint32 (has a palette).</summary>
    public const uint VersionV002 = 0x32303056;

    private const int HeaderSize = 16;   // magic + version + width + height + mipCount
    /// <summary>
    /// The most pixels <see cref="DecodeMip"/> decodes for one mip (8192 x 8192; game data is at most 2048 x 4096).
    /// This is a stable limit: it caps the 256 MiB output buffer that a few bytes of run commands could otherwise
    /// demand, and it stays even if the experimental decoder changes.
    /// </summary>
    public const int MaxDecodePixels = 8192 * 8192;

    private const int MaxMipCount = 32;  // game data has 9 or 10; a 16-bit dimension allows at most 17

    /// <summary>Format version: <see cref="VersionZero"/> or <see cref="VersionV002"/>.</summary>
    /// <exception cref="InvalidOperationException">
    /// The version is changed while <see cref="Mips"/> holds data: the mip blocks are encoded for the current version
    /// and would not decode under another. Clear <see cref="Mips"/> first.
    /// </exception>
    public uint Version
    {
        get => _version;
        set
        {
            if (value != _version && Mips.Count != 0)
                throw new InvalidOperationException(
                    $"LRLE mips are encoded for version 0x{_version:X8}; clear Mips before changing the version");
            _version = value;
        }
    }

    private uint _version = VersionZero;

    /// <summary>Image width in pixels (mip 0).</summary>
    public ushort Width { get; set; }

    /// <summary>Image height in pixels (mip 0).</summary>
    public ushort Height { get; set; }

    /// <summary>
    /// Palette colours (V002 only; must be empty for version 0), each as the 4 bytes stored in the file read as a
    /// little-endian uint32. The 4th stored byte behaves like alpha (0xFF in opaque images); the order of the
    /// other three channels is not verified.
    /// </summary>
    public List<uint> Palette { get; } = [];

    /// <summary>
    /// Compressed data of each mip level, largest first. Offsets and the mip count are recomputed from this list
    /// when the resource is written.
    /// </summary>
    public List<byte[]> Mips { get; } = [];

    /// <inheritdoc/>
    public LrleResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"LRLE data too short: {data.Length} bytes");

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (magic != Magic)
            throw new ResourceFormatException($"LRLE magic 0x{magic:X8} is not 'LRLE'");

        // Set the field, not the property: the mips are replaced below, so the version-change guard does not apply.
        _version = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (_version != VersionZero && _version != VersionV002)
            throw new UnsupportedResourceVersionException("LRLE", _version, VersionV002,
                $"LRLE version 0x{_version:X8} has no verified layout (only 0 and 'V002' are supported)");

        Width = BinaryPrimitives.ReadUInt16LittleEndian(data[8..]);
        Height = BinaryPrimitives.ReadUInt16LittleEndian(data[10..]);

        uint storedMipCount = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        int mipCount = CountGuard.Check(storedMipCount, data.Length - HeaderSize, 4, "LRLE mip offset");
        if (mipCount > MaxMipCount)
            throw new ResourceFormatException($"LRLE mip count {mipCount} exceeds {MaxMipCount}");

        var offsets = new uint[mipCount];
        int pos = HeaderSize;
        for (int i = 0; i < mipCount; i++, pos += 4)
            offsets[i] = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);

        Palette.Clear();
        if (Version == VersionV002)
        {
            if (data.Length - pos < 4)
                throw new ResourceFormatException("LRLE V002 data ends before the palette count");
            uint storedPaletteCount = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
            pos += 4;
            int paletteCount = CountGuard.Check(storedPaletteCount, data.Length - pos, 4, "LRLE palette");
            Palette.Capacity = paletteCount;
            for (int i = 0; i < paletteCount; i++, pos += 4)
                Palette.Add(BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]));
        }

        // Offsets are relative to the start of the mip data. Writing recomputes them from the block lengths, so
        // only a table that starts at 0 and never goes backwards can be reproduced; game data always is.
        var body = data[pos..];
        Mips.Clear();
        Mips.Capacity = mipCount;
        for (int i = 0; i < mipCount; i++)
        {
            uint start = offsets[i];
            uint end = i + 1 < mipCount ? offsets[i + 1] : (uint)body.Length;
            if (i == 0 && start != 0)
                throw new ResourceFormatException($"LRLE first mip offset is {start}, expected 0");
            if (end < start || end > (uint)body.Length)
                throw new ResourceFormatException(
                    $"LRLE mip {i} spans {start}..{end}, outside the {body.Length} bytes of mip data");
            Mips.Add(body[(int)start..(int)end].ToArray());
        }

        if (mipCount == 0 && !body.IsEmpty)
            throw new ResourceFormatException($"LRLE has no mips but {body.Length} bytes of mip data");
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    /// The version is not one this wrapper can read back, a version 0 resource has a palette, a mip is null, or there
    /// are more mips than Parse accepts.
    /// </exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (Version != VersionZero && Version != VersionV002)
            throw new InvalidOperationException(
                $"LRLE can only be written as version 0 or 'V002' (got 0x{Version:X8})");
        if (Version == VersionZero && Palette.Count != 0)
            throw new InvalidOperationException("LRLE version 0 has no palette; clear Palette or use V002");
        if (Mips.Count > MaxMipCount)
            throw new InvalidOperationException($"LRLE can hold at most {MaxMipCount} mips (got {Mips.Count})");

        long mipBytes = 0;
        for (int i = 0; i < Mips.Count; i++)
        {
            if (Mips[i] is null)
                throw new InvalidOperationException($"LRLE mip {i} is null");
            mipBytes += Mips[i].Length;
        }
        int paletteBytes = Version == VersionV002 ? 4 + 4 * Palette.Count : 0;
        long total = HeaderSize + 4L * Mips.Count + paletteBytes + mipBytes;
        if (total > Array.MaxLength)
            throw new InvalidOperationException($"LRLE would be {total} bytes, too large to write");

        var buffer = new byte[total];
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], Version);
        BinaryPrimitives.WriteUInt16LittleEndian(span[8..], Width);
        BinaryPrimitives.WriteUInt16LittleEndian(span[10..], Height);
        BinaryPrimitives.WriteInt32LittleEndian(span[12..], Mips.Count);

        int pos = HeaderSize;
        uint offset = 0;
        foreach (var mip in Mips)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], offset);
            offset += (uint)mip.Length;
            pos += 4;
        }

        if (Version == VersionV002)
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[pos..], Palette.Count);
            pos += 4;
            foreach (uint colour in Palette)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], colour);
                pos += 4;
            }
        }

        foreach (var mip in Mips)
        {
            mip.CopyTo(span[pos..]);
            pos += mip.Length;
        }

        return buffer;
    }

    /// <summary>Width of mip <paramref name="level"/> in pixels (at least 1).</summary>
    /// <param name="level">Mip level, 0 = largest.</param>
    public int MipWidth(int level) => Math.Max(1, Width >> level);

    /// <summary>Height of mip <paramref name="level"/> in pixels (at least 1).</summary>
    /// <param name="level">Mip level, 0 = largest.</param>
    public int MipHeight(int level) => Math.Max(1, Height >> level);

    /// <summary>
    /// Decodes a mip into 4 bytes per pixel, in the order the pixels occur in the stream.
    /// </summary>
    /// <param name="level">Mip level, 0 = largest.</param>
    /// <returns>
    /// <c>MipWidth(level) * MipHeight(level) * 4</c> bytes in stream order; each pixel's 4 bytes as stored, except in
    /// version 0 op 3 runs, whose channel-planar bytes are interleaved into pixels (see remarks).
    /// </returns>
    /// <remarks>
    /// <para>Both grammars below are verified on game data: for every mip of every game resource (24,949 version 0
    /// mips, 55,849 V002 mips) decoding consumes exactly the mip's bytes, yields exactly width x height pixels and
    /// uses no out-of-range palette index or run. "varint" is LEB128.</para>
    /// <para>Version 0 (colours inline). The command's low 2 bits select the operation:</para>
    /// <code>
    /// op 0: varint v,   count = v >> 2   count pixels of 00 00 00 00
    /// op 1: one byte b, count = b >> 2   count literal pixels, 4 bytes each (b is not a varint)
    /// op 2: varint v,   count = v >> 2   one 4-byte pixel, repeated count times
    /// op 3: one byte b, count = b >> 2   4 * count bytes, byte-RLE coded (below), then split into pixels
    /// byte-RLE sub-commands (varint v): v &amp; 1 -> v >> 1 literal bytes;
    ///   v &amp; 3 == 2 -> one byte repeated v >> 2 times; v &amp; 3 == 0 -> v >> 2 zero bytes
    /// </code>
    /// <para>V002 (palette). Each command is a varint v:</para>
    /// <code>
    /// v &amp; 3 == 1: count = v >> 2, then count palette indices (varint each)
    /// v &amp; 3 == 3: count = v >> 2, then count raw 4-byte pixels
    /// v &amp; 7 == 2: count = v >> 3, then one palette index (1 byte), repeated
    /// v &amp; 7 == 4: count = v >> 3, then one palette index (uint16), repeated
    /// v &amp; 7 == 6: count = v >> 3, then one raw 4-byte pixel, repeated
    /// v &amp; 7 == 0: not seen in game data; refused
    /// </code>
    /// <para>The raw-pixel commands occur only in the two game resources whose palette is full (65,536 colours).</para>
    /// <para>Unverified (the data can only support, not prove, these): (1) version 0 op 3 bytes are channel-planar
    /// (all first bytes, then all second bytes, ...) rather than pixel-interleaved; (2) stream order is 4x4 blocks
    /// row by row, each block's 16 pixels row-major; (3) the 4th byte of each pixel is alpha and the first three are
    /// R, G, B. On the version 0 mips with real content, (1) and (2) give the smoother image of the two
    /// alternatives in every case tested, but no reference decoder confirmed them. This method interleaves the
    /// version 0 op 3 bytes into pixels according to (1), but does not reorder pixels: they are returned in stream
    /// order, not raster order.</para>
    /// <para>Because (1) to (3) may change once a reference decoder confirms the layout, this method is marked
    /// experimental (diagnostic <c>TS4LRLE001</c>): callers opt in knowing its output may change.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not a mip level.</exception>
    /// <exception cref="NotSupportedException">The version is not 0 or V002.</exception>
    /// <exception cref="ResourceFormatException">
    /// The mip data is malformed, or the mip has more than <see cref="MaxDecodePixels"/> pixels.
    /// </exception>
    [Experimental("TS4LRLE001")]
    public byte[] DecodeMip(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(level, Mips.Count);

        // The dimensions come from the file and a few bytes of run commands can legally fill any number of pixels,
        // so the output size is capped before it is allocated (game data is at most 2048 x 4096).
        long pixelCount = (long)MipWidth(level) * MipHeight(level);
        if (pixelCount > MaxDecodePixels)
            throw new ResourceFormatException(
                $"LRLE mip {level} is {MipWidth(level)} x {MipHeight(level)} pixels; " +
                $"at most {MaxDecodePixels} pixels are decoded");
        var output = new byte[pixelCount * 4];
        if (Version == VersionZero)
            DecodeVersionZero(Mips[level], output, (int)pixelCount, level);
        else if (Version == VersionV002)
            DecodeV002(Mips[level], output, (int)pixelCount, level);
        else
            throw new NotSupportedException($"LRLE version 0x{Version:X8} cannot be decoded");
        return output;
    }

    private void DecodeV002(ReadOnlySpan<byte> m, Span<byte> output, int pixelCount, int level)
    {
        int i = 0;
        int px = 0;
        while (px < pixelCount)
        {
            if (i >= m.Length)
                throw new ResourceFormatException($"LRLE mip {level} ends after {px} of {pixelCount} pixels");

            uint v = ReadVarint(m, ref i, level);
            uint count = (v & 1) != 0 ? v >> 2 : v >> 3;
            if (count > (uint)(pixelCount - px))
                throw new ResourceFormatException(
                    $"LRLE mip {level} run of {count} pixels passes the end ({pixelCount - px} left)");
            int c = (int)count;
            var target = output.Slice(px * 4, c * 4);

            if ((v & 3) == 1)
            {
                for (int k = 0; k < c; k++)
                    WriteColour(target[(k * 4)..], PaletteColour(ReadVarint(m, ref i, level), level));
            }
            else if ((v & 3) == 3)
            {
                Take(m, ref i, c * 4, level).CopyTo(target);
            }
            else
            {
                uint colour = (v & 7) switch
                {
                    2 => PaletteColour(Take(m, ref i, 1, level)[0], level),
                    4 => PaletteColour(BinaryPrimitives.ReadUInt16LittleEndian(Take(m, ref i, 2, level)), level),
                    6 => BinaryPrimitives.ReadUInt32LittleEndian(Take(m, ref i, 4, level)),
                    _ => throw new ResourceFormatException(
                        $"LRLE mip {level} uses V002 command 0x{v:X} (low bits 000), not seen in game data"),
                };
                for (int k = 0; k < c; k++)
                    WriteColour(target[(k * 4)..], colour);
            }

            px += c;
        }

        if (i != m.Length)
            throw new ResourceFormatException(
                $"LRLE mip {level} has {m.Length - i} bytes left after its {pixelCount} pixels");
    }

    private uint PaletteColour(uint index, int level)
    {
        if (index >= (uint)Palette.Count)
            throw new ResourceFormatException(
                $"LRLE mip {level} uses palette index {index} but the palette has {Palette.Count} colours");
        return Palette[(int)index];
    }

    private static void WriteColour(Span<byte> target, uint colour) =>
        BinaryPrimitives.WriteUInt32LittleEndian(target, colour);

    private static void DecodeVersionZero(ReadOnlySpan<byte> m, Span<byte> output, int pixelCount, int level)
    {
        int i = 0;
        int px = 0;
        while (px < pixelCount)
        {
            if (i >= m.Length)
                throw new ResourceFormatException($"LRLE mip {level} ends after {px} of {pixelCount} pixels");

            int op = m[i] & 3;
            uint count;
            if (op is 1 or 3)
                count = (uint)(m[i++] >> 2);
            else
                count = ReadVarint(m, ref i, level) >> 2;

            if (count > (uint)(pixelCount - px))
                throw new ResourceFormatException(
                    $"LRLE mip {level} run of {count} pixels passes the end ({pixelCount - px} left)");
            int c = (int)count;
            var target = output.Slice(px * 4, c * 4);

            switch (op)
            {
                case 0:
                    break;  // output is already zero
                case 1:
                    Take(m, ref i, c * 4, level).CopyTo(target);
                    break;
                case 2:
                    var colour = Take(m, ref i, 4, level);
                    for (int k = 0; k < c; k++)
                        colour.CopyTo(target[(k * 4)..]);
                    break;
                default:
                    DecodePlanar(m, ref i, target, c, level);
                    break;
            }

            px += c;
        }

        if (i != m.Length)
            throw new ResourceFormatException(
                $"LRLE mip {level} has {m.Length - i} bytes left after its {pixelCount} pixels");
    }

    // Op 3: 4 * count bytes of byte-RLE, assumed channel-planar (unverified; see DecodeMip remarks).
    private static void DecodePlanar(ReadOnlySpan<byte> m, ref int i, Span<byte> target, int count, int level)
    {
        int total = count * 4;
        var bytes = new byte[total];
        int k = 0;
        while (k < total)
        {
            uint v = ReadVarint(m, ref i, level);
            uint n = (v & 1) != 0 ? v >> 1 : v >> 2;
            if (n > (uint)(total - k))
                throw new ResourceFormatException(
                    $"LRLE mip {level} byte run of {n} passes the end of its {total}-byte block");
            int len = (int)n;
            if ((v & 1) != 0)
                Take(m, ref i, len, level).CopyTo(bytes.AsSpan(k));
            else if ((v & 2) != 0)
                bytes.AsSpan(k, len).Fill(Take(m, ref i, 1, level)[0]);
            // else: zero bytes, already zero
            k += len;
        }

        for (int ch = 0; ch < 4; ch++)
            for (int p = 0; p < count; p++)
                target[p * 4 + ch] = bytes[ch * count + p];
    }

    private static ReadOnlySpan<byte> Take(ReadOnlySpan<byte> m, ref int i, int length, int level)
    {
        if (length > m.Length - i)
            throw new ResourceFormatException($"LRLE mip {level} ends inside a command's data");
        var slice = m.Slice(i, length);
        i += length;
        return slice;
    }

    private static uint ReadVarint(ReadOnlySpan<byte> m, ref int i, int level)
    {
        uint value = 0;
        for (int shift = 0; shift < 35; shift += 7)
        {
            if (i >= m.Length)
                throw new ResourceFormatException($"LRLE mip {level} ends inside a varint");
            byte b = m[i++];
            if (shift == 28 && b > 0x0F)
                throw new ResourceFormatException($"LRLE mip {level} has a varint wider than 32 bits");
            value |= (uint)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
                return value;
        }

        throw new ResourceFormatException($"LRLE mip {level} has a varint wider than 32 bits");
    }
}
