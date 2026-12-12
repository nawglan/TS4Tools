using TS4Tools.Resources;

namespace TS4Tools.Wrappers.MediaResource;

/// <summary>The container a <see cref="CursorResource"/> holds.</summary>
public enum CursorFormat
{
    /// <summary>Windows icon file (ICONDIR type 1).</summary>
    Icon = 1,

    /// <summary>Windows cursor file (ICONDIR type 2).</summary>
    Cursor = 2,

    /// <summary>Windows animated cursor (RIFF <c>ACON</c>).</summary>
    Animated = 3,
}

/// <summary>
/// One ICONDIR entry of a <see cref="CursorResource"/>.
/// </summary>
/// <param name="Width">Image width in pixels (the stored 0 means 256).</param>
/// <param name="Height">Image height in pixels (the stored 0 means 256).</param>
/// <param name="ColorCount">Palette size, 0 when there is no palette.</param>
/// <param name="HotspotX">For cursors the hotspot X; for icons the colour planes.</param>
/// <param name="HotspotY">For cursors the hotspot Y; for icons the bits per pixel.</param>
/// <param name="ImageSize">Size of the image data in bytes.</param>
/// <param name="ImageOffset">Offset of the image data from the start of the resource.</param>
public readonly record struct CursorImage(
    int Width, int Height, byte ColorCount, ushort HotspotX, ushort HotspotY, uint ImageSize, uint ImageOffset);

/// <summary>
/// Cursor file stored whole in a package (<c>_CUR</c>).
/// Type ID: 0x26978421
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 76 (0x26978421 _CUR .cur).</para>
/// <para>The layout was verified against game data (ClientDeltaBuild0 and ClientFullBuild0, 68 resources): 65 are
/// Windows cursor files (ICONDIR type 2, one 32x32 image), 2 are icon files (type 1, one image) and 1 is an animated
/// cursor (RIFF <c>ACON</c>, <c>anih</c> + <c>LIST fram</c>). In all 67 ICONDIR files the single image entry ends
/// exactly at the end of the data.</para>
/// <code>
/// ICONDIR:  uint16 reserved (0), uint16 type (1 icon, 2 cursor), uint16 count,
///           (uint8 width, uint8 height, uint8 colorCount, uint8 reserved,
///            uint16 hotspotX/planes, uint16 hotspotY/bitCount, uint32 size, uint32 offset)[count]
/// ACON:     'RIFF', uint32 size, 'ACON', (char[4] tag, uint32 size, data, pad to even)[]
/// </code>
/// <para>The wrapper validates the structure and keeps the original bytes, which are written back unchanged. A
/// resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class CursorResource : TypedResource
{
    /// <summary>Type ID for cursor resources.</summary>
    public const uint TypeId = 0x26978421;

    private const int DirHeaderSize = 6;
    private const int DirEntrySize = 16;
    private const int RiffHeaderSize = 12;
    private const int ChunkHeaderSize = 8;

    private byte[] _raw = [];
    private CursorImage[] _images = [];
    private MediaBlock[] _chunks = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>The container format; meaningful only when <see cref="IsEmpty"/> is false.</summary>
    public CursorFormat Format { get; private set; } = CursorFormat.Cursor;

    /// <summary>The image directory of an icon or cursor file (empty for animated cursors).</summary>
    public IReadOnlyList<CursorImage> Images => _images;

    /// <summary>The RIFF chunks of an animated cursor (empty for icon and cursor files).</summary>
    public IReadOnlyList<MediaBlock> RiffChunks => _chunks;

    /// <summary>Length of the data in bytes.</summary>
    public int Length => _raw.Length;

    /// <inheritdoc/>
    public CursorResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layouts verified against game data (see class remarks); no legacy parser exists.
        if (data.Length >= 4 && data[..4].SequenceEqual("RIFF"u8))
        {
            ParseRiff(data);
            return;
        }
        ParseDirectory(data);
    }

    private void ParseDirectory(ReadOnlySpan<byte> data)
    {
        if (data.Length < DirHeaderSize)
            throw new ResourceFormatException($"Cursor data too short: {data.Length} bytes");

        ushort reserved = BinaryPrimitives.ReadUInt16LittleEndian(data);
        ushort type = BinaryPrimitives.ReadUInt16LittleEndian(data[2..]);
        if (reserved != 0 || (type != 1 && type != 2))
            throw new ResourceFormatException(
                $"Not an icon or cursor file (reserved {reserved}, type {type}, expected 0 and 1 or 2)");

        int count = CountGuard.Check(BinaryPrimitives.ReadUInt16LittleEndian(data[4..]),
            data.Length - DirHeaderSize, DirEntrySize, "cursor image");
        if (count == 0)
            throw new ResourceFormatException("Cursor file has no images");

        int directoryEnd = DirHeaderSize + count * DirEntrySize;
        var images = new CursorImage[count];
        for (int i = 0; i < count; i++)
        {
            var e = data[(DirHeaderSize + i * DirEntrySize)..];
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(e[8..]);
            uint offset = BinaryPrimitives.ReadUInt32LittleEndian(e[12..]);
            if (offset < directoryEnd || (long)offset + size > data.Length)
                throw new ResourceFormatException(
                    $"Cursor image {i} (offset {offset}, size {size}) lies outside the {data.Length}-byte data");
            images[i] = new CursorImage(
                e[0] == 0 ? 256 : e[0], e[1] == 0 ? 256 : e[1], e[2],
                BinaryPrimitives.ReadUInt16LittleEndian(e[4..]), BinaryPrimitives.ReadUInt16LittleEndian(e[6..]),
                size, offset);
        }

        _raw = data.ToArray();
        _images = images;
        _chunks = [];
        Format = (CursorFormat)type;
    }

    private void ParseRiff(ReadOnlySpan<byte> data)
    {
        if (data.Length < RiffHeaderSize)
            throw new ResourceFormatException($"RIFF cursor too short: {data.Length} bytes");
        if (!data.Slice(8, 4).SequenceEqual("ACON"u8))
            throw new ResourceFormatException("RIFF cursor form type is not 'ACON'");

        uint riffSize = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (riffSize < 4 || (long)riffSize + 8 > data.Length)
            throw new ResourceFormatException($"RIFF size {riffSize} does not fit the {data.Length}-byte data");
        int end = (int)riffSize + 8;

        // Every chunk is at least 8 bytes, so the chunk count is bounded by the data length.
        var chunks = new List<MediaBlock>();
        int pos = RiffHeaderSize;
        while (pos < end)
        {
            if (end - pos < ChunkHeaderSize)
                throw new ResourceFormatException($"RIFF chunk header at {pos} is truncated");
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 4)..]);
            if ((long)pos + ChunkHeaderSize + size > end)
                throw new ResourceFormatException($"RIFF chunk at {pos} (size {size}) runs past the end of the data");
            chunks.Add(new MediaBlock(Encoding.Latin1.GetString(data.Slice(pos, 4)), pos, (int)size));
            pos += ChunkHeaderSize + (int)size + (int)(size & 1); // chunks are padded to an even length
        }

        _raw = data.ToArray();
        _images = [];
        _chunks = [.. chunks];
        Format = CursorFormat.Animated;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
