using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Platform trim catalog resource (S4S "PlatformResource").
/// Resource Type: 0x99C07284
///
/// Source: legacy s4pi has no wrapper for this type id. The layout is that of floor trim field for field, so the
/// wrapper follows legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFLTResource.cs lines 115-145
/// (version, CatalogCommon, TrimRef, MaterialVariant, ModlRef, SwatchGrouping, Colors, Unk02) and CatalogCommon.cs
/// for the common block. Field names follow Sims4Studio; the layout is verified against game data (every resource of
/// this type is version 0x07 and walks to its exact end).
///
/// Unlike <see cref="CfltResource"/>, which keeps legacy's tolerance of any version and of trailing bytes, this type
/// has no legacy reader: other versions are refused, and data must be exactly the verified layout.
/// </summary>
public sealed class PlatformTrimResource : SimpleCatalogResource
{
    /// <summary>
    /// Resource type ID for platform trim resources.
    /// </summary>
    public const uint TypeId = 0x99C07284;

    /// <summary>
    /// The only resource version this wrapper parses and writes (0x07, the only version in the game).
    /// </summary>
    public const uint SupportedVersion = 0x07;

    // TrimRef (16) + MaterialVariant (4) + ModlRef (16) + SwatchGrouping (8)
    private const int FixedPrefixSize = (TgiReference.SerializedSize * 2) + 4 + 8;

    // Unknown1 (4)
    private const int TailSize = 4;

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
    /// Unknown uint32 (S4S "U1", CFLT "Unk02"); meaning unknown.
    /// </summary>
    public uint Unknown1 { get; set; }

    #endregion

    /// <summary>
    /// Creates a new platform trim resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public PlatformTrimResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CFLTResource.cs lines 115-126 (the field order); the exact-length check has no legacy equivalent.
    /// </remarks>
    /// <exception cref="ResourceFormatException">The data ends before the last field or continues after it.</exception>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        // The layout is fixed apart from the colour count, so the exact length is known before any field is read.
        RequireColorListLayout(data, offset, FixedPrefixSize, TailSize);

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
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CFLTResource.cs lines 128-145.
    /// </remarks>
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
    }

    /// <inheritdoc/>
    /// <remarks><see cref="ColorList.GetSerializedSize"/> refuses more colours than its one-byte count can store.</remarks>
    protected override int GetTypeSpecificSerializedSize()
    {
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
    }
}
