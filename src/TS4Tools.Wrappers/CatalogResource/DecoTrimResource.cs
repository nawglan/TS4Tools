using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Decorative trim catalog resource (S4S "DecoTrimResource").
/// Resource Type: 0x13CF0ED2
///
/// Source: legacy s4pi has no wrapper for this type id. The wrapper is modelled on
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFLTResource.cs lines 115-145 (version, CatalogCommon,
/// TrimRef, MaterialVariant, ModlRef, SwatchGrouping, Colors - the prefix this type shares with floor trim) and on
/// CatalogCommon.cs for the common block. The fields after the colour list have no legacy code: their names follow
/// Sims4Studio and the layout is verified against game data (every resource of this type walks to its exact end).
/// Only resource version 0x07 occurs in the game; other versions are refused.
/// </summary>
public sealed class DecoTrimResource : SimpleCatalogResource
{
    /// <summary>
    /// Resource type ID for decorative trim resources.
    /// </summary>
    public const uint TypeId = 0x13CF0ED2;

    /// <summary>
    /// The only resource version this wrapper parses and writes (0x07, the only version in the game).
    /// </summary>
    public const uint SupportedVersion = 0x07;

    // TrimRef (16) + MaterialVariant (4) + ModlRef (16) + SwatchGrouping (8)
    private const int FixedPrefixSize = (TgiReference.SerializedSize * 2) + 4 + 8;

    // Unknown1 (4) + Unknown2 (4) + Unknown3 (4) + Unknown4 (1)
    private const int TailSize = 4 + 4 + 4 + 1;

    /// <inheritdoc/>
    /// <remarks>
    /// A newer version would be written with this layout and lose whatever it appends, so it is refused.
    /// </remarks>
    protected override uint? MaxSupportedVersion => SupportedVersion;

    /// <inheritdoc/>
    /// <remarks>Older versions do not occur in the game, so their layout is unverified.</remarks>
    protected override uint? MinSupportedVersion => SupportedVersion;

    #region Properties

    /// <summary>
    /// Reference to the trim resource (TRIM type 0x76BCF80C in game data).
    /// </summary>
    public TgiReference TrimRef { get; set; }

    /// <summary>
    /// Material variant hash.
    /// </summary>
    public uint MaterialVariant { get; set; }

    /// <summary>
    /// Reference to the model resource (MODL type 0x01661233 in game data).
    /// </summary>
    public TgiReference ModlRef { get; set; }

    /// <summary>
    /// Swatch grouping instance ID for color variants (S4S "PrototypeId").
    /// </summary>
    public ulong SwatchGrouping { get; set; }

    /// <summary>
    /// Color list (ARGB values).
    /// </summary>
    public ColorList Colors { get; set; } = new();

    /// <summary>
    /// Unknown uint32 (S4S "U1"); meaning unknown.
    /// </summary>
    public uint Unknown1 { get; set; }

    /// <summary>
    /// Unknown float32 (S4S "F1"); meaning unknown.
    /// </summary>
    public float Unknown2 { get; set; }

    /// <summary>
    /// Unknown uint32 (S4S "U2"); meaning unknown.
    /// </summary>
    public uint Unknown3 { get; set; }

    /// <summary>
    /// Unknown byte (S4S "B1"); meaning unknown.
    /// </summary>
    public byte Unknown4 { get; set; }

    #endregion

    /// <summary>
    /// Creates a new decorative trim resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public DecoTrimResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CFLTResource.cs lines 115-126 for the fields up to the colour list; the rest has no legacy code
    /// (names from Sims4Studio, layout verified against game data).
    /// </remarks>
    /// <exception cref="UnsupportedResourceVersionException">The resource version is not 0x07.</exception>
    /// <exception cref="ResourceFormatException">The data ends before the last field or continues after it.</exception>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        // The layout is fixed apart from the colour count, so the exact length is known before any field is read.
        int remaining = data.Length - offset;
        if (remaining < FixedPrefixSize + 1)
            throw new ResourceFormatException($"{nameof(DecoTrimResource)} truncated: {remaining} bytes follow the common block, at least {FixedPrefixSize + 1 + TailSize} are needed.");

        int colorCount = data[offset + FixedPrefixSize];
        int expected = FixedPrefixSize + 1 + (colorCount * 4) + TailSize;
        if (remaining < expected)
            throw new ResourceFormatException($"{nameof(DecoTrimResource)} truncated: {colorCount} colors need {expected} bytes after the common block, {remaining} remain.");

        // Writing the resource back would drop any extra bytes, so they are refused rather than ignored.
        if (remaining > expected)
            throw new ResourceFormatException($"{nameof(DecoTrimResource)} has {remaining - expected} byte(s) after its last field; the layout is not the verified one.");

        // TRIMRef (ITG order, 16 bytes)
        TrimRef = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;

        // MaterialVariant (uint)
        MaterialVariant = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // MODLRef (ITG order, 16 bytes)
        ModlRef = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;

        // SwatchGrouping (ulong)
        SwatchGrouping = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
        offset += 8;

        // Colors (byte count + uint values)
        Colors = ColorList.Parse(data[offset..], out int colorBytes);
        offset += colorBytes;

        // Unknown1 (uint)
        Unknown1 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Unknown2 (float)
        Unknown2 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
        offset += 4;

        // Unknown3 (uint)
        Unknown3 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Unknown4 (byte)
        Unknown4 = data[offset++];
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CFLTResource.cs lines 128-145 for the fields up to the colour list; the rest has no legacy code.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The resource version is not 0x07.</exception>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // TRIMRef
        TrimRef.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;

        // MaterialVariant
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], MaterialVariant);
        offset += 4;

        // MODLRef
        ModlRef.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;

        // SwatchGrouping
        BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], SwatchGrouping);
        offset += 8;

        // Colors
        offset += Colors.WriteTo(buffer[offset..]);

        // Unknown1
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown1);
        offset += 4;

        // Unknown2
        BinaryPrimitives.WriteSingleLittleEndian(buffer[offset..], Unknown2);
        offset += 4;

        // Unknown3
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown3);
        offset += 4;

        // Unknown4
        buffer[offset++] = Unknown4;
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The colour list has more entries than its one-byte count can store.</exception>
    protected override int GetTypeSpecificSerializedSize()
    {
        if (Colors.Count > byte.MaxValue)
            throw new InvalidOperationException($"{nameof(DecoTrimResource)} has {Colors.Count} colors; the format stores at most {byte.MaxValue}.");

        return FixedPrefixSize + Colors.GetSerializedSize() + TailSize;
    }

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        TrimRef = TgiReference.Empty;
        MaterialVariant = 0;
        ModlRef = TgiReference.Empty;
        SwatchGrouping = 0;
        Colors = new ColorList();
        Unknown1 = 0;
        Unknown2 = 0f;
        Unknown3 = 0;
        Unknown4 = 0;
    }
}
