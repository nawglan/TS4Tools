// Source: legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/GEOM.cs lines 122-177 (baseline 0x0C layout; legacy
// has no 0x0D-0x0F code). The lists below are derived from Sims 4 Studio field names plus byte analysis verified
// against the game data of December 2026: vertex stitches walk all 6,919 version 0x0D, 58,832 version 0x0E and
// 111,658 version 0x0F GEOMs to the TGI list exactly; geometry states walk all 111,658 version 0x0F GEOMs (32 carry
// entries). s4pi accepts only versions 0x05 and 0x0C (GEOM.cs lines 128-130), so TS4 MorphMaker is the only
// reference for the versions 0x0D-0x0F: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1343-1381 (read order),
// 1181-1212, 1520-1527, 2829-2840, 2906-2910, 2985-3023 and 3081-3088 (the entry types).
// GeomGeometryState mirrors the legacy MLOD GeometryState element (MLOD.cs lines 83-140).

namespace TS4Tools.Wrappers.MeshChunks;

/// <summary>
/// A vertex stitch entry (GEOM version 0x0D and later), named "VertexStitches" by Sims 4 Studio.
/// Serialized as uint32 <see cref="Index"/> followed by uint16 <see cref="VertId"/> (6 bytes).
/// TS4 MorphMaker calls this entry <c>SeamStitch</c> (legacy_references/TS4MorphMaker/src/GEOM.cs lines 2893-2900):
/// the seam type is <c>VertId &gt;&gt; 12</c> and the seam index is <c>VertId &amp; 0xFFF</c>.
/// </summary>
public sealed class GeomVertexStitch
{
    /// <summary>Size in bytes when serialized.</summary>
    public const int Size = 6;

    /// <summary>"Index" in the Sims 4 Studio dump.</summary>
    public uint Index { get; set; }

    /// <summary>"VertID" in the Sims 4 Studio dump.</summary>
    public ushort VertId { get; set; }

    /// <summary>Creates an empty vertex stitch.</summary>
    public GeomVertexStitch()
    {
    }

    /// <summary>Creates a vertex stitch with the specified values.</summary>
    public GeomVertexStitch(uint index, ushort vertId)
    {
        Index = index;
        VertId = vertId;
    }

    /// <summary>Reads a vertex stitch from the span.</summary>
    public static GeomVertexStitch Read(ReadOnlySpan<byte> data, ref int position)
    {
        var stitch = new GeomVertexStitch
        {
            Index = BinaryPrimitives.ReadUInt32LittleEndian(data[position..]),
            VertId = BinaryPrimitives.ReadUInt16LittleEndian(data[(position + 4)..]),
        };
        position += Size;
        return stitch;
    }

    /// <summary>Writes the vertex stitch to a binary writer.</summary>
    public void Write(BinaryWriter writer)
    {
        writer.Write(Index);
        writer.Write(VertId);
    }
}

/// <summary>
/// List of vertex stitches (GEOM version 0x0D and later): int32 count followed by the entries. It sits between
/// the UV stitch list (<see cref="GeomUnknownThingList"/>) and the slot ray intersection list
/// (<see cref="GeomUnknownThing2List"/>).
/// </summary>
public sealed class GeomVertexStitchList
{
    private readonly List<GeomVertexStitch> _stitches = [];

    /// <summary>The entries in this list.</summary>
    public IReadOnlyList<GeomVertexStitch> Stitches => _stitches;

    /// <summary>Number of entries.</summary>
    public int Count => _stitches.Count;

    /// <summary>Creates an empty list.</summary>
    public GeomVertexStitchList()
    {
    }

    /// <summary>Creates a list with the specified entries.</summary>
    public GeomVertexStitchList(IEnumerable<GeomVertexStitch> stitches)
    {
        _stitches.AddRange(stitches);
    }

    /// <summary>Reads the list from the span.</summary>
    public static GeomVertexStitchList Read(ReadOnlySpan<byte> data, ref int position)
    {
        int count = GeomReadGuard.ReadCount(data, ref position, GeomVertexStitch.Size, "vertex stitch");

        var list = new GeomVertexStitchList();
        for (int i = 0; i < count; i++)
        {
            list._stitches.Add(GeomVertexStitch.Read(data, ref position));
        }

        return list;
    }

