// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1960-1987 (AddIDNumbers), with isBase (lines 246-249),
// insertVertexIDinFormatList (lines 1989-2014, ported as GeomBlock.AddVertexIds) and IsEqual (lines 3364-3368).
// The caller of MorphMaker is NumberGEOM_button_Click (MakeBGEO.cs lines 340-366): it numbers a GEOM, saves it, and
// writes an OBJ and an MS3D of it with the adult rig. The dialogs, the save and the choice of the rig belong to the
// WinForms caller and are not ported: a caller of this library numbers the GEOM, saves it, and exports it with
// GeomMeshExporter and the rig of its choice.

using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Morphs.Meshes;

/// <summary>
/// The vertex-ID tool of TS4 MorphMaker: it gives each vertex of a base GEOM mesh a vertex ID, the number that a
/// BGEO morph uses to find the vertex.
/// </summary>
/// <remarks>
/// <para>The tool of MorphMaker numbers a GEOM, then saves it and writes an OBJ and an MS3D of it, to be used as the
/// base mesh of a BGEO morph. This class does the numbering only. To do the rest, save the GEOM with its resource,
/// and call <see cref="GeomMeshExporter.ToObj"/> (with vertex IDs) and <see cref="GeomMeshExporter.ToMs3d"/> with the
/// rig of the age and species of the mesh. MorphMaker always takes the adult rig there, which is wrong for a mesh of
/// another age.</para>
/// </remarks>
public static class GeomVertexIds
{
    /// <summary>
    /// Gives each vertex of a base mesh a vertex ID and returns the next free number. A vertex whose position and
    /// normal are equal to those of an earlier vertex (each axis within 0.0001, the texture coordinates are not
    /// compared) takes the ID of the first such vertex; every other vertex takes the next number, from
    /// <paramref name="start"/> on (a negative start counts as 0).
    /// </summary>
    /// <param name="geom">The GEOM. When it has no VertexID entry, the entry is added (see
    /// <see cref="GeomBlock.AddVertexIds"/>); when it has one, every ID is replaced.</param>
    /// <param name="start">The first number.</param>
    /// <returns>The number after the last one given: the start number of the next mesh.</returns>
    /// <exception cref="ArgumentException"><see cref="GeomBlock.GetVertexIdState"/> gives a state that the tool
    /// refuses (<see cref="GeomVertexIdStates.CanNumber"/> is false: a new block, 3 vertex formats or fewer, or no
    /// VertexID entry and more than one weights entry), or a vertex has no position or no normal. The message says
    /// which. The GEOM is not changed. Call <see cref="GeomBlock.GetVertexIdState"/> first to branch on the state.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The numbers would pass <see cref="int.MaxValue"/>.</exception>
    /// <remarks>
    /// <para>Legacy compares each vertex with every earlier vertex. Planned difference from legacy: a grid of the
    /// positions gives the same first match in about linear time (<see cref="ToleranceGrid"/> gives the proof), so
    /// a body mesh of tens of thousands of vertices is numbered at once.</para>
    /// <para>Legacy computes the next number in an int with no check, so a start number near
    /// <see cref="int.MaxValue"/> wraps to negative numbers, which it stores as large IDs. Planned difference from
    /// legacy: such a start is refused, and nothing is changed.</para>
    /// <para>Legacy throws a NullReferenceException for a mesh with no normals. Planned difference from legacy: an
    /// <see cref="ArgumentException"/> that says which vertex.</para>
    /// </remarks>
    // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1960-1987
    public static int AddIdNumbers(GeomBlock geom, int start)
    {
        ArgumentNullException.ThrowIfNull(geom);

        // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1962-1963. GeomBlock.GetVertexIdState is the one
        // rule of the format lists that take vertex IDs, which GeomBlock.AddVertexIds uses too. It comes first, so that
        // nothing is changed and the caller gets an ArgumentException for the argument.
        var state = geom.GetVertexIdState();
        if (!GeomVertexIdStates.CanNumber(state))
            throw new ArgumentException(geom.DescribeVertexIdState(), nameof(geom));

        var vertices = geom.Vertices?.Vertices ?? [];
        var positions = new Vector3[vertices.Count];
        var normals = new Vector3[vertices.Count];
        for (int i = 0; i < vertices.Count; i++)
        {
            var p = vertices[i].Position
                ?? throw MessageText.ArgumentError($"Vertex {i + 1} of the GEOM has no position.", nameof(geom));
            var n = vertices[i].Normal
                ?? throw MessageText.ArgumentError($"Vertex {i + 1} of the GEOM has no normal.", nameof(geom));
            positions[i] = new Vector3(p.X, p.Y, p.Z);
            normals[i] = new Vector3(n.X, n.Y, n.Z);
        }

        uint[] ids = Number(positions, normals, start, out int next);

        // Source: legacy_references/TS4MorphMaker/src/GEOM.cs line 1963
        if (state == GeomVertexIdState.CanAddVertexIdEntry)
            geom.AddVertexIds();

        // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1321-1322, 1474-1475 and 1985. Legacy keeps one ID
        // for each vertex and writes it at each VertexID entry, so a GEOM with two such entries gets the ID in both.
        for (int i = 0; i < vertices.Count; i++)
        {
            foreach (var element in vertices[i].Elements)
            {
                if (element is VertexIDElement id)
                    id.Id = ids[i];
            }
        }

        return next;
    }

    /// <summary>The IDs of AddIDNumbers for the positions and normals, and the next free number.</summary>
    // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1964-1984
    internal static uint[] Number(Vector3[] positions, Vector3[] normals, int start, out int next)
    {
        var ids = new uint[positions.Length];
        long nextNumber = Math.Max(0, start);
        var grid = new ToleranceGrid();
        for (int i = 0; i < positions.Length; i++)
        {
            int current = i;
            int j = grid.FindFirst(positions[i], k =>
                ToleranceGrid.IsEqual(positions[current], positions[k]) &&
                ToleranceGrid.IsEqual(normals[current], normals[k]));
            if (j >= 0)
            {
                ids[i] = ids[j];
            }
            else
            {
                // Legacy stores the number and then adds 1, so the number returned must fit in an int too.
                if (nextNumber >= int.MaxValue)
                    // No actual value: the exception would add it to the message in the current culture, and the
                    // message gives the number.
                    throw new ArgumentOutOfRangeException(
                        nameof(start),
                        MessageText.Format($"The vertex IDs from {Math.Max(0, start)} on would pass {int.MaxValue}. Give a smaller start."));
                ids[i] = (uint)nextNumber;
                nextNumber++;
            }

            grid.Add(i, positions[i]);
        }

        next = (int)nextNumber;
        return ids;
    }
}
