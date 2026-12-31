// Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 437-488 (DeltaOBJ), 513-541 (TrianglesUV1), 135-181
// (GroupPointArray and PointArray, which MakeDMAP.cs lines 581-595 read for the texture area of the morph) and
// 983-1067 (GroupTriangle); legacy_references/TS4MorphMaker/src/Geometry.cs lines 144-152 and 507-511 (the Vector3
// equality with a tolerance of 0.00005 that "!= zero" uses).
//
// Planned differences from legacy:
// - MorphMaker throws an ApplicationException for meshes with another number of faces, or with other faces where the
//   normal counts differ (OBJ.cs lines 442-443 and 464-465), and an IndexOutOfRangeException or a
//   NullReferenceException for a face corner with no texture coordinate or normal, an index outside its list, or a
//   normal of the base mesh that no corner of the morph mesh gives a value (lines 466-477 and 532-535). Each of these
//   gives a MorphBuildException here, before the long sampling starts.
// - DeltaOBJ replaces the normal list of the morph mesh of the caller when the normal counts differ (line 471). The
//   port keeps the meshes as they are; the list is used for the delta only, so the result is the same.

using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Meshes;

namespace TS4Tools.Morphs.Deformers;

/// <summary>
/// The difference of a base mesh and a morph mesh, as TS4 MorphMaker's <c>OBJ.DeltaOBJ</c> makes it: the positions
/// and normals of the base minus those of the morph, the texture coordinates and faces of the base.
/// </summary>
internal sealed class DeltaMesh
{
    private DeltaMesh(Vector3[] positions, Vector2[] uvs, Vector3[] normals, List<List<ObjFace>> groups)
    {
        Positions = positions;
        TextureCoordinates = uvs;
        Normals = normals;
        Groups = groups;
    }

    /// <summary>Base minus morph for each position.</summary>
    internal Vector3[] Positions { get; }

    /// <summary>The texture coordinates of the base mesh.</summary>
    internal Vector2[] TextureCoordinates { get; }

    /// <summary>Base minus morph for each normal of the base mesh (see <see cref="Create"/>).</summary>
    internal Vector3[] Normals { get; }

    /// <summary>The faces of the base mesh, group by group.</summary>
    internal List<List<ObjFace>> Groups { get; }

    /// <summary>
    /// Makes the delta mesh. <paramref name="what"/> names the meshes in a message ("skin-tight" or "robe").
    /// </summary>
    /// <exception cref="MorphBuildException">The meshes cannot give a delta (see the planned differences).</exception>
    // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 437-488
    internal static DeltaMesh Create(ObjMesh baseMesh, ObjMesh morphMesh, string what)
    {
        var baseFaces = baseMesh.Groups.SelectMany(g => g.Faces).ToList();
        var morphFaces = morphMesh.Groups.SelectMany(g => g.Faces).ToList();
        if (baseFaces.Count != morphFaces.Count)
            throw Fail($"The base and morph {what} meshes have another number of faces: {baseFaces.Count} and {morphFaces.Count}.");

        // The caller checked that the position counts are the same (MakeDMAP.cs lines 282-286).
        var positions = new Vector3[baseMesh.Positions.Count];
        for (int i = 0; i < positions.Length; i++)
        {
            var b = baseMesh.Positions[i];
            var m = morphMesh.Positions[i];
            positions[i] = new Vector3(b.X - m.X, b.Y - m.Y, b.Z - m.Z);
        }

        var uvs = baseMesh.TextureCoordinates.ToArray();

        // With the same normal count the normals are paired by index. Else the normal of each morph corner is put at
        // the index of its position (lines 459-472), and paired with the base normal of that index.
        int normalCount = baseMesh.Normals.Count;
        Vector3[] morphNormals;
        if (normalCount == morphMesh.Normals.Count)
        {
            morphNormals = [.. morphMesh.Normals];
        }
        else
        {
            var placed = new Vector3?[normalCount];
            for (int i = 0; i < baseFaces.Count; i++)
            {
                if (!SortedPositions(baseFaces[i]).SequenceEqual(SortedPositions(morphFaces[i])))
                    throw Fail($"The base and morph {what} meshes have other faces: {Triangle(morphMesh, i)} of the morph mesh has other vertices than the same triangle of the base mesh.");
                foreach (var corner in Corners(morphFaces[i]))
                {
                    if (corner.Position < 1 || corner.Position > normalCount)
                        throw Fail($"The base and morph {what} meshes have another number of normals ({normalCount} and {morphMesh.Normals.Count}), and the position index {corner.Position} of {Triangle(morphMesh, i)} of the morph mesh is not an index of a base normal.");
                    if (corner.Normal < 1 || corner.Normal > morphMesh.Normals.Count)
                        throw Fail($"The normal index {corner.Normal} of {Triangle(morphMesh, i)} of the morph {what} mesh is not an index of one of its {morphMesh.Normals.Count} normals.");
                    placed[corner.Position - 1] = morphMesh.Normals[corner.Normal - 1];
                }
            }

            morphNormals = new Vector3[normalCount];
            for (int i = 0; i < normalCount; i++)
            {
                morphNormals[i] = placed[i]
                    ?? throw Fail($"The base and morph {what} meshes have another number of normals ({normalCount} and {morphMesh.Normals.Count}), and no face corner of the morph mesh gives a normal for the base normal {i + 1}.");
            }
        }

        var normals = new Vector3[normalCount];
        for (int i = 0; i < normalCount; i++)
        {
            var b = baseMesh.Normals[i];
            var m = morphNormals[i];
            normals[i] = new Vector3(b.X - m.X, b.Y - m.Y, b.Z - m.Z);
        }

        // Every base corner is read by TrianglesUV1 and PointArray: its position, texture coordinate and normal.
        for (int face = 0; face < baseFaces.Count; face++)
        {
            foreach (var corner in Corners(baseFaces[face]))
            {
                if (corner.Position < 1 || corner.Position > positions.Length)
                    throw Fail($"The position index {corner.Position} of {Triangle(baseMesh, face)} of the base {what} mesh is not an index of one of its {positions.Length} positions.");
                if (corner.TextureCoordinate < 1 || corner.TextureCoordinate > uvs.Length)
                    throw Fail($"The texture coordinate index {corner.TextureCoordinate} of {Triangle(baseMesh, face)} of the base {what} mesh is not an index of one of its {uvs.Length} texture coordinates. Export the mesh with texture coordinates.");
                if (corner.Normal < 1 || corner.Normal > normalCount)
                    throw Fail($"The normal index {corner.Normal} of {Triangle(baseMesh, face)} of the base {what} mesh is not an index of one of its {normalCount} normals. Export the mesh with normals.");
            }
        }

        var groups = baseMesh.Groups.Select(g => g.Faces.ToList()).ToList();
        return new DeltaMesh(positions, uvs, normals, groups);
    }

