using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Generic MTX catalog resource (CMTX; Sims4Studio "GenericMTXResource"): a version and the common catalog block,
/// with no type-specific fields.
/// Resource Type: 0xAC03A936
/// </summary>
/// <remarks>
/// <para>Source: legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 187 (tags the type
/// <c>CMTX</c>). Legacy s4pi has no wrapper for it. The class is modelled on the simple catalog pattern of
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 115-145 (uint32 version, then
/// the common block) and the common block of
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CatalogCommon.cs lines 342-441.</para>
/// <para>The type name follows Sims4Studio. The layout was verified against game data: every resource is resource
/// version 1 and ends exactly at the end of the common block, with common block versions 9 and 11 both occurring.</para>
/// <code>
/// uint32 version (1), CatalogCommon
/// </code>
/// <para>Other resource versions have no verified layout and are refused, on read and on write. Data that does not
/// end with the common block is refused as well, so that nothing is dropped when the resource is written back.</para>
/// </remarks>
public sealed class GenericMtxResource : SimpleCatalogResource
{
    /// <summary>
    /// Resource type ID for CMTX resources.
    /// </summary>
    public const uint TypeId = 0xAC03A936;

    /// <summary>The only resource version found in game data.</summary>
    public const uint SupportedVersion = 0x01;

    /// <inheritdoc/>
    protected override uint? MaxSupportedVersion => SupportedVersion;

    /// <inheritdoc/>
    protected override uint? MinSupportedVersion => SupportedVersion;

    /// <summary>
    /// Creates a new CMTX resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public GenericMtxResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    /// <remarks>No legacy parser exists; layout verified against game data (see the class remarks).</remarks>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        // There are no type-specific fields: the resource ends with the common block.
        if (offset != data.Length)
            throw new ResourceFormatException(
                $"{nameof(GenericMtxResource)} has {data.Length - offset} unexpected bytes after the common block.");
    }

    /// <inheritdoc/>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // No type-specific fields.
    }

    /// <inheritdoc/>
    protected override int GetTypeSpecificSerializedSize() => 0;

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        // The base default (SimpleCatalogResource.DefaultVersion) is above the only version this type has.
        Version = SupportedVersion;
    }
}
