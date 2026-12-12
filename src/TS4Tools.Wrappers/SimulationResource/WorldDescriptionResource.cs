using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// World description (Sims4Studio <c>WorldDescriptionResource</c>): the name, region and ambience of one world (a
/// neighborhood inside a region).
/// Type ID: 0xA680EA4B
/// The game calls this type WORLD_DESCRIPTION (<c>sims4/resources.pyc</c> <c>Types</c> in <c>Data/Simulation/Gameplay/core.zip</c>).
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type, and the type id does not appear anywhere in
/// legacy_references/Sims4Tools/ (not in s4pi Extras/Extensions/Extensions.txt either).</para>
/// <para>The layout was verified against every resource of this type in the game install (515 resources with data, 187
/// distinct contents). Three versions exist; each newer version appends fields to the older layout, and every byte is
/// consumed:</para>
/// <code>
/// version 7:
///   uint32 version, uint32 worldNameKey, uint32 worldDescriptionKey, uint32 simoleonPrice,
///   uint64 regionDescriptionInstanceId, uint32 nameLength, char[nameLength] name,
///   uint64 ambienceFileInstanceId, uint32 publicSpaceAuralMaterial,
///   uint8 enableTimeOverride, uint8 hour, uint8 minute, uint64 hsvTweakerFileInstanceId
/// version 8 adds:
///   uint64 descriptorIconFileNameHash, uint64 descriptorSelectedIconFileNameHash
/// version 11 adds:
///   uint8 unknown1, uint8 unknown2, uint32 count, uint32[count] unknownList, uint8 unknown3
/// </code>
/// <para>The names come from Sims4Studio JSON exports of <c>A680EA4B:00000000:0000000000005299</c> (version 7) and
/// <c>A680EA4B:00000000:0000000000007B5C</c> (version 11). The name keys, the region id, the name, the ambience id and
/// the aural material of both exports match the bytes. The price, the time override, the HSV tweaker id and the two
/// icon hashes are 0 in both exports; their names follow from their size and from the order in which Sims4Studio
/// lists them. Sims4Studio labels the version 11 fields only <c>B1</c>, <c>B2</c>, <c>L1</c> and <c>B3</c>, so they
/// have neutral names here, in file order: <see cref="Unknown1"/> ("B1"), <see cref="Unknown2"/> ("B2"),
/// <see cref="UnknownList"/> ("L1") and <see cref="Unknown3"/> ("B3"). The list is empty in all but two game contents,
/// which hold one value each (3 and 4). Sims4Studio also shows <c>WorldName</c> and <c>WorldDescription</c>: those are
/// string table texts that it looks up with the two keys, they are not in the resource.</para>
/// <para>The name is not terminated: its length field gives its size (at most 30 bytes in game data).</para>
/// <para>Versions 9 and 10 and versions above 11 are not in game data and are refused. The original bytes are kept and
/// written back unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class WorldDescriptionResource : TypedResource
{
    /// <summary>Type ID for world descriptions.</summary>
    public const uint TypeId = 0xA680EA4B;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = 11;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. A version below <see cref="MaxSupportedVersion"/> that is
    /// not in this list has no verified layout and is refused.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [7, 8, 11];

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (7, 8 or 11); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>Sims4Studio "WorldNameKey": string table key of the world name.</summary>
    public uint WorldNameKey { get; private set; }

    /// <summary>Sims4Studio "WorldDescriptionKey": string table key of the world description.</summary>
    public uint WorldDescriptionKey { get; private set; }

    /// <summary>Sims4Studio "SimoleonPrice".</summary>
    public uint SimoleonPrice { get; private set; }

    /// <summary>
    /// Sims4Studio "RegionDescriptionInstanceId": instance id of the region (<see cref="RegionDescriptionResource"/>)
    /// that holds this world.
    /// </summary>
    public ulong RegionDescriptionInstanceId { get; private set; }

    /// <summary>Sims4Studio "Name": the internal name of the world, for example <c>GP07_Downtown_01</c>.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Sims4Studio "AmbienceFileInstanceId".</summary>
    public ulong AmbienceFileInstanceId { get; private set; }

    /// <summary>Sims4Studio "PublicSpaceAuralMaterial": a 32-bit hash.</summary>
    public uint PublicSpaceAuralMaterial { get; private set; }

    /// <summary>Sims4Studio "EnableTimeOverride" (0 or 1 in game data).</summary>
    public byte EnableTimeOverride { get; private set; }

    /// <summary>Sims4Studio "Hour".</summary>
    public byte Hour { get; private set; }

    /// <summary>Sims4Studio "Minute".</summary>
    public byte Minute { get; private set; }

    /// <summary>Sims4Studio "HSVTweakerFileInstanceId".</summary>
    public ulong HsvTweakerFileInstanceId { get; private set; }

    /// <summary>Sims4Studio "DescriptorIconFileNameHash"; null in version 7.</summary>
    public ulong? DescriptorIconFileNameHash { get; private set; }

    /// <summary>Sims4Studio "DescriptorSelectedIconFileNameHash"; null in version 7.</summary>
    public ulong? DescriptorSelectedIconFileNameHash { get; private set; }

    /// <summary>Sims4Studio "B1" (0 or 1 in game data; meaning not established); null before version 11.</summary>
    public byte? Unknown1 { get; private set; }

    /// <summary>Sims4Studio "B2" (0, 1 or 2 in game data; meaning not established); null before version 11.</summary>
    public byte? Unknown2 { get; private set; }

    /// <summary>Sims4Studio "L1": a list of 32-bit values (meaning not established); empty before version 11.</summary>
    public IReadOnlyList<uint> UnknownList { get; private set; } = [];

    /// <summary>Sims4Studio "B3" (0 or 1 in game data; meaning not established); null before version 11.</summary>
    public byte? Unknown3 { get; private set; }

    /// <inheritdoc/>
    public WorldDescriptionResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "World description");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("World description", version, MaxSupportedVersion);

        uint worldNameKey = reader.ReadUInt32();
        uint worldDescriptionKey = reader.ReadUInt32();
        uint simoleonPrice = reader.ReadUInt32();
        ulong region = reader.ReadUInt64();
        int nameLength = reader.CheckCount(reader.ReadUInt32(), 1, "name bytes");
        string name = Encoding.UTF8.GetString(reader.ReadSpan(nameLength));
        ulong ambience = reader.ReadUInt64();
        uint auralMaterial = reader.ReadUInt32();
        byte enableTimeOverride = reader.ReadByte();
        byte hour = reader.ReadByte();
        byte minute = reader.ReadByte();
        ulong hsvTweaker = reader.ReadUInt64();

        ulong? icon = null;
        ulong? selectedIcon = null;
        if (version >= 8)
        {
            icon = reader.ReadUInt64();
            selectedIcon = reader.ReadUInt64();
        }

        byte? unknown1 = null;
        byte? unknown2 = null;
        uint[] list = [];
        byte? unknown3 = null;
        if (version >= 11)
        {
            unknown1 = reader.ReadByte();
            unknown2 = reader.ReadByte();
            int count = reader.CheckCount(reader.ReadUInt32(), sizeof(uint), "list values");
            list = new uint[count];
            for (int i = 0; i < count; i++)
                list[i] = reader.ReadUInt32();
            unknown3 = reader.ReadByte();
        }
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        WorldNameKey = worldNameKey;
        WorldDescriptionKey = worldDescriptionKey;
        SimoleonPrice = simoleonPrice;
        RegionDescriptionInstanceId = region;
        Name = name;
        AmbienceFileInstanceId = ambience;
        PublicSpaceAuralMaterial = auralMaterial;
        EnableTimeOverride = enableTimeOverride;
        Hour = hour;
        Minute = minute;
        HsvTweakerFileInstanceId = hsvTweaker;
        DescriptorIconFileNameHash = icon;
        DescriptorSelectedIconFileNameHash = selectedIcon;
        Unknown1 = unknown1;
        Unknown2 = unknown2;
        UnknownList = list;
        Unknown3 = unknown3;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
