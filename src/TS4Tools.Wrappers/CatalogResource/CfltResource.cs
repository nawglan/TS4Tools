using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Catalog Floor Trim (CFLT) resource.
/// Used for decorative trim around floor edges.
/// Resource Type: 0x84C23219
/// Source: CFLTResource.cs lines 27-162
/// </summary>
/// <remarks>
/// Also wraps platform trim (<see cref="CfltResourceFactory.PlatformTrimType"/>), which has the same layout.
/// </remarks>
public sealed class CfltResource : SimpleCatalogResource
{
    /// <summary>
    /// Resource type ID for CFLT resources.
    /// </summary>
    public const uint TypeId = 0x84C23219;

    /// <summary>
    /// The only version of platform trim (<see cref="CfltResourceFactory.PlatformTrimType"/>) whose layout is
    /// verified against game data.
    /// </summary>
    public const uint PlatformTrimVersion = 0x07;

    /// <inheritdoc/>
    /// <remarks>
    /// Legacy reads every CFLT version with one layout (CFLTResource.cs lines 115-126). Platform trim has no legacy
    /// reader, so only its verified version is accepted.
    /// </remarks>
    protected override uint? MaxSupportedVersion => IsPlatformTrim ? PlatformTrimVersion : null;

    /// <inheritdoc/>
    protected override uint? MinSupportedVersion => IsPlatformTrim ? PlatformTrimVersion : null;

    private bool IsPlatformTrim => Key.ResourceType == CfltResourceFactory.PlatformTrimType;

    #region Properties

    /// <summary>
    /// Reference to the trim resource (TRIM type).
    /// </summary>
    public TgiReference TrimRef { get; set; }

    /// <summary>
    /// Material variant hash.
    /// </summary>
    public uint MaterialVariant { get; set; }

    /// <summary>
    /// Reference to the model resource (MODL type).
    /// </summary>
    public TgiReference ModlRef { get; set; }

    /// <summary>
    /// Swatch grouping instance ID for color variants.
    /// </summary>
    public ulong SwatchGrouping { get; set; }

    /// <summary>
    /// Color list (ARGB values).
    /// </summary>
    public ColorList Colors { get; set; } = new();

    /// <summary>
    /// Unknown field.
    /// </summary>
    public uint Unk02 { get; set; }

    #endregion

    /// <summary>
    /// Creates a new CFLT resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public CfltResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CFLTResource.cs lines 115-126
    /// </remarks>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        if (IsPlatformTrim)
            CheckPlatformTrimLength(data, offset);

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

        // Unk02 (uint)
        Unk02 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
    }

    // TRIMRef (16) + MaterialVariant (4) + MODLRef (16) + SwatchGrouping (8), before the colour count byte.
    private const int FixedPrefixSize = TgiReference.SerializedSize + 4 + TgiReference.SerializedSize + 8;

    /// <summary>
    /// Platform trim has no legacy reader, so, like the other types legacy never handled, it must be exactly the
    /// verified layout: missing bytes are reported as malformed and extra bytes are refused rather than dropped when
    /// the resource is written back. Plain CFLT keeps the legacy behaviour (CFLTResource.cs lines 115-126).
    /// </summary>
    private static void CheckPlatformTrimLength(ReadOnlySpan<byte> data, int offset)
    {
        int remaining = data.Length - offset;
        if (remaining < FixedPrefixSize + 1)
            throw new ResourceFormatException($"Platform trim truncated: {remaining} bytes follow the common block, at least {FixedPrefixSize + 1 + 4} are needed.");

        int colorCount = data[offset + FixedPrefixSize];
        int expected = FixedPrefixSize + 1 + (colorCount * 4) + 4;
        if (remaining < expected)
            throw new ResourceFormatException($"Platform trim truncated: {colorCount} colors need {expected} bytes after the common block, {remaining} remain.");
        if (remaining > expected)
            throw new ResourceFormatException($"Platform trim has {remaining - expected} byte(s) after its last field; the layout is not the verified one.");
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CFLTResource.cs lines 128-145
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

        // Unk02
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unk02);
        offset += 4;
    }

    /// <inheritdoc/>
    protected override int GetTypeSpecificSerializedSize()
    {
        int size = 0;

        // TRIMRef (16) + MaterialVariant (4) + MODLRef (16) + SwatchGrouping (8) = 44
        size += TgiReference.SerializedSize; // TRIMRef
        size += 4; // MaterialVariant
        size += TgiReference.SerializedSize; // MODLRef
        size += 8; // SwatchGrouping

        // Colors (byte count + values)
        size += Colors.GetSerializedSize();

        // Unk02
        size += 4;

        return size;
    }

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        TrimRef = TgiReference.Empty;
        MaterialVariant = 0;
        ModlRef = TgiReference.Empty;
        SwatchGrouping = 0;
        Colors = new ColorList();
        Unk02 = 0;
    }
}
