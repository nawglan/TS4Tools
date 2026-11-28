using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Catalog Fence resource (0x0418FE2A).
/// Contains fence data with MODL references, GP7 references, slot, colors, and unknown lists.
///
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFENResource.cs lines 28-291 (version 0x0A).
/// Versions 0x0B (adds <see cref="Unk05"/>) and 0x0C (also adds <see cref="Seasons1"/>..<see cref="Seasons3"/>) are
/// derived from S4S field names plus byte analysis verified against the installed game (268 and 4,580 resources).
/// </summary>
public sealed class CfenResource : SimpleCatalogResource
{
    /// <summary>
    /// Type ID for CFEN resources.
    /// </summary>
    public const uint TypeId = 0x0418FE2A;

    #region Properties

    /// <summary>
    /// MODL entry list 1.
    /// Source: CFENResource.cs line 37
    /// </summary>
    public SpnFenModlEntryList ModlEntryList01 { get; set; } = new();

    /// <summary>
    /// MODL entry list 2.
    /// Source: CFENResource.cs line 38
    /// </summary>
    public SpnFenModlEntryList ModlEntryList02 { get; set; } = new();

    /// <summary>
    /// MODL entry list 3.
    /// Source: CFENResource.cs line 39
    /// </summary>
    public SpnFenModlEntryList ModlEntryList03 { get; set; } = new();

    /// <summary>
    /// MODL entry list 4.
    /// Source: CFENResource.cs line 40
    /// </summary>
    public SpnFenModlEntryList ModlEntryList04 { get; set; } = new();

    /// <summary>
    /// GP7 reference list (7 fixed TGI references).
    /// Source: CFENResource.cs line 41
    /// </summary>
    public Gp7References ReferenceList { get; set; } = new();

    /// <summary>
    /// Unknown byte field 1.
    /// Source: CFENResource.cs line 42
    /// </summary>
    public byte Unk01 { get; set; }

    /// <summary>
    /// Unknown uint field 2.
    /// Source: CFENResource.cs line 43
    /// </summary>
    public uint Unk02 { get; set; }

    /// <summary>
    /// Material variant hash.
    /// Source: CFENResource.cs line 44
    /// </summary>
    public uint MaterialVariant { get; set; }

    /// <summary>
    /// Swatch grouping identifier.
    /// Source: CFENResource.cs line 45
    /// </summary>
    public ulong SwatchGrouping { get; set; }

    /// <summary>
    /// Slot TGI reference.
    /// Source: CFENResource.cs line 46
    /// </summary>
    public TgiReference Slot { get; set; } = TgiReference.Empty;

    /// <summary>
    /// Unknown list 1 (ushort count + uint values).
    /// Source: CFENResource.cs line 47
    /// </summary>
    public UInt16CountedUInt32List UnkList01 { get; set; } = new();

    /// <summary>
    /// Unknown list 2 (ushort count + uint values).
    /// Source: CFENResource.cs line 48
    /// </summary>
    public UInt16CountedUInt32List UnkList02 { get; set; } = new();

    /// <summary>
    /// Unknown list 3 (ushort count + uint values).
    /// Source: CFENResource.cs line 49
    /// </summary>
    public UInt16CountedUInt32List UnkList03 { get; set; } = new();

    /// <summary>
    /// Color list.
    /// Source: CFENResource.cs line 50
    /// </summary>
    public ColorList Colors { get; set; } = new();

    /// <summary>
    /// Unknown uint field 4.
    /// Source: CFENResource.cs line 51
    /// </summary>
    public uint Unk04 { get; set; }

    /// <summary>
    /// S4S <c>Seasons1</c> (float), written after <see cref="ModlEntryList04"/> (version 0x0C+).
    /// </summary>
    /// <remarks>
    /// Source: no legacy equivalent. Derived from S4S field names plus byte analysis verified against the installed
    /// game (4,580 version 0x0C resources; values such as 1.0, 0.98, 1.05 observed).
    /// </remarks>
    public float Seasons1 { get; set; }

    /// <summary>
    /// S4S <c>Seasons2</c> (float), after <see cref="Seasons1"/> (version 0x0C+; values such as 0.04, 0.1 observed).
    /// </summary>
    public float Seasons2 { get; set; }

    /// <summary>
    /// S4S <c>Seasons3</c> (byte), after <see cref="Seasons2"/> (version 0x0C+; values 0 and 1 observed).
    /// </summary>
    public byte Seasons3 { get; set; }

    /// <summary>
    /// Unknown byte at the end of the resource, after <see cref="Unk04"/> (version 0x0B+). S4S calls it <c>B2</c>;
    /// meaning unknown (always 0 in the installed game).
    /// </summary>
    /// <remarks>
    /// Source: no legacy equivalent. Derived from S4S field names plus byte analysis verified against the installed
    /// game (268 version 0x0B and 4,580 version 0x0C resources).
    /// </remarks>
    public byte Unk05 { get; set; }

    #endregion

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CFENResource.cs line 35 (version = 0x0A). 0x0B and 0x0C are derived from S4S field names plus byte
    /// analysis verified against the installed game; newer versions are refused.
    /// </remarks>
    protected override uint? MaxSupportedVersion => 0x0C;

