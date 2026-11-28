using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Resource type 0xA8F7B517 catalog resource.
/// Extends ObjectCatalogResource with 3 COBJ TGI references.
///
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/A8F7B517CatalogResource.cs lines 37-93.
/// S4S calls this type WindowSetResource and the three references WindowKey1-3. Version 0x01 with catalog version
/// 0x0B uses the catalog version 10+/11+ header fields (pack flags, 9 reserved bytes, uint32 tags; legacy
/// CatalogCommon.cs lines 342-389, via <see cref="UsesVersionedCatalogHeader"/>); verified with byte analysis against
/// the installed game (all 20 resources, 8 at catalog version 0x09 and 12 at 0x0B, walk to their exact end). Resource
/// versions other than 0x01 do not occur in the game and are refused.
/// </summary>
public sealed class A8f7b517CatalogResource : ObjectCatalogResource
{
    /// <summary>
    /// Type ID for A8F7B517 catalog resources.
    /// </summary>
    public const uint TypeId = 0xA8F7B517;

    /// <summary>
    /// Highest resource version this wrapper parses (0x01, the only version in the installed game).
    /// </summary>
    public const uint MaxSupportedVersion = 0x01;

    /// <inheritdoc/>
    /// <remarks>
    /// Catalog version 0x09 reads identically with or without the hook; catalog version 0x0B needs it. Verified
    /// against all 20 resources in the installed game.
    /// </remarks>
    protected override bool UsesVersionedCatalogHeader => true;

    /// <inheritdoc/>
    protected override uint? HighestSupportedVersion => MaxSupportedVersion;

    #region Properties

    /// <summary>
    /// First COBJ TGI reference (ITG order).
    /// Source: A8F7B517CatalogResource.cs line 40
    /// </summary>
    public TgiReference CobjTgiReference1 { get; set; } = TgiReference.Empty;

    /// <summary>
    /// Second COBJ TGI reference (ITG order).
    /// Source: A8F7B517CatalogResource.cs line 41
    /// </summary>
    public TgiReference CobjTgiReference2 { get; set; } = TgiReference.Empty;

    /// <summary>
    /// Third COBJ TGI reference (ITG order).
    /// Source: A8F7B517CatalogResource.cs line 42
    /// </summary>
    public TgiReference CobjTgiReference3 { get; set; } = TgiReference.Empty;

    #endregion

    /// <summary>
    /// Creates a new A8F7B517 catalog resource.
    /// </summary>
    public A8f7b517CatalogResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Refuse unverified versions before the header is read. Legacy (A8F7B517CatalogResource.cs lines 48-55) has
        // no version branches; only 0x01 occurs in (and is verified against) the installed game.
        if (data.Length >= 4)
        {
            uint version = BinaryPrimitives.ReadUInt32LittleEndian(data);
            if (version > MaxSupportedVersion)
                throw new UnsupportedResourceVersionException(nameof(A8f7b517CatalogResource), version, MaxSupportedVersion);
        }

        base.Parse(data);
    }

    /// <inheritdoc/>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        // Source: A8F7B517CatalogResource.cs lines 52-54
        CobjTgiReference1 = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;

        CobjTgiReference2 = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;

        CobjTgiReference3 = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;
    }

    /// <inheritdoc/>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // Source: A8F7B517CatalogResource.cs lines 61-66
        CobjTgiReference1.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;

        CobjTgiReference2.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;

        CobjTgiReference3.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;
    }

    /// <inheritdoc/>
    protected override int GetTypeSpecificSerializedSize()
    {
        // 3 TGI references = 3 * 16 bytes = 48 bytes
        return TgiReference.SerializedSize * 3;
    }

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        CobjTgiReference1 = TgiReference.Empty;
        CobjTgiReference2 = TgiReference.Empty;
        CobjTgiReference3 = TgiReference.Empty;
    }
}
