using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Catalog resource with a single value after the common block. Claimed for two game types:
/// 0x1427C109 (Sims4Studio "TerrainToolResource") and 0x5003333C (Sims4Studio "PondResource").
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for either type, and neither id is listed in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt. The class is modelled on the simple catalog
/// pattern of legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 115-145 (uint32
/// version, then the common block, then type-specific fields) and the common block of
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CatalogCommon.cs lines 342-441.</para>
/// <para>Type and field names follow Sims4Studio. The layout was verified against game data: every resource of both
/// types is resource version 1 and ends exactly four bytes after the common block.</para>
/// <code>
/// uint32 version (1), CatalogCommon, uint32 unknown1
/// </code>
/// <para>Other resource versions have no verified layout and are refused, on read and on write. Data that does not
/// end after the last field is refused as well, so that nothing is dropped when the resource is written back.</para>
/// </remarks>
public sealed class CatalogValueResource : SimpleCatalogResource
{
    /// <summary>The only resource version found in game data.</summary>
    public const uint SupportedVersion = 0x01;

    /// <summary>
    /// Unknown value (Sims4Studio "U1"); a small number in game data.
    /// </summary>
    public uint Unknown1 { get; set; }

    /// <inheritdoc/>
    protected override uint? MaxSupportedVersion => SupportedVersion;

    /// <inheritdoc/>
    protected override uint? MinSupportedVersion => SupportedVersion;

    /// <summary>
    /// Creates a new catalog value resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public CatalogValueResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    /// <remarks>No legacy parser exists; layout verified against game data (see the class remarks).</remarks>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        if (data.Length - offset < 4)
            throw new ResourceFormatException(
                $"{nameof(CatalogValueResource)} is truncated: 4 bytes needed at offset {offset}, {Math.Max(0, data.Length - offset)} available.");

        Unknown1 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        if (offset != data.Length)
            throw new ResourceFormatException(
                $"{nameof(CatalogValueResource)} has {data.Length - offset} unexpected bytes after its last field.");
    }

    /// <inheritdoc/>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown1);
        offset += 4;
    }

    /// <inheritdoc/>
    protected override int GetTypeSpecificSerializedSize() => 4;

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        // The base default (SimpleCatalogResource.DefaultVersion) is above the only version this type has.
        Version = SupportedVersion;
        Unknown1 = 0;
    }
}
