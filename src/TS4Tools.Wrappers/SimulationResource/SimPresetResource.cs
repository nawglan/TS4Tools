using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Wrappers;

/// <summary>
/// Sim preset (Sims4Studio <c>SimPresetResource</c>): a premade look for Create a Sim (one sim outfit, 0x025ED6F4) with
/// age, gender, species, colors and tags.
/// Type ID: 0x105205BA
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type; legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt
/// line 49 lists the type id only as "UNKN .bnry". The age and gender field uses the flags of
/// legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/CASPFlags.cs lines 42-54, and the tag list the CAS part
/// flag layout of Handlers/Flag.cs lines 36-42 (16-bit value in version 2, 32-bit value in version 5).</para>
/// <para>The layout was verified against every resource of this type in the game install (2,938 resources with data,
/// 44 more are empty). Three versions exist:</para>
/// <code>
/// version 1: uint32 version, uint32 ageGenderFlags, uint32 species, float sortOrder, uint64 simInfoFileInstanceId
/// version 2: the same, then uint32 tagCount, tagCount times: uint16 category, uint16 value
/// version 5: uint32 version, uint32 ageGenderFlags, uint32 species, uint32 unknown1, float sortOrder, uint16 unknown2,
///            uint64 prototypeId, uint8 colorCount, colorCount times uint32 color (0xAARRGGBB),
///            uint64 variantThumbnailInstance, uint64 simInfoFileInstanceId,
///            uint32 tagCount, tagCount times: uint16 category, uint32 value
/// </code>
/// <para>The names come from the Sims4Studio exports of 3 version 5 resources (<c>105205BA:00000000:000000000000324A</c>,
/// <c>00000000000032E4</c> and <c>000000000002525F</c>). Their values match the data: <c>AgeGenderFlags</c>,
/// <c>Species</c> ("Human" 1, "SmallDog" 4), <c>U1</c> (1, 1, 0), <c>SortOrder</c> (2, 12, 50), <c>U2</c> 0,
/// <c>PrototypeId</c> (0x31CF, 0x2C62D), <c>SwatchColors</c> (none, or three), <c>VariantThumbnailInstance</c>,
/// <c>SimInfoFileInstanceId</c> and the tags. In 2525F <c>Species</c> is 4 and <c>U1</c> 0, which places
/// <see cref="Species"/> right after the age and gender (it is also in version 1) and <see cref="Unknown1"/> after
/// it. 2525F also has a non-zero <c>VariantThumbnailInstance</c> (0x25DA27F3CE209BBA) where the data has its only
/// uint64 between the colors and the sim info id, so that uint64 is <see cref="VariantThumbnailInstance"/>.
/// Sims4Studio also shows <c>ThumbnailInstance</c> (0 in all three) and <c>SortField</c> (equal to <c>SortOrder</c>
/// in all three); neither is in the data.</para>
/// <para>What the data shows: <see cref="SimInfoFileInstanceId"/> is the instance of a sim outfit (0x025ED6F4) for 839
/// of the 840 distinct values; <see cref="VariantThumbnailInstance"/>, when not 0, is the instance of a DST image
/// (0x00B2D882) in all 194 distinct values. <see cref="AgeGenderFlags"/> holds valid CAS age and gender flags (one age
/// and one gender in version 1). <see cref="Species"/> holds 1 to 6 (0 in 30 version 1 resources), the values the
/// species field of deformer maps uses (1 human, 2 dog, 3 cat, 4 little dog, 5 fox, 6 horse). The colors have an alpha
/// of 0xFF. All 72 version 2 resources have exactly one tag, so the 16-bit split of their 4-byte tag is inferred from
/// the CAS part layout. <see cref="PrototypeId"/> is a small id; in 520 version 5 resources it is the instance of the
/// preset plus or minus 1.</para>
/// <para>Not established: <see cref="Unknown1"/> (0 or 1) and <see cref="Unknown2"/> (0, 1, 2, 5, 10 or 15).</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class SimPresetResource : TypedResource
{
    /// <summary>Type ID for sim presets.</summary>
    public const uint TypeId = 0x105205BA;

    /// <summary>The oldest version found in game data.</summary>
    public const uint Version1 = 1;

    /// <summary>The version that adds the tag list (16-bit values).</summary>
    public const uint Version2 = 2;

    /// <summary>The newest version found in game data.</summary>
    public const uint Version5 = 5;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = Version5;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. A version that is not in this list (for example 3 or 4) has
    /// no verified layout and is refused.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [Version1, Version2, Version5];

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (1, 2 or 5); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>Sims4Studio <c>AgeGenderFlags</c>: the ages and genders the preset is for.</summary>
    public AgeGenderFlags AgeGenderFlags { get; private set; }

    /// <summary>
    /// Sims4Studio <c>Species</c>: 1 is <see cref="Species.Human"/> and 4 <see cref="Species.SmallDog"/>. Game data holds
    /// 1 to 6 (2 <see cref="Species.Dog"/>, which Sims4Studio shows as "LargeDog", 3 cat, 4 small dog, 5 fox, 6 horse) and
    /// 0 in some version 1 resources.
    /// </summary>
    public Species Species { get; private set; }

    /// <summary>
    /// Sims4Studio <c>U1</c>: uint32 that version 5 adds after <see cref="Species"/> (0 or 1; meaning not established);
    /// null before version 5.
    /// </summary>
    public uint? Unknown1 { get; private set; }

    /// <summary>Sims4Studio <c>SortOrder</c> (0 to 595 in game data).</summary>
    public float SortOrder { get; private set; }

    /// <summary>Sims4Studio <c>U2</c>: uint16 that version 5 adds (meaning not established); null before version 5.</summary>
    public ushort? Unknown2 { get; private set; }

    /// <summary>Sims4Studio <c>PrototypeId</c>: uint64 that version 5 adds (a small id); null before version 5.</summary>
    public ulong? PrototypeId { get; private set; }

    /// <summary>Sims4Studio <c>SwatchColors</c>: the colors (0xAARRGGBB), in file order; empty before version 5.</summary>
    public IReadOnlyList<uint> SwatchColors { get; private set; } = [];

    /// <summary>
    /// Sims4Studio <c>VariantThumbnailInstance</c>: instance of a DST image (0x00B2D882), 0 for none; null before
    /// version 5.
    /// </summary>
    public ulong? VariantThumbnailInstance { get; private set; }

    /// <summary>Sims4Studio <c>SimInfoFileInstanceId</c>: instance of the sim outfit (0x025ED6F4) that holds the look.</summary>
    public ulong SimInfoFileInstanceId { get; private set; }

    /// <summary>
    /// Sims4Studio <c>Tags</c>, in file order; empty in version 1. Version 2 stores 16-bit values, version 5 32-bit
    /// values.
    /// </summary>
    public IReadOnlyList<CaspFlag> Tags { get; private set; } = [];

    /// <inheritdoc/>
    public SimPresetResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "Sim preset");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Sim preset", version, MaxSupportedVersion);

        var ageGenderFlags = (AgeGenderFlags)reader.ReadUInt32();
        var species = (Species)reader.ReadUInt32();
        uint? unknown1 = version >= Version5 ? reader.ReadUInt32() : null;
        float sortOrder = reader.ReadSingle();

        ushort? unknown2 = null;
        ulong? prototypeId = null;
        ulong? variantThumbnailInstance = null;
        uint[] swatchColors = [];
        if (version >= Version5)
        {
            unknown2 = reader.ReadUInt16();
            prototypeId = reader.ReadUInt64();
            int colorCount = reader.ReadByte();
            reader.CheckCount((uint)colorCount, sizeof(uint), "colors");
            swatchColors = new uint[colorCount];
            for (int i = 0; i < colorCount; i++)
                swatchColors[i] = reader.ReadUInt32();
            variantThumbnailInstance = reader.ReadUInt64();
        }

        ulong simInfoFileInstanceId = reader.ReadUInt64();
        CaspFlag[] tags = version >= Version2
            ? CaspFlagList.ReadTags(ref reader, use32BitValue: version >= Version5)
            : [];
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        AgeGenderFlags = ageGenderFlags;
        Species = species;
        Unknown1 = unknown1;
        SortOrder = sortOrder;
        Unknown2 = unknown2;
        PrototypeId = prototypeId;
        SwatchColors = swatchColors;
        VariantThumbnailInstance = variantThumbnailInstance;
        SimInfoFileInstanceId = simInfoFileInstanceId;
        Tags = tags;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
