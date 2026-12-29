// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1149-1179 (GEOMsFromOBJ) and lines 975-1147
// (GEOMsFromMS3D) turn a mesh file into GEOM objects. The morph builders use them as containers of positions,
// normals, vertex IDs, and for MS3D also of texture coordinates, bones, weights and tag values (MakeBGEO.cs lines
// 130-324). The GEOMs of GEOMsFromOBJ are no valid meshes: their UV arrays are null and their faces and bones are
// those of the reference mesh. MorphMaker never writes them to a file.
// Planned difference from legacy: the import gives this model of what the file holds, and no GEOM, so that no
// half-valid GEOM exists and the header data of the reference mesh, which the file does not hold, is not needed.

namespace TS4Tools.Morphs.Meshes;

/// <summary>
/// A mesh read from an OBJ or MS3D file for the morph builders: groups of vertices (position, normal, vertex ID,
/// and for MS3D also texture coordinates, bones, weights and the tag value) and faces.
/// </summary>
/// <remarks>
/// <see cref="MorphMeshImporter"/> makes one. The vertices of a group are in the order that TS4 MorphMaker gives its
/// GEOM, so that an index here is the vertex index of MorphMaker.
/// </remarks>
public sealed class MorphMesh
{
    /// <summary>The groups, in the order of MorphMaker (see <see cref="MorphMeshImporter"/>).</summary>
    public List<MorphMeshGroup> Groups { get; } = [];

    /// <summary>True when the file gives a vertex ID for each vertex; <see cref="MorphMeshVertex.VertexId"/> is then
    /// set for every vertex, and otherwise null for every vertex.</summary>
    public bool HasVertexIds { get; set; }
}

/// <summary>A group of a <see cref="MorphMesh"/>: one GEOM of MorphMaker.</summary>
/// <param name="name">The name of the group in the file.</param>
public sealed class MorphMeshGroup(string name)
{
    /// <summary>The name of the group in the file.</summary>
    public string Name { get; set; } = name;

    /// <summary>The vertices.</summary>
    public List<MorphMeshVertex> Vertices { get; } = [];

    /// <summary>The triangles, as indices into <see cref="Vertices"/>.</summary>
    public List<MorphMeshFace> Faces { get; } = [];

    /// <summary>
    /// The bone hashes that <see cref="MorphMeshVertex.BoneIndices"/> index: for MS3D the FNV-32 hash of the name
    /// of each joint, in joint order, the same for every group; for OBJ none.
    /// </summary>
    public List<uint> BoneHashes { get; } = [];
}

/// <summary>A vertex of a <see cref="MorphMeshGroup"/>.</summary>
public sealed class MorphMeshVertex
{
    /// <summary>The position.</summary>
    public Vector3 Position { get; set; }

    /// <summary>The normal.</summary>
    public Vector3 Normal { get; set; }

    /// <summary>The vertex ID, or null when the file has none (see <see cref="MorphMesh.HasVertexIds"/>).</summary>
    public uint? VertexId { get; set; }

    /// <summary>The texture coordinate as the MS3D file stores it (no flip), or null for OBJ.</summary>
    public Vector2? TextureCoordinate { get; set; }

    /// <summary>
    /// The four bone indices into <see cref="MorphMeshGroup.BoneHashes"/>, or null for OBJ. A joint that the file
    /// does not give is 0, as in the GEOM of MorphMaker; its weight is 0 unless the file gives a weight for it.
    /// </summary>
    public byte[]? BoneIndices { get; set; }

    /// <summary>The four weights of <see cref="BoneIndices"/>, each 0 to 255, or null for OBJ.</summary>
    public byte[]? BoneWeights { get; set; }

    /// <summary>The tag value, or null when the file has none (an MS3D file with vertex extras of subversion 3 has
    /// one).</summary>
    public uint? TagValue { get; set; }
}

/// <summary>A triangle of a <see cref="MorphMeshGroup"/>.</summary>
/// <param name="A">The index of the first vertex.</param>
/// <param name="B">The index of the second vertex.</param>
/// <param name="C">The index of the third vertex.</param>
public readonly record struct MorphMeshFace(int A, int B, int C);
