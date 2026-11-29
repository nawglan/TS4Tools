using TS4Tools.Resources;
using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// World road polys resource (Sims4Studio "WorldRoadPolysResource", magic <c>WRPR</c>, Extensions.txt tag <c>WRPR</c>): a
/// 3D bounding box, a list of 3D polygons (vector lists) and, from version 2, a list of 2D point runs.
/// Type ID: 0x6F40796A
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type;
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 143 only lists it as <c>WRPR .bnry</c>.
/// The layout was derived from game data alone.</para>
/// <para>Names follow Sims4Studio, whose dump shows <c>Bounds</c> (<c>Min</c>/<c>Max</c>, held here as
/// <see cref="BoundsMin"/> and <see cref="BoundsMax"/>), <c>Items</c> (each item a <c>Vectors</c> list; held here as
/// <see cref="Polygons"/>, a list of <see cref="WorldRoadPolygon"/>) and the version 2 data as <c>List2</c> and
/// <c>List3</c>. Both were empty in the dumped resource (version 2, 600 bytes of 3D data followed by two zero counts), so Sims4Studio gives no
/// field names for them; the 2D data keeps the neutral structure and names found in game data
/// (<see cref="PointGroups"/> of <see cref="WorldRoadPolysPointGroup"/>), where Sims4Studio's "List2" corresponds to the
/// shared 2D point array (the first version 2 count) and "List3" to the records (the second count). That pairing is an
/// inference from the order of the two counts, not something the dump shows. Byte order and field order were taken
/// from game data.</para>
/// <para>Verified against game data: 7,340 resources, 2,314 of version 1 and 5,026 of version 2. A Python parse and
/// re-serialise of this layout is byte-identical for all of them and consumes every byte. In every resource the
/// bounding box equals the componentwise extent of all 3D points (all zero when there are none), the 2D runs are
/// contiguous and in record order, and each record's 2D box equals the extent of its run. Resources of type
/// 0x78C8BCE4 (<see cref="WorldManifestResource"/>) reference WRPR resources by key. What the polygons describe is not
/// established, so they keep neutral names.</para>
/// <code>
/// char[4] "WRPR", uint32 version (1 or 2),
/// float[3] boundsMin, float[3] boundsMax,        // S4S Bounds Min, Max
/// uint32 polygonCount, (uint32 pointCount, float[3][pointCount] vectors)[polygonCount],   // S4S Items[].Vectors
/// -- version 2 only --
/// uint32 pointCount2, uint32 recordCount,        // S4S List2, List3
/// float[2][pointCount2] points2,
/// (float[2] min, float[2] max, uint32 start, uint32 count, uint32 unknown1)[recordCount]
/// </code>
/// <para>The 2D records are exposed as <see cref="WorldRoadPolysPointGroup"/>s that own their run of <c>points2</c>; the shared
/// point count and each record's start and count are recomputed on write. Data whose runs are not contiguous in
/// record order, or do not cover the point array exactly, cannot be represented that way and is refused. The bounding
/// boxes are stored as read so that any input round-trips; <see cref="UpdateBounds"/> recomputes them after an edit
/// (for all 7,340 game resources it reproduces the stored boxes bit for bit).</para>
/// <para>Other versions have no verified layout and are refused, on read and on write. Writing version 1 with 2D
/// records is refused. Truncated or over-long data is refused.</para>
/// </remarks>
public sealed class WorldRoadPolysResource : TypedResource
{
    /// <summary>Type ID for WRPR resources.</summary>
    public const uint TypeId = 0x6F40796A;

    /// <summary>The first version found in game data (no 2D records).</summary>
    public const uint Version1 = 1;

    /// <summary>The second version found in game data (adds the 2D records).</summary>
    public const uint Version2 = 2;

    /// <summary>The magic <c>WRPR</c>, read as a little-endian uint32.</summary>
    public const uint Magic = 0x52505257;

    private const int HeaderSize = 36;      // magic + version + 6 floats + list count
    private const int Version2HeadSize = 8; // point count + record count
    private const int RecordSize = 28;      // 4 floats + start + count + unknown1

