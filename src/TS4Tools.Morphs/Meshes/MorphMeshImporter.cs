// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1149-1179 (GEOMsFromOBJ) with OBJ.cs lines 135-168
// (GroupPointArray), 606-609 (Sort), 668-682 (Group.CompareTo) and 1069-1161 (Point: equal and ordered by the
// position index); GEOM.cs lines 975-1147 (GEOMsFromMS3D) with vertexData.Equals (lines 2057-2060), IsEqual (lines
// 3364-3368), MS3D.Joint.JointName (MS3D.cs line 942) with TrimUnprintable (lines 1306-1337), and FNVhash.FNV32
// (FNV.cs lines 64-75: ASCII bytes of the lower-case text), which FnvHash.Fnv32 gives.
//
// The caller in MorphMaker is BGEOgo_button_Click (MakeBGEO.cs lines 130-324). After the import of a morph OBJ it
// drops an empty first group when the morph has one group more than the base mesh, and sorts the groups by vertex
// count when they are not in decreasing order ("Blender weirdness", lines 183-203). These fix-ups compare the base
// and the morph mesh, which the import of one file does not know, so they belong to the BGEO builder
// (BlendGeometry/BlendGeometryBuilder.cs) and are not done here. The import keeps a group with no face, so that the
// builder can find it.
//
// Planned differences from legacy:
// - The result is a MorphMesh, not GEOM objects (see MorphMesh.cs). The reference mesh of legacy gives the GEOMs
//   their header, shader, TGI list and vertex formats, and in GEOMsFromOBJ also their faces and bones; nothing of
//   the positions, normals, IDs, texture coordinates, bones, weights or tag values depends on it, so it is not an
//   argument. The vertex formats of the reference mesh decide in legacy whether the GEOM reports vertex IDs; here
//   MorphMesh.HasVertexIds says whether the file has them.
// - OBJ faces. Legacy keeps the faces of the reference mesh. The import gives the faces of the file, each corner
//   mapped to the vertex of its position index.
// - OBJ texture coordinates. Legacy reads the texture coordinate of every corner and throws for a corner without
//   one; the GEOM does not keep it. The import does not need it and takes a corner without one.
// - OBJ normals. Legacy throws an IndexOutOfRangeException for a corner without a normal. The import throws a
//   MeshFileException that names the group and the triangle.
// - OBJ group order. Legacy sorts the group list of the OBJ object in place with List.Sort (OBJ.cs lines 606-609),
//   which is not stable: groups with the same LOD can change their order. The sort of both MorphMaker builds
//   (net4.8 and net6.0-windows, ArraySortHelper) handles 2 and 3 items with compare-and-swap steps (lo with mid,
//   lo with hi, mid with hi for 3), sorts 4 to 16 items by insertion, and more items with introsort. The steps for 3
//   items are not stable: "a_lod1", "b_lod1", "c_lod0" gives c, b, a in MorphMaker. The step for 2 items and the
//   insertion sort are stable, and above 16 items the order of equal LODs depends on the pivots. The import sorts a
//   copy with a stable sort (OrderBy), so groups with the same LOD always keep their file order ("a_lod1",
//   "b_lod1", "c_lod0" gives c, a, b), which is what a user expects and does not depend on the sort of a runtime.
//   The order can differ from MorphMaker only for 3 groups or more than 16 groups, and only when some groups have
//   the same LOD. The import does not change the ObjMesh.
// - MS3D groups that list one triangle more than once (in two groups, or twice in one group). Legacy imports the
//   triangle again for each listing (GEOM.cs lines 1012-1074 walk GroupFaceIndices of each group), so 256 groups
//   that each list 65,535 triangles make it hold 256 times the triangles of the file. The MS3D export of MorphMaker
//   lists each triangle in one group, one time (MS3D.cs lines 556-558: each new triangle gets the next index), and so
//   does GeomMeshExporter. The import refuses such a model with a MeshFileException that
//   names the triangle and the groups. Legacy reads the triangles of a group from the list of the group only, and
//   never compares it with Ms3dTriangle.GroupIndex: apart from the read and the write of the triangle, only
//   MS3D.GroupVertexRange (MS3D.cs line 105) reads that byte, and only GroupNumberOfVertices calls that, which
//   nothing calls. So the import does not require that the two agree. Ms3dReader and Ms3dWriter still
//   read and write such a model with the same bytes: the lists are a valid MS3D file, and only the import
//   refuses them.
// - Speed. GroupPointArray tests each corner with List.Contains, and GEOMsFromMS3D finds the vertices of a group
//   with a scan of every face for every vertex and finds a vertex with List.IndexOf. The import uses a map, which
//   gives the same vertices in the same order. The search for an equal vertex when a vertex is split uses
//   ToleranceGrid, which gives the same first match as the scan of legacy.
// - MS3D values that legacy cannot read: legacy throws for a vertex extra with no tag value or no vertex ID (and for
//   a model with no extras). The import gives null for each. A weight in percent above 100 makes legacy wrap
//   (byte)Math.Round(w / 100 * 255); the import gives 255.
// - MS3D joint indices 128 to 254 (Ms3dRules.IsJointIndex): legacy reads them as negative and gives joint 0; the
//   import gives the joint.
// - TrimUnprintable reads the 32 chars that a UTF-8 BinaryReader gives for a name field. The import decodes the 32
//   bytes of the field as UTF-8, which gives the same chars for a field of ASCII bytes (every name that MorphMaker
//   and MilkShape write). For a field with another byte legacy reads more than 32 bytes and every later field of
//   the file at a wrong place, so no hash of legacy exists to match.
// - FNV32 lower-cases the name in the culture of the system; FnvHash.Fnv32 in the invariant culture. They differ
//   only in a Turkish culture, where legacy hashes an 'I' as '?'.

