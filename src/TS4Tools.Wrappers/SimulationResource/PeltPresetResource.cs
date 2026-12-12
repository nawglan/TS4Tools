using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Wrappers;

/// <summary>
/// Pelt preset (Sims4Studio <c>PeltPresetResource</c>): a preset pet coat made of pelt layers (0x26AF8338), each with a
/// color, plus age, gender and tags.
/// Type ID: 0xC4DFAE6D
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type, and the type id does not appear anywhere in
/// legacy_references/Sims4Tools/ (not in s4pi Extras/Extensions/Extensions.txt either). The age and gender field uses
/// the flags of legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/CASPFlags.cs lines 42-54, and the tag list
/// the CAS part flag layout of Handlers/Flag.cs lines 36-42. Every instance also has a thumbnail of type
/// 0x8E71065D.</para>
/// <para>The layout was verified against every resource of this type in the game install (5,410 resources, all with
/// data, all version 6):</para>
/// <code>
/// uint32 version (6), uint32 ageGenderFlags, uint32 unknown1, float sortOrder, uint16 secondaryDisplayIndex,
/// uint64 prototypeId, uint32 unknown2, uint32 unknown3, uint8 allowForRandom,
/// uint32 layerCount, then layerCount times: uint64 layerId, uint32 color (0xAARRGGBB),
/// uint32 tagCount,   then tagCount times:   uint16 category, uint32 value
/// </code>
/// <para>The names come from the Sims4Studio exports of 2 resources (<c>C4DFAE6D:00000000:000000000001C433</c> and
/// <c>C4DFAE6D:00000000:000000000001C434</c>). Their values match the data: <c>U1</c> 0x14, <c>SortOrder</c> 2 and 5,
/// <c>SecondaryDisplayIndex</c> 0, <c>PrototypeId</c> 0x25796 and 0x25799, <c>AllowForRandom</c> true, three
/// <c>PeltLayers</c> (<c>LayerID</c> and <c>Color</c>) and the tags. Sims4Studio shows the 8 bytes between
/// <see cref="PrototypeId"/> and <see cref="AllowForRandom"/> as two uint32, <c>U2</c> and <c>U3</c>; the wrapper read
/// them as one uint64 before. They are 0 in all game data, so the values cannot show which is right; the wrapper
/// follows Sims4Studio. <see cref="PrototypeId"/> is a small id; in 958 resources it is the instance of the preset
/// minus 1.</para>
/// <para>Not confirmed by an export: <see cref="Unknown1"/> holds 0x02, 0x04, 0x08, 0x14, 0x20 and 0x40. Read as bit
/// (1 &lt;&lt; species), as for <see cref="PeltLayerResource.Unknown1"/>, it is probably a species mask. Sims4Studio
/// does not name it.</para>
/// <para>What the data shows: each of the 484 distinct layer ids is a pelt layer (0x26AF8338) in the game, and the
/// 12-byte layer entry is the one sim outfits use for their pelt layers (<see cref="PeltLayer"/>). The colors have an
/// alpha of 0xFF.</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class PeltPresetResource : TypedResource
{
    /// <summary>Type ID for pelt presets.</summary>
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

    /// <summary>Sims4Studio <c>AgeGenderFlags</c>: the ages and genders the preset is for.</summary>
    public AgeGenderFlags AgeGenderFlags { get; private set; }

    /// <summary>
    /// Sims4Studio <c>U1</c> (0x02 to 0x40 in game data). Probably a species mask, read as bit (1 &lt;&lt; species); not
    /// confirmed (see remarks).
    /// </summary>
    public uint Unknown1 { get; private set; }

    /// <summary>Sims4Studio <c>SortOrder</c> (0 to 75 in game data).</summary>
    public float SortOrder { get; private set; }

    /// <summary>Sims4Studio <c>SecondaryDisplayIndex</c> (0 to 40 in game data).</summary>
    public ushort SecondaryDisplayIndex { get; private set; }

    /// <summary>Sims4Studio <c>PrototypeId</c> (a small id; see remarks).</summary>
    public ulong PrototypeId { get; private set; }

    /// <summary>Sims4Studio <c>U2</c> (0 in all game data; meaning not established).</summary>
    public uint Unknown2 { get; private set; }

    /// <summary>Sims4Studio <c>U3</c> (0 in all game data; meaning not established).</summary>
    public uint Unknown3 { get; private set; }

    /// <summary>Sims4Studio <c>AllowForRandom</c>: true when the byte before the layer list is not 0 (0 or 1 in game data).</summary>
    public bool AllowForRandom { get; private set; }

    /// <summary>
    /// Sims4Studio <c>PeltLayers</c>, in file order: <see cref="PeltLayer.LayerId"/> is Sims4Studio <c>LayerID</c>,
    /// the instance of a pelt layer (0x26AF8338), and <see cref="PeltLayer.Color"/> its color (0xAARRGGBB).
    /// </summary>
    public IReadOnlyList<PeltLayer> PeltLayers { get; private set; } = [];

    /// <summary>Sims4Studio <c>Tags</c>, in file order, in the 6-byte CAS part form.</summary>
    public IReadOnlyList<CaspFlag> Tags { get; private set; } = [];

    /// <inheritdoc/>
    public PeltPresetResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "Pelt preset");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Pelt preset", version, MaxSupportedVersion);

        var ageGenderFlags = (AgeGenderFlags)reader.ReadUInt32();
        uint unknown1 = reader.ReadUInt32();
        float sortOrder = reader.ReadSingle();
        ushort secondaryDisplayIndex = reader.ReadUInt16();
        ulong prototypeId = reader.ReadUInt64();
        uint unknown2 = reader.ReadUInt32();
        uint unknown3 = reader.ReadUInt32();
        bool allowForRandom = reader.ReadByte() != 0;

        int layerCount = reader.CheckCount(reader.ReadUInt32(), PeltLayer.SerializedSize, "pelt layers");
        var layers = new PeltLayer[layerCount];
        for (int i = 0; i < layerCount; i++)
            layers[i] = new PeltLayer(reader.ReadUInt64(), reader.ReadUInt32());

        var tags = CaspFlagList.ReadTags(ref reader, use32BitValue: true);
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        AgeGenderFlags = ageGenderFlags;
        Unknown1 = unknown1;
        SortOrder = sortOrder;
        SecondaryDisplayIndex = secondaryDisplayIndex;
        PrototypeId = prototypeId;
        Unknown2 = unknown2;
        Unknown3 = unknown3;
        AllowForRandom = allowForRandom;
        PeltLayers = layers;
        Tags = tags;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
