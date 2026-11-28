using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Catalog Stair (CSTR) resource.
/// Used for staircase definitions.
/// Resource Type: 0x9A20CD1C
/// Source: CSTRResource.cs lines 27-365 (version 0x0A).
/// Versions 0x0B (adds <see cref="RailingKey"/>, <see cref="Unk06"/>) and 0x0D (also adds <see cref="Unk07"/>,
/// <see cref="AdditionalModels"/>) are derived from S4S field names plus byte analysis verified against the installed
/// game (1,170 and 108 resources). Version 0x0C does not occur in the game and is refused.
/// </summary>
public sealed class CstrResource : SimpleCatalogResource
{
    /// <summary>
    /// Resource type ID for CSTR resources.
    /// </summary>
    public const uint TypeId = 0x9A20CD1C;

    /// <summary>
    /// Default version for CSTR resources.
    /// </summary>
    public new const uint DefaultVersion = 0x0A;

    #region Properties

    /// <summary>
    /// Hash indicator flag.
    /// </summary>
    public uint HashIndicator { get; set; } = 0x1;

    /// <summary>
    /// Hash value 1. Default FNV hash seed.
    /// </summary>
    public uint Hash01 { get; set; } = 0x811C9DC5;

    /// <summary>
    /// Hash value 2. Default FNV hash seed.
    /// </summary>
    public uint Hash02 { get; set; } = 0x811C9DC5;

    /// <summary>
    /// Hash value 3. Default FNV hash seed.
    /// </summary>
    public uint Hash03 { get; set; } = 0x811C9DC5;

    /// <summary>
    /// The 6 TGI references for stair resources.
    /// </summary>
    public CstrReferences ReferenceList { get; set; } = new();

    /// <summary>
    /// Unknown field 1 (byte).
    /// </summary>
    public byte Unk01 { get; set; }

    /// <summary>
    /// Unknown field 2 (byte).
    /// </summary>
    public byte Unk02 { get; set; }

    /// <summary>
    /// Unknown field 3 (byte).
    /// </summary>
    public byte Unk03 { get; set; }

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

    /// <summary>
    /// Unknown field 5 (byte).
    /// </summary>
    public byte Unk05 { get; set; }

    /// <summary>
    /// Railing key (ITG order) after <see cref="Unk05"/> (version 0x0B+). Named after S4S <c>RailingKey</c>.
    /// </summary>
    /// <remarks>
    /// Source: no legacy equivalent. Derived from S4S field names plus byte analysis verified against the installed
    /// game (1,278 version 0x0B/0x0D resources; non-empty keys have type 0x1C1CF1F7).
    /// </remarks>
    public TgiReference RailingKey { get; set; } = TgiReference.Empty;

    /// <summary>
    /// Unknown byte after <see cref="RailingKey"/> (version 0x0B+). S4S calls it <c>B5</c>; meaning unknown
    /// (values 0, 1, 2 observed).
    /// </summary>
    public byte Unk06 { get; set; }

    /// <summary>
    /// Unknown byte after <see cref="Unk06"/> (version 0x0D+). S4S calls it <c>B6</c>; meaning unknown
    /// (values 1 and 3 observed).
    /// </summary>
    /// <remarks>
    /// Source: no legacy equivalent. Derived from S4S field names plus byte analysis verified against the installed
    /// game (108 version 0x0D resources).
    /// </remarks>
    public byte Unk07 { get; set; }

    /// <summary>
    /// Additional model references (byte count + ITG TGIs) at the end of the resource (version 0x0D+).
    /// Named after S4S <c>AdditionalModels</c>.
    /// </summary>
    public TgiReferenceList AdditionalModels { get; set; } = new();

    #endregion

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CSTRResource.cs line 34 (version = 0x0A). 0x0B and 0x0D are derived from S4S field names plus byte
    /// analysis verified against the installed game; 0x0C (no game sample) and newer versions are refused.
    /// </remarks>
    protected override uint? MaxSupportedVersion => 0x0D;

    /// <summary>
    /// Version between 0x0A and 0x0D whose layout could not be verified (no resource in the installed game).
    /// </summary>
    private const uint UnverifiedVersion = 0x0C;

    /// <summary>
    /// Creates a new CSTR resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public CstrResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CSTRResource.cs lines 158-175
    /// </remarks>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        if (Version == UnverifiedVersion)
            throw new UnsupportedResourceVersionException(GetType().Name, Version, 0x0D,
                $"{GetType().Name} version 0x{Version:X} has no verified layout (0x0A, 0x0B and 0x0D are supported)");

        // HashIndicator (uint)
        HashIndicator = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Hash01 (uint)
        Hash01 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Hash02 (uint)
        Hash02 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Hash03 (uint)
        Hash03 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // CSTR_references (6 TGIs)
        ReferenceList = CstrReferences.Parse(data[offset..]);
        offset += CstrReferences.SerializedSize;

