using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Wrappers;

/// <summary>
/// Sim preset: a premade look for Create a Sim (one sim outfit, 0x025ED6F4) with age, gender, species, colors and tags.
/// Type ID: 0x105205BA
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type; legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt
/// line 49 lists the type id only as "UNKN .bnry". The age and gender field uses the flags of
/// legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/CASPFlags.cs lines 42-54, and the tag list the CAS part
/// flag layout of Handlers/Flag.cs lines 36-42 (16-bit value in version 2, 32-bit value in version 5). The community
/// resource type index names the type "Sim Preset".</para>
/// <para>The layout was verified against every resource of this type in the game install (2,938 resources with data,
/// 44 more are empty). Three versions exist:</para>
/// <code>
/// version 1: uint32 version, uint32 ageGender, uint32 species, float unknown2, uint64 outfitInstance
/// version 2: the same, then uint32 tagCount, tagCount times: uint16 category, uint16 value
/// version 5: uint32 version, uint32 ageGender, uint32 species, uint32 unknown1, float unknown2, uint16 unknown3,
///            uint64 unknown4, uint8 colorCount, colorCount times uint32 color (0xAARRGGBB), uint64 dstImageInstance,
///            uint64 outfitInstance, uint32 tagCount, tagCount times: uint16 category, uint32 value
/// </code>
/// <para>What the evidence shows: <see cref="OutfitInstance"/> is the instance of a sim outfit (0x025ED6F4) for 839 of the 840
/// distinct values; <see cref="DstImageInstance"/>, when not 0, is the instance of a DST image (0x00B2D882) in all 194
/// distinct values. <see cref="AgeGender"/> holds valid CAS age and gender flags (one age and one gender in version 1).
/// <see cref="Species"/> holds 1 to 6 (0 in 30 version 1 resources), the values the species field of deformer maps
/// uses (1 human, 2 dog, 3 cat, 4 little dog, 5 fox, 6 horse). The colors have an alpha of 0xFF. All 72 version 2
/// resources have exactly one tag, so the 16-bit split of their 4-byte tag is inferred from the CAS part layout.</para>
/// <para>Not established: <see cref="Unknown1"/> (0 or 1), <see cref="Unknown2"/> (0 to 595), <see cref="Unknown3"/>
/// (0, 1, 2, 5, 10 or 15), <see cref="Unknown4"/> (small ids; in 520 version 5 resources the
/// instance of the preset plus or minus 1), and whether
/// the DST image is the thumbnail.</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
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

    /// <summary>Ages and genders the preset is for (CAS age and gender flags).</summary>
    public AgeGenderFlags AgeGender { get; private set; }

    /// <summary>Species (1 human, 2 dog, 3 cat, 4 little dog, 5 fox, 6 horse; 0 in some version 1 resources).</summary>
    public uint Species { get; private set; }

    /// <summary>uint32 that version 5 adds after <see cref="Species"/> (0 or 1; meaning not established); null before version 5.</summary>
    public uint? Unknown1 { get; private set; }

    /// <summary>Float before the instances (0 to 595 in game data; meaning not established).</summary>
    public float Unknown2 { get; private set; }

    /// <summary>uint16 that version 5 adds (meaning not established); null before version 5.</summary>
    public ushort? Unknown3 { get; private set; }

    /// <summary>uint64 that version 5 adds (small ids; meaning not established); null before version 5.</summary>
    public ulong? Unknown4 { get; private set; }

    /// <summary>The colors (0xAARRGGBB), in file order; empty before version 5.</summary>
    public IReadOnlyList<uint> Colors { get; private set; } = [];

    /// <summary>Instance of a DST image (0x00B2D882), 0 for none; null before version 5.</summary>
    public ulong? DstImageInstance { get; private set; }

    /// <summary>Instance of the sim outfit (0x025ED6F4) that holds the look.</summary>
    public ulong OutfitInstance { get; private set; }

    /// <summary>
    /// The tags, in file order; empty in version 1. Version 2 stores 16-bit values, version 5 32-bit values.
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

        var ageGender = (AgeGenderFlags)reader.ReadUInt32();
        uint species = reader.ReadUInt32();
        uint? unknown1 = version >= Version5 ? reader.ReadUInt32() : null;
        float unknown2 = reader.ReadSingle();

        ushort? unknown3 = null;
        ulong? unknown4 = null;
        ulong? dstImageInstance = null;
        uint[] colors = [];
        if (version >= Version5)
        {
            unknown3 = reader.ReadUInt16();
            unknown4 = reader.ReadUInt64();
            int colorCount = reader.ReadByte();
            reader.CheckCount((uint)colorCount, sizeof(uint), "colors");
            colors = new uint[colorCount];
            for (int i = 0; i < colorCount; i++)
                colors[i] = reader.ReadUInt32();
            dstImageInstance = reader.ReadUInt64();
        }

        ulong outfitInstance = reader.ReadUInt64();
        CaspFlag[] tags = version >= Version2
            ? CaspFlagList.ReadTags(ref reader, use32BitValue: version >= Version5)
            : [];
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        AgeGender = ageGender;
        Species = species;
        Unknown1 = unknown1;
        Unknown2 = unknown2;
        Unknown3 = unknown3;
        Unknown4 = unknown4;
        Colors = colors;
        DstImageInstance = dstImageInstance;
        OutfitInstance = outfitInstance;
        Tags = tags;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