using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.Morphs.Meshes;

/// <summary>
/// Reads an OBJ or MS3D mesh as TS4 MorphMaker reads a base or morph mesh for a morph.
/// </summary>
/// <remarks>
/// <para>An OBJ group gives one vertex for each position that its faces use, in the order of the position index,
/// with the normal of the first corner that uses it and the vertex ID of the position. The groups are sorted by the
/// LOD in their name (<c>lod0</c> or <c>LOD0</c> to <c>lod3</c> or <c>LOD3</c>; a name without one first), and keep
/// their file order otherwise.</para>
/// <para>An MS3D group gives one vertex for each vertex that its triangles use, in vertex order. A vertex whose
/// triangles give it another normal or texture coordinate (more than 0.0001 apart on an axis) is split: the
/// corner takes an earlier vertex of the group that is equal within that tolerance, or a new vertex at the end of
/// the group with the ID, bones and tag value of the file vertex. The MS3D groups keep their file order. A model
/// that lists a triangle more than once (in two groups or twice in one group) is refused.</para>
/// </remarks>
public static class MorphMeshImporter
{
    /// <summary>Makes the morph mesh of an OBJ mesh.</summary>
    /// <param name="obj">The OBJ mesh, for example from <see cref="ObjReader"/>.</param>
    /// <returns>The mesh.</returns>
    /// <exception cref="MeshFileException">A corner names no position or no normal, or the number of vertex IDs is
    /// neither 0 nor the number of positions.</exception>
    // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1149-1179
    public static MorphMesh FromObj(ObjMesh obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        if (obj.VertexIds.Count != 0 && obj.VertexIds.Count != obj.Positions.Count)
            throw ObjError($"the mesh has {MessageText.Count(obj.VertexIds.Count, "vertex ID", "vertex IDs")} for {MessageText.Count(obj.Positions.Count, "position", "positions")}");
        bool hasIds = obj.VertexIds.Count > 0;

        // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 606-609 and 668-682. OrderBy is stable; see the
        // planned difference on the group order at the top of the file.
        // The number of each group in the ObjMesh, counted from 1, is taken before the sort, so that a message names
        // the group by its place in the file.
        var groups = obj.Groups
            .Select((g, i) => (Group: g ?? throw ObjError($"group {i + 1} is null"), Number: i + 1))
            .OrderBy(g => LodOf(g.Group.Name))
            .ToList();

        var mesh = new MorphMesh { HasVertexIds = hasIds };
        foreach (var (objGroup, number) in groups)
            mesh.Groups.Add(ObjGroupToMorph(obj, objGroup, number, hasIds));
        return mesh;
    }

