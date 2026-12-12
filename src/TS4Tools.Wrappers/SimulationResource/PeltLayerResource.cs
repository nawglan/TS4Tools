using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Wrappers;

/// <summary>
/// Pelt layer (Sims4Studio <c>PeltLayerResource</c>): one paint layer of the pet (and werewolf) coat editor, with its
/// RLE mask image, an optional name and a tag list.
/// Type ID: 0x26AF8338
/// The game calls this type PELT_LAYER (<c>sims4/resources.pyc</c> <c>Types</c> in <c>Data/Simulation/Gameplay/core.zip</c>).
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type, and the type id does not appear anywhere in
/// legacy_references/Sims4Tools/ (not in s4pi Extras/Extensions/Extensions.txt either). The tag list uses the CAS
/// part flag layout of legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/Handlers/Flag.cs lines 36-42
/// (uint16 category, uint32 value).</para>
/// <para>The layout was verified against every resource of this type in the game install (2,545 resources, all with
/// data). Three versions exist:</para>
/// <code>
/// uint32 version (5, 6 or 8), uint32 unknown1, float sortOrder, uint8 layerUsage,
/// [version 6+] uint64 linkedPeltLayer,
/// uint32 nameKey,
/// [version 8] uint32 gameplayLockedDescriptionKey, uint8 unknown2,
/// uint64 textureKey, uint64 thumbnailKey,
/// uint32 tagCount, then tagCount times: uint16 category, uint32 value
/// </code>
/// <para>The names come from the Sims4Studio exports of 3 version 8 resources (<c>26AF8338:00000000:</c>
/// <c>000000000001C0FD</c>, <c>000000000001C1B1</c> and <c>000000000006E5A5</c>), whose values match the data. The
/// third one places every field: Sims4Studio <c>U2</c> is 2 there (0x14 in the other two), which is the uint32 after
/// the version (<see cref="Unknown1"/>); <c>LayerUsage</c> 6 is the byte after the float; <c>B1</c> 2
/// (<see cref="Unknown2"/>) is the byte after <c>GameplayLockedDescriptionKey</c> 0x159BEC65 ("Requires Tattooing Skill
/// Level 5"); <c>TextureKey</c> and <c>ThumbnailKey</c> are the two uint64 before the tags. <c>SortOrder</c> is 0 in
/// all three, so its place is the remaining float (0, or 5 to 65 in steps of 5 when the layer has a name, in game
/// data). Sims4Studio shows <c>LayerUsage</c> 0 as "Pattern" and 6 as the number 6.</para>
/// <para>What the data shows: <see cref="TextureKey"/> is the instance of an RLE image (0x3453CF95) in all 514
/// distinct values; <see cref="ThumbnailKey"/>, when not 0, is the instance of a DST image (0x00B2D882) in all 62
/// distinct values; <see cref="LinkedPeltLayer"/>, when not 0, is the instance of another pelt layer, and pelt
/// presets (0xC4DFAE6D) and sim outfits (0x025ED6F4) list pelt layers by instance. <see cref="NameKey"/> and
/// <see cref="GameplayLockedDescriptionKey"/> are string table keys in all game data ("Calico 1", "Stripes 2", ...;
/// "Requires Tattooing Skill Level 5").</para>
/// <para>Not confirmed by an export: <see cref="Unknown1"/> holds only 0x02, 0x04, 0x08, 0x10, 0x20, 0x40 and their
/// unions (0x14, 0x1C; 0x02 in the human tattoo layer 6E5A5, 0x14 in the two dog layers). Read as bit (1 &lt;&lt; species) of the species enum (human 1, dog 2, cat 3, little dog 4, fox
/// 5, horse 6), this matches the packs that hold them (cat and dog layers in Cats &amp; Dogs, horse layers in Horse
/// Ranch, human layers in Werewolves and later packs, where some need the tattooing skill), so it is probably a species
/// mask. Sims4Studio does not name it.</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class PeltLayerResource : TypedResource
{
    /// <summary>Type ID for pelt layers.</summary>
    public const uint TypeId = 0x26AF8338;

    /// <summary>The oldest version found in game data.</summary>
    public const uint Version5 = 5;

    /// <summary>The version that adds <see cref="LinkedPeltLayer"/>.</summary>
    public const uint Version6 = 6;

    /// <summary>The version that adds <see cref="GameplayLockedDescriptionKey"/> and <see cref="Unknown2"/>.</summary>
    public const uint Version8 = 8;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = Version8;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. A version that is not in this list (for example 7) has no
    /// verified layout and is refused.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [Version5, Version6, Version8];

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (5, 6 or 8); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>
    /// Sims4Studio <c>U2</c>: the uint32 after the version (0x02 to 0x40 and their unions in game data). Probably a
    /// species mask, read as bit (1 &lt;&lt; species): 0x02 human, 0x04 dog, 0x08 cat, 0x10 little dog, 0x20 fox,
    /// 0x40 horse; not confirmed (see remarks).
    /// </summary>
    public uint Unknown1 { get; private set; }

    /// <summary>Sims4Studio <c>SortOrder</c> (0, or 5 to 65 in steps of 5 when <see cref="NameKey"/> is set).</summary>
    public float SortOrder { get; private set; }

    /// <summary>
    /// Sims4Studio <c>LayerUsage</c>: Sims4Studio shows 0 as "Pattern" and 6 as a number. The other values in game data
    /// (1 and 2) are not named by an export.
    /// </summary>
    public byte LayerUsage { get; private set; }

    /// <summary>Sims4Studio <c>LinkedPeltLayer</c>: instance of another pelt layer (0 for none); null before version 6.</summary>
    public ulong? LinkedPeltLayer { get; private set; }

    /// <summary>Sims4Studio <c>NameKey</c>: string table key of the layer name; 0 for none.</summary>
    public uint NameKey { get; private set; }

    /// <summary>
    /// Sims4Studio <c>GameplayLockedDescriptionKey</c>: string table key of the text shown while the layer is locked (0
    /// for none); null before version 8.
    /// </summary>
    public uint? GameplayLockedDescriptionKey { get; private set; }

    /// <summary>
    /// Sims4Studio <c>B1</c>: the byte that version 8 adds (0, 1 or 2 in game data; meaning not established); null before
    /// version 8.
    /// </summary>
    public byte? Unknown2 { get; private set; }

    /// <summary>Sims4Studio <c>TextureKey</c>: instance of an RLE image (0x3453CF95), the layer mask.</summary>
    public ulong TextureKey { get; private set; }

    /// <summary>Sims4Studio <c>ThumbnailKey</c>: instance of a DST image (0x00B2D882); 0 for none.</summary>
    public ulong ThumbnailKey { get; private set; }

    /// <summary>
    /// The tags, in file order, in the 6-byte form that CAS parts use from version 37 (<see cref="CaspFlag.Category"/>,
    /// <see cref="CaspFlag.Value"/>).
    /// </summary>
    public IReadOnlyList<CaspFlag> Tags { get; private set; } = [];

    /// <inheritdoc/>
    public PeltLayerResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "Pelt layer");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Pelt layer", version, MaxSupportedVersion);

        uint unknown1 = reader.ReadUInt32();
        float sortOrder = reader.ReadSingle();
        byte layerUsage = reader.ReadByte();
        ulong? linkedPeltLayer = version >= Version6 ? reader.ReadUInt64() : null;
        uint nameKey = reader.ReadUInt32();
        uint? lockedKey = null;
        byte? unknown2 = null;
        if (version >= Version8)
        {
            lockedKey = reader.ReadUInt32();
            unknown2 = reader.ReadByte();
        }

        ulong textureKey = reader.ReadUInt64();
        ulong thumbnailKey = reader.ReadUInt64();
        var tags = CaspFlagList.ReadTags(ref reader, use32BitValue: true);
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        Unknown1 = unknown1;
        SortOrder = sortOrder;
        LayerUsage = layerUsage;
        LinkedPeltLayer = linkedPeltLayer;
        NameKey = nameKey;
        GameplayLockedDescriptionKey = lockedKey;
        Unknown2 = unknown2;
        TextureKey = textureKey;
        ThumbnailKey = thumbnailKey;
        Tags = tags;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
