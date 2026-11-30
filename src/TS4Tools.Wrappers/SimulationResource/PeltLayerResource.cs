using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Wrappers;

/// <summary>
/// Pelt layer: one paint layer of the pet (and werewolf) coat editor, with its RLE mask image, an optional name and
/// a tag list.
/// Type ID: 0x26AF8338
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type, and the type id does not appear anywhere in
/// legacy_references/Sims4Tools/ (not in s4pi Extras/Extensions/Extensions.txt either). The tag list uses the CAS
/// part flag layout of legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/Handlers/Flag.cs lines 36-42
/// (uint16 category, uint32 value). The community resource type index names the type "Pelt Layer".</para>
/// <para>The layout was verified against every resource of this type in the game install (2,545 resources, all with
/// data). Three versions exist:</para>
/// <code>
/// uint32 version (5, 6 or 8), uint32 speciesFlags, float unknown1, uint8 unknown2,
/// [version 6+] uint64 linkedLayerInstance,
/// uint32 nameKey,
/// [version 8] uint32 gameplayLockedDescriptionKey, uint8 unknown3,
/// uint64 rleImageInstance, uint64 dstImageInstance,
/// uint32 tagCount, then tagCount times: uint16 category, uint32 value
/// </code>
/// <para>What the evidence shows: <see cref="RleImageInstance"/> is the instance of an RLE image (0x3453CF95) in all 514
/// distinct values; <see cref="DstImageInstance"/>, when not 0, is the instance of a DST image (0x00B2D882) in all 62
/// distinct values; <see cref="LinkedLayerInstance"/>, when not 0, is the instance of another pelt layer, and pet coat
/// patterns (0xC4DFAE6D) and sim outfits (0x025ED6F4) list pelt layers by instance. <see cref="NameKey"/> and
/// <see cref="GameplayLockedDescriptionKey"/> are string table keys in all game data ("Calico 1", "Stripes 2", ...;
/// "Requires Tattooing Skill Level 5"). <see cref="SpeciesFlags"/> holds only 0x02, 0x04, 0x08, 0x10, 0x20, 0x40 and
/// their unions (0x14, 0x1C): read as bit (1 &lt;&lt; species) of the species enum (human 1, dog 2, cat 3, little dog
/// 4, fox 5, horse 6), this matches the packs that hold them (cat and dog layers in Cats &amp; Dogs, horse layers in
/// Horse Ranch, human layers in Werewolves and later packs, where some need the tattooing skill). That reading is
/// inferred, not confirmed by an export.</para>
/// <para>Not established: <see cref="Unknown1"/> (0, or a multiple of 5 up to 65 when the layer has a name; possibly a
/// sort order), <see cref="Unknown2"/> (0, 1, 2 or 6; 2 or 6 exactly when a DST image is present),
/// <see cref="Unknown3"/> (0, 1 or 2), and whether the DST image is the thumbnail.</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class PeltLayerResource : TypedResource
{
    /// <summary>Type ID for pelt layers.</summary>
    public const uint TypeId = 0x26AF8338;

    /// <summary>The oldest version found in game data.</summary>
    public const uint Version5 = 5;

    /// <summary>The version that adds <see cref="LinkedLayerInstance"/>.</summary>
    public const uint Version6 = 6;

    /// <summary>The version that adds <see cref="GameplayLockedDescriptionKey"/> and <see cref="Unknown3"/>.</summary>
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
    /// Species bit mask, read as bit (1 &lt;&lt; species): 0x02 human, 0x04 dog, 0x08 cat, 0x10 little dog, 0x20 fox,
    /// 0x40 horse. Inferred from game data (see remarks).
    /// </summary>
    public uint SpeciesFlags { get; private set; }

    /// <summary>First float (0, or 5 to 65 in steps of 5 when <see cref="NameKey"/> is set; meaning not established).</summary>
    public float Unknown1 { get; private set; }

    /// <summary>Byte after <see cref="Unknown1"/> (0, 1, 2 or 6 in game data; meaning not established).</summary>
    public byte Unknown2 { get; private set; }

    /// <summary>Instance of another pelt layer (0 for none); null before version 6.</summary>
    public ulong? LinkedLayerInstance { get; private set; }

    /// <summary>String table key of the layer name; 0 for none.</summary>
    public uint NameKey { get; private set; }

    /// <summary>
    /// String table key of the text shown while the layer is locked (0 for none); null before version 8.
    /// </summary>
    public uint? GameplayLockedDescriptionKey { get; private set; }

    /// <summary>Byte that version 8 adds (0, 1 or 2 in game data; meaning not established); null before version 8.</summary>
    public byte? Unknown3 { get; private set; }

    /// <summary>Instance of an RLE image (0x3453CF95), the layer mask.</summary>
    public ulong RleImageInstance { get; private set; }

    /// <summary>Instance of a DST image (0x00B2D882); 0 for none. Its role (possibly the thumbnail) is not established.</summary>
    public ulong DstImageInstance { get; private set; }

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

        uint speciesFlags = reader.ReadUInt32();
        float unknown1 = reader.ReadSingle();
        byte unknown2 = reader.ReadByte();
        ulong? linkedLayerInstance = version >= Version6 ? reader.ReadUInt64() : null;
        uint nameKey = reader.ReadUInt32();
        uint? lockedKey = null;
        byte? unknown3 = null;
        if (version >= Version8)
        {
            lockedKey = reader.ReadUInt32();
            unknown3 = reader.ReadByte();
        }

        ulong rleImageInstance = reader.ReadUInt64();
        ulong dstImageInstance = reader.ReadUInt64();
        var tags = CaspFlagList.ReadTags(ref reader, use32BitValue: true);
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        SpeciesFlags = speciesFlags;
        Unknown1 = unknown1;
        Unknown2 = unknown2;
        LinkedLayerInstance = linkedLayerInstance;
        NameKey = nameKey;
        GameplayLockedDescriptionKey = lockedKey;
        Unknown3 = unknown3;
        RleImageInstance = rleImageInstance;
        DstImageInstance = dstImageInstance;
        Tags = tags;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