    /// <summary>Makes the morph mesh of an MS3D model.</summary>
    /// <param name="model">The model, for example from <see cref="Ms3dReader"/>.</param>
    /// <returns>The mesh.</returns>
    /// <exception cref="MeshFileException">An index of the model names no vertex, triangle or joint, or the groups
    /// list a triangle more than once.</exception>
    // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 975-1147
    public static MorphMesh FromMs3d(Ms3dModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        int vertexCount = model.Vertices.Count;
        CheckMs3d(model);

        // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1126-1131
        var hashes = model.Joints.Select(j => FnvHash.Fnv32(TrimUnprintable(j.RawName))).ToList();

        bool hasIds = model.VertexExtras.Count == vertexCount && model.VertexExtras.All(e => e.VertexId is not null);

        // The values that depend on the file vertex only. Source: GEOM.cs lines 1020-1028.
        var bones = new byte[vertexCount][];
        var weights = new byte[vertexCount][];
        for (int v = 0; v < vertexCount; v++)
        {
            int[] fileBones = model.GetBones(v);
            byte[] fileWeights = model.GetBoneWeights(v);
            bones[v] = new byte[4];
            weights[v] = new byte[4];
            for (int k = 0; k < 4; k++)
            {
                bones[v][k] = (byte)Math.Max(0, fileBones[k]);
                weights[v][k] = (byte)Math.Min(byte.MaxValue, Math.Round(fileWeights[k] / 100.0 * 255.0));
            }
        }

        var mesh = new MorphMesh { HasVertexIds = hasIds };
        for (int g = 0; g < model.Groups.Count; g++)
        {
            var group = Ms3dGroupToMorph(model, g, bones, weights, hasIds);
            group.BoneHashes.AddRange(hashes);
            mesh.Groups.Add(group);
        }

        return mesh;
    }

    // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 135-168 (GroupPointArray) and GEOM.cs lines 1155-1176
    private static MorphMeshGroup ObjGroupToMorph(ObjMesh obj, ObjGroup objGroup, int groupNumber, bool hasIds)
    {
        var normalOf = new Dictionary<int, Vector3>();
        var corners = new List<int>(objGroup.Faces.Count * 3);
        for (int f = 0; f < objGroup.Faces.Count; f++)
        {
            var face = objGroup.Faces[f];
            foreach (var corner in (ReadOnlySpan<ObjCorner>)[face.A, face.B, face.C])
            {
                // The text of the triangle is made only when a check fails (CornerError), not for each corner.
                if (corner.Position < 1 || corner.Position > obj.Positions.Count)
                    throw CornerError(f, groupNumber, objGroup.Name, ObjMessageText.CornerKind.Position, corner.Position, obj.Positions.Count);
                if (corner.Normal < 1 || corner.Normal > obj.Normals.Count)
                {
                    throw corner.Normal == 0
                        ? ObjError($"{ObjMessageText.TriangleText(f, groupNumber, objGroup.Name)} has a corner without a normal; export the mesh with normals")
                        : CornerError(f, groupNumber, objGroup.Name, ObjMessageText.CornerKind.Normal, corner.Normal, obj.Normals.Count);
                }

                // The first corner of a position gives its normal (legacy adds a point only if no point has its index).
                normalOf.TryAdd(corner.Position, obj.Normals[corner.Normal - 1]);
                corners.Add(corner.Position);
            }
        }

        // Points are equal and ordered by the position index (OBJ.cs lines 1151-1160).
        var order = normalOf.Keys.Order().ToList();
        var indexOf = new Dictionary<int, int>(order.Count);
        var group = new MorphMeshGroup(objGroup.Name);
        foreach (int position in order)
        {
            indexOf[position] = group.Vertices.Count;
            group.Vertices.Add(new MorphMeshVertex
            {
                Position = obj.Positions[position - 1],
                Normal = normalOf[position],
                VertexId = hasIds ? obj.VertexIds[position - 1] : null,
            });
        }

        for (int i = 0; i < corners.Count; i += 3)
            group.Faces.Add(new MorphMeshFace(indexOf[corners[i]], indexOf[corners[i + 1]], indexOf[corners[i + 2]]));
        return group;
    }