    /// <summary>Format version (1 or 2).</summary>
    public uint Version { get; set; } = Version2;

    /// <summary>Sims4Studio "Bounds" Min: minimum corner of the 3D box (the extent of all <see cref="Polygons"/> in game data).</summary>
    public MeshVector3 BoundsMin { get; set; }

    /// <summary>Sims4Studio "Bounds" Max: maximum corner of the 3D box (the extent of all <see cref="Polygons"/> in game data).</summary>
    public MeshVector3 BoundsMax { get; set; }

    /// <summary>Sims4Studio "Items": the 3D polygons, each with its vectors (Sims4Studio "Vectors"), in file order (meaning not established).</summary>
    public List<WorldRoadPolygon> Polygons { get; } = [];

    /// <summary>The 2D records with their point runs, in file order (version 2 only; Sims4Studio "List2"/"List3", whose fields it does not name).</summary>
    public List<WorldRoadPolysPointGroup> PointGroups { get; } = [];

    /// <inheritdoc/>
    public WorldRoadPolysResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <summary>
    /// Sets <see cref="BoundsMin"/> and <see cref="BoundsMax"/> to the extent of all points in
    /// <see cref="Polygons"/> (all zero when there are none), and calls <see cref="WorldRoadPolysPointGroup.UpdateBounds"/> on
    /// every record, matching what game data holds.
    /// </summary>
    public void UpdateBounds()
    {
        bool any = false;
        float minX = 0, minY = 0, minZ = 0, maxX = 0, maxY = 0, maxZ = 0;
        foreach (var polygon in Polygons)
        {
            foreach (var p in polygon.Vectors)
            {
                if (!any)
                {
                    (minX, minY, minZ, maxX, maxY, maxZ) = (p.X, p.Y, p.Z, p.X, p.Y, p.Z);
                    any = true;
                    continue;
                }

                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.Z < minZ) minZ = p.Z;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
                if (p.Z > maxZ) maxZ = p.Z;
            }
        }

