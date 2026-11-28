using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Roof style catalog resource (0x91EDBD3E).
/// Extends ObjectCatalogResource with roof-specific TGI references.
///
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/RoofStyleResource.cs lines 37-109
/// (version 0x04, catalog version 0x09). Version 0x05 uses catalog version 0x0B (pack flags, 9 reserved bytes and
/// uint32 tags; legacy CatalogCommon.cs lines 342-389, via <see cref="UsesVersionedCatalogHeader"/>) and appends
/// <see cref="Unknown3"/>; derived from S4S RoofResource field names (U1, PatternKey, TrimKey1, TrimKey2, RoofToolKey,
/// U2, U3) plus byte analysis verified against the installed game (all 48 version 0x05 resources walk to their exact
/// end; the 36 that also exist at version 0x04 match it byte for byte up to <see cref="Unknown3"/>). Newer versions
/// are refused.
/// </summary>
public sealed class RoofStyleResource : ObjectCatalogResource
{
    /// <summary>
    /// Type ID for roof style resources.
    /// </summary>
    public const uint TypeId = 0x91EDBD3E;

    /// <summary>
    /// First version with <see cref="Unknown3"/>.
    /// </summary>
    private const uint Unknown3Version = 0x05;

    /// <summary>
    /// Highest resource version this wrapper parses (0x05, verified against the installed game).
    /// </summary>
    public const uint MaxSupportedVersion = Unknown3Version;

    /// <inheritdoc/>
    /// <remarks>
    /// Catalog version 0x09 (all version 0x04 resources) reads identically with or without the hook; catalog
    /// version 0x0B (all version 0x05 resources) needs it. Verified against all 72 roof style resources in the
    /// installed game.
    /// </remarks>
    protected override bool UsesVersionedCatalogHeader => true;

    /// <inheritdoc/>
    protected override uint? HighestSupportedVersion => MaxSupportedVersion;

    #region Properties

    /// <summary>
    /// Unknown field 1.
    /// Source: RoofStyleResource.cs line 40
    /// </summary>
    public uint Unknown1 { get; set; }

    /// <summary>
    /// CRMT (Catalog Roof Material Trim?) TGI reference.
    /// Source: RoofStyleResource.cs line 41
    /// </summary>
    public TgiReference CrmtTgiReference { get; set; } = TgiReference.Empty;

    /// <summary>
    /// First CRTR (Catalog Roof Trim Rim?) TGI reference.
    /// Source: RoofStyleResource.cs line 42
    /// </summary>
    public TgiReference CrtrTgiReference1 { get; set; } = TgiReference.Empty;

    /// <summary>
    /// Second CRTR TGI reference.
    /// Source: RoofStyleResource.cs line 43
    /// </summary>
    public TgiReference CrtrTgiReference2 { get; set; } = TgiReference.Empty;

    /// <summary>
    /// Tool TGI reference.
    /// Source: RoofStyleResource.cs line 44
    /// </summary>
    public TgiReference ToolTgiReference { get; set; } = TgiReference.Empty;

    /// <summary>
    /// Unknown field 2.
    /// Source: RoofStyleResource.cs line 45
    /// </summary>
    public uint Unknown2 { get; set; }

    /// <summary>
    /// Unknown field 3 (version 0x05+), appended after <see cref="Unknown2"/>. Named after S4S <c>U3</c>; meaning
    /// unknown (values 0, 5, 6 and 8 observed).
    /// </summary>
    /// <remarks>
    /// Source: no legacy equivalent. Derived from S4S field names plus byte analysis verified against the installed
    /// game (48 version 0x05 resources).
    /// </remarks>
    public uint Unknown3 { get; set; }

    #endregion

    /// <summary>
    /// Creates a new roof style resource.
    /// </summary>
    public RoofStyleResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Refuse unverified versions before the header is read. Legacy (RoofStyleResource.cs lines 51-61) has no
        // version branches; 0x05 is verified against the installed game.
        if (data.Length >= 4)
        {
            uint version = BinaryPrimitives.ReadUInt32LittleEndian(data);
            if (version > MaxSupportedVersion)
                throw new UnsupportedResourceVersionException(nameof(RoofStyleResource), version, MaxSupportedVersion);
        }

        base.Parse(data);
    }

    /// <inheritdoc/>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        // Source: RoofStyleResource.cs lines 55-60
        Unknown1 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        CrmtTgiReference = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;

        CrtrTgiReference1 = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;

        CrtrTgiReference2 = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;

        ToolTgiReference = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;

        Unknown2 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Unknown3 (version 0x05+). No legacy equivalent; verified against the installed game (48 resources).
        Unknown3 = 0;
        if (Version >= Unknown3Version)
        {
            Unknown3 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;
        }
    }

    /// <inheritdoc/>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // Source: RoofStyleResource.cs lines 67-76
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown1);
        offset += 4;

        CrmtTgiReference.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;

        CrtrTgiReference1.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;

        CrtrTgiReference2.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;

        ToolTgiReference.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown2);
        offset += 4;

        if (Version >= Unknown3Version)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown3);
            offset += 4;
        }
    }

    /// <inheritdoc/>
    protected override int GetTypeSpecificSerializedSize()
    {
        // unknown1 (4) + 4 TGI refs (4 * 16) + unknown2 (4) = 72 bytes, + unknown3 (4) for version 0x05+
        return 4 + (TgiReference.SerializedSize * 4) + 4 + (Version >= Unknown3Version ? 4 : 0);
    }

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        Unknown1 = 0;
        CrmtTgiReference = TgiReference.Empty;
        CrtrTgiReference1 = TgiReference.Empty;
        CrtrTgiReference2 = TgiReference.Empty;
        ToolTgiReference = TgiReference.Empty;
        Unknown2 = 0;
        Unknown3 = 0;
    }
}
