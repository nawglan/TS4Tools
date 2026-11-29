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
/// <para>Mip data is kept as opaque compressed blocks, so parsing and writing are byte-identical whatever the
/// pixels are. <see cref="DecodeMipRgba"/> decodes a mip of either version to raster-order RGBA; its remarks give the
/// command grammars and the pixel layout, confirmed against Sims4Studio PNG exports. There is no encoder. Other
/// versions are refused, on read and on write. The mip blocks are encoded for one version, so
/// <see cref="Version"/> can only be changed while <see cref="Mips"/> is empty.</para>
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
    /// The most pixels <see cref="DecodeMipRgba"/> decodes for one mip (8192 x 8192; game data is at most
    /// 2048 x 4096). It caps the output that a few bytes of run commands could otherwise demand: decoding holds two
    /// buffers of 4 bytes per pixel at once (the stream-order pixels and the raster-order result), so the peak at the cap
    /// is 512 MiB (2 x 256 MiB).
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
    /// little-endian uint32. The stored bytes are blue, green, red, alpha (confirmed; see
    /// <see cref="DecodeMipRgba"/>), so the uint32 reads as 0xAARRGGBB.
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

    /// <summary>
    /// The size in bytes the resource has when written (header, mip offsets, palette, mips), computed from the
    /// current fields without building the data. Null mips count as empty; writing refuses them.
    /// </summary>
    public int DataLength
    {
        get
        {
            long total = HeaderSize + 4L * Mips.Count + (Version == VersionV002 ? 4 + 4L * Palette.Count : 0);
            foreach (var mip in Mips)
                total += mip?.Length ?? 0;
            return (int)Math.Min(total, int.MaxValue);
        }
    }

    /// <summary>Width of mip <paramref name="level"/> in pixels (at least 1).</summary>
    /// <param name="level">Mip level, 0 = largest.</param>
    public int MipWidth(int level) => Math.Max(1, Width >> level);

    /// <summary>Height of mip <paramref name="level"/> in pixels (at least 1).</summary>
    /// <param name="level">Mip level, 0 = largest.</param>
    public int MipHeight(int level) => Math.Max(1, Height >> level);

    /// <summary>
    /// Decodes a mip into straight (not premultiplied) RGBA, 4 bytes per pixel, rows top to bottom, each row left to
    /// right.
    /// </summary>
    /// <param name="level">Mip level, 0 = largest.</param>
    /// <returns><c>MipWidth(level) * MipHeight(level) * 4</c> bytes: R, G, B, A for each pixel in raster order.</returns>
    /// <remarks>
    /// <para>Both grammars below are verified on game data: for every mip of every game resource (24,949 version 0
    /// mips, 55,849 V002 mips) decoding consumes exactly the mip's bytes, yields exactly width x height pixels and
    /// uses no out-of-range palette index or run. "varint" is LEB128.</para>
    /// <para>Version 0 (colours inline). The command's low 2 bits select the operation:</para>
    /// <code>
    /// op 0: varint v,   count = v >> 2   count pixels of 00 00 00 00
    /// op 1: one byte b, count = b >> 2   count literal pixels, 4 bytes each (b is not a varint)
    /// op 2: varint v,   count = v >> 2   one 4-byte pixel, repeated count times
    /// op 3: one byte b, count = b >> 2   4 * count bytes, byte-RLE coded (below), channel-planar: the first stored
    ///                                    byte of all count pixels, then the second byte of all, and so on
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
    /// <para>Pixel layout, confirmed against a reference decoder: the mip 0 output of this method is byte-identical
    /// (all four channels of every pixel) to the PNG that Sims4Studio exports for each of three 1024 x 2048
    /// resources: <c>2BC04EDF:00000000:CC4F406CB33CB2C9</c> (version 0) and <c>2BC04EDF:00000000:B782B6C14B7B7056</c>
    /// (V002, 779 palette colours), both in the base game's <c>Data/Client/ClientDeltaBuild6.package</c>, and a
    /// third-party V002 resource. This confirms that (1) the pixels are stored in 4 x 4 blocks, the blocks row by row
    /// from the top left, each block's 16 pixels row by row; (2) version 0 op 3 bytes are channel-planar as above;
    /// (3) each pixel's 4 stored bytes, inline or in a palette colour, are blue, green, red, alpha; the V002 raw-pixel
    /// commands, which the two game samples do not use, are read the same way. Raster order, column-major blocks and
    /// the other channel orders do not match the reference.</para>
    /// <para>Mips with a side that is not a multiple of 4 are refused with <see cref="NotSupportedException"/>. None
    /// exists in the game or in the third-party resources surveyed (10,088 resources, all 1024 x 2048, 2048 x 1024 or
    /// 2048 x 4096 with 9 mips, so the smallest side is 4), which means there is no reference for how the 4 x 4 blocks
    /// are cut or padded at the right and bottom edges. Rather than guess a layout that callers would come to depend on,
    /// decoding stops there. Parsing and writing such a resource still work and are byte-identical, because the mip data
    /// is kept as opaque blocks. A stored width or height of 0 is such a case (<see cref="MipWidth"/> and
    /// <see cref="MipHeight"/> give 1).</para>
    /// <para>A mip whose data ends exactly one pixel short is accepted, and the missing last pixel (the bottom-right
    /// corner, the last pixel of the last block) is left 00 00 00 00 (transparent black). No game resource does this;
    /// 64 third-party resources do (in 63 of them only the smallest mip, 31 of 32 pixels; in one, every mip but the
    /// first), and Sims4Studio opens them. Their data does not say what the missing pixel was: the last command is
    /// a literal or a run of any kind, with no count or value pattern. Its neighbours, and the same corner of the next
    /// larger mip, are not transparent, so the zero pixel is most likely not the intended colour, but any other value
    /// would be invented. A mip that ends two or more pixels short is refused.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not a mip level.</exception>
    /// <exception cref="NotSupportedException">
    /// The version is not 0 or V002, or the mip has a side that is not a multiple of 4 (layout not confirmed).
    /// </exception>
    /// <exception cref="ResourceFormatException">
    /// The mip data is malformed, or the mip has more than <see cref="MaxDecodePixels"/> pixels.
    /// </exception>
    public byte[] DecodeMipRgba(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(level, Mips.Count);

        // The dimensions come from the file and a few bytes of run commands can legally fill any number of pixels,
        // so the output size is capped before it is allocated (game data is at most 2048 x 4096).
        int width = MipWidth(level);
        int height = MipHeight(level);
        long pixelCount = (long)width * height;
        if (pixelCount > MaxDecodePixels)
            throw new ResourceFormatException(
                $"LRLE mip {level} is {width} x {height} pixels; at most {MaxDecodePixels} pixels are decoded");

        if ((width & 3) != 0 || (height & 3) != 0)
            throw new NotSupportedException(
                $"LRLE mip {level} is {width} x {height} pixels; the block layout for sides that are not a multiple of 4 is not confirmed, so it is not decoded");

        var stream = new byte[pixelCount * 4];
        if (Version == VersionZero)
            DecodeVersionZero(Mips[level], stream, (int)pixelCount, level);
        else if (Version == VersionV002)
            DecodeV002(Mips[level], stream, (int)pixelCount, level);
        else
            throw new NotSupportedException($"LRLE version 0x{Version:X8} cannot be decoded");

        var rgba = new byte[stream.Length];
        Unswizzle(stream, rgba, width, height);
        return rgba;
    }

    // Stream order (4x4 blocks, row-major blocks of row-major pixels, B G R A) to raster-order R G B A.
    // Width and height are multiples of 4 (DecodeMipRgba refuses anything else).
    private static void Unswizzle(ReadOnlySpan<byte> stream, Span<byte> rgba, int width, int height)
    {
        int s = 0;
        for (int by = 0; by < height; by += 4)
        {
            for (int bx = 0; bx < width; bx += 4)
            {
                for (int y = by; y < by + 4; y++)
                {
                    for (int x = bx; x < bx + 4; x++, s += 4)
                    {
                        int d = (y * width + x) * 4;
                        rgba[d] = stream[s + 2];
                        rgba[d + 1] = stream[s + 1];
                        rgba[d + 2] = stream[s];
                        rgba[d + 3] = stream[s + 3];
                    }
                }
            }
        }
    }

    // True when the data has ended and the mip may stop: exactly one pixel short (see DecodeMipRgba remarks).
    private static bool EndsOnePixelShort(int i, int length, int px, int pixelCount, int level)
    {
        if (i < length)
            return false;
        if (px > 0 && px == pixelCount - 1)
            return true;   // at least one pixel was decoded: an empty mip is never tolerated
        throw new ResourceFormatException($"LRLE mip {level} ends after {px} of {pixelCount} pixels");
    }

    private void DecodeV002(ReadOnlySpan<byte> m, Span<byte> output, int pixelCount, int level)
    {
        int i = 0;
        int px = 0;
        while (px < pixelCount)
        {
            if (EndsOnePixelShort(i, m.Length, px, pixelCount, level))
                break;   // the last pixel stays 00 00 00 00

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
            if (EndsOnePixelShort(i, m.Length, px, pixelCount, level))
                break;   // the last pixel stays 00 00 00 00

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

    // Op 3: 4 * count bytes of byte-RLE, channel-planar (confirmed; see DecodeMipRgba remarks).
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
