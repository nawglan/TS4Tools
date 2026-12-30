// Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 349-392 and MS3D.cs lines 425-634 take an array of GEOMs
// and a separate array of group names (groupnames[m]); MakeDMAP.cs lines 77-90 joins two GEOMs into one with
// GEOM.AppendMesh (GEOM.cs lines 1791-1958) before the export.
// Planned difference from legacy: a group carries its name, so a name cannot be missing, and it carries the GEOMs
// that make one group of the output, so the export joins them without building a joined GEOM.

using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Morphs.Meshes;

/// <summary>
/// One group of an exported mesh file: a name and the GEOM meshes that make it. Several meshes are joined into
/// one group, as TS4 MorphMaker joins the body and the head with <c>GEOM.AppendMesh</c> before it exports a body.
/// </summary>
public sealed class GeomMeshGroup
{
    /// <summary>Creates a group.</summary>
    /// <param name="name">The name of the group in the file.</param>
    /// <param name="blocks">The meshes of the group, at least one, in the order in which they are joined.</param>
    /// <exception cref="ArgumentException">No mesh is given, or a mesh is null.</exception>
    public GeomMeshGroup(string name, params IEnumerable<GeomBlock> blocks)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(blocks);
        Name = name;
        Blocks = [.. blocks];
        if (Blocks.Count == 0)
            throw new ArgumentException("A group needs at least one GEOM.", nameof(blocks));
        for (int i = 0; i < Blocks.Count; i++)
        {
            if (Blocks[i] is null)
                throw MessageText.ArgumentError($"GEOM {i + 1} of the group '{MessageText.Quote(name)}' is null.", nameof(blocks));
        }
    }

    /// <summary>The name of the group in the file.</summary>
    public string Name { get; }

    /// <summary>The meshes of the group, in the order in which they are joined.</summary>
    public IReadOnlyList<GeomBlock> Blocks { get; }
}
