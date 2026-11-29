using TS4Tools.Resources;
using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// Camera manifest resource (Sims4Studio "CameraManifestResource", magic <c>CMRF</c>): three unknown values, a terrain
/// KD-tree key (type 0x033B2B66), a list of such keys and, from version 2, a list of model keys and a list of points.
/// Type ID: 0x656322B7
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it. Keys are stored in the "ITG"
/// order legacy uses (e.g. legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs
/// lines 106-124). The layout was derived from game data alone.</para>
/// <para>Names follow Sims4Studio, whose dump lists <c>U1</c>, <c>U2</c>, <c>U3</c>, <c>TerrainKDTreeReference</c>,
/// <c>TerrainKDTreeList</c>, <c>Models</c> and <c>Points</c>; Sims4Studio type 0x033B2B66 is a terrain KD-tree. Byte order
/// and field order were taken from game data (the file order matches the JSON order here). <see cref="Unknown1"/>,
/// <see cref="Unknown2"/> and <see cref="Unknown3"/> are Sims4Studio "U1", "U2" and "U3". The key and key list that
/// Sims4Studio calls <c>TerrainKDTreeReference</c> and <c>TerrainKDTreeList</c> are named <see cref="TerrainKDTree"/>
/// and <see cref="TerrainKDTrees"/> here, matching the same-shaped fields of <see cref="WorldManifestResource"/>.</para>
/// <para>Verified against game data: 90 resources (all distinct), 6 of version 1 and 84 of version 2. A Python parse
/// and re-serialise of this layout is byte-identical for all of them and consumes every byte. In all 90:
/// <see cref="Unknown1"/> is 7; <see cref="TerrainKDTree"/> has type 0x033B2B66 and group 0, and in 89 of 90 the resource's
/// own instance; every <see cref="TerrainKDTrees"/> key has type 0x033B2B66 and group 0. In all 84 version 2 resources
/// <see cref="Models"/> holds MODL keys (type 0x01661233) with the same instances, in the same order, as
/// <see cref="TerrainKDTrees"/>, and <see cref="Points"/> has the same count (the values look like world coordinates,
/// multiples of 128, but this is not established). <see cref="Unknown2"/> and <see cref="Unknown3"/> vary with no
/// evident relation to the list counts.</para>
/// <code>
/// char[4] "CMRF", uint32 version (1 or 2),
/// uint32 unknown1, uint32 unknown2, uint32 unknown3,   // S4S U1, U2, U3
/// key terrainKDTree,                                 // S4S TerrainKDTreeReference
/// uint32 count, key[count] terrainKDTrees,            // S4S TerrainKDTreeList
/// -- version 2 only --
/// uint32 count, key[count] models,
/// uint32 count, float[2][count] points
/// key = (uint64 instance, uint32 type, uint32 group)
/// </code>
/// <para>The part from <c>unknown1</c> to <c>terrainKDTrees</c> has the same shape as the middle of
/// <see cref="WorldManifestResource"/> (type 0x78C8BCE4), and both read it with the same <see cref="WorldBinary"/>
/// helpers. Each list count is recomputed on write from its list; the three version 2 lists are not forced to the same
/// length.</para>
/// <para>Other versions have no verified layout and are refused, on read and on write. Writing version 1 with models
/// or float pairs is refused. Truncated or over-long data is refused.</para>
/// </remarks>
public sealed class CameraManifestResource : TypedResource
{
    /// <summary>Type ID for CMRF resources.</summary>
    public const uint TypeId = 0x656322B7;

    /// <summary>The first version found in game data (no model or float pair lists).</summary>
    public const uint Version1 = 1;

    /// <summary>The second version found in game data (adds the model and float pair lists).</summary>
    public const uint Version2 = 2;

    /// <summary>The magic <c>CMRF</c>, read as a little-endian uint32.</summary>
    public const uint Magic = 0x46524D43;

    private const int HeaderSize = 36; // magic + version + three uint32 + one key

    /// <summary>Format version (1 or 2).</summary>
    public uint Version { get; set; } = Version2;

    /// <summary>Sims4Studio "U1": first unknown value (7 in all game data).</summary>
    public uint Unknown1 { get; set; }

    /// <summary>Sims4Studio "U2": second unknown value.</summary>
    public uint Unknown2 { get; set; }

    /// <summary>Sims4Studio "U3": third unknown value.</summary>
    public uint Unknown3 { get; set; }

    /// <summary>Sims4Studio "TerrainKDTreeReference" (named as in <see cref="WorldManifestResource.TerrainKDTree"/>): a key of type 0x033B2B66 (terrain KD-tree), almost always with this resource's own instance in game data.</summary>
    public ResourceKey TerrainKDTree { get; set; }

    /// <summary>Sims4Studio "TerrainKDTreeList" (named as in <see cref="WorldManifestResource.TerrainKDTrees"/>): keys of type 0x033B2B66 (all game data), in file order.</summary>
    public List<ResourceKey> TerrainKDTrees { get; } = [];

    /// <summary>Sims4Studio "Models": model keys (type 0x01661233 in all game data), in file order (version 2 only).</summary>
    public List<ResourceKey> Models { get; } = [];

    /// <summary>Sims4Studio "Points": float pairs, one per model in all game data (version 2 only; meaning not established).</summary>
    public List<MeshVector2> Points { get; } = [];

    /// <inheritdoc/>
    public CameraManifestResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"CMRF data too short: {data.Length} bytes");

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (magic != Magic)
            throw new ResourceFormatException($"CMRF magic 0x{magic:X8} is not 'CMRF'");

        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (Version != Version1 && Version != Version2)
            throw new UnsupportedResourceVersionException("CMRF", Version, Version2,
                $"CMRF version 0x{Version:X} has no verified layout (only 0x1 and 0x2 are supported)");

        Unknown1 = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
        Unknown2 = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        Unknown3 = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);
        TerrainKDTree = WorldBinary.ReadKey(data[20..]);

        int pos = HeaderSize;
        WorldBinary.ReadKeyList(data, ref pos, TerrainKDTrees, "CMRF", "0x033B2B66 key");
        Models.Clear();
        Points.Clear();
        if (Version == Version2)
        {
            WorldBinary.ReadKeyList(data, ref pos, Models, "CMRF", "model");
            WorldBinary.ReadPairList(data, ref pos, Points, "CMRF");
        }

        if (pos != data.Length)
            throw new ResourceFormatException($"CMRF has {data.Length - pos} unexpected trailing bytes");
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The version is unsupported or version 1 holds version 2 lists.</exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (Version != Version1 && Version != Version2)
            throw new InvalidOperationException(
                $"CMRF can only be written as version 1 or 2 (got 0x{Version:X})");
        if (Version == Version1 && (Models.Count != 0 || Points.Count != 0))
            throw new InvalidOperationException("CMRF version 1 has no model or float pair lists to hold the values");

        long size = HeaderSize + WorldBinary.KeyListSize(TerrainKDTrees);
        if (Version == Version2)
            size += WorldBinary.KeyListSize(Models) + WorldBinary.PairListSize(Points);

        var buffer = WorldBinary.Allocate(size, "CMRF");
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], Version);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], Unknown1);
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], Unknown2);
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], Unknown3);
        WorldBinary.WriteKey(span[20..], TerrainKDTree);
        int pos = HeaderSize;
        WorldBinary.WriteKeyList(span, ref pos, TerrainKDTrees);
        if (Version == Version2)
        {
            WorldBinary.WriteKeyList(span, ref pos, Models);
            WorldBinary.WritePairList(span, ref pos, Points);
        }

        return buffer;
    }
}
