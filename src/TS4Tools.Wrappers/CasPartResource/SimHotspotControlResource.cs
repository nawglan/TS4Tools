using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// One entry of <see cref="SimHotspotControlResource.Items"/> (Sims4Studio <c>Items</c>): four sim modifiers and their
/// settings.
/// </summary>
/// <param name="Unknown1">
/// Sims4Studio <c>U1</c>: first byte (1 to 63 in game data, for example 7 and 24 in the exports; meaning not
/// established). The common values 7, 24, 32 and 63 suggest bit flags, perhaps of camera views.
/// </param>
/// <param name="Unknown2">Sims4Studio <c>U2</c>: second byte (0 or 1 in game data; meaning not established).</param>
/// <param name="Unknown3">Sims4Studio <c>F1</c>: first float (1 in most game data; meaning not established).</param>
/// <param name="Unknown4">Sims4Studio <c>F2</c>: second float (1 in most game data; meaning not established).</param>
/// <param name="ModifierInstanceId1">Sims4Studio <c>ModifierInstanceId1</c>: instance id of a sim modifier (0xC5F6763E), or 0.</param>
/// <param name="ModifierInstanceId2">Sims4Studio <c>ModifierInstanceId2</c>: instance id of a sim modifier (0xC5F6763E), or 0.</param>
/// <param name="ModifierInstanceId3">Sims4Studio <c>ModifierInstanceId3</c>: instance id of a sim modifier (0xC5F6763E), or 0.</param>
/// <param name="ModifierInstanceId4">Sims4Studio <c>ModifierInstanceId4</c>: instance id of a sim modifier (0xC5F6763E), or 0.</param>
public readonly record struct SimHotspotControlItem(
    byte Unknown1,
    byte Unknown2,
    float Unknown3,
    float Unknown4,
    ulong ModifierInstanceId1,
    ulong ModifierInstanceId2,
    ulong ModifierInstanceId3,
    ulong ModifierInstanceId4)
{
    /// <summary>Serialized size in bytes.</summary>
    public const int Size = 42;
}