    /// <summary>
    /// The UV1 triangles of the faces on the map, group by group, as <c>OBJ.TrianglesUV1</c> gives them. A face with a
    /// corner left of the map (texture coordinate U below 0.5) is left out.
    /// </summary>
    // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 513-541
    internal List<UvTriangle> TrianglesUV1(float mapWidth, float mapHeight)
    {
        var result = new List<UvTriangle>();
        var points = new Vector2[3];
        var deltaPositions = new Vector3[3];
        var deltaNormals = new Vector3[3];
        foreach (var group in Groups)
        {
            foreach (var face in group)
            {
                bool drop = false;
                int j = 0;
                foreach (var corner in Corners(face))
                {
                    var uv = TextureCoordinates[corner.TextureCoordinate - 1];
                    float x = (float)(((uv.X * 2d) - 1d) * mapWidth);
                    if (x < 0f)
                    {
                        drop = true;
                        j++;
                        continue;
                    }

                    float y = uv.Y * mapHeight;
                    points[j] = new Vector2(x, y);
                    deltaPositions[j] = Positions[corner.Position - 1];
                    deltaNormals[j] = Normals[corner.Normal - 1];
                    j++;
                }

                if (!drop)
                    result.Add(new UvTriangle(points, deltaPositions, deltaNormals));
            }
        }

        return result;
    }

    /// <summary>
    /// The texture coordinates of the points of the mesh whose position delta or normal delta is not zero: for each
    /// group, the first corner of each position index, as <c>OBJ.PointArray</c> gives the points.
    /// </summary>
    // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 135-181 (a point per position index and group, the
    // first corner that names it), read by MakeDMAP.cs lines 586-595.
    internal IEnumerable<Vector2> ChangedPointTextureCoordinates()
    {
        var seen = new HashSet<int>();
        foreach (var group in Groups)
        {
            seen.Clear();
            foreach (var face in group)
            {
                foreach (var corner in Corners(face))
                {
                    if (!seen.Add(corner.Position))
                        continue;
                    if (!IsAlmostZero(Positions[corner.Position - 1]) || !IsAlmostZero(Normals[corner.Normal - 1]))
                        yield return TextureCoordinates[corner.TextureCoordinate - 1];
                }
            }
        }
    }

