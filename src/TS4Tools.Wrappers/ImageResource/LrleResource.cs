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
/// RLE2/RLES formats. TS4 MorphMaker is the second reference (see "TS4 MorphMaker is the reference for morphs" in
/// AGENTS.md). Its LRLE code gives the same layout as below. The layout below was first worked out from game data,
/// and the decoders of MorphMaker agree with it on every command of both versions.</para>
/// <para>Source: legacy_references/TS4MorphMaker/src/LRLE.cs lines 39-91 (header reader), 118-304 (version 0
/// decoder, with the planar sub-commands in lines 249-304), 312-490 (V002 decoder), 492-537 (varint writers),
/// 646-716 (command emitter), 719-899 (encoder) and 901-927 (writer).</para>
/// <para>Planned differences from legacy: s4pi has no LRLE code, so MorphMaker is the legacy reference for this format.
/// This class differs from MorphMaker in these points, on purpose:</para>
/// <list type="bullet">
/// <item>MorphMaker reads exactly 9 mips and always writes 9 (LRLE.cs lines 74-90, 728-735 and 908). The game has 10
/// mips for 2048 x 4096 (32 resources). This class reads any mip count up to 32 and writes
/// log2(min(width, height)) - 1 mips, as the game does.</item>
/// <item>MorphMaker orders the palette by count, with equal counts in reverse order of first use (LRLE.cs lines
/// 623-631 and 874-880). This class orders it by reference count, then by colour value, which is close to the game order (see
/// <see cref="ImportRgba"/>).</item>
/// <item>MorphMaker makes the lower mips with GDI+ scaling (LRLE.cs lines 842-871). This class uses an alpha-weighted
/// 2 x 2 box filter (see <see cref="ImportRgba"/>).</item>
/// </list>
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
/// command grammars and the pixel layout, confirmed against Sims4Studio PNG exports. <see cref="ImportRgba"/> encodes
/// an image, always as V002 (a version 0 resource becomes V002); its remarks give the encoding rules, taken from the game
/// data. Other versions are refused, on read and on write. The mip blocks are encoded for one version, so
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

    /// <summary>
    /// Replaces <see cref="Version"/>, <see cref="Width"/>, <see cref="Height"/>, <see cref="Palette"/> and
    /// <see cref="Mips"/> with a V002 encoding of the image and a full mip chain. A version 0 resource becomes V002.
    /// </summary>
    /// <param name="rgba">
    /// Straight (not premultiplied) RGBA, 4 bytes per pixel, rows top to bottom, each row left to right: the layout
    /// <see cref="DecodeMipRgba"/> returns.
    /// </param>
    /// <param name="width">Image width in pixels.</param>
    /// <param name="height">Image height in pixels.</param>
    /// <remarks>
    /// <para>Source: legacy s4pi has no LRLE encoder. The encoder of TS4 MorphMaker is the second reference (see the
    /// class remarks). The rules below follow a survey of all 6,205 V002 game resources
    /// (111,874,628 run and 65,566,132 literal commands in their 55,849 mips), and the output stays inside what that
    /// data shows. <see cref="DecodeMipRgba"/> of every mip gives back the pixels encoded, so mip 0 is the input
    /// except for pixels with alpha 0: each of them becomes 00 00 00 00 (first item below).</para>
    /// <list type="bullet">
    /// <item>A pixel with alpha 0 is stored as 00 00 00 00, whatever its colour was, in mip 0 and in every lower mip.
    /// TS4 MorphMaker does the same (LRLE.cs lines 577-582, 591-596 and 613-618 set the colour to 0 when the alpha is
    /// 0), and none of the 6,205 V002 palettes of the game holds a colour with alpha 0 and a colour other than 0. How
    /// the game draws a transparent pixel that has a colour is not verified. A filtered pixel can get alpha 0 with a
    /// colour in the sum (alphas 1, 0, 0, 0 give alpha 0), and it is cleared too. This is no planned difference from
    /// legacy: s4pi has no encoder, and MorphMaker clears the colour too. It is a change from TS4Tools 0.7.0, which kept
    /// the colour.</item>
    /// <item>Mip count log2(min(width, height)) - 1 (at least 1), as in all 8,974 game resources. Every mip side must be
    /// a multiple of 4, because <see cref="DecodeMipRgba"/> refuses anything else.</item>
    /// <item>Mips: each is made from the one above with a 2 x 2 box filter, alpha = (sum + 2) / 4 and each colour
    /// channel weighted by alpha, rounded to nearest (the plain mean when all four alphas are 0). The game's own mips
    /// are not reproducible from its stored pixels; they were probably made from a source with more precision. Over a
    /// 413-resource sample, on 2 x 2 groups that are not uniform and not fully transparent, this filter gives the game's
    /// mip 1 pixel exactly in 57.4% of groups (straight box 56.6%, truncating box 37.0%, nearest 29.5%). For
    /// translucent groups it halves the colour error of the straight box (mean 3.25 against 5.95 per channel); for
    /// opaque groups it equals the straight box (mean error 0.42; linear-light averaging 0.50).</item>
    /// <item>Commands: every stretch of 2 or more equal pixels is one run, and every other stretch is one literal, with no
    /// limit on either count (the game has runs of 2 to 5,311,647 pixels and literals of up to 9,711 pixels). In the
    /// game data no literal holds two equal neighbours, no run is shorter than 2, no command follows one of the same
    /// colour, and commands cross 4 x 4 block and block-row boundaries freely (20,963,563 and 567,504 commands).
    /// Commands do not cross mips.</item>
    /// <item>Runs use the 1-byte index (v &amp; 7 == 2) when the index is below 256 and the uint16 index (v &amp; 7 == 4)
    /// otherwise: all 102,396,355 1-byte runs have an index of at most 255, all 9,478,258 uint16 runs one of at least
    /// 256.</item>
    /// <item>Palette: one for all mips (in 5,752 game resources some colours occur only in lower mips), with each
    /// colour once, ordered by reference count (one per literal pixel, one per run, over all mips) descending, then by
    /// value ascending. The game order is close to this but not exactly it: in a 413-resource sample the 128 most
    /// referenced colours are 94.6% within the first 128 indices, the mean displacement is 2.8% of the palette size,
    /// and 97% of neighbours with equal counts ascend by value. It is not first-use, value or pixel-frequency order
    /// (0 of 6,205 resources each). The order only affects the size.</item>
    /// <item>More than 65,536 colours: the palette keeps the 65,536 most referenced. A run of another colour is a raw
    /// run (v &amp; 7 == 6); a literal that holds any colour outside the palette is one raw literal (v &amp; 3 == 3) for
    /// all its pixels. This is what the two full-palette game resources do: their 15 raw runs are all of colours outside
    /// the palette, each of their 3,577 raw literals holds at least one such colour (most of the pixels in them are in
    /// the palette), no index literal is next to a raw literal, and the colours left out have at most 3 references.
    /// Index literals use v &amp; 3 == 1. Command 0 (v &amp; 7 == 0) is never written.</item>
    /// </list>
    /// <para>The encoding is deterministic. Reference counts are kept in a dictionary up to about a million colours and
    /// found by sorting one entry per reference above that, which gives the same palette in far less memory. Measured
    /// (Release build, one thread, first call): a 2048 x 4096 game texture (5,015 colours in mip 0) takes about 0.1 s and
    /// allocates about 60 MB; 2048 x 4096 random noise (about 11 million colours, the worst case for the palette count)
    /// about 1.0 s and 370 MB; 8192 x 8192 noise, the largest image accepted, about 8 s, with a process peak working set
    /// of about 2.4 GB (the 256 MB input and the written resource included).</para>
    /// <para>Checked in the game: override packages that hold lipstick textures written by this method (one whose game
    /// resource is V002, <c>2BC04EDF:00000000:FE57B212AD597AFE</c>, and 18 whose game resources are version 0) show
    /// the changed pixels in Create a Sim.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="width"/> or <paramref name="height"/> is not 1 to 65,535, or the image has more than
    /// <see cref="MaxDecodePixels"/> pixels.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="rgba"/> is not <c>width * height * 4</c> bytes, or a mip side is not a multiple of 4.
    /// </exception>
    /// <seealso cref="CanEncode"/>
    public void ImportRgba(ReadOnlySpan<byte> rgba, int width, int height)
    {
        // Keep CanEncode in step with the size checks below: it answers the same question without throwing.
        // Validate everything before changing anything (no legacy encoder; see the remarks for the surveyed rules).
        if (width < 1 || width > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(width), width, $"LRLE width must be 1 to {ushort.MaxValue}");
        if (height < 1 || height > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(height), height, $"LRLE height must be 1 to {ushort.MaxValue}");
        long pixelCount = (long)width * height;
        if (pixelCount > MaxDecodePixels)
        {
            // Both sides together are the cause; the parameter named is the larger one.
            bool heightLarger = height > width;
            throw new ArgumentOutOfRangeException(heightLarger ? nameof(height) : nameof(width), heightLarger ? height : width,
                $"LRLE image of width {width} x height {height} has {pixelCount} pixels, more than the {MaxDecodePixels} allowed");
        }
        if (rgba.Length != pixelCount * 4)
            throw new ArgumentException(
                $"RGBA buffer length is {rgba.Length} bytes; a {width} x {height} image needs {pixelCount * 4}", nameof(rgba));

        int mipCount = EncodedMipCount(width, height);
        int badLevel = FirstUnencodableMip(width, height, mipCount);
        if (badLevel >= 0)
            throw new ArgumentException(
                $"LRLE {width} x {height} with {mipCount} mips has mip {badLevel} of {width >> badLevel} x {height >> badLevel} pixels; every mip side must be a multiple of 4",
                nameof(width));

        // Mip chain in stream order. Each lower mip is filtered from the raster pixels of the one above.
        var streams = new uint[mipCount][];
        byte[]? previous = null;
        for (int level = 0; level < mipCount; level++)
        {
            int mw = width >> level, mh = height >> level;
            ReadOnlySpan<byte> raster = rgba;
            if (level > 0)
            {
                ReadOnlySpan<byte> above = previous is null ? rgba : previous;
                previous = Downsample(above, mw * 2, mh * 2);
                raster = previous;
            }
            streams[level] = Swizzle(raster, mw, mh);
        }

        // Pass 1: the palette, ranked by reference count over all mips.
        var palette = RankPalette(streams);
        var index = new Dictionary<uint, int>(palette.Length);
        for (int k = 0; k < palette.Length; k++)
            index.Add(palette[k], k);

        // Pass 2: the commands.
        var mips = new List<byte[]>(mipCount);
        foreach (var stream in streams)
            mips.Add(EncodeV002(stream, index));

        Width = (ushort)width;
        Height = (ushort)height;
        Palette.Clear();
        Palette.AddRange(palette);
        Mips.Clear();
        Mips.AddRange(mips);
        _version = VersionV002;   // the field, not the property: the mips were replaced with V002 data above
        OnChanged();
    }

    /// <summary>
    /// Whether <see cref="ImportRgba"/> accepts an image of this size: both sides 1 to 65,535, no more than
    /// <see cref="MaxDecodePixels"/> pixels, and every mip side a multiple of 4.
    /// </summary>
    /// <remarks>No legacy source (s4pi has no LRLE code). This is the size rule of <see cref="ImportRgba"/>.</remarks>
    public static bool CanEncode(int width, int height) =>
        width >= 1 && width <= ushort.MaxValue && height >= 1 && height <= ushort.MaxValue
        && (long)width * height <= MaxDecodePixels
        && FirstUnencodableMip(width, height, EncodedMipCount(width, height)) < 0;

    // The mip chain ImportRgba writes: max(1, log2(min(width, height)) - 1) levels, so the smallest side ends at 4.
    private static int EncodedMipCount(int width, int height) => Math.Max(1, int.Log2(Math.Min(width, height)) - 1);

    // The first mip level with a side that is not a multiple of 4 (the decoder has no confirmed layout for it), or -1.
    private static int FirstUnencodableMip(int width, int height, int mipCount)
    {
        for (int level = 0; level < mipCount; level++)
        {
            if (((width >> level) & 3) != 0 || ((height >> level) & 3) != 0)
                return level;
        }
        return -1;
    }

    /// <summary>The most colours a V002 palette holds (its uint16 run index); further colours are stored raw.</summary>
    public const int MaxPaletteColours = 65536;

    // Distinct colours counted in a dictionary before counting switches to sorting. Below it (game textures have at
    // most a few tens of thousands of colours) the dictionary is the faster of the two; above it, it is the larger by
    // far (about 16 bytes per colour, twice that while it grows), and noise can have one colour per pixel.
    private const int DictionaryCountLimit = 1 << 20;

    // The palette: the colours referenced in the streams (one reference per literal pixel, one per run), ordered by
    // reference count descending, then by value ascending, at most MaxPaletteColours of them.
    private static uint[] RankPalette(uint[][] streams)
    {
        // Count in a dictionary while the colours are few, and count the references for the sort below if not.
        var counts = new Dictionary<uint, int>();
        long references = 0;
        foreach (var stream in streams)
        {
            for (int i = 0; i < stream.Length;)
            {
                int end = SegmentEnd(stream, i, out bool run);
                references += run ? 1 : end - i;
                if (counts is not null)
                {
                    if (run)
                    {
                        CollectionsMarshal.GetValueRefOrAddDefault(counts, stream[i], out _)++;
                    }
                    else
                    {
                        // Checked per pixel: in noise one literal can be a whole mip.
                        for (int k = i; k < end && counts.Count <= DictionaryCountLimit; k++)
                            CollectionsMarshal.GetValueRefOrAddDefault(counts, stream[k], out _)++;
                    }
                    if (counts.Count > DictionaryCountLimit)
                        counts = null;
                }
                i = end;
            }
        }

        if (counts is not null)
        {
            // Count descending, then colour ascending, as one ulong sort key (a count is at most 2^27, the pixels of
            // all mips).
            var ranked = new ulong[counts.Count];
            int r = 0;
            foreach (var (colour, count) in counts)
                ranked[r++] = ((ulong)(uint.MaxValue - (uint)count) << 32) | colour;
            Array.Sort(ranked);
            var palette = new uint[Math.Min(ranked.Length, MaxPaletteColours)];
            for (int k = 0; k < palette.Length; k++)
                palette[k] = (uint)ranked[k];
            return palette;
        }

        // Many colours: sort one entry per reference, so equal colours are adjacent and each group's length is its
        // count. This holds 4 bytes per reference instead of a dictionary entry and a sort key per colour.
        var sorted = new uint[references];
        int n = 0;
        foreach (var stream in streams)
        {
            for (int i = 0; i < stream.Length;)
            {
                int end = SegmentEnd(stream, i, out bool run);
                if (run)
                {
                    sorted[n++] = stream[i];
                }
                else
                {
                    stream.AsSpan(i, end - i).CopyTo(sorted.AsSpan(n));
                    n += end - i;
                }
                i = end;
            }
        }
        Array.Sort(sorted);

        // The palette is every colour counted more than a threshold T, plus the lowest-valued colours counted exactly
        // T: T is the count at which the colours counted at least T first reach MaxPaletteColours (or the lowest
        // count, when there are fewer colours). The groups come in ascending colour order, so the first ones counted
        // T are the ones the order keeps.
        var colours = new Dictionary<int, int>();   // count -> number of colours with it (at most ~2^14 counts)
        for (int i = 0; i < sorted.Length;)
        {
            int end = GroupEnd(sorted, i);
            CollectionsMarshal.GetValueRefOrAddDefault(colours, end - i, out _)++;
            i = end;
        }
        var byCount = colours.Keys.ToArray();
        Array.Sort(byCount, (a, b) => b.CompareTo(a));
        int threshold = byCount[^1], above = 0;
        for (int c = 0; c < byCount.Length; c++)
        {
            int count = byCount[c];
            if (c == byCount.Length - 1 || above + colours[count] >= MaxPaletteColours)
            {
                threshold = count;
                break;
            }
            above += colours[count];
        }
        int atThreshold = Math.Min(colours[threshold], MaxPaletteColours - above);

        var keys = new ulong[above + atThreshold];
        int kept = 0;
        for (int i = 0; i < sorted.Length;)
        {
            int end = GroupEnd(sorted, i);
            int count = end - i;
            if (count > threshold || (count == threshold && atThreshold-- > 0))
                keys[kept++] = ((ulong)(uint.MaxValue - (uint)count) << 32) | sorted[i];
            i = end;
        }
        Array.Sort(keys);
        var result = new uint[keys.Length];
        for (int k = 0; k < keys.Length; k++)
            result[k] = (uint)keys[k];
        return result;
    }

    // End (exclusive) of the group of equal values that starts at i in a sorted array.
    private static int GroupEnd(uint[] sorted, int i)
    {
        int end = i + 1;
        while (end < sorted.Length && sorted[end] == sorted[i])
            end++;
        return end;
    }

    // End (exclusive) of the command that starts at i: a run of 2 or more equal pixels, or a literal that stops where
    // the next run starts (see the ImportRgba remarks).
    private static int SegmentEnd(uint[] s, int i, out bool run)
    {
        int n = s.Length;
        if (i + 1 < n && s[i] == s[i + 1])
        {
            int j = i + 2;
            while (j < n && s[j] == s[i])
                j++;
            run = true;
            return j;
        }

        int e = i + 1;
        while (e < n && !(e + 1 < n && s[e] == s[e + 1]))
            e++;
        run = false;
        return e;
    }

    private static byte[] EncodeV002(uint[] stream, Dictionary<uint, int> index)
    {
        var w = new ByteWriter(Math.Max(16, stream.Length / 2));
        for (int i = 0; i < stream.Length;)
        {
            int end = SegmentEnd(stream, i, out bool run);
            uint count = (uint)(end - i);   // at most MaxDecodePixels (2^26), so count << 3 fits in 32 bits
            if (run)
            {
                uint colour = stream[i];
                if (!index.TryGetValue(colour, out int k))
                {
                    w.Varint((count << 3) | 6);
                    w.UInt32(colour);
                }
                else if (k < 256)
                {
                    w.Varint((count << 3) | 2);
                    w.Byte((byte)k);
                }
                else
                {
                    w.Varint((count << 3) | 4);
                    w.UInt16((ushort)k);
                }
            }
            else
            {
                bool raw = false;
                for (int p = i; p < end && !raw; p++)
                    raw = !index.ContainsKey(stream[p]);

                if (raw)
                {
                    w.Varint((count << 2) | 3);
                    for (int p = i; p < end; p++)
                        w.UInt32(stream[p]);
                }
                else
                {
                    w.Varint((count << 2) | 1);
                    for (int p = i; p < end; p++)
                        w.Varint((uint)index[stream[p]]);
                }
            }
            i = end;
        }
        return w.ToArray();
    }

    // Growable output buffer for one mip.
    private sealed class ByteWriter(int capacity)
    {
        private byte[] _buffer = new byte[capacity];
        private int _length;

        public void Byte(byte b)
        {
            Ensure(1);
            _buffer[_length++] = b;
        }

        public void UInt16(ushort v)
        {
            Ensure(2);
            BinaryPrimitives.WriteUInt16LittleEndian(_buffer.AsSpan(_length), v);
            _length += 2;
        }

        public void UInt32(uint v)
        {
            Ensure(4);
            BinaryPrimitives.WriteUInt32LittleEndian(_buffer.AsSpan(_length), v);
            _length += 4;
        }

        // LEB128, the inverse of ReadVarint.
        public void Varint(uint v)
        {
            Ensure(5);
            while (v >= 0x80)
            {
                _buffer[_length++] = (byte)(v | 0x80);
                v >>= 7;
            }
            _buffer[_length++] = (byte)v;
        }

        public byte[] ToArray() => _buffer.AsSpan(0, _length).ToArray();

        private void Ensure(int extra)
        {
            if (_length + extra > _buffer.Length)
                Array.Resize(ref _buffer, (int)Math.Min(Array.MaxLength, Math.Max(_length + extra, (long)_buffer.Length * 2)));
        }
    }

    // Raster-order R G B A to stream order (the inverse of Unswizzle), each pixel as the uint32 of its stored
    // B G R A bytes (0xAARRGGBB), except that a pixel with alpha 0 becomes 0. Width and height are multiples of 4 (ImportRgba checks).
    private static uint[] Swizzle(ReadOnlySpan<byte> rgba, int width, int height)
    {
        var stream = new uint[width * height];
        int s = 0;
        for (int by = 0; by < height; by += 4)
        {
            for (int bx = 0; bx < width; bx += 4)
            {
                for (int y = by; y < by + 4; y++)
                {
                    for (int x = bx; x < bx + 4; x++, s++)
                    {
                        int d = (y * width + x) * 4;
                        // A pixel with alpha 0 is stored as 00 00 00 00 (see the ImportRgba remarks).
                        stream[s] = rgba[d + 3] == 0
                            ? 0
                            : (uint)(rgba[d + 3] << 24 | rgba[d] << 16 | rgba[d + 1] << 8 | rgba[d + 2]);
                    }
                }
            }
        }
        return stream;
    }

    // 2 x 2 box filter of raster RGBA with even sides: alpha is the rounded mean, colour the alpha-weighted rounded
    // mean. A result pixel with alpha 0 is 00 00 00 00 (see the ImportRgba remarks). Alpha 0 comes from alphas whose sum
    // is below 2, so the sum is not 0 for a pixel that keeps its colour. See the ImportRgba remarks for why this filter.
    private static byte[] Downsample(ReadOnlySpan<byte> src, int width, int height)
    {
        int nw = width / 2, nh = height / 2;
        var dst = new byte[nw * nh * 4];
        for (int y = 0; y < nh; y++)
        {
            int r0 = 2 * y * width * 4, r1 = r0 + width * 4;
            for (int x = 0; x < nw; x++)
            {
                int p0 = r0 + 8 * x, p1 = p0 + 4, p2 = r1 + 8 * x, p3 = p2 + 4;
                int a0 = src[p0 + 3], a1 = src[p1 + 3], a2 = src[p2 + 3], a3 = src[p3 + 3];
                int sa = a0 + a1 + a2 + a3;
                int alpha = (sa + 2) / 4;
                if (alpha == 0)
                    continue;   // the pixel stays 00 00 00 00
                int t = (y * nw + x) * 4;
                for (int c = 0; c < 3; c++)
                    dst[t + c] = (byte)((src[p0 + c] * a0 + src[p1 + c] * a1 + src[p2 + c] * a2 + src[p3 + c] * a3 + sa / 2) / sa);
                dst[t + 3] = (byte)alpha;
            }
        }
        return dst;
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
