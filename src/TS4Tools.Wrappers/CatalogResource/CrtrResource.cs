using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Catalog Roof Trim (CRTR) resource.
/// Used for decorative trim on roofs.
/// Resource Type: 0xB0311D0F
/// Source: CRTRResource.cs lines 27-171 (version 0x05).
/// Version 0x06 stores a single flags byte before <see cref="TrimRef"/> in place of the two version 0x05 bytes;
/// derived from S4S field names (B1/B2, where S4S reports B2 = 0 for version 0x06) plus byte analysis verified
/// against the installed game (all 932 version 0x06 resources walk to their exact end). In the 50 instances that
/// exist at both versions, the 0x06 byte has the 0x05 <see cref="Unk01"/> in bit 0 and <see cref="Unk02"/> in bit 1
/// (1,1 gives 3 or 7; 0,1 gives 2; 1,0 gives 1), plus a new bit 2. Newer versions are refused.
/// </summary>
public sealed class CrtrResource : SimpleCatalogResource
{
    /// <summary>
    /// Resource type ID for CRTR resources.
    /// </summary>
    public const uint TypeId = 0xB0311D0F;

    /// <summary>
    /// Default version for CRTR resources (legacy CRTRResource.cs line 33).
    /// </summary>
    public new const uint DefaultVersion = 0x05;

    /// <summary>
    /// First version with a single flags byte instead of <see cref="Unk01"/> and <see cref="Unk02"/>.
    /// </summary>
    private const uint SingleByteVersion = 0x06;

    /// <inheritdoc/>
    /// <remarks>
    /// Legacy knows only version 0x05 (CRTRResource.cs line 33). 0x06 is verified against the installed game.
    /// </remarks>
    protected override uint? MaxSupportedVersion => SingleByteVersion;

    #region Properties

    /// <summary>
    /// Unknown field 1 (S4S <c>B1</c>). For version 0x06+ this is the single flags byte (see the class remarks).
    /// </summary>
    public byte Unk01 { get; set; }

    /// <summary>
    /// Unknown field 2 (S4S <c>B2</c>). Only stored for versions before 0x06; version 0x06+ folds it into the
    /// <see cref="Unk01"/> flags byte, and this value is ignored on write.
    /// </summary>
    public byte Unk02 { get; set; }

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

    #endregion

    /// <summary>
    /// Creates a new CRTR resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public CrtrResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CRTRResource.cs lines 122-134
    /// </remarks>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        // Unk01 (byte)
        Unk01 = data[offset++];

        // Unk02 (byte, versions before 0x06). Version 0x06 has a single byte before TRIMRef: verified against the
        // installed game (932 version 0x06 resources).
        Unk02 = 0;
        if (Version < SingleByteVersion)
            Unk02 = data[offset++];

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
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CRTRResource.cs lines 136-154
    /// </remarks>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // Version 0x06+ stores one flags byte (Unk01); a value left in Unk02 would be lost silently.
        if (Version >= SingleByteVersion && Unk02 != 0)
            throw new InvalidOperationException(
                $"{GetType().Name} version 0x{Version:X} does not store Unk02 (it is bit 1 of the Unk01 flags byte from 0x06); fold it into Unk01 and clear it.");

        // Unk01
        buffer[offset++] = Unk01;

        // Unk02 (versions before 0x06)
        if (Version < SingleByteVersion)
            buffer[offset++] = Unk02;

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
    }

    /// <inheritdoc/>
    protected override int GetTypeSpecificSerializedSize()
    {
        int size = 0;

        // Unk01 (1) + Unk02 (1) + TRIMRef (16) + MaterialVariant (4) + MODLRef (16) + SwatchGrouping (8)
        size += 1; // Unk01
        if (Version < SingleByteVersion)
            size += 1; // Unk02
        size += TgiReference.SerializedSize; // TRIMRef
        size += 4; // MaterialVariant
        size += TgiReference.SerializedSize; // MODLRef
        size += 8; // SwatchGrouping

        // Colors (byte count + values)
        size += Colors.GetSerializedSize();

        return size;
    }

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        Version = DefaultVersion;
        Unk01 = 0;
        Unk02 = 0;
        TrimRef = TgiReference.Empty;
        MaterialVariant = 0;
        ModlRef = TgiReference.Empty;
        SwatchGrouping = 0;
        Colors = new ColorList();
    }
}
