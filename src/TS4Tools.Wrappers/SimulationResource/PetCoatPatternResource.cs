using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Wrappers;

/// <summary>
/// Pet coat pattern: a preset coat made of pelt layers (0x26AF8338), each with a color, plus age, gender, species and
/// tags.
/// Type ID: 0xC4DFAE6D
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type, and the type id does not appear anywhere in
/// legacy_references/Sims4Tools/ (not in s4pi Extras/Extensions/Extensions.txt either). The age and gender field uses
/// the flags of legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/CASPFlags.cs lines 42-54, and the tag list
/// the CAS part flag layout of Handlers/Flag.cs lines 36-42. The community resource type index names the type "Pet
/// Coat Pattern"; every instance also has a thumbnail of type 0x8E71065D.</para>
/// <para>The layout was verified against every resource of this type in the game install (5,410 resources, all with
/// data, all version 6):</para>
/// <code>
/// uint32 version (6), uint32 ageGender, uint32 speciesFlags, float unknown1, uint16 unknown2, uint64 unknown3,
/// uint64 unknown4, uint8 unknown5,
/// uint32 layerCount, then layerCount times: uint64 peltLayerInstance, uint32 color (0xAARRGGBB),
/// uint32 tagCount,   then tagCount times:   uint16 category, uint32 value
/// </code>
/// <para>What the evidence shows: each of the 484 distinct layer instances is a pelt layer (0x26AF8338) in the game, and
/// the 12-byte layer entry is the one sim outfits use for their pelt layers (<see cref="PeltLayer"/>). The colors have
/// an alpha of 0xFF. <see cref="AgeGender"/> holds only values such as 0x307C, 0x3078 and 0x1020 that are valid CAS age
/// and gender flags. <see cref="SpeciesFlags"/> holds 0x02, 0x04, 0x08, 0x14, 0x20 and 0x40, read as bit
/// (1 &lt;&lt; species) as for <see cref="PeltLayerResource.SpeciesFlags"/>; that reading is inferred.</para>
/// <para>Not established: <see cref="Unknown1"/> (0 to 75), <see cref="Unknown2"/> (0 to 40), <see cref="Unknown3"/>
/// (small ids, in 958 resources the instance of the pattern minus 1; none is the instance of another resource type
/// apart from chance matches with tuning data),
/// <see cref="Unknown4"/> (0 in all game data) and <see cref="Unknown5"/> (0 or 1).</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class PetCoatPatternResource : TypedResource
{
    /// <summary>Type ID for pet coat patterns.</summary>
    public const uint TypeId = 0xC4DFAE6D;

    /// <summary>The highest (and only) version found in game data.</summary>
    public const uint MaxSupportedVersion = 6;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. A version that is not in this list has no verified layout
    /// and is refused.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [MaxSupportedVersion];

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (6); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>Ages and genders the pattern is for (CAS age and gender flags).</summary>
    public AgeGenderFlags AgeGender { get; private set; }

    /// <summary>Species bit mask, read as bit (1 &lt;&lt; species); inferred from game data (see remarks).</summary>
    public uint SpeciesFlags { get; private set; }

    /// <summary>First float (0 to 75 in game data; meaning not established).</summary>
    public float Unknown1 { get; private set; }

    /// <summary>uint16 after <see cref="Unknown1"/> (0 to 40 in game data; meaning not established).</summary>
    public ushort Unknown2 { get; private set; }

    /// <summary>uint64 after <see cref="Unknown2"/> (small ids; meaning not established).</summary>
    public ulong Unknown3 { get; private set; }

    /// <summary>uint64 after <see cref="Unknown3"/> (0 in all game data; meaning not established).</summary>
    public ulong Unknown4 { get; private set; }

    /// <summary>Byte before the layer list (0 or 1 in game data; meaning not established).</summary>
    public byte Unknown5 { get; private set; }

    /// <summary>
    /// The pelt layers, in file order: <see cref="PeltLayer.Instance"/> is the instance of a pelt layer (0x26AF8338)
    /// and <see cref="PeltLayer.Color"/> its color (0xAARRGGBB).
    /// </summary>
    public IReadOnlyList<PeltLayer> Layers { get; private set; } = [];

    /// <summary>The tags, in file order, in the 6-byte CAS part form.</summary>
    public IReadOnlyList<CaspFlag> Tags { get; private set; } = [];

    /// <inheritdoc/>
    public PetCoatPatternResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "Pet coat pattern");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Pet coat pattern", version, MaxSupportedVersion);

        var ageGender = (AgeGenderFlags)reader.ReadUInt32();
        uint speciesFlags = reader.ReadUInt32();
        float unknown1 = reader.ReadSingle();
        ushort unknown2 = reader.ReadUInt16();
        ulong unknown3 = reader.ReadUInt64();
        ulong unknown4 = reader.ReadUInt64();
        byte unknown5 = reader.ReadByte();

        int layerCount = reader.CheckCount(reader.ReadUInt32(), PeltLayer.SerializedSize, "pelt layers");
        var layers = new PeltLayer[layerCount];
        for (int i = 0; i < layerCount; i++)
            layers[i] = new PeltLayer(reader.ReadUInt64(), reader.ReadUInt32());

        var tags = CaspFlagList.ReadTags(ref reader, use32BitValue: true);
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        AgeGender = ageGender;
        SpeciesFlags = speciesFlags;
        Unknown1 = unknown1;
        Unknown2 = unknown2;
        Unknown3 = unknown3;
        Unknown4 = unknown4;
        Unknown5 = unknown5;
        Layers = layers;
        Tags = tags;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