/// <summary>
/// Sim hotspot control (Sims4Studio <c>SimHotspotControlResource</c>): one clickable area of a sim in Create a Sim, with
/// the sim modifiers that dragging it applies.
/// Type ID: 0x8B18FF6E
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. legacy_references/Sims4Tools/s4pi Extras/Extensions/
/// Extensions.txt line 163 lists it only as <c>UNKN .bnry</c>. The content names an image (0x00B2D882) and lists sim
/// modifier (0xC5F6763E) instance ids in groups of four.</para>
/// <para>The layout was verified against every resource of this type in the game install (2,226 resources, 839
/// distinct contents, none empty). Three versions exist:</para>
/// <code>
/// uint32 version (11, 14 or 15), uint32 ageGenderFlags,
/// version 14 and 15: uint32 species,
/// version 15 only:   uint32 occultTypes,
/// uint8 unknown1, uint8 unknown2, uint8 unknown3, uint32 region,
/// version 14 and 15: uint32 unknown4, uint8 unknown5,
/// uint64 casHotSpotAtlasKey, uint32 unknown6,
/// uint8 itemCount, itemCount times: uint8, uint8, float, float, uint64 modifier x 4 (42 bytes)
/// </code>
/// <para>The names come from the Sims4Studio exports of 2 version 15 resources
/// (<c>8B18FF6E:00000000:0000000000001FFB</c>, "ChinHotspotControl", and <c>8B18FF6E:00000000:0000000000002029</c>,
/// "ForeheadHotspotControl"). Their values match the data: <c>AgeGenderFlags</c> 0x2078, <c>Species</c> "Human" (1),
/// <c>OccultTypes</c> 0, <c>CASHotSpotAtlasKey</c>, <c>U5</c> (<see cref="Unknown6"/>; 1 and 11) and the items.</para>
/// <para>Disagreement: Sims4Studio shows the 12 bytes between <see cref="OccultTypes"/> and
/// <see cref="CasHotSpotAtlasKey"/> as three uint32 (<c>U2</c>, <c>U3</c>, <c>U4</c>; for example <c>U2</c> =
/// 0x04016400). The wrapper keeps its own split (three bytes, a uint32, a uint32 and a byte), because the data supports
/// it: version 11 has only 7 bytes there (so these fields cannot all be uint32), and over all 503 distinct version 15
/// resources the Sims4Studio <c>U3</c> and <c>U4</c> only ever have a non-zero top byte (0x01000000 to 0x06000000),
/// which is <see cref="Unknown4"/> and <see cref="Unknown5"/> in the wrapper's split. The top byte of the Sims4Studio
/// <c>U2</c> is the low byte of <see cref="Region"/>.</para>
/// <para>The name <see cref="Region"/> is inferred; Sims4Studio does not show it (it is part of its <c>U2</c>). The value
/// (0 to 34 in game data) is the face or body region, numbered as <see cref="CasPresetResource.Region"/>: it is 4 in
/// the chin hotspot and 6 in the forehead hotspot. <see cref="Unknown2"/> is a multiple
/// of 10 from 10 to 250, perhaps the shade of the area in the texture. The other unknown values are small numbers
/// (see each property).</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class SimHotspotControlResource : TypedResource
{
    /// <summary>Type ID for sim hotspot controls.</summary>
    public const uint TypeId = 0x8B18FF6E;

    /// <summary>The oldest version found in game data.</summary>
    public const uint Version11 = 11;

    /// <summary>The middle version found in game data.</summary>
    public const uint Version14 = 14;

    /// <summary>The newest version found in game data.</summary>
    public const uint Version15 = 15;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = Version15;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. A version below <see cref="MaxSupportedVersion"/> that is
    /// not in this list has no verified layout and is refused.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [Version11, Version14, Version15];

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (11, 14 or 15); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>Sims4Studio <c>AgeGenderFlags</c>: the ages and genders the hotspot is for.</summary>
    public AgeGenderFlags AgeGenderFlags { get; private set; }

    /// <summary>
    /// Sims4Studio <c>Species</c>, versions 14 and 15: 1 is <see cref="Species.Human"/> (1 to 6 in game
    /// data; Sims4Studio shows the text, "LargeDog" for the game's <see cref="Species.Dog"/>); null in version 11.
    /// </summary>
    public Species? Species { get; private set; }

    /// <summary>
    /// Sims4Studio <c>OccultTypes</c>, version 15 only: occult flags (0 or 32, <see cref="OccultType.Werewolf"/>, in game data; Sims4Studio shows 0 as no
    /// occult); null in versions 11 and 14.
    /// </summary>
    public OccultType? OccultTypes { get; private set; }

    /// <summary>First byte of the Sims4Studio <c>U2</c> (0, 1 or 2 in game data; meaning not established).</summary>
    public byte Unknown1 { get; private set; }

    /// <summary>
    /// Second byte of the Sims4Studio <c>U2</c> (a multiple of 10 from 10 to 250 in game data; meaning not established,
    /// see remarks).
    /// </summary>
    public byte Unknown2 { get; private set; }

    /// <summary>Third byte of the Sims4Studio <c>U2</c> (0 to 5 in game data; meaning not established).</summary>
    public byte Unknown3 { get; private set; }

    /// <summary>
    /// The face or body region of the hotspot, numbered as <see cref="CasPresetResource.Region"/> (0 to 34 in game data;
    /// 4 in the chin hotspot, 6 in the forehead hotspot). The name is inferred: Sims4Studio does not show it, the
    /// uint32 starts at the last byte of its <c>U2</c> (see remarks).
    /// </summary>
    public SimRegion Region { get; private set; }

    /// <summary>
    /// Versions 14 and 15: 0 to 6 in game data (meaning not established; part of the Sims4Studio <c>U3</c>); null in
    /// version 11.
    /// </summary>
    public uint? Unknown4 { get; private set; }

    /// <summary>
    /// Versions 14 and 15: 0, 1 or 2 in game data (meaning not established; part of the Sims4Studio <c>U4</c>); null in
    /// version 11.
    /// </summary>
    public byte? Unknown5 { get; private set; }

    /// <summary>Sims4Studio <c>CASHotSpotAtlasKey</c>: instance id of an image (0x00B2D882), or 0.</summary>
    public ulong CasHotSpotAtlasKey { get; private set; }

    /// <summary>Sims4Studio <c>U5</c> (0 to 30 in game data; meaning not established).</summary>
    public uint Unknown6 { get; private set; }

    /// <summary>Sims4Studio <c>Items</c>, in file order (0 to 4 in game data).</summary>
    public IReadOnlyList<SimHotspotControlItem> Items { get; private set; } = [];

    /// <inheritdoc/>
    public SimHotspotControlResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "Sim hotspot control");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Sim hotspot control", version, MaxSupportedVersion);

        var ageGenderFlags = (AgeGenderFlags)reader.ReadUInt32();
        Species? species = version >= Version14 ? (Species)reader.ReadUInt32() : null;
        OccultType? occultTypes = version >= Version15 ? (OccultType)reader.ReadUInt32() : null;
        byte unknown1 = reader.ReadByte();
        byte unknown2 = reader.ReadByte();
        byte unknown3 = reader.ReadByte();
        var region = (SimRegion)reader.ReadUInt32();
        uint? unknown4 = null;
        byte? unknown5 = null;
        if (version >= Version14)
        {
            unknown4 = reader.ReadUInt32();
            unknown5 = reader.ReadByte();
        }
        ulong atlasKey = reader.ReadUInt64();
        uint unknown6 = reader.ReadUInt32();

        int itemCount = reader.CheckCount(reader.ReadByte(), SimHotspotControlItem.Size, "items");
        var items = new SimHotspotControlItem[itemCount];
        for (int i = 0; i < itemCount; i++)
        {
            items[i] = new SimHotspotControlItem(
                reader.ReadByte(),
                reader.ReadByte(),
                reader.ReadSingle(),
                reader.ReadSingle(),
                reader.ReadUInt64(),
                reader.ReadUInt64(),
                reader.ReadUInt64(),
                reader.ReadUInt64());
        }
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        AgeGenderFlags = ageGenderFlags;
        Species = species;
        OccultTypes = occultTypes;
        Unknown1 = unknown1;
        Unknown2 = unknown2;
        Unknown3 = unknown3;
        Region = region;
        Unknown4 = unknown4;
        Unknown5 = unknown5;
        CasHotSpotAtlasKey = atlasKey;
        Unknown6 = unknown6;
        Items = items;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
