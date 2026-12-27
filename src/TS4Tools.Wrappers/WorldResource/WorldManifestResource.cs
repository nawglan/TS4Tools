using TS4Tools.Resources;
using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// World manifest resource (Sims4Studio "WorldManifestResource", magic and tag <c>WMRF</c>, legacy tag <c>WRMF</c>): lists
/// of model, world road polygon and terrain KD-tree resource keys, three unknown values and a list of points.
/// Type ID: 0x78C8BCE4
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type;
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 155 only lists it as <c>WRMF .bnry</c>
/// (the data's magic is <c>WMRF</c>). TS4ToolsExtensionCorrections.txt (TS4Tools.Core) gives the type the tag
/// <c>WMRF</c> of its magic. Keys are stored in the "ITG" order legacy uses (e.g.
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs lines 106-124). The layout
/// was derived from game data alone.</para>
/// <para>Names follow Sims4Studio, whose dump lists <c>Models</c>, <c>WorldRoadPolygons</c>, <c>TerrainKDTrees</c> (a
/// list), <c>TerrainKDTree</c> (a single key), <c>Points</c>, then <c>U1</c>, <c>U2</c>, <c>U3</c>. Sims4Studio type
/// 0x033B2B66 is a terrain KD-tree. Byte order and field order were taken from game data (file order wins where the
/// JSON order differs): <see cref="Unknown1"/>, <see cref="Unknown2"/> and <see cref="Unknown3"/> are, in file order,
/// Sims4Studio "U1", "U2" and "U3".</para>
/// <para>Verified against game data: 340 resources (170 distinct), all version 5. A Python parse and re-serialise of
/// this layout is byte-identical for all of them and consumes every byte. In all 340: every
/// <see cref="Models"/> key has the MODL type 0x01661233 and group 0; every <see cref="WorldRoadPolygons"/> entry is either a
/// key of type 0x6F40796A (<see cref="WorldRoadPolysResource"/>) whose instance is also a model instance, or the all-zero key;
/// <see cref="TerrainKDTree"/> has type 0x033B2B66, group 0 and the resource's own instance; every <see cref="TerrainKDTrees"/> key
/// has type 0x033B2B66; and <see cref="Points"/> has as many entries as <see cref="Models"/> (the values look like
/// world coordinates, mostly multiples of 128, but this is not established). <see cref="Unknown1"/> is 5 or 7;
/// <see cref="Unknown2"/> and <see cref="Unknown3"/> vary (2 to 26) with no evident relation to the list
/// counts.</para>
/// <code>
/// char[4] "WMRF", uint32 version (5),
/// uint32 count, key[count] models,
/// uint32 count, key[count] worldRoadPolygons,
/// uint32 unknown1, uint32 unknown2, uint32 unknown3,   // S4S U1, U2, U3
/// key terrainKDTree,
/// uint32 count, key[count] terrainKDTrees,
/// uint32 count, float[2][count] points
/// key = (uint64 instance, uint32 type, uint32 group)
/// </code>
/// <para>The part from <c>unknown1</c> to <c>terrainKDTrees</c> has the same shape as the start of
/// <see cref="CameraManifestResource"/> (type 0x656322B7), and the two read it with the same <see cref="WorldBinary"/> helpers; the rest of the
/// two layouts differs. Each list count is recomputed on write from its list.</para>
/// <para>Other versions have no verified layout and are refused, on read and on write. Truncated or over-long data is
/// refused.</para>
/// </remarks>
public sealed class WorldManifestResource : TypedResource
{
    /// <summary>Type ID for WMRF resources.</summary>
    public const uint TypeId = 0x78C8BCE4;

    /// <summary>The only version found in game data.</summary>
    public const uint SupportedVersion = 5;

    /// <summary>The magic <c>WMRF</c>, read as a little-endian uint32.</summary>
    public const uint Magic = 0x46524D57;

    private const int HeaderSize = 8;  // magic + version
    private const int MidSize = 28;    // three uint32 + one key

