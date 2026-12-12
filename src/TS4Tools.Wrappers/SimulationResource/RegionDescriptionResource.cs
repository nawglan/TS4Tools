using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Region description (Sims4Studio <c>RegionDescriptionResource</c>): the name keys, images and thumbnail camera of
/// one region (a world of the world-selection screen), and the households that live in it.
/// Type ID: 0xD65DAFF9
/// The game calls this type REGION_DESCRIPTION (<c>sims4/resources.pyc</c> <c>Types</c> in <c>Data/Simulation/Gameplay/core.zip</c>).
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 225 (0xD65DAFF9 UNKN .bnry).</para>
/// <para>The layout was verified against every resource of this type in the game install (209 resources, 78 distinct
/// contents). Four versions exist; each newer version appends fields to the older layout, and every byte is
/// consumed:</para>
/// <code>
/// version 7 (70 bytes):
///   uint32 version, uint32 regionNameKey, uint32 regionDescriptionKey, uint32 simoleonPrice, uint32 devCategoryFlags,
///   uint64 regionImageFileNameHash, uint64 ambienceFileInstanceId,
///   float thumbnailCameraPitch, thumbnailCameraYaw, thumbnailCameraWidth,
///   uint8 thumbnailTimeOfDayHour, uint8 thumbnailTimeOfDayMinute,
///   uint64 regionThumbnailFileNameHash, uint64 mapBackgroundFileNameHash, float lightRotationOffset
/// version 9 (120 bytes) adds:
///   uint8 isDestinationWorld, uint8 isPlayerFacing, uint64[5] parallaxLayerImageFileNameHash,
///   uint64 overlayImageFileNameHash
/// version 11 (129 + 8 * count bytes) adds:
///   uint64 mapFlashFileNameHash, uint8 count, uint64[count] householdDescriptions
/// version 12 adds:
///   uint8 unknown1
/// </code>
/// <para>The names come from a Sims4Studio JSON export of <c>D65DAFF9:00000000:000000000003041F</c> (version 12, 7
/// households); every value of the export matches the bytes. Sims4Studio labels the last byte only <c>U1</c>, so it is
/// <see cref="Unknown1"/> here (0 in 43 distinct contents, 1 in 2). Sims4Studio also shows <c>RegionName</c> and
/// <c>RegionDescription</c>: those are string table texts that it looks up with the two keys, they are not in the
/// resource.</para>
/// <para>Sims4Studio cannot decode version 7 (it fails on <c>D65DAFF9:00000000:0000000000001F96</c>), and no export of
/// version 9 was taken. The names of the older versions follow from the newer layout: the same instance exists as
/// version 7 and as version 12 in different packages, and the bytes of the version 7 fields are the same in both
/// (except the map background hash, which the newer resource clears).</para>
/// <para>Versions 8 and 10 and versions above 12 are not in game data and are refused. The original bytes are kept and
/// written back unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class RegionDescriptionResource : TypedResource
{
    /// <summary>Type ID for region descriptions.</summary>
    public const uint TypeId = 0xD65DAFF9;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = 12;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. A version below <see cref="MaxSupportedVersion"/> that is
    /// not in this list has no verified layout and is refused.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [7, 9, 11, 12];

    private const int ParallaxLayerCount = 5;

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (7, 9, 11 or 12); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>Sims4Studio "RegionNameKey": string table key of the region name.</summary>
    public uint RegionNameKey { get; private set; }

    /// <summary>Sims4Studio "RegionDescriptionKey": string table key of the region description.</summary>
    public uint RegionDescriptionKey { get; private set; }

    /// <summary>Sims4Studio "SimoleonPrice".</summary>
    public uint SimoleonPrice { get; private set; }

    /// <summary>Sims4Studio "DevCategoryFlags".</summary>
    public uint DevCategoryFlags { get; private set; }

    /// <summary>Sims4Studio "RegionImageFileNameHash".</summary>
    public ulong RegionImageFileNameHash { get; private set; }

    /// <summary>Sims4Studio "AmbienceFileInstanceId".</summary>
    public ulong AmbienceFileInstanceId { get; private set; }

    /// <summary>Sims4Studio "ThumbnailCameraPitch".</summary>
    public float ThumbnailCameraPitch { get; private set; }

    /// <summary>Sims4Studio "ThumbnailCameraYaw".</summary>
    public float ThumbnailCameraYaw { get; private set; }

    /// <summary>Sims4Studio "ThumbnailCameraWidth".</summary>
    public float ThumbnailCameraWidth { get; private set; }

    /// <summary>Sims4Studio "ThumbnailTimeOfDayHour".</summary>
    public byte ThumbnailTimeOfDayHour { get; private set; }

    /// <summary>Sims4Studio "ThumbnailTimeOfDayMinute".</summary>
    public byte ThumbnailTimeOfDayMinute { get; private set; }

    /// <summary>Sims4Studio "RegionThumbnailFileNameHash".</summary>
    public ulong RegionThumbnailFileNameHash { get; private set; }

    /// <summary>Sims4Studio "MapBackgroundFileNameHash".</summary>
    public ulong MapBackgroundFileNameHash { get; private set; }

    /// <summary>Sims4Studio "LightRotationOffset".</summary>
    public float LightRotationOffset { get; private set; }

    /// <summary>Sims4Studio "IsDestinationWorld" (0 or 1 in game data); null before version 9.</summary>
    public byte? IsDestinationWorld { get; private set; }

    /// <summary>Sims4Studio "IsPlayerFacing" (0 or 1 in game data); null before version 9.</summary>
    public byte? IsPlayerFacing { get; private set; }

    /// <summary>
    /// Sims4Studio "ParallaxLayerImageFileNameHash1" to "ParallaxLayerImageFileNameHash5", in that order; empty before
    /// version 9.
    /// </summary>
    public IReadOnlyList<ulong> ParallaxLayerImageFileNameHashes { get; private set; } = [];

    /// <summary>Sims4Studio "OverlayImageFileNameHash"; null before version 9.</summary>
    public ulong? OverlayImageFileNameHash { get; private set; }

    /// <summary>Sims4Studio "MapFlashFileNameHash"; null before version 11.</summary>
    public ulong? MapFlashFileNameHash { get; private set; }

    /// <summary>
    /// Sims4Studio "HouseholdDescriptions": instance ids of the household descriptions
    /// (<see cref="HouseholdDescriptionResource"/>) of the region; empty before version 11.
    /// </summary>
    public IReadOnlyList<ulong> HouseholdDescriptions { get; private set; } = [];

    /// <summary>Sims4Studio "U1": last byte of version 12 (0 or 1 in game data; meaning not established); null before version 12.</summary>
    public byte? Unknown1 { get; private set; }

    /// <inheritdoc/>
    public RegionDescriptionResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "Region description");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Region description", version, MaxSupportedVersion);

        uint regionNameKey = reader.ReadUInt32();
        uint regionDescriptionKey = reader.ReadUInt32();
        uint simoleonPrice = reader.ReadUInt32();
        uint devCategoryFlags = reader.ReadUInt32();
        ulong regionImage = reader.ReadUInt64();
        ulong ambience = reader.ReadUInt64();
        float pitch = reader.ReadSingle();
        float yaw = reader.ReadSingle();
        float width = reader.ReadSingle();
        byte hour = reader.ReadByte();
        byte minute = reader.ReadByte();
        ulong regionThumbnail = reader.ReadUInt64();
        ulong mapBackground = reader.ReadUInt64();
        float lightRotationOffset = reader.ReadSingle();

        byte? isDestinationWorld = null;
        byte? isPlayerFacing = null;
        ulong[] parallax = [];
        ulong? overlay = null;
        if (version >= 9)
        {
            isDestinationWorld = reader.ReadByte();
            isPlayerFacing = reader.ReadByte();
            parallax = new ulong[ParallaxLayerCount];
            for (int i = 0; i < ParallaxLayerCount; i++)
                parallax[i] = reader.ReadUInt64();
            overlay = reader.ReadUInt64();
        }

        ulong? mapFlash = null;
        ulong[] households = [];
        if (version >= 11)
        {
            mapFlash = reader.ReadUInt64();
            int count = reader.CheckCount(reader.ReadByte(), sizeof(ulong), "household descriptions");
            households = new ulong[count];
            for (int i = 0; i < count; i++)
                households[i] = reader.ReadUInt64();
        }

        byte? unknown1 = version >= 12 ? reader.ReadByte() : null;
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        RegionNameKey = regionNameKey;
        RegionDescriptionKey = regionDescriptionKey;
        SimoleonPrice = simoleonPrice;
        DevCategoryFlags = devCategoryFlags;
        RegionImageFileNameHash = regionImage;
        AmbienceFileInstanceId = ambience;
        ThumbnailCameraPitch = pitch;
        ThumbnailCameraYaw = yaw;
        ThumbnailCameraWidth = width;
        ThumbnailTimeOfDayHour = hour;
        ThumbnailTimeOfDayMinute = minute;
        RegionThumbnailFileNameHash = regionThumbnail;
        MapBackgroundFileNameHash = mapBackground;
        LightRotationOffset = lightRotationOffset;
        IsDestinationWorld = isDestinationWorld;
        IsPlayerFacing = isPlayerFacing;
        ParallaxLayerImageFileNameHashes = parallax;
        OverlayImageFileNameHash = overlay;
        MapFlashFileNameHash = mapFlash;
        HouseholdDescriptions = households;
        Unknown1 = unknown1;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
