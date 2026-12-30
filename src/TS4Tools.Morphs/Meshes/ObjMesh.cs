// Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 28-62 (the lists of the OBJ class and hasIDs,
// hasNormals), lines 635-683 (Group), 685-748 (Position), 750-832 (UV), 834-898 (Normal) and 900-981 (Face).
// The legacy classes Position, UV and Normal hold two or three floats each; this model stores them as Vector3
// and Vector2. The legacy Face holds three int[] points of up to three indices; this model stores them as ObjCorner.

namespace TS4Tools.Morphs.Meshes;

/// <summary>
/// A Wavefront OBJ mesh as TS4 MorphMaker reads and writes it: positions, texture coordinates, normals, the
/// vertex IDs that MorphMaker stores in <c>#vid</c> comments, and groups of triangles.
/// </summary>
/// <remarks>
/// <see cref="ObjReader"/> makes one from a file and <see cref="ObjWriter"/> writes one. The indices of a face
/// corner are 1-based, as in the file.
/// </remarks>
public sealed class ObjMesh
{
    /// <summary>The positions (<c>v</c> lines) in file order.</summary>
    public List<Vector3> Positions { get; } = [];

    /// <summary>
    /// The texture coordinates (<c>vt</c> lines) in file order, with the values as the file has them (no flip).
    /// </summary>
    public List<Vector2> TextureCoordinates { get; } = [];

    /// <summary>The normals (<c>vn</c> lines) in file order.</summary>
    public List<Vector3> Normals { get; } = [];

    /// <summary>
    /// The vertex IDs (<c>#vid</c> comment lines), one for each position in position order, or none.
    /// </summary>
    public List<uint> VertexIds { get; } = [];

    /// <summary>The groups (<c>g</c> or <c>o</c> lines) in the order of their first appearance.</summary>
    public List<ObjGroup> Groups { get; } = [];

    /// <summary>True when the mesh has vertex IDs.</summary>
    // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 54-57. Legacy combines the two tests with the
    // non-short-circuit '&', so a null list throws; here the list is never null.
    public bool HasVertexIds => VertexIds.Count > 0;

    /// <summary>True when the mesh has normals.</summary>
    // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 59-62
    public bool HasNormals => Normals.Count > 0;
}

/// <summary>A named group of triangles of an <see cref="ObjMesh"/>.</summary>
/// <param name="name">The name of the group: not empty, with no space, tab or line break.</param>
// Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 635-666. Legacy CompareTo (lines 668-682) serves
// OBJ.Sort, which belongs to the GEOM conversion and is not ported here.
public sealed class ObjGroup(string name)
{
    /// <summary>The name of the group. Legacy names a group that the file does not name "default".</summary>
    public string Name { get; set; } = name;

    /// <summary>The triangles of the group in file order.</summary>
    public List<ObjFace> Faces { get; } = [];
}

/// <summary>
/// One corner of a face: 1-based indices into <see cref="ObjMesh.Positions"/>,
/// <see cref="ObjMesh.TextureCoordinates"/> and <see cref="ObjMesh.Normals"/>. 0 means that the corner has
/// no such index (only allowed for the texture coordinate and the normal).
/// </summary>
/// <param name="Position">The 1-based index of the position.</param>
/// <param name="TextureCoordinate">The 1-based index of the texture coordinate, or 0 for none.</param>
/// <param name="Normal">The 1-based index of the normal, or 0 for none.</param>
// Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 943-954 (a point of three indices, 0 when absent)
public readonly record struct ObjCorner(int Position, int TextureCoordinate, int Normal);

/// <summary>A triangle of an <see cref="ObjGroup"/>.</summary>
/// <param name="A">The first corner.</param>
/// <param name="B">The second corner.</param>
/// <param name="C">The third corner.</param>
// Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 900-954
public readonly record struct ObjFace(ObjCorner A, ObjCorner B, ObjCorner C);