    /// <summary>Format version (5 in all game data).</summary>
    public uint Version { get; set; } = SupportedVersion;

    /// <summary>Sims4Studio "Models": model keys (type 0x01661233 in all game data), in file order.</summary>
    public List<ResourceKey> Models { get; } = [];

    /// <summary>
    /// Sims4Studio "WorldRoadPolygons": keys of world road polys resources (type 0x6F40796A) or all-zero keys, in file order. The list length is not tied to
    /// <see cref="Models"/>.
    /// </summary>
    public List<ResourceKey> WorldRoadPolygons { get; } = [];

    /// <summary>Sims4Studio "U1": first unknown value (5 or 7 in game data).</summary>
    public uint Unknown1 { get; set; }

    /// <summary>Sims4Studio "U2": second unknown value.</summary>
    public uint Unknown2 { get; set; }

    /// <summary>Sims4Studio "U3": third unknown value.</summary>
    public uint Unknown3 { get; set; }

    /// <summary>Sims4Studio "TerrainKDTree": a single key of type 0x033B2B66 with this resource's own instance in all game data.</summary>
    public ResourceKey TerrainKDTree { get; set; }

    /// <summary>Sims4Studio "TerrainKDTrees": keys of type 0x033B2B66 (all game data), in file order.</summary>
    public List<ResourceKey> TerrainKDTrees { get; } = [];

    /// <summary>Sims4Studio "Points": float pairs, one per model in all game data (meaning not established).</summary>
    public List<MeshVector2> Points { get; } = [];

    /// <inheritdoc/>
    public WorldManifestResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"WMRF data too short: {data.Length} bytes");

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (magic != Magic)
            throw new ResourceFormatException($"WMRF magic 0x{magic:X8} is not 'WMRF'");

        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (Version != SupportedVersion)
            throw new UnsupportedResourceVersionException("WMRF", Version, SupportedVersion,
                $"WMRF version 0x{Version:X} has no verified layout (only 0x{SupportedVersion:X} is supported)");

        int pos = HeaderSize;
        WorldBinary.ReadKeyList(data, ref pos, Models, "WMRF", "model");
        WorldBinary.ReadKeyList(data, ref pos, WorldRoadPolygons, "WMRF", "WRPR key");

        WorldBinary.Need(data, pos, MidSize, "WMRF", "unknown values");
        Unknown1 = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        Unknown2 = BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 4)..]);
        Unknown3 = BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 8)..]);
        TerrainKDTree = WorldBinary.ReadKey(data[(pos + 12)..]);
        pos += MidSize;

        WorldBinary.ReadKeyList(data, ref pos, TerrainKDTrees, "WMRF", "0x033B2B66 key");
        WorldBinary.ReadPairList(data, ref pos, Points, "WMRF");

        if (pos != data.Length)
            throw new ResourceFormatException($"WMRF has {data.Length - pos} unexpected trailing bytes");
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The version was set to one this wrapper cannot read back.</exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (Version != SupportedVersion)
            throw new InvalidOperationException(
                $"WMRF can only be written as version 0x{SupportedVersion:X} (got 0x{Version:X})");

        long size = HeaderSize + WorldBinary.KeyListSize(Models) + WorldBinary.KeyListSize(WorldRoadPolygons) + MidSize +
                    WorldBinary.KeyListSize(TerrainKDTrees) + WorldBinary.PairListSize(Points);
        var buffer = WorldBinary.Allocate(size, "WMRF");
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], Version);
        int pos = HeaderSize;
        WorldBinary.WriteKeyList(span, ref pos, Models);
        WorldBinary.WriteKeyList(span, ref pos, WorldRoadPolygons);
        BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], Unknown1);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(pos + 4)..], Unknown2);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(pos + 8)..], Unknown3);
        WorldBinary.WriteKey(span[(pos + 12)..], TerrainKDTree);
        pos += MidSize;
        WorldBinary.WriteKeyList(span, ref pos, TerrainKDTrees);
        WorldBinary.WritePairList(span, ref pos, Points);
        return buffer;
    }
}
