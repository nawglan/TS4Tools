// Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 437-488 (DeltaOBJ), 513-541 (TrianglesUV1), 135-181
// (GroupPointArray and PointArray, which MakeDMAP.cs lines 581-595 read for the texture area of the morph) and
// 983-1067 (GroupTriangle); legacy_references/TS4MorphMaker/src/Geometry.cs lines 144-152 and 507-511 (the Vector3
// equality with a tolerance of 0.00005 that "!= zero" uses).
//
// Planned differences from legacy:
// - MorphMaker throws an ApplicationException for meshes with another number of faces, or with other faces where the
//   normal counts differ (OBJ.cs lines 442-443 and 464-465), and an IndexOutOfRangeException or a
//   NullReferenceException for a face corner with no texture coordinate or normal, or an index outside its list
//   (lines 466-477 and 532-535). Each of these gives a MorphBuildException here, before the long sampling starts. When
//   the meshes also have another number of groups, the message says so: the morph mesh must hold every group of the
//   base mesh (issue #405: a morph exported with one LOD group of four).
// - The normal delta of each face corner. MorphMaker subtracts the morph normals from the base normals by the index
//   of the normal (lines 473-478). With another normal count it first puts the normal of each morph corner at the
//   index of its POSITION (lines 459-472), so it mixes two index spaces: the result is right only when base normal i
//   belongs to position i. With the same normal count it assumes that the morph numbers its normals as the base does,
//   which a 3D program that exports the morph again often does not keep. Both give the wrong normal delta where that
//   does not hold. Here the delta of a base normal is that normal minus the normal of the morph corner that belongs to
//   a base corner that uses it: the corner of the same face with the same position, after the check of the reference
//   that the faces have the same positions (facePositionListSorted, lines 464-465). When several corners use one base
//   normal and their morph corners have other normals (a morph that a 3D program exported with split normals), the
//   last corner in face order wins: MorphMaker overwrites the normal of a position in that order (line 469), so the
//   result is MorphMaker's wherever MorphMaker is right (normal i of the base belongs to position i, as in the base
//   meshes that MorphMaker exports, or both meshes number the normals alike). Only when the faces do not have the same
//   positions and the normal counts are the same are the normals paired by index as in MorphMaker: no corner of the
//   morph is known to belong to a base corner then.
// - A base normal that no corner uses: MorphMaker throws a NullReferenceException for it with another normal count.
//   No corner reads it, so the port does not refuse it.
// - DeltaOBJ replaces the normal list of the morph mesh of the caller when the normal counts differ (line 471). The
//   port keeps the meshes as they are.
// - A face corner a little left of the seam (see TrianglesUV1 and SeamTolerance).

using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Meshes;

namespace TS4Tools.Morphs.Deformers;

/// <summary>
/// The difference of a base mesh and a morph mesh, as TS4 MorphMaker's <c>OBJ.DeltaOBJ</c> makes it: the positions
/// and normals of the base minus those of the morph, the texture coordinates and faces of the base.
/// </summary>
internal sealed class DeltaMesh
{
    /// <summary>
    /// How far left of the seam (texture coordinate U 0.5), in pixels, a face corner may lie and still count as a corner
    /// on the seam. See <see cref="TrianglesUV1"/>.
    /// </summary>
    internal const float SeamTolerance = 0.5f;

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

    /// <summary>
    /// Base minus morph for each normal of the base mesh (see <see cref="Create"/>). A normal that no base corner uses
    /// is 0: nothing reads it.
    /// </summary>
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
            throw Fail($"The base and morph {what} meshes have another number of faces: {baseFaces.Count} and {morphFaces.Count}.{GroupHint(baseMesh, morphMesh)}");

        // The caller checked that the position counts are the same (MakeDMAP.cs lines 282-286).
        var positions = new Vector3[baseMesh.Positions.Count];
        for (int i = 0; i < positions.Length; i++)
        {
            var b = baseMesh.Positions[i];
            var m = morphMesh.Positions[i];
            positions[i] = new Vector3(b.X - m.X, b.Y - m.Y, b.Z - m.Z);
            // Planned difference from legacy: MorphMaker takes each difference (OBJ.cs DeltaOBJ). The readers refuse
            // a number that is not finite, but two finite numbers of opposite sign can differ by more than a float
            // holds, and a mesh that a program makes can hold any value. One such difference makes the range of the
            // map infinite, and then no byte of the map decodes to a number. DeformerMapEncoder refuses every map
            // with such a range or delta. This check comes first, so that the message names the vertex.
            if (!IsFinite(positions[i]))
                throw Fail($"Vertex {i + 1} of the base and morph {what} meshes: the difference of its positions is not a finite number. Correct the coordinates of that vertex in both meshes.");
        }

        var uvs = baseMesh.TextureCoordinates.ToArray();

        // Every base corner is read by TrianglesUV1 and PointArray: its position, texture coordinate and normal.
        int normalCount = baseMesh.Normals.Count;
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

        // The faces correspond when each has the positions of the same face of the base (OBJ.cs lines 464-465).
        int otherFace = -1;
        for (int i = 0; i < baseFaces.Count && otherFace < 0; i++)
        {
            if (!SortedPositions(baseFaces[i]).SequenceEqual(SortedPositions(morphFaces[i])))
                otherFace = i;
        }