    /// <summary>The "== zero" of MorphMaker's Vector3: each component within 0.00005 of 0.</summary>
    // Source: legacy_references/TS4MorphMaker/src/Geometry.cs lines 144-152 and 507-511. A NaN component is not zero.
    internal static bool IsAlmostZero(Vector3 v) =>
        AlmostEquals(v.X, 0f) && AlmostEquals(v.Y, 0f) && AlmostEquals(v.Z, 0f);

    /// <summary>The "==" of MorphMaker's Vector3 (Geometry.cs lines 144-152).</summary>
    internal static bool AlmostEqual(Vector3 a, Vector3 b) =>
        AlmostEquals(a.X, b.X) && AlmostEquals(a.Y, b.Y) && AlmostEquals(a.Z, b.Z);

    // Source: legacy_references/TS4MorphMaker/src/Geometry.cs lines 507-511
    private static bool AlmostEquals(float f1, float f2)
    {
        const float Epsilon = 0.00005f;
        return Math.Abs(f1 - f2) < Epsilon;
    }

    private static ObjCorner[] Corners(ObjFace face) => [face.A, face.B, face.C];

    // The triangle of the index in the list of all faces (MorphMaker's FaceArray, OBJ.cs lines 102-113) as the
    // messages of the library name it: "triangle 3 of group 2 ('top')", both counted from 1.
    private static string Triangle(ObjMesh mesh, int index)
    {
        for (int g = 0; g < mesh.Groups.Count; g++)
        {
            if (index < mesh.Groups[g].Faces.Count)
                return MessageText.Format($"triangle {index + 1} of {MessageText.Group(g + 1, mesh.Groups[g].Name)}");
            index -= mesh.Groups[g].Faces.Count;
        }

        throw new ArgumentOutOfRangeException(nameof(index));
    }

    // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 909-912 (facePositionListSorted)
    private static int[] SortedPositions(ObjFace face)
    {
        int[] p = [face.A.Position, face.B.Position, face.C.Position];
        Array.Sort(p);
        return p;
    }

    private static MorphBuildException Fail(ref InvariantText message) => new(message.ToStringAndClear());
}

/// <summary>
/// A face on the map: the three points in pixels and the position and normal deltas of its corners. MorphMaker's
/// <c>OBJ.GroupTriangle</c> with its <c>Triangle2D</c>.
/// </summary>
// Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 983-1040 and Geometry.cs lines 732-799. The group number
// of legacy is left out: MakeDMAP.cs reads it only into DeltaPoint.group, which nothing reads.
internal sealed class UvTriangle
{
    internal UvTriangle(Vector2[] points, Vector3[] positions, Vector3[] normals)
    {
        P1 = points[0];
        P2 = points[1];
        P3 = points[2];
        Position1 = positions[0];
        Position2 = positions[1];
        Position3 = positions[2];
        Normal1 = normals[0];
        Normal2 = normals[1];
        Normal3 = normals[2];
    }

    internal Vector2 P1 { get; }

    internal Vector2 P2 { get; }

    internal Vector2 P3 { get; }

    internal Vector3 Position1 { get; }

    internal Vector3 Position2 { get; }

    internal Vector3 Position3 { get; }

    internal Vector3 Normal1 { get; }

    internal Vector3 Normal2 { get; }

    internal Vector3 Normal3 { get; }

    internal Vector2 Point(int i) => i switch { 0 => P1, 1 => P2, _ => P3 };

    internal Vector3 Position(int i) => i switch { 0 => Position1, 1 => Position2, _ => Position3 };

    internal Vector3 Normal(int i) => i switch { 0 => Normal1, 1 => Normal2, _ => Normal3 };

    /// <summary>
    /// Whether the point is inside the triangle, with a padding of 0.0001, and the barycentric weights of the point.
    /// </summary>
    // Source: legacy_references/TS4MorphMaker/src/Geometry.cs lines 787-799. The float arithmetic is the same, step
    // by step, so that the weights have the same bits.
    internal bool PointInUV1Triangle(Vector2 p, out float w1, out float w2, out float w3)
    {
        const float Padding = 0.0001f;
        const float Lowval = 0f - Padding;
        const float Highval = 1f + Padding;
        float denominator = ((P2.Y - P3.Y) * (P1.X - P3.X)) + ((P3.X - P2.X) * (P1.Y - P3.Y));
        w1 = (((P2.Y - P3.Y) * (p.X - P3.X)) + ((P3.X - P2.X) * (p.Y - P3.Y))) / denominator;
        w2 = (((P3.Y - P1.Y) * (p.X - P3.X)) + ((P1.X - P3.X) * (p.Y - P3.Y))) / denominator;
        w3 = 1f - w1 - w2;
        return Lowval <= w1 && w1 <= Highval && Lowval <= w2 && w2 <= Highval && Lowval <= w3 && w3 <= Highval;
    }
}
