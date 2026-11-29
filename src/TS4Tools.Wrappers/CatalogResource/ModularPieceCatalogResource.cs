using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Modular piece catalog resource (CPMP).
/// Resource Type: 0xA0451CBD
///
/// Source: legacy s4pi has no wrapper for this type; its only legacy mention is the CPMP tag in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 181. The class is modelled on the legacy
/// simple catalog pattern (version + CatalogCommon + fields),
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 115-145, with the common block of
/// CatalogCommon.cs lines 342-389 (the game stores this type with common block versions 9 and 11) and the aural
/// materials block of AbstractCatalogResource.cs lines 497-500. Field names follow Sims4Studio; its "PreviewTexture"
/// is derived from the common block's thumbnail hash and is not a stored field. The layout is derived from byte
/// analysis and verified against the installed game, where every resource of this type has resource version 0x04
/// and walks to its exact end. Newer versions are refused.
/// </summary>
public sealed class ModularPieceCatalogResource : SimpleCatalogResource
{
    /// <summary>
    /// Resource type ID for modular piece (CPMP) resources.
    /// </summary>
    public const uint TypeId = 0xA0451CBD;

    /// <summary>
    /// The resource version this wrapper reads and writes (0x04, the only version in the installed game).
    /// </summary>
    public const uint SupportedVersion = 0x04;

    // Aural materials (4 x 4) + 2 TGI references.
    private const int FixedSize = 16 + (2 * TgiReference.SerializedSize);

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

    #endregion

    /// <summary>
    /// Creates a new modular piece catalog resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public ModularPieceCatalogResource(ResourceKey key, ReadOnlyMemory<byte> data)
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
        if (FixedSize > data.Length - offset)
            throw new ResourceFormatException($"{nameof(ModularPieceCatalogResource)} is truncated: {FixedSize} bytes needed at offset {offset}, {Math.Max(0, data.Length - offset)} available.");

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

        // Legacy wrappers never hold unparsed data; bytes after the last field mean an unknown layout.
        if (offset != data.Length)
            throw new ResourceFormatException($"{nameof(ModularPieceCatalogResource)} has {data.Length - offset} bytes after the last field.");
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
    }

    /// <inheritdoc/>
    protected override int GetTypeSpecificSerializedSize() => FixedSize;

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
    }
}
