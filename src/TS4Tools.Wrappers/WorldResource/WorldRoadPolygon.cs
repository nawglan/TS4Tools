using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// One 3D polygon of a <see cref="WorldRoadPolysResource"/> (Sims4Studio "Items" entry): a list of vectors.
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for type 0x6F40796A (see <see cref="WorldRoadPolysResource"/>); this layout was
/// derived from game data only. Sims4Studio shows each item as an object holding a <c>Vectors</c> list, so the polygon
/// is its own type here: a field added to items by a later version can then be added without changing the type of
/// <see cref="WorldRoadPolysResource.Polygons"/>.</para>
/// <para>In the file a polygon is <c>uint32 pointCount, float[3][pointCount] vectors</c>; the count is recomputed from
/// <see cref="Vectors"/> on write.</para>
/// </remarks>
public sealed class WorldRoadPolygon
{
    /// <summary>Sims4Studio "Vectors": the polygon's 3D points, in file order.</summary>
    public List<MeshVector3> Vectors { get; } = [];
}