    /// <summary>The error of a corner index of an OBJ triangle; it runs only on the path of the throw.</summary>
    private static MeshFileException CornerError(int faceIndex, int groupNumber, string groupName, ObjMessageText.CornerKind kind, int index, int count) =>
        ObjError($"{ObjMessageText.CornerIndexText(ObjMessageText.TriangleText(faceIndex, groupNumber, groupName), kind, index, count)}");

    // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 990-1074
    private static MorphMeshGroup Ms3dGroupToMorph(Ms3dModel model, int groupIndex, byte[][] bones, byte[][] weights, bool hasIds)
    {
        var fileGroup = model.Groups[groupIndex];
        var triangleIndices = fileGroup.TriangleIndices;

        // Source: GEOM.cs lines 992-1009: the vertices that the triangles of the group use, in vertex order, each
        // with a slot that the first corner of the vertex fills.
        var used = new bool[model.Vertices.Count];
        foreach (ushort t in triangleIndices)
        {
            foreach (ushort v in model.Triangles[t].VertexIndices)
                used[v] = true;
        }

        var slotOf = new int[model.Vertices.Count];
        var slots = new List<MorphMeshVertex?>();
        for (int v = 0; v < used.Length; v++)
        {
            if (used[v])
            {
                slotOf[v] = slots.Count;
                slots.Add(null);
            }
        }

        var group = new MorphMeshGroup(fileGroup.Name);
        var grid = new ToleranceGrid();

        // Source: GEOM.cs lines 1014-1073
        foreach (ushort t in triangleIndices)
        {
            var triangle = model.Triangles[t];
            var newFace = new int[3];
            for (int j = 0; j < 3; j++)
            {
                int v = triangle.VertexIndices[j];
                var extra = v < model.VertexExtras.Count ? model.VertexExtras[v] : null;
                // The bones and weights do not take part in the comparison (vertexData.Equals), so the vertex gets
                // its own copies only when it is kept (Keep), not for a corner that takes an existing vertex.
                var vert = new MorphMeshVertex
                {
                    Position = model.Vertices[v].Position,
                    Normal = triangle.Normals[j],
                    TextureCoordinate = triangle.TextureCoordinates[j],
                    TagValue = extra?.TagValue,
                    VertexId = hasIds ? extra!.VertexId : null,
                };

                int slot = slotOf[v];
                if (slots[slot] is null)
                {
                    slots[slot] = Keep(vert, v);
                    grid.Add(slot, vert.Position);
                    newFace[j] = slot;
                }
                else if (SameVertex(vert, slots[slot]!))
                {
                    newFace[j] = slot;
                }
                else
                {
                    int match = grid.FindFirst(vert.Position, l => SameVertex(vert, slots[l]!));
                    if (match >= 0)
                    {
                        newFace[j] = match;
                    }
                    else
                    {
                        newFace[j] = slots.Count;
                        grid.Add(slots.Count, vert.Position);
                        slots.Add(Keep(vert, v));
                    }
                }
            }

            group.Faces.Add(new MorphMeshFace(newFace[0], newFace[1], newFace[2]));
        }

        // Every slot is filled: each vertex of the sequence is used by a triangle of the group.
        group.Vertices.AddRange(slots.Select(s => s!));
        return group;

        MorphMeshVertex Keep(MorphMeshVertex vertex, int fileVertex)
        {
            vertex.BoneIndices = (byte[])bones[fileVertex].Clone();
            vertex.BoneWeights = (byte[])weights[fileVertex].Clone();
            return vertex;
        }
    }

    // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 2057-2060
    private static bool SameVertex(MorphMeshVertex a, MorphMeshVertex b) =>
        ToleranceGrid.IsEqual(a.Position, b.Position) && ToleranceGrid.IsEqual(a.Normal, b.Normal) &&
        ToleranceGrid.IsEqual(a.TextureCoordinate!.Value, b.TextureCoordinate!.Value);

