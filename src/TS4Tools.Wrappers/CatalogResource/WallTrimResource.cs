using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Wall trim catalog resource (S4S "WallTrimResource").
/// Resource Type: 0xFE33068E
///
/// Source: legacy s4pi has no wrapper for this type id. The wrapper is modelled on
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFLTResource.cs lines 115-145 (version, CatalogCommon,
/// TrimRef, MaterialVariant, ModlRef, SwatchGrouping, Colors - the prefix this type shares with floor trim) and on
/// CatalogCommon.cs for the common block. The fields after the colour list have no legacy code: their names follow
/// Sims4Studio and the layout is verified against game data (every resource of this type walks to its exact end).
/// Only resource version 0x07 occurs in the game; other versions are refused.
/// </summary>
public sealed class WallTrimResource : SimpleCatalogResource
{
    /// <summary>
    /// Resource type ID for wall trim resources.
    /// </summary>
    public const uint TypeId = 0xFE33068E;

    /// <summary>
    /// The only resource version this wrapper parses and writes (0x07, the only version in the game).
    /// </summary>
    public const uint SupportedVersion = 0x07;

    // TrimRef (16) + MaterialVariant (4) + ModlRef (16) + SwatchGrouping (8)
    private const int FixedPrefixSize = (TgiReference.SerializedSize * 2) + 4 + 8;

    // Unknown1 (4) + aural materials version and 3 hashes (16) + ObjectCatalogRef (16) + FenceRef (16)
    private const int TailSize = 4 + 16 + (TgiReference.SerializedSize * 2);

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
    /// Unknown field (S4S "U1"); meaning unknown.
    /// </summary>
    public uint Unknown1 { get; set; }

    /// <summary>
    /// Aural materials version.
    /// </summary>
    public uint AuralMaterialsVersion { get; set; } = 0x1;

    /// <summary>
    /// Aural material hash 1.
    /// </summary>
    public uint AuralMaterials1 { get; set; } = CatalogCommon.FnvOffsetBasis;

    /// <summary>
    /// Aural material hash 2.
    /// </summary>
    public uint AuralMaterials2 { get; set; } = CatalogCommon.FnvOffsetBasis;

    /// <summary>
    /// Aural material hash 3.
    /// </summary>
    public uint AuralMaterials3 { get; set; } = CatalogCommon.FnvOffsetBasis;

    /// <summary>
    /// Reference to an object catalog resource (S4S "ObjectCatalogKey1").
    /// </summary>
    public TgiReference ObjectCatalogRef { get; set; }

    /// <summary>
    /// Reference to a fence resource (S4S "FenceKey").
    /// </summary>
    public TgiReference FenceRef { get; set; }

    #endregion

    /// <summary>
    /// Creates a new wall trim resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public WallTrimResource(ResourceKey key, ReadOnlyMemory<byte> data)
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
            throw new ResourceFormatException($"{nameof(WallTrimResource)} truncated: {remaining} bytes follow the common block, at least {FixedPrefixSize + 1 + TailSize} are needed.");

        int colorCount = data[offset + FixedPrefixSize];
        int expected = FixedPrefixSize + 1 + (colorCount * 4) + TailSize;
        if (remaining < expected)
            throw new ResourceFormatException($"{nameof(WallTrimResource)} truncated: {colorCount} colors need {expected} bytes after the common block, {remaining} remain.");

        // Writing the resource back would drop any extra bytes, so they are refused rather than ignored.
        if (remaining > expected)
            throw new ResourceFormatException($"{nameof(WallTrimResource)} has {remaining - expected} byte(s) after its last field; the layout is not the verified one.");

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

        // Aural materials (version + 3 hashes)
        AuralMaterialsVersion = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        AuralMaterials1 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        AuralMaterials2 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        AuralMaterials3 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // ObjectCatalogRef (ITG order, 16 bytes)
        ObjectCatalogRef = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;

        // FenceRef (ITG order, 16 bytes)
        FenceRef = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;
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

        // Aural materials
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], AuralMaterialsVersion);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], AuralMaterials1);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], AuralMaterials2);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], AuralMaterials3);
        offset += 4;

        // ObjectCatalogRef
        ObjectCatalogRef.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;

        // FenceRef
        FenceRef.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The colour list has more entries than its one-byte count can store.</exception>
    protected override int GetTypeSpecificSerializedSize()
    {
        if (Colors.Count > byte.MaxValue)
            throw new InvalidOperationException($"{nameof(WallTrimResource)} has {Colors.Count} colors; the format stores at most {byte.MaxValue}.");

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
        AuralMaterialsVersion = 0x1;
        AuralMaterials1 = CatalogCommon.FnvOffsetBasis;
        AuralMaterials2 = CatalogCommon.FnvOffsetBasis;
        AuralMaterials3 = CatalogCommon.FnvOffsetBasis;
        ObjectCatalogRef = TgiReference.Empty;
        FenceRef = TgiReference.Empty;
    }
}