    /// <summary>Writes the list to a binary writer.</summary>
    public void Write(BinaryWriter writer)
    {
        writer.Write(_stitches.Count);
        foreach (var stitch in _stitches)
        {
            stitch.Write(writer);
        }
    }
}

/// <summary>
/// A geometry state (GEOM version 0x0F and later), listed as "GeometryStates" by Sims 4 Studio. The 20-byte
/// layout and the field names follow the legacy MLOD GeometryState element (MLOD.cs lines 83-140): uint32 name
/// hash, then int32 start index, min vertex index, vertex count and primitive count. Game data matches this
/// reading (a state covering a whole mesh has vertex count = vertices and primitive count = indices / 3).
/// </summary>
public sealed class GeomGeometryState
{
    /// <summary>Size in bytes when serialized.</summary>
    public const int Size = 20;

    /// <summary>State name hash. TS4 MorphMaker calls the entry <c>State</c>.</summary>
    public uint Name { get; set; }

    /// <summary>First index of the state.</summary>
    public int StartIndex { get; set; }

    /// <summary>Lowest vertex index used by the state.</summary>
    public int MinVertexIndex { get; set; }

    /// <summary>Number of vertices used by the state.</summary>
    public int VertexCount { get; set; }

    /// <summary>Number of primitives (triangles) in the state.</summary>
    public int PrimitiveCount { get; set; }

    /// <summary>Creates an empty geometry state.</summary>
    public GeomGeometryState()
    {
    }

    /// <summary>Creates a geometry state with the specified values.</summary>
    public GeomGeometryState(uint name, int startIndex, int minVertexIndex, int vertexCount, int primitiveCount)
    {
        Name = name;
        StartIndex = startIndex;
        MinVertexIndex = minVertexIndex;
        VertexCount = vertexCount;
        PrimitiveCount = primitiveCount;
    }

    /// <summary>Reads a geometry state from the span.</summary>
    public static GeomGeometryState Read(ReadOnlySpan<byte> data, ref int position)
    {
        var s = data[position..];
        var state = new GeomGeometryState(
            BinaryPrimitives.ReadUInt32LittleEndian(s),
            BinaryPrimitives.ReadInt32LittleEndian(s[4..]),
            BinaryPrimitives.ReadInt32LittleEndian(s[8..]),
            BinaryPrimitives.ReadInt32LittleEndian(s[12..]),
            BinaryPrimitives.ReadInt32LittleEndian(s[16..]));
        position += Size;
        return state;
    }

    /// <summary>Writes the geometry state to a binary writer.</summary>
    public void Write(BinaryWriter writer)
    {
        writer.Write(Name);
        writer.Write(StartIndex);
        writer.Write(MinVertexIndex);
        writer.Write(VertexCount);
        writer.Write(PrimitiveCount);
    }
}

/// <summary>
/// List of geometry states (GEOM version 0x0F and later): int32 count followed by the entries. It follows the
/// bone hash list, directly before the TGI list.
/// </summary>
public sealed class GeomGeometryStateList
{
    private readonly List<GeomGeometryState> _states = [];

    /// <summary>The entries in this list.</summary>
    public IReadOnlyList<GeomGeometryState> States => _states;

    /// <summary>Number of entries.</summary>
    public int Count => _states.Count;

    /// <summary>Creates an empty list.</summary>
    public GeomGeometryStateList()
    {
    }

    /// <summary>Creates a list with the specified entries.</summary>
    public GeomGeometryStateList(IEnumerable<GeomGeometryState> states)
    {
        _states.AddRange(states);
    }

    /// <summary>Reads the list from the span.</summary>
    public static GeomGeometryStateList Read(ReadOnlySpan<byte> data, ref int position)
    {
        int count = GeomReadGuard.ReadCount(data, ref position, GeomGeometryState.Size, "geometry state");

        var list = new GeomGeometryStateList();
        for (int i = 0; i < count; i++)
        {
            list._states.Add(GeomGeometryState.Read(data, ref position));
        }

        return list;
    }

    /// <summary>Writes the list to a binary writer.</summary>
    public void Write(BinaryWriter writer)
    {
        writer.Write(_states.Count);
        foreach (var state in _states)
        {
            state.Write(writer);
        }
    }
}