    /// <summary>
    /// Creates a new CFEN resource.
    /// </summary>
    public CfenResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        // Source: CFENResource.cs lines 176-190
        ModlEntryList01 = SpnFenModlEntryList.Parse(data[offset..], out int bytes1);
        offset += bytes1;

        ModlEntryList02 = SpnFenModlEntryList.Parse(data[offset..], out int bytes2);
        offset += bytes2;

        ModlEntryList03 = SpnFenModlEntryList.Parse(data[offset..], out int bytes3);
        offset += bytes3;

        ModlEntryList04 = SpnFenModlEntryList.Parse(data[offset..], out int bytes4);
        offset += bytes4;

        // Version 0x0C+: seasons block (no legacy equivalent; verified against 4,580 game resources)
        Seasons1 = 0;
        Seasons2 = 0;
        Seasons3 = 0;
        if (Version >= 0x0C)
        {
            Seasons1 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
            offset += 4;

            Seasons2 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
            offset += 4;

            Seasons3 = data[offset++];
        }

        ReferenceList = Gp7References.Parse(data[offset..]);
        offset += Gp7References.SerializedSize;

        Unk01 = data[offset++];

        Unk02 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        MaterialVariant = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        SwatchGrouping = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
        offset += 8;

        Slot = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;

        UnkList01 = UInt16CountedUInt32List.Parse(data[offset..], out int listBytes1);
        offset += listBytes1;

        UnkList02 = UInt16CountedUInt32List.Parse(data[offset..], out int listBytes2);
        offset += listBytes2;

        UnkList03 = UInt16CountedUInt32List.Parse(data[offset..], out int listBytes3);
        offset += listBytes3;

        Colors = ColorList.Parse(data[offset..], out int colorBytes);
        offset += colorBytes;

        Unk04 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Version 0x0B+: trailing byte (no legacy equivalent; verified against 4,848 game resources)
        Unk05 = Version >= 0x0B ? data[offset++] : (byte)0;
    }

    /// <inheritdoc/>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // Source: CFENResource.cs lines 200-224
        offset += ModlEntryList01.WriteTo(buffer[offset..]);
        offset += ModlEntryList02.WriteTo(buffer[offset..]);
        offset += ModlEntryList03.WriteTo(buffer[offset..]);
        offset += ModlEntryList04.WriteTo(buffer[offset..]);

        if (Version >= 0x0C)
        {
            BinaryPrimitives.WriteSingleLittleEndian(buffer[offset..], Seasons1);
            offset += 4;

            BinaryPrimitives.WriteSingleLittleEndian(buffer[offset..], Seasons2);
            offset += 4;

            buffer[offset++] = Seasons3;
        }

        ReferenceList.WriteTo(buffer[offset..]);
        offset += Gp7References.SerializedSize;

        buffer[offset++] = Unk01;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unk02);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], MaterialVariant);
        offset += 4;

        BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], SwatchGrouping);
        offset += 8;

        Slot.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;

        offset += UnkList01.WriteTo(buffer[offset..]);
        offset += UnkList02.WriteTo(buffer[offset..]);
        offset += UnkList03.WriteTo(buffer[offset..]);

        offset += Colors.WriteTo(buffer[offset..]);

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unk04);
        offset += 4;

        if (Version >= 0x0B)
            buffer[offset++] = Unk05;
    }

    /// <inheritdoc/>
    protected override int GetTypeSpecificSerializedSize()
    {
        int size = 0;

        size += ModlEntryList01.GetSerializedSize();
        size += ModlEntryList02.GetSerializedSize();
        size += ModlEntryList03.GetSerializedSize();
        size += ModlEntryList04.GetSerializedSize();

        size += Gp7References.SerializedSize; // 7 * 16 = 112

        size += 1; // Unk01
        size += 4; // Unk02
        size += 4; // MaterialVariant
        size += 8; // SwatchGrouping
        size += TgiReference.SerializedSize; // Slot (16)

        size += UnkList01.GetSerializedSize();
        size += UnkList02.GetSerializedSize();
        size += UnkList03.GetSerializedSize();

        size += Colors.GetSerializedSize();

        size += 4; // Unk04

        if (Version >= 0x0C)
            size += 9; // Seasons1 (4) + Seasons2 (4) + Seasons3 (1)

        if (Version >= 0x0B)
            size += 1; // Unk05

        return size;
    }

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        // Source: CFENResource.cs line 35 (legacy default version for a new resource)
        Version = 0x0A;
        ModlEntryList01 = new SpnFenModlEntryList();
        ModlEntryList02 = new SpnFenModlEntryList();
        ModlEntryList03 = new SpnFenModlEntryList();
        ModlEntryList04 = new SpnFenModlEntryList();
        ReferenceList = new Gp7References();
        Unk01 = 0;
        Unk02 = 0;
        MaterialVariant = 0;
        SwatchGrouping = 0;
        Slot = TgiReference.Empty;
        UnkList01 = new UInt16CountedUInt32List();
        UnkList02 = new UInt16CountedUInt32List();
        UnkList03 = new UInt16CountedUInt32List();
        Colors = new ColorList();
        Unk04 = 0;
        Seasons1 = 0;
        Seasons2 = 0;
        Seasons3 = 0;
        Unk05 = 0;
    }
}