    /// <summary>The name of a joint as legacy JointName gives it, for the bone hash.</summary>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 1306-1337
    internal static string TrimUnprintable(byte[] rawName)
    {
        string text = Encoding.UTF8.GetString(rawName);
        static bool Printable(char c) => char.IsLetterOrDigit(c) || char.IsPunctuation(c) || char.IsSeparator(c);
        int begin = -1, end = -1;
        for (int i = 0; i < text.Length; i++)
        {
            if (Printable(text[i]))
            {
                begin = i;
                break;
            }
        }

        for (int i = text.Length - 1; i >= 0; i--)
        {
            if (Printable(text[i]))
            {
                end = i;
                break;
            }
        }

        return begin >= 0 && end >= 0 ? text[begin..(end + 1)] : "(none)";
    }

    /// <summary>The LOD of a group name for the sort of legacy: 0 to 3, or -1 for none.</summary>
    // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 668-682
    internal static int LodOf(string name)
    {
        for (int lod = 0; lod <= 3; lod++)
        {
            string digit = lod.ToString(CultureInfo.InvariantCulture);
            if (name.Contains("lod" + digit, StringComparison.Ordinal) || name.Contains("LOD" + digit, StringComparison.Ordinal))
                return lod;
        }

        return -1;
    }

    private static void CheckMs3d(Ms3dModel model)
    {
        if (model.Vertices.Contains(null!) || model.Triangles.Contains(null!) || model.Groups.Contains(null!) ||
            model.Joints.Contains(null!) || model.VertexExtras.Contains(null!))
            throw Ms3dError($"a list of the model holds null");

        for (int t = 0; t < model.Triangles.Count; t++)
        {
            foreach (ushort v in model.Triangles[t].VertexIndices)
            {
                if (v >= model.Vertices.Count)
                    throw Ms3dError($"triangle {t + 1} has the vertex index {v}, but the model has {MessageText.Count(model.Vertices.Count, "vertex", "vertices")}");
            }
        }

        // The group that lists each triangle, or -1; see the planned difference on triangles that groups list more
        // than once at the top of the file.
        var listedBy = new int[model.Triangles.Count];
        Array.Fill(listedBy, -1);
        for (int g = 0; g < model.Groups.Count; g++)
        {
            foreach (ushort t in model.Groups[g].TriangleIndices)
            {
                if (t >= model.Triangles.Count)
                    throw Ms3dError($"group {g + 1} has the triangle index {t}, but the model has {MessageText.Count(model.Triangles.Count, "triangle", "triangles")}");
                if (listedBy[t] >= 0)
                {
                    throw listedBy[t] == g
                        ? Ms3dError($"group {g + 1} lists the triangle index {t} twice; each triangle must be in one group, one time")
                        : Ms3dError($"the triangle index {t} is listed in group {listedBy[t] + 1} and in group {g + 1}; each triangle must be in one group, one time");
                }

                listedBy[t] = g;
            }
        }

        for (int v = 0; v < model.Vertices.Count; v++)
        {
            int[] bones = model.GetBones(v);
            for (int k = 0; k < bones.Length; k++)
            {
                if (bones[k] >= model.Joints.Count)
                {
                    // GetBones gives the joint of the vertex, then Bone1 to Bone3 of its vertex extra.
                    string subject = k == 0 ? MessageText.Format($"vertex {v + 1}") : MessageText.Format($"vertex extra {v + 1} (Bone{k})");
                    throw Ms3dError($"{subject} has the joint index {bones[k]}, {Ms3dRules.JointIndexRule(model.Joints.Count, "model")}");
                }
            }
        }
    }

    private static MeshFileException ObjError(ref InvariantText message) =>
        new(MessageText.Format($"OBJ mesh cannot be imported: {message.ToStringAndClear()}."));

    private static MeshFileException Ms3dError(ref InvariantText message) =>
        new(MessageText.Format($"MS3D model cannot be imported: {message.ToStringAndClear()}."));
}