        BoundsMin = new MeshVector3(minX, minY, minZ);
        BoundsMax = new MeshVector3(maxX, maxY, maxZ);
        foreach (var group in PointGroups)
            group.UpdateBounds();
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"WRPR data too short: {data.Length} bytes");

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (magic != Magic)
            throw new ResourceFormatException($"WRPR magic 0x{magic:X8} is not 'WRPR'");

        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (Version != Version1 && Version != Version2)
            throw new UnsupportedResourceVersionException("WRPR", Version, Version2,
                $"WRPR version 0x{Version:X} has no verified layout (only 0x1 and 0x2 are supported)");

        int pos = 8;
        BoundsMin = MeshVector3.Read(data, ref pos);
        BoundsMax = MeshVector3.Read(data, ref pos);

        Polygons.Clear();
        PointGroups.Clear();

        // Every count comes from the file: check it against the bytes that remain before sizing a list.
        uint storedListCount = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;
        int listCount = CountGuard.Check(storedListCount, data.Length - pos, 4, "WRPR point list");
        Polygons.Capacity = listCount;
        for (int i = 0; i < listCount; i++)
        {
            WorldBinary.Need(data, pos, 4, "WRPR", "point list count");
            uint storedPoints = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
            pos += 4;
            int points = CountGuard.Check(storedPoints, data.Length - pos, MeshVector3.Size, "WRPR 3D point");
            var polygon = new WorldRoadPolygon();
            polygon.Vectors.Capacity = points;
            for (int j = 0; j < points; j++)
                polygon.Vectors.Add(MeshVector3.Read(data, ref pos));
            Polygons.Add(polygon);
        }

        if (Version == Version2)
            pos = ParseGroups(data, pos);

        if (pos != data.Length)
            throw new ResourceFormatException($"WRPR has {data.Length - pos} unexpected trailing bytes");
    }

    private int ParseGroups(ReadOnlySpan<byte> data, int pos)
    {
        WorldBinary.Need(data, pos, Version2HeadSize, "WRPR", "version 2 counts");
        uint storedPointCount = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        uint storedRecordCount = BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 4)..]);
        pos += Version2HeadSize;

        int pointCount = CountGuard.Check(storedPointCount, data.Length - pos, MeshVector2.Size, "WRPR 2D point");
        int pointsStart = pos;
        pos += pointCount * MeshVector2.Size;
        int recordCount = CountGuard.Check(storedRecordCount, data.Length - pos, RecordSize, "WRPR record");

        PointGroups.Capacity = recordCount;
        int next = 0;
        for (int i = 0; i < recordCount; i++)
        {
            var group = new WorldRoadPolysPointGroup
            {
                BoundsMin = MeshVector2.Read(data, ref pos),
                BoundsMax = MeshVector2.Read(data, ref pos),
            };
            uint start = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 4)..]);
            group.Unknown1 = BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 8)..]);
            pos += 12;

            // The runs are contiguous in all game data; any other arrangement cannot be written back unchanged.
            if (start != next || count > (uint)(pointCount - next))
                throw new ResourceFormatException(
                    $"WRPR record {i} covers points {start}+{count}, expected a run starting at {next} " +
                    $"within {pointCount} points");

            int pointPos = pointsStart + next * MeshVector2.Size;
            group.Points.Capacity = (int)count;
            for (int j = 0; j < count; j++)
                group.Points.Add(MeshVector2.Read(data, ref pointPos));
            next += (int)count;
            PointGroups.Add(group);
        }

        if (next != pointCount)
            throw new ResourceFormatException(
                $"WRPR records cover {next} of {pointCount} 2D points");
        return pos;
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    /// The version is unsupported, version 1 holds 2D records, a polygon or record is null, or the data would be too
    /// large to write.
    /// </exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (Version != Version1 && Version != Version2)
            throw new InvalidOperationException(
                $"WRPR can only be written as version 1 or 2 (got 0x{Version:X})");
        if (Version == Version1 && PointGroups.Count != 0)
            throw new InvalidOperationException("WRPR version 1 has no 2D records to hold the point groups");
        WorldBinary.ThrowIfAnyNull(Polygons, "WRPR", "polygon");
        WorldBinary.ThrowIfAnyNull(PointGroups, "WRPR", "point group");

        long size = HeaderSize;
        foreach (var polygon in Polygons)
            size += 4 + (long)polygon.Vectors.Count * MeshVector3.Size;
        long pointCount = 0;
        if (Version == Version2)
        {
            size += Version2HeadSize + (long)PointGroups.Count * RecordSize;
            foreach (var group in PointGroups)
                pointCount += group.Points.Count;
            size += (long)pointCount * MeshVector2.Size;
        }

        var buffer = WorldBinary.Allocate(size, "WRPR");
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], Version);
        int pos = 8;
        BoundsMin.Write(span, ref pos);
        BoundsMax.Write(span, ref pos);
        BinaryPrimitives.WriteInt32LittleEndian(span[pos..], Polygons.Count);
        pos += 4;
        foreach (var polygon in Polygons)
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[pos..], polygon.Vectors.Count);
            pos += 4;
            foreach (var point in polygon.Vectors)
                point.Write(span, ref pos);
        }

        if (Version == Version2)
        {
            BinaryPrimitives.WriteInt32LittleEndian(span[pos..], (int)pointCount);
            BinaryPrimitives.WriteInt32LittleEndian(span[(pos + 4)..], PointGroups.Count);
            pos += Version2HeadSize;
            foreach (var group in PointGroups)
                foreach (var point in group.Points)
                    point.Write(span, ref pos);

            int start = 0;
            foreach (var group in PointGroups)
            {
                group.BoundsMin.Write(span, ref pos);
                group.BoundsMax.Write(span, ref pos);
                BinaryPrimitives.WriteInt32LittleEndian(span[pos..], start);
                BinaryPrimitives.WriteInt32LittleEndian(span[(pos + 4)..], group.Points.Count);
                BinaryPrimitives.WriteUInt32LittleEndian(span[(pos + 8)..], group.Unknown1);
                pos += 12;
                start += group.Points.Count;
            }
        }

        return buffer;
    }
}
