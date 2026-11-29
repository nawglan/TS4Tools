using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// One record of the version 2 tail of a <see cref="WorldRoadPolysResource"/>: a 2D bounding box, an unknown 32-bit value and a
/// run of 2D points.
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for type 0x6F40796A (see <see cref="WorldRoadPolysResource"/>); this layout was
/// derived from game data only. Sims4Studio shows the version 2 tail of the resource only as "List2" and "List3" (empty in its dump) and names no fields, so the names here are neutral.</para>
/// <para>In the file each record stores its box, the start index and count of its run in a point array shared by all
/// records, and <see cref="Unknown1"/>. In all game data the runs are contiguous and in record order, so the start and
/// count are recomputed on write from <see cref="Points"/>. The box equals the extent of the run's points in all game
/// data, but it is stored as read (not recomputed) so that any input round-trips; call <see cref="UpdateBounds"/>
/// after editing the points. <see cref="Unknown1"/> takes 15 distinct values in game data (for example 0xDE081DBD and
/// 0x48896D1C) and has no evident meaning.</para>
/// </remarks>
public sealed class WorldRoadPolysPointGroup
{
    /// <summary>Minimum corner of the record's 2D box (the extent of <see cref="Points"/> in game data).</summary>
    public MeshVector2 BoundsMin { get; set; }

    /// <summary>Maximum corner of the record's 2D box (the extent of <see cref="Points"/> in game data).</summary>
    public MeshVector2 BoundsMax { get; set; }

    /// <summary>A 32-bit value of unknown meaning (possibly a hash; not verified).</summary>
    public uint Unknown1 { get; set; }

    /// <summary>The points of this record, in file order.</summary>
    public List<MeshVector2> Points { get; } = [];

    /// <summary>
    /// Sets <see cref="BoundsMin"/> and <see cref="BoundsMax"/> to the componentwise extent of <see cref="Points"/>,
    /// or to (0, 0) when there are none.
    /// </summary>
    public void UpdateBounds()
    {
        if (Points.Count == 0)
        {
            BoundsMin = MeshVector2.Zero;
            BoundsMax = MeshVector2.Zero;
            return;
        }

        float minX = Points[0].X, minY = Points[0].Y, maxX = minX, maxY = minY;
        for (int i = 1; i < Points.Count; i++)
        {
            var p = Points[i];
            if (p.X < minX) minX = p.X;
            if (p.Y < minY) minY = p.Y;
            if (p.X > maxX) maxX = p.X;
            if (p.Y > maxY) maxY = p.Y;
        }

        BoundsMin = new MeshVector2(minX, minY);
        BoundsMax = new MeshVector2(maxX, maxY);
    }
}
