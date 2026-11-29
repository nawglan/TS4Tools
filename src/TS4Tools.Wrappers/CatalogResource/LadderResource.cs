using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Ladder catalog resource.
/// Resource Type: 0xCC09004D
///
/// Source: legacy s4pi has no wrapper (and no Extensions.txt tag) for this type. The class is modelled on the
/// legacy simple catalog pattern (version + CatalogCommon + fields),
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 115-145, with the common block of
/// CatalogCommon.cs lines 342-389, the colour list of CatalogCommon.cs lines 709-768 and the aural materials block of
/// AbstractCatalogResource.cs lines 497-500. Field names follow Sims4Studio; the layout is derived from byte
/// analysis and verified against the installed game, where every resource of this type has resource version 0x02
/// and walks to its exact end. Newer versions are refused.
/// </summary>
public sealed class LadderResource : SimpleCatalogResource
{
    /// <summary>
    /// Resource type ID for ladder resources.
    /// </summary>
    public const uint TypeId = 0xCC09004D;

    /// <summary>
    /// The resource version this wrapper reads and writes (0x02, the only version in the installed game).
    /// </summary>
    public const uint SupportedVersion = 0x02;

    // Aural materials (4 x 4) + 5 TGI references + MaterialVariant (4) + SwatchGrouping (8), before the colour list.
    private const int FixedSize = 16 + (5 * TgiReference.SerializedSize) + 4 + 8;

    /// <inheritdoc/>
    protected override uint? MaxSupportedVersion => SupportedVersion;

    /// <inheritdoc/>
    protected override uint? MinSupportedVersion => SupportedVersion;

    #region Properties

    /// <summary>
    /// Aural materials version (1 in game data).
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
    /// First model reference (MODL type).
    /// </summary>
    public TgiReference Model1Ref { get; set; }

    /// <summary>
    /// Second model reference (MODL type).
    /// </summary>
    public TgiReference Model2Ref { get; set; }

    /// <summary>
    /// Third model reference (MODL type).
    /// </summary>
    public TgiReference Model3Ref { get; set; }

    /// <summary>
    /// Fourth model reference (MODL type).
    /// </summary>
    public TgiReference Model4Ref { get; set; }

    /// <summary>
    /// Reference to the catalog object (S4S "ObjectKey"; COBJ type).
    /// </summary>
    public TgiReference ObjectRef { get; set; }

    /// <summary>
    /// Material variant hash.
    /// </summary>
    public uint MaterialVariant { get; set; }

    /// <summary>
    /// Swatch grouping instance ID for color variants.
    /// </summary>
    public ulong SwatchGrouping { get; set; }

    /// <summary>
    /// Color list (ARGB values).
    /// </summary>
    public ColorList Colors { get; set; } = new();

    #endregion

    /// <summary>
    /// Creates a new ladder resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public LadderResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: no legacy parser; field order verified against game data (pattern: CFTRResource.cs lines 115-126,
    /// aural materials as in AbstractCatalogResource.cs lines 497-500).
    /// </remarks>
    /// <exception cref="ResourceFormatException">The data ends inside the fields, or bytes follow the last field.</exception>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        // Fixed fields + colour count (byte)
        RequireBytes(data, offset, FixedSize + 1);

        // Aural materials
        AuralMaterialsVersion = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        AuralMaterials1 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        AuralMaterials2 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        AuralMaterials3 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Model references (ITG order, 16 bytes each)
        Model1Ref = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;
        Model2Ref = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;
        Model3Ref = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;
        Model4Ref = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;

        // ObjectRef (ITG order, 16 bytes)
        ObjectRef = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;

        // MaterialVariant (uint)
        MaterialVariant = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // SwatchGrouping (ulong)
        SwatchGrouping = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
        offset += 8;

        // Colors (byte count + uint values): validate the count before reading the values.
        int colorCount = data[offset];
        RequireBytes(data, offset, 1 + (colorCount * 4));
        Colors = ColorList.Parse(data[offset..], out int colorBytes);
        offset += colorBytes;

        // Legacy wrappers never hold unparsed data; bytes after the last field mean an unknown layout.
        if (offset != data.Length)
            throw new ResourceFormatException($"{nameof(LadderResource)} has {data.Length - offset} bytes after the last field.");
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: no legacy writer; mirrors <see cref="ParseTypeSpecific"/> (pattern: CFTRResource.cs lines 128-145).
    /// </remarks>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // Aural materials
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], AuralMaterialsVersion);
        offset += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], AuralMaterials1);
        offset += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], AuralMaterials2);
        offset += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], AuralMaterials3);
        offset += 4;

        // Model references
        Model1Ref.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;
        Model2Ref.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;
        Model3Ref.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;
        Model4Ref.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;

        // ObjectRef
        ObjectRef.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;

        // MaterialVariant
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], MaterialVariant);
        offset += 4;

        // SwatchGrouping
        BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], SwatchGrouping);
        offset += 8;

        // Colors
        offset += Colors.WriteTo(buffer[offset..]);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The colour list has more entries than its one-byte count can store.</exception>
    protected override int GetTypeSpecificSerializedSize()
    {
        if (Colors.Count > byte.MaxValue)
            throw new InvalidOperationException($"Colors has {Colors.Count} entries; the format stores at most {byte.MaxValue}.");

        return FixedSize + Colors.GetSerializedSize();
    }

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        // The base default (SimpleCatalogResource.DefaultVersion) is above this type's only version.
        Version = SupportedVersion;
        AuralMaterialsVersion = 0x1;
        AuralMaterials1 = CatalogCommon.FnvOffsetBasis;
        AuralMaterials2 = CatalogCommon.FnvOffsetBasis;
        AuralMaterials3 = CatalogCommon.FnvOffsetBasis;
        Model1Ref = TgiReference.Empty;
        Model2Ref = TgiReference.Empty;
        Model3Ref = TgiReference.Empty;
        Model4Ref = TgiReference.Empty;
        ObjectRef = TgiReference.Empty;
        MaterialVariant = 0;
        SwatchGrouping = 0;
        Colors = new ColorList();
    }

    private static void RequireBytes(ReadOnlySpan<byte> data, int offset, int count)
    {
        if (count > data.Length - offset)
            throw new ResourceFormatException($"{nameof(LadderResource)} is truncated: {count} bytes needed at offset {offset}, {Math.Max(0, data.Length - offset)} available.");
    }
}
