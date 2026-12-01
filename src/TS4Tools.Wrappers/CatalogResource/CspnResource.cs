using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Catalog Spindle (CSPN) resource.
/// Used for spindle/spandrel definitions (ceiling rails).
/// Resource Type: 0x3F0C529A
/// The game calls this type CEILING_RAILING (<c>sims4/resources.pyc</c> <c>Types</c> in <c>Data/Simulation/Gameplay/core.zip</c>).
/// Source: CSPNResource.cs lines 28-187 (version 0x07).
/// Version 0x08 (adds <see cref="Seasons1"/> and <see cref="Seasons2"/> after the fourth MODL entry list) is derived
/// from S4S field names plus byte analysis verified against the installed game (all 1,442 version 0x08 resources walk
/// to their exact end). Newer versions are refused.
/// </summary>
public sealed class CspnResource : SimpleCatalogResource
{
    /// <summary>
    /// Resource type ID for CSPN resources.
    /// </summary>
    public const uint TypeId = 0x3F0C529A;

    /// <summary>
    /// Default version for CSPN resources.
    /// </summary>
    public new const uint DefaultVersion = 0x07;

    /// <summary>
    /// First version with <see cref="Seasons1"/> and <see cref="Seasons2"/>.
    /// </summary>
    private const uint SeasonsVersion = 0x08;

    /// <inheritdoc/>
    /// <remarks>
    /// Legacy knows only version 0x07 (CSPNResource.cs line 35). 0x08 is verified against the installed game.
    /// </remarks>
    protected override uint? MaxSupportedVersion => SeasonsVersion;

    #region Properties

    /// <summary>
    /// MODL entry list 1.
    /// </summary>
    public SpnFenModlEntryList ModlEntryList01 { get; set; } = new();

    /// <summary>
    /// MODL entry list 2.
    /// </summary>
    public SpnFenModlEntryList ModlEntryList02 { get; set; } = new();

    /// <summary>
    /// MODL entry list 3.
    /// </summary>
    public SpnFenModlEntryList ModlEntryList03 { get; set; } = new();

    /// <summary>
    /// MODL entry list 4.
    /// </summary>
    public SpnFenModlEntryList ModlEntryList04 { get; set; } = new();

    /// <summary>
    /// Season data, 64-bit (version 0x08+), written right after <see cref="ModlEntryList04"/>.
    /// Named after S4S <c>Seasons1</c>; meaning unknown (every game resource holds 0x3E19999A00000000).
    /// </summary>
    /// <remarks>
    /// Source: no legacy equivalent. Derived from S4S field names plus byte analysis verified against the installed
    /// game (1,442 version 0x08 resources).
    /// </remarks>
    public ulong Seasons1 { get; set; }

    /// <summary>
    /// Season byte (version 0x08+), written after <see cref="Seasons1"/>.
    /// Named after S4S <c>Seasons2</c>; meaning unknown (every game resource holds 1).
    /// </summary>
    /// <remarks>
    /// Source: no legacy equivalent. Derived from S4S field names plus byte analysis verified against the installed
    /// game (1,442 version 0x08 resources).
    /// </remarks>
    public byte Seasons2 { get; set; }

    /// <summary>
    /// The 7 TGI references.
    /// </summary>
    public Gp7References ReferenceList { get; set; } = new();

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

    #endregion

    /// <summary>
    /// Creates a new CSPN resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public CspnResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CSPNResource.cs lines 122-135
    /// </remarks>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        // ModlEntryList01
        ModlEntryList01 = SpnFenModlEntryList.Parse(data[offset..], out int bytes1);
        offset += bytes1;

        // ModlEntryList02
        ModlEntryList02 = SpnFenModlEntryList.Parse(data[offset..], out int bytes2);
        offset += bytes2;

        // ModlEntryList03
        ModlEntryList03 = SpnFenModlEntryList.Parse(data[offset..], out int bytes3);
        offset += bytes3;

        // ModlEntryList04
        ModlEntryList04 = SpnFenModlEntryList.Parse(data[offset..], out int bytes4);
        offset += bytes4;

        // Version 0x08+: Seasons1 (ulong) + Seasons2 (byte). No legacy equivalent; derived from S4S field names plus
        // byte analysis verified against the installed game (1,442 version 0x08 resources).
        Seasons1 = 0;
        Seasons2 = 0;
        if (Version >= SeasonsVersion)
        {
            if (data.Length - offset < 9)
                throw new ResourceFormatException($"CSPN version 0x{Version:X} season fields truncated");
            Seasons1 = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;
            Seasons2 = data[offset++];
        }

        // ReferenceList (7 TGIs)
        ReferenceList = Gp7References.Parse(data[offset..]);
        offset += Gp7References.SerializedSize;

        // MaterialVariant (uint)
        MaterialVariant = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // SwatchGrouping (ulong)
        SwatchGrouping = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
        offset += 8;

        // Colors (byte count + uint values)
        Colors = ColorList.Parse(data[offset..], out int colorBytes);
        offset += colorBytes;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CSPNResource.cs lines 137-159
    /// </remarks>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // ModlEntryList01
        offset += ModlEntryList01.WriteTo(buffer[offset..]);

        // ModlEntryList02
        offset += ModlEntryList02.WriteTo(buffer[offset..]);

        // ModlEntryList03
        offset += ModlEntryList03.WriteTo(buffer[offset..]);

        // ModlEntryList04
        offset += ModlEntryList04.WriteTo(buffer[offset..]);

        // Seasons (version 0x08+)
        if (Version >= SeasonsVersion)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], Seasons1);
            offset += 8;
            buffer[offset++] = Seasons2;
        }

        // ReferenceList
        ReferenceList.WriteTo(buffer[offset..]);
        offset += Gp7References.SerializedSize;

        // MaterialVariant
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], MaterialVariant);
        offset += 4;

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

        // ModlEntryList01-04
        size += ModlEntryList01.GetSerializedSize();
        size += ModlEntryList02.GetSerializedSize();
        size += ModlEntryList03.GetSerializedSize();
        size += ModlEntryList04.GetSerializedSize();

        // Seasons1 (8) + Seasons2 (1), version 0x08+
        if (Version >= SeasonsVersion)
            size += 9;

        // ReferenceList (7 * 16 = 112)
        size += Gp7References.SerializedSize;

        // MaterialVariant (4) + SwatchGrouping (8) = 12
        size += 12;

        // Colors (1 + 4*count)
        size += Colors.GetSerializedSize();

        return size;
    }

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        ModlEntryList01 = new SpnFenModlEntryList();
        ModlEntryList02 = new SpnFenModlEntryList();
        ModlEntryList03 = new SpnFenModlEntryList();
        ModlEntryList04 = new SpnFenModlEntryList();
        Seasons1 = 0;
        Seasons2 = 0;
        ReferenceList = new Gp7References();
        MaterialVariant = 0;
        SwatchGrouping = 0;
        Colors = new ColorList();
    }
}
