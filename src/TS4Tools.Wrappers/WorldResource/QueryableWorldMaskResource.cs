using TS4Tools.Resources;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// Queryable world mask (magic <c>QWMK</c>): a width x height image mask of one-byte cells followed by four scalar values.
/// Type ID: 0x0119B36D
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it.</para>
/// <para>Naming: Sims4Studio shows this resource as an image mask (there is no Sims4Studio JSON dump of it). The class
/// name <c>QueryableWorldMaskResource</c> is inferred from the <c>QWMK</c> magic and from the Sims4Studio name of the
/// QWMM manifest (<see cref="QueryableWorldMaskManifestResource"/>); it is not a name Sims4Studio reports. The cells are
/// a width x height mask with one byte per cell. Field order and byte order were taken from game data.</para>
/// <para>Verified against game data: 922 resources (441 distinct instances), all version 1, all 128 x 128, all exactly
/// <c>16 + width * height + 16</c> = 16416 bytes. The width and height multiply out to the payload size, which is how
/// they were identified; what the cell values mean is not established, so they are kept as raw bytes.</para>
/// <code>
/// char[4] "QWMK", uint32 version (1), uint32 width, uint32 height,
/// byte[width * height] cells,
/// float unknown1, float unknown2, uint32 unknown3, uint32 unknown4
/// </code>
/// <para>The 16-byte trailer is two floats and two uint32. In the 860 cases where a <see cref="WaterMaskResource"/>
/// (type 0x47FDDFBC) of the same name exists, the trailer is bit-identical to that resource's four scalars
/// (<see cref="WaterMaskResource.Unknown1"/> .. <see cref="WaterMaskResource.Unknown4"/>), so it uses the same types:
/// Sims4Studio shows the water mask's third and fourth scalars as uint32. The names are neutral because the game data
/// does not say what they mean. Every one of the 417 WMSK instance ids also has a QWMK resource with the same
/// instance id (the QWMK population has 24 additional instances).</para>
/// <para>Other versions have no verified layout and are refused, on read and on write. Data whose length does not
/// match its dimensions is refused.</para>
/// </remarks>
public sealed class QueryableWorldMaskResource : TypedResource
{
    /// <summary>Type ID for QWMK resources.</summary>
    public const uint TypeId = 0x0119B36D;

    /// <summary>The only version found in game data.</summary>
    public const uint SupportedVersion = 1;

    /// <summary>The magic <c>QWMK</c>, read as a little-endian uint32.</summary>
    public const uint Magic = 0x4B4D5751;

    private const int HeaderSize = 16;   // magic + version + width + height
    private const int TrailerSize = 16;  // two floats + two uint32

    /// <summary>Format version (1 in all game data).</summary>
    public uint Version { get; set; } = SupportedVersion;

    /// <summary>Grid width in cells (128 in all game data).</summary>
    public uint Width { get; set; }

    /// <summary>Grid height in cells (128 in all game data).</summary>
    public uint Height { get; set; }

    /// <summary>The cell bytes, row by row; must hold <see cref="Width"/> * <see cref="Height"/> bytes to be written.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public byte[] Cells
    {
        get => _cells;
        set => _cells = value ?? throw new ArgumentNullException(nameof(value));
    }

    private byte[] _cells = [];

    /// <summary>First trailer float (equals <see cref="WaterMaskResource.Unknown1"/> of the matching WMSK).</summary>
    public float Unknown1 { get; set; }

    /// <summary>Second trailer float.</summary>
    public float Unknown2 { get; set; }

    /// <summary>Third trailer value, a uint32 (equals <see cref="WaterMaskResource.Unknown3"/> of the matching WMSK).</summary>
    public uint Unknown3 { get; set; }

    /// <summary>Fourth trailer value, a uint32 (equals <see cref="WaterMaskResource.Unknown4"/> of the matching WMSK).</summary>
    public uint Unknown4 { get; set; }

    /// <inheritdoc/>
    public QueryableWorldMaskResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize + TrailerSize)
            throw new ResourceFormatException($"QWMK data too short: {data.Length} bytes");

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (magic != Magic)
            throw new ResourceFormatException($"QWMK magic 0x{magic:X8} is not 'QWMK'");

        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (Version != SupportedVersion)
            throw new UnsupportedResourceVersionException("QWMK", Version, SupportedVersion,
                $"QWMK version 0x{Version:X} has no verified layout (only 0x{SupportedVersion:X} is supported)");

        // Width and height come from the file: the product must match the bytes between header and trailer exactly.
        Width = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
        Height = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        long cellCount = (long)Width * Height;
        long available = data.Length - HeaderSize - TrailerSize;
        if (cellCount != available)
            throw new ResourceFormatException(
                $"QWMK is {Width} x {Height} ({cellCount} cells) but holds {available} cell bytes");

        Cells = data.Slice(HeaderSize, (int)cellCount).ToArray();
        int t = HeaderSize + (int)cellCount;
        Unknown1 = BinaryPrimitives.ReadSingleLittleEndian(data[t..]);
        Unknown2 = BinaryPrimitives.ReadSingleLittleEndian(data[(t + 4)..]);
        Unknown3 = BinaryPrimitives.ReadUInt32LittleEndian(data[(t + 8)..]);
        Unknown4 = BinaryPrimitives.ReadUInt32LittleEndian(data[(t + 12)..]);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The version is unsupported or the cells do not match the dimensions.</exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (Version != SupportedVersion)
            throw new InvalidOperationException(
                $"QWMK can only be written as version 0x{SupportedVersion:X} (got 0x{Version:X})");
        if ((long)Width * Height != Cells.Length)
            throw new InvalidOperationException(
                $"QWMK is {Width} x {Height} but holds {Cells.Length} cell bytes");

        var buffer = WorldBinary.Allocate((long)HeaderSize + Cells.Length + TrailerSize, "QWMK");
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], Version);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], Width);
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], Height);
        Cells.CopyTo(span[HeaderSize..]);
        int t = HeaderSize + Cells.Length;
        BinaryPrimitives.WriteSingleLittleEndian(span[t..], Unknown1);
        BinaryPrimitives.WriteSingleLittleEndian(span[(t + 4)..], Unknown2);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(t + 8)..], Unknown3);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(t + 12)..], Unknown4);
        return buffer;
    }
}
