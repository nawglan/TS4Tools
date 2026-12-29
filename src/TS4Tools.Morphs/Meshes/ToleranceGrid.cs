// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 3364-3368 (IsEqual: |x - y| < 1e-4 in float), used
// by position.Equals (lines 2194-2197), normal.Equals (lines 2273-2276) and uv.Equals (lines 2346-2349), which
// AddIDNumbers (lines 1960-1987) and the vertex split of GEOMsFromMS3D (lines 1039-1063, vertexData.Equals at lines
// 2057-2060) call. Legacy finds the first earlier vertex that is equal with a scan of every earlier vertex.
//
// Planned difference from legacy: the scan is O(n^2). This grid gives the same first match, in about linear time
// for points that are spread out or that match an early point. The proof that the result is the same for every
// input:
// - Equal values within the tolerance need |fl(a - b)| < e on each axis, with e = 1e-4f. The float subtraction
//   rounds to nearest, which is monotone, and e is a float, so |a - b| >= e would give |fl(a - b)| >= e. So the real
//   difference is below e < 1e-4 on each axis.
// - The cell of a coordinate a is floor(a / c) with c = 2e-4, computed in double. For |a| <= MaxCoordinate (1e6),
//   a / c <= 5e9, and the double division errs by at most 5e9 * 2^-53 < 1e-6. Two coordinates that differ by less
//   than 1e-4 have real quotients that differ by less than 0.5, so the computed quotients differ by less than 1, and
//   their cells by at most 1.
// - So every point that can be equal to a query point lies in one of the 27 cells around the cell of the query. A
//   point with a coordinate outside +-MaxCoordinate, NaN or infinite, has no cell: it is in a list that every query
//   reads, and a query point with such a coordinate reads every point. The caller tests each candidate with the
//   legacy comparison and takes the smallest index that passes, which is the first match of the legacy scan.
// - Each list (a cell, the list of points with no cell, the list of all points) holds its indices in ascending
//   order, whatever the order of the adds. So the first index of a list that passes is the smallest one of that
//   list that passes, and the scan of a list stops there, as the legacy scan stops at its first match (GEOM.cs
//   lines 1970-1976 and 1047-1054: break). The scan of a list also stops at the first index that is not below the
//   best index found in an earlier list, because no later index of the list can be smaller. The smallest of the
//   results of the lists is the smallest index of all candidates that passes.
//
// Cost. A query reads at most 27 cells and the list with no cell. With many points at one position that match
// each other, each query stops at the first one: linear in all. Points at one position (or within one cell and
// its neighbours) that do not match each other, because their normals or texture coordinates differ, still cost
// one comparison each for every later query, so n such points cost O(n^2) comparisons, as in legacy (which costs
// that for every input). For the MS3D import, each corner adds at most one point, so n is at most the number of
// corners of a group: 3 * 65,535 = 196,605, because a group lists at most 65,535 triangles. The sum over all groups
// has the same bound, because a model has at most 65,535 triangles and MorphMeshImporter refuses a model that lists
// a triangle twice. For GeomVertexIds, n is the vertex count of the GEOM. An add into a list that is not at its end
// moves the later indices of that list (List.Insert), at most n moves of an int for each add: O(n^2) when many
// points of one cell come in descending order (in the MS3D import, a slot is filled at the first corner of its
// vertex), and nothing when the indices come in ascending order, as in GeomVertexIds.

namespace TS4Tools.Morphs.Meshes;

/// <summary>
/// The comparison of TS4 MorphMaker for two floats, and a grid of points that gives the candidates for the first
/// point that is equal to a query point within that tolerance.
/// </summary>
internal sealed class ToleranceGrid
{
    /// <summary>The tolerance of the legacy comparison.</summary>
    public const float Epsilon = 1e-4f;

    // The largest coordinate that gets a cell; see the proof at the top of the file.
    private const double MaxCoordinate = 1e6;

    // The size of a cell: twice the tolerance.
    private const double CellSize = 2e-4;

    private readonly Dictionary<(long X, long Y, long Z), List<int>> _cells = [];
    private readonly List<int> _noCell = [];
    private readonly List<int> _all = [];

    /// <summary>True when the two floats differ by less than the tolerance, as legacy IsEqual.</summary>
    // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 3364-3368
    public static bool IsEqual(float x, float y) => MathF.Abs(x - y) < Epsilon;

    /// <summary>True when every axis of the two vectors is equal within the tolerance (legacy position.Equals).</summary>
    // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 2194-2197 and 2273-2276
    public static bool IsEqual(Vector3 a, Vector3 b) => IsEqual(a.X, b.X) && IsEqual(a.Y, b.Y) && IsEqual(a.Z, b.Z);

    /// <summary>True when both axes of the two vectors are equal within the tolerance (legacy uv.Equals).</summary>
    // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 2346-2349
    public static bool IsEqual(Vector2 a, Vector2 b) => IsEqual(a.X, b.X) && IsEqual(a.Y, b.Y);

    /// <summary>Adds a point with its index. Each index is added at most once, in any order.</summary>
    public void Add(int index, Vector3 position)
    {
        InsertSorted(_all, index);
        if (CellOf(position) is { } cell)
        {
            if (!_cells.TryGetValue(cell, out var list))
            {
                list = [];
                _cells[cell] = list;
            }

            InsertSorted(list, index);
        }
        else
        {
            InsertSorted(_noCell, index);
        }
    }

    // Keeps the list in ascending order (see the proof at the top of the file). An index above the last one, the
    // case of indices that are added in order, is appended at once.
    private static void InsertSorted(List<int> list, int index)
    {
        if (list.Count == 0 || list[^1] < index)
        {
            list.Add(index);
            return;
        }

        int at = list.BinarySearch(index);
        list.Insert(at < 0 ? ~at : at, index);
    }

    /// <summary>
    /// The smallest index of a point that the grid holds and that <paramref name="matches"/> accepts, or -1. Each
    /// point that can be equal to <paramref name="position"/> within the tolerance is offered to
    /// <paramref name="matches"/>, and some others are.
    /// </summary>
    public int FindFirst(Vector3 position, Func<int, bool> matches)
    {
        int best;
        if (CellOf(position) is not { } cell)
        {
            best = First(_all, matches, int.MaxValue);
            return best == int.MaxValue ? -1 : best;
        }

        best = First(_noCell, matches, int.MaxValue);
        for (long dx = -1; dx <= 1; dx++)
        {
            for (long dy = -1; dy <= 1; dy++)
            {
                for (long dz = -1; dz <= 1; dz++)
                {
                    if (_cells.TryGetValue((cell.X + dx, cell.Y + dy, cell.Z + dz), out var list))
                        best = First(list, matches, best);
                }
            }
        }

        return best == int.MaxValue ? -1 : best;
    }

    // The smallest index of the list below 'best' that matches, else 'best'. The list is in ascending order, so the
    // scan stops at the first match and at the first index that is not below 'best'.
    private static int First(List<int> list, Func<int, bool> matches, int best)
    {
        foreach (int index in list)
        {
            if (index >= best)
                break;
            if (matches(index))
                return index;
        }

        return best;
    }

    private static (long X, long Y, long Z)? CellOf(Vector3 p)
    {
        if (!InRange(p.X) || !InRange(p.Y) || !InRange(p.Z))
            return null;
        return (Cell(p.X), Cell(p.Y), Cell(p.Z));
    }

    private static bool InRange(float value) => Math.Abs((double)value) <= MaxCoordinate;

    private static long Cell(float value) => (long)Math.Floor(value / CellSize);
}
