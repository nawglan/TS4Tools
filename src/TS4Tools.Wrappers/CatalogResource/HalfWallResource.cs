using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Half wall catalog resource (CWST, ".wallstyle").
/// Resource Type: 0x9151E6BC
///
/// Source: legacy s4pi has no wrapper for this type; its only legacy mention is the CWST tag in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 167. The class is modelled on the legacy
/// simple catalog pattern (version + CatalogCommon + fields),
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 115-145, with the common block of
/// CatalogCommon.cs lines 342-389. Field names follow Sims4Studio; the layout is derived from byte analysis and
/// verified against the installed game, where every resource of this type has resource version 0x01 and walks to
/// its exact end. Newer versions are refused.
/// </summary>
public sealed class HalfWallResource : SimpleCatalogResource
{
    /// <summary>
    /// Resource type ID for half wall (CWST) resources.
    /// </summary>
    public const uint TypeId = 0x9151E6BC;

    /// <summary>
    /// The resource version this wrapper reads and writes (0x01, the only version in the installed game).
    /// </summary>
    public const uint SupportedVersion = 0x01;

    // Unknown1 (4) + Height (4) + 2 TGI references.
    private const int FixedSize = 4 + 4 + (2 * TgiReference.SerializedSize);

    /// <inheritdoc/>
    protected override uint? MaxSupportedVersion => SupportedVersion;

    /// <inheritdoc/>
    protected override uint? MinSupportedVersion => SupportedVersion;

    #region Properties

    /// <summary>
    /// Unknown float (S4S "F1"); meaning unknown, 0 in the game data examined. Kept so it is written back unchanged.
    /// </summary>
    public float Unknown1 { get; set; }

    /// <summary>
    /// Wall height.
    /// </summary>
    public float Height { get; set; }

    /// <summary>
    /// Reference to the wall pattern (S4S "WallPattern"; type 0xD5F0F921 in game data).
    /// </summary>
    public TgiReference WallPatternRef { get; set; }

    /// <summary>
    /// Reference to the pool trim (S4S "PoolTrim"; type 0xA5DFFCF3 in game data).
    /// </summary>
    public TgiReference PoolTrimRef { get; set; }

    #endregion

    /// <summary>
    /// Creates a new half wall resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public HalfWallResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: no legacy parser; field order verified against game data (pattern: CFTRResource.cs lines 115-126).
    /// </remarks>
    /// <exception cref="ResourceFormatException">The data ends inside the fields, or bytes follow the last field.</exception>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        if (FixedSize > data.Length - offset)
            throw new ResourceFormatException($"{nameof(HalfWallResource)} is truncated: {FixedSize} bytes needed at offset {offset}, {Math.Max(0, data.Length - offset)} available.");

        // Unknown1 (float)
        Unknown1 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
        offset += 4;

        // Height (float)
        Height = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
        offset += 4;

        // WallPatternRef (ITG order, 16 bytes)
        WallPatternRef = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;

        // PoolTrimRef (ITG order, 16 bytes)
        PoolTrimRef = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;

        // Legacy wrappers never hold unparsed data; bytes after the last field mean an unknown layout.
        if (offset != data.Length)
            throw new ResourceFormatException($"{nameof(HalfWallResource)} has {data.Length - offset} bytes after the last field.");
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: no legacy writer; mirrors <see cref="ParseTypeSpecific"/> (pattern: CFTRResource.cs lines 128-145).
    /// </remarks>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // Unknown1
        BinaryPrimitives.WriteSingleLittleEndian(buffer[offset..], Unknown1);
        offset += 4;

        // Height
        BinaryPrimitives.WriteSingleLittleEndian(buffer[offset..], Height);
        offset += 4;

        // WallPatternRef
        WallPatternRef.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;

        // PoolTrimRef
        PoolTrimRef.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;
    }

    /// <inheritdoc/>
    protected override int GetTypeSpecificSerializedSize() => FixedSize;

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        // The base default (SimpleCatalogResource.DefaultVersion) is above this type's only version.
        Version = SupportedVersion;
        Unknown1 = 0;
        Height = 0;
        WallPatternRef = TgiReference.Empty;
        PoolTrimRef = TgiReference.Empty;
    }
}
