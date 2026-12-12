using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Lot description (Sims4Studio <c>LotDescriptionResource</c>): the world, id, size, price and options of one lot.
/// Type ID: 0x01942E2C
/// The game calls this type LOT_DESCRIPTION (<c>sims4/resources.pyc</c> <c>Types</c> in <c>Data/Simulation/Gameplay/core.zip</c>).
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type, and the type id does not appear anywhere in
/// legacy_references/Sims4Tools/ (not in s4pi Extras/Extensions/Extensions.txt either).</para>
/// <para>The layout was verified against every resource of this type in the game install (1,954 resources with data,
/// 717 distinct contents). Five versions exist, each with one fixed size; each newer version appends fields to the
/// older layout:</para>
/// <code>
/// version 6 (43 bytes):
///   uint32 version, uint64 worldDescriptionInstanceId, uint32 lotId, uint32 simoleonPrice,
///   uint8 lotSizeX, uint8 lotSizeY, uint8 isEditable, uint64 ambienceFileInstanceId,
///   uint8 enabledForAutoTest, uint8 hasOverrideAmbience, uint64 audioEffectFileInstanceId,
///   uint8 disableBuildBuy, uint8 hideFromLotPicker
/// version 9 (79 bytes) adds:
///   uint32 buildingNameKey, float cameraPosX, cameraPosY, cameraPosZ, float cameraTargetX, cameraTargetY, cameraTargetZ,
///   uint64 lotRequirementsVenue
/// version 10 (80 bytes) adds:  uint8 unknown1
/// version 11 (84 bytes) adds:  uint32 unknown2
/// version 12 (92 bytes) adds:  uint64 householdTemplateId
/// </code>
/// <para>The names come from Sims4Studio JSON exports of <c>01942E2C:00000000:0000000000005096</c> (version 6),
/// <c>01942E2C:00000000:0000000000078D34</c> and <c>01942E2C:00000000:0000000000059C66</c> (both version 12). The world
/// id, lot id, price, lot size, the editable and auto-test bytes, the ambience id, the building name key and the
/// household template id of the exports match the bytes. The other fields are 0 in all three exports; their
/// names follow from their size and from the order in which Sims4Studio lists them. The file order of the last three
/// fields comes from game data, because each one arrives with its own version: Sims4Studio lists
/// <c>HouseholdTemplateId</c> before the two it labels only <c>Unknown</c> (a number) and <c>Unknown2</c> (8 hex
/// digits), but the uint64 is the last field in the file, and the third export confirms it there (0x015B0D092891F142). <see cref="Unknown1"/> is "Unknown" and
/// <see cref="Unknown2"/> is "Unknown2".</para>
/// <para>Versions 7 and 8 and versions above 12 are not in game data and are refused. The original bytes are kept and
/// written back unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class LotDescriptionResource : TypedResource
{
    /// <summary>Type ID for lot descriptions.</summary>
    public const uint TypeId = 0x01942E2C;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = 12;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. A version below <see cref="MaxSupportedVersion"/> that is
    /// not in this list has no verified layout and is refused.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [6, 9, 10, 11, 12];

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (6, 9, 10, 11 or 12); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>
    /// Sims4Studio "WorldDescriptionInstanceId": instance id of the world (<see cref="WorldDescriptionResource"/>) that
    /// holds this lot.
    /// </summary>
    public ulong WorldDescriptionInstanceId { get; private set; }

    /// <summary>Sims4Studio "LotId".</summary>
    public uint LotId { get; private set; }

    /// <summary>Sims4Studio "SimoleonPrice".</summary>
    public uint SimoleonPrice { get; private set; }

    /// <summary>Sims4Studio "LotSizeX".</summary>
    public byte LotSizeX { get; private set; }

    /// <summary>Sims4Studio "LotSizeY".</summary>
    public byte LotSizeY { get; private set; }

    /// <summary>Sims4Studio "IsEditable" (0 or 1 in game data).</summary>
    public byte IsEditable { get; private set; }

    /// <summary>Sims4Studio "AmbienceFileInstanceId".</summary>
    public ulong AmbienceFileInstanceId { get; private set; }

    /// <summary>Sims4Studio "EnabledForAutoTest" (0 or 1 in game data).</summary>
    public byte EnabledForAutoTest { get; private set; }

    /// <summary>Sims4Studio "HasOverrideAmbience" (0 or 1 in game data).</summary>
    public byte HasOverrideAmbience { get; private set; }

    /// <summary>Sims4Studio "AudioEffectFileInstanceId".</summary>
    public ulong AudioEffectFileInstanceId { get; private set; }

    /// <summary>Sims4Studio "DisableBuildBuy" (0 or 1 in game data).</summary>
    public byte DisableBuildBuy { get; private set; }

    /// <summary>Sims4Studio "HideFromLotPicker" (0 or 1 in game data).</summary>
    public byte HideFromLotPicker { get; private set; }

    /// <summary>Sims4Studio "BuildingNameKey": string table key of the building name; null before version 9.</summary>
    public uint? BuildingNameKey { get; private set; }

    /// <summary>Sims4Studio "CameraPosX"; null before version 9.</summary>
    public float? CameraPosX { get; private set; }

    /// <summary>Sims4Studio "CameraPosY"; null before version 9.</summary>
    public float? CameraPosY { get; private set; }

    /// <summary>Sims4Studio "CameraPosZ"; null before version 9.</summary>
    public float? CameraPosZ { get; private set; }

    /// <summary>Sims4Studio "CameraTargetX"; null before version 9.</summary>
    public float? CameraTargetX { get; private set; }

    /// <summary>Sims4Studio "CameraTargetY"; null before version 9.</summary>
    public float? CameraTargetY { get; private set; }

    /// <summary>Sims4Studio "CameraTargetZ"; null before version 9.</summary>
    public float? CameraTargetZ { get; private set; }

    /// <summary>Sims4Studio "LotRequirementsVenue": a venue tuning id; null before version 9.</summary>
    public ulong? LotRequirementsVenue { get; private set; }

    /// <summary>Sims4Studio "Unknown" (0 or 1 in game data; meaning not established); null before version 10.</summary>
    public byte? Unknown1 { get; private set; }

    /// <summary>Sims4Studio "Unknown2" (0, 1 or 2 in game data; meaning not established); null before version 11.</summary>
    public uint? Unknown2 { get; private set; }

    /// <summary>Sims4Studio "HouseholdTemplateId"; null before version 12.</summary>
    public ulong? HouseholdTemplateId { get; private set; }

    /// <inheritdoc/>
    public LotDescriptionResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "Lot description");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Lot description", version, MaxSupportedVersion);

        ulong world = reader.ReadUInt64();
        uint lotId = reader.ReadUInt32();
        uint simoleonPrice = reader.ReadUInt32();
        byte lotSizeX = reader.ReadByte();
        byte lotSizeY = reader.ReadByte();
        byte isEditable = reader.ReadByte();
        ulong ambience = reader.ReadUInt64();
        byte enabledForAutoTest = reader.ReadByte();
        byte hasOverrideAmbience = reader.ReadByte();
        ulong audioEffect = reader.ReadUInt64();
        byte disableBuildBuy = reader.ReadByte();
        byte hideFromLotPicker = reader.ReadByte();

        uint? buildingNameKey = null;
        float? posX = null, posY = null, posZ = null, targetX = null, targetY = null, targetZ = null;
        ulong? venue = null;
        if (version >= 9)
        {
            buildingNameKey = reader.ReadUInt32();
            posX = reader.ReadSingle();
            posY = reader.ReadSingle();
            posZ = reader.ReadSingle();
            targetX = reader.ReadSingle();
            targetY = reader.ReadSingle();
            targetZ = reader.ReadSingle();
            venue = reader.ReadUInt64();
        }

        byte? unknown1 = version >= 10 ? reader.ReadByte() : null;
        uint? unknown2 = version >= 11 ? reader.ReadUInt32() : null;
        ulong? householdTemplateId = version >= 12 ? reader.ReadUInt64() : null;
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        WorldDescriptionInstanceId = world;
        LotId = lotId;
        SimoleonPrice = simoleonPrice;
        LotSizeX = lotSizeX;
        LotSizeY = lotSizeY;
        IsEditable = isEditable;
        AmbienceFileInstanceId = ambience;
        EnabledForAutoTest = enabledForAutoTest;
        HasOverrideAmbience = hasOverrideAmbience;
        AudioEffectFileInstanceId = audioEffect;
        DisableBuildBuy = disableBuildBuy;
        HideFromLotPicker = hideFromLotPicker;
        BuildingNameKey = buildingNameKey;
        CameraPosX = posX;
        CameraPosY = posY;
        CameraPosZ = posZ;
        CameraTargetX = targetX;
        CameraTargetY = targetY;
        CameraTargetZ = targetZ;
        LotRequirementsVenue = venue;
        Unknown1 = unknown1;
        Unknown2 = unknown2;
        HouseholdTemplateId = householdTemplateId;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