        var normals = new Vector3[normalCount];
        if (otherFace < 0)
        {
            // In face order, so that a later corner overwrites an earlier one (the order of OBJ.cs lines 461-470).
            for (int i = 0; i < baseFaces.Count; i++)
                PairCorners(baseMesh, morphMesh, baseFaces[i], morphFaces[i], i, what, normals);
        }
        else if (normalCount == morphMesh.Normals.Count)
        {
            // No corner of the morph is known to belong to a base corner: the normals are paired by index, as in
            // MorphMaker (lines 473-478).
            for (int i = 0; i < normalCount; i++)
            {
                normals[i] = Subtract(baseMesh.Normals[i], morphMesh.Normals[i]);
                // Planned difference from legacy, as for the positions above.
                if (!IsFinite(normals[i]))
                    throw Fail($"Normal {i + 1} of the base and morph {what} meshes: the difference of the two normals is not a finite number. Correct those normals.");
            }
        }
        else
        {
            throw Fail($"The base and morph {what} meshes have other faces: {Triangle(morphMesh, otherFace)} of the morph mesh has other vertices than the same triangle of the base mesh.");
        }

        var groups = baseMesh.Groups.Select(g => g.Faces.ToList()).ToList();
        return new DeltaMesh(positions, uvs, normals, groups);
    }

    // The normal deltas of the base normals of the three corners of a base face: base normal minus the normal of the
    // morph corner with the same position. A face that names a position more than once pairs its corners in order.
    private static void PairCorners(
        ObjMesh baseMesh, ObjMesh morphMesh, ObjFace baseFace, ObjFace morphFace, int face, string what, Vector3[] normals)
    {
        var baseCorners = Corners(baseFace);
        var morphCorners = Corners(morphFace);
        Span<bool> taken = stackalloc bool[3];
        for (int k = 0; k < 3; k++)
        {
            int m = 0;
            while (taken[m] || morphCorners[m].Position != baseCorners[k].Position)
                m++; // the sorted positions are the same, so a corner is found
            taken[m] = true;
            var corner = morphCorners[m];
            if (corner.Normal < 1 || corner.Normal > morphMesh.Normals.Count)
                throw Fail($"The normal index {corner.Normal} of {Triangle(morphMesh, face)} of the morph {what} mesh is not an index of one of its {morphMesh.Normals.Count} normals.");
            int n = baseCorners[k].Normal - 1;
            normals[n] = Subtract(baseMesh.Normals[n], morphMesh.Normals[corner.Normal - 1]);
            // Planned difference from legacy, as for the positions in Create.
            if (!IsFinite(normals[n]))
                throw Fail($"Normal {n + 1} of the base {what} mesh and normal {corner.Normal} of the morph {what} mesh, at {Triangle(morphMesh, face)}: their difference is not a finite number. Correct those normals.");
        }
    }

    /// <summary>
    /// A sentence for a message about another number of vertices or faces when the meshes also have another number of
    /// groups, else an empty text.
    /// </summary>
    internal static string GroupHint(ObjMesh baseMesh, ObjMesh morphMesh) =>
        baseMesh.Groups.Count == morphMesh.Groups.Count
            ? string.Empty
            : MessageText.Format($" The base mesh has {baseMesh.Groups.Count} groups and the morph mesh {morphMesh.Groups.Count}: the morph mesh must hold every group of the base mesh.");

    private static Vector3 Subtract(Vector3 b, Vector3 m) => new(b.X - m.X, b.Y - m.Y, b.Z - m.Z);

    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    /// <summary>
    /// The UV1 triangles of the faces on the map, group by group, as <c>OBJ.TrianglesUV1</c> gives them. A face with a
    /// corner left of the map (texture coordinate U below 0.5) is left out, except a corner on the seam (see the
    /// remarks).
    /// </summary>
    /// <remarks>
    /// Planned difference from legacy: MorphMaker leaves out every face with a corner at x &lt; 0 (OBJ.cs lines
    /// 526-531). A reader of the map takes the column of a vertex from the absolute value of its second texture
    /// coordinate (MorphMaker's previewer, PreviewControl.cs lines 641-648: x = (int)(|MapWidth * u1| - MinCol - 0.5)),
    /// as the map holds one half of a body that the other half mirrors. The vertices of the centre line of a mesh can
    /// have two copies, one for each half of the texture, and the copy of a half can lie a float step on the wrong side
    /// of the seam. The base mesh of the adult horse that MorphMaker exports (ahBodyComplete, issue #410) has its 28
    /// copies at U = 0.5 + 1.01E-06 and 0.5 - 1.01E-06, and the right half of the body uses the copies at
    /// 0.5 - 1.01E-06 (x = -0.001 pixels in a map of 512): MorphMaker leaves out all faces of the right half at the
    /// centre line, its map has no data in columns 0 to 12, and a reader gives those vertices no delta (the dip down the
    /// centre of the neck of the report). Here a corner at most <see cref="SeamTolerance"/> pixels left of the seam is
    /// put at its mirror image |x|, where a reader reads it, and its face is kept. Half a pixel keeps the corner in the
    /// column 0 of the reader and is far wider than the float error that the data shows (a thousandth of a pixel),
    /// and a face of the left half with a corner further left is still left out.
    /// </remarks>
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
                    if (x < -SeamTolerance)
                    {
                        drop = true;
                        j++;
                        continue;
                    }

                    // A corner on the seam is read at its mirror image (see the remarks).
                    x = Math.Abs(x);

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