        // Unk01 (byte)
        Unk01 = data[offset++];

        // Unk02 (byte)
        Unk02 = data[offset++];

        // Unk03 (byte)
        Unk03 = data[offset++];

        // MaterialVariant (uint)
        MaterialVariant = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // SwatchGrouping (ulong)
        SwatchGrouping = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
        offset += 8;

        // Colors (byte count + uint values)
        Colors = ColorList.Parse(data[offset..], out int colorBytes);
        offset += colorBytes;

        // Unk05 (byte)
        Unk05 = data[offset++];

        // Version 0x0B+ / 0x0D+ tail (no legacy equivalent; derived from S4S field names plus byte analysis
        // verified against 1,170 version 0x0B and 108 version 0x0D game resources)
        RailingKey = TgiReference.Empty;
        Unk06 = 0;
        Unk07 = 0;
        AdditionalModels = new TgiReferenceList();
        if (Version >= 0x0B)
        {
            RailingKey = TgiReference.Parse(data[offset..]);
            offset += TgiReference.SerializedSize;

            Unk06 = data[offset++];
        }

        if (Version >= 0x0D)
        {
            Unk07 = data[offset++];

            int count = data[offset];
            if (1 + (count * TgiReference.SerializedSize) > data.Length - offset)
                throw new ResourceFormatException($"CSTR additional model count {count} exceeds the remaining {data.Length - offset - 1} bytes.");

            AdditionalModels = TgiReferenceList.Parse(data[offset..], out int modelBytes);
            offset += modelBytes;
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CSTRResource.cs lines 177-199
    /// </remarks>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // Same gate as ParseTypeSpecific: the unverified version would be written with a neighbouring layout.
        if (Version == UnverifiedVersion)
            throw new InvalidOperationException($"{GetType().Name} version 0x{Version:X} has no verified layout and cannot be written.");

        // HashIndicator
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], HashIndicator);
        offset += 4;

        // Hash01
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Hash01);
        offset += 4;

        // Hash02
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Hash02);
        offset += 4;

        // Hash03
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Hash03);
        offset += 4;

        // ReferenceList
        ReferenceList.WriteTo(buffer[offset..]);
        offset += CstrReferences.SerializedSize;

        // Unk01
        buffer[offset++] = Unk01;

        // Unk02
        buffer[offset++] = Unk02;

        // Unk03
        buffer[offset++] = Unk03;

        // MaterialVariant
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], MaterialVariant);
        offset += 4;

        // SwatchGrouping
        BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], SwatchGrouping);
        offset += 8;

        // Colors
        offset += Colors.WriteTo(buffer[offset..]);

        // Unk05
        buffer[offset++] = Unk05;

        if (Version >= 0x0B)
        {
            RailingKey.WriteTo(buffer[offset..]);
            offset += TgiReference.SerializedSize;

            buffer[offset++] = Unk06;
        }

        if (Version >= 0x0D)
        {
            buffer[offset++] = Unk07;
            offset += AdditionalModels.WriteTo(buffer[offset..]);
        }
    }

    /// <inheritdoc/>
    protected override int GetTypeSpecificSerializedSize()
    {
        int size = 0;

        // HashIndicator (4) + Hash01-03 (12) = 16
        size += 16;

        // ReferenceList (6 * 16 = 96)
        size += CstrReferences.SerializedSize;

        // Unk01-03 (3)
        size += 3;

        // MaterialVariant (4) + SwatchGrouping (8) = 12
        size += 12;

        // Colors (1 + 4*count)
        size += Colors.GetSerializedSize();

        // Unk05 (1)
        size += 1;

        // RailingKey (16) + Unk06 (1), version 0x0B+
        if (Version >= 0x0B)
            size += TgiReference.SerializedSize + 1;

        // Unk07 (1) + AdditionalModels (1 + 16*count), version 0x0D+
        if (Version >= 0x0D)
        {
            if (AdditionalModels.Count > byte.MaxValue)
                throw new InvalidOperationException($"AdditionalModels has {AdditionalModels.Count} entries; the format stores at most {byte.MaxValue}.");
            size += 1 + AdditionalModels.GetSerializedSize();
        }

        return size;
    }

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        // Source: CSTRResource.cs line 34 (legacy default version for a new resource)
        Version = DefaultVersion;
        HashIndicator = 0x1;
        Hash01 = 0x811C9DC5;
        Hash02 = 0x811C9DC5;
        Hash03 = 0x811C9DC5;
        ReferenceList = new CstrReferences();
        Unk01 = 0;
        Unk02 = 0;
        Unk03 = 0;
        MaterialVariant = 0;
        SwatchGrouping = 0;
        Colors = new ColorList();
        Unk05 = 0;
        RailingKey = TgiReference.Empty;
        Unk06 = 0;
        Unk07 = 0;
        AdditionalModels = new TgiReferenceList();
    }
}
