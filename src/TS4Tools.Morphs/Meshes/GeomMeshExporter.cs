// Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 349-392 (the constructor OBJ(GEOM[], int, bool,
// string[])) with Face(int[], int) at lines 955-966 and UV(float[], bool) at lines 780-791 (the V flip), and
// legacy_references/TS4MorphMaker/src/MS3D.cs lines 425-634 (the constructor MS3D(GEOM[], RIG, int, string[])) with
// the Comment constructor from a GEOM at lines 1057-1075, TranslateBone at lines 1339-1346 and the Joint constructor
// at lines 944-966. The joint rotation is Quaternion.toEuler of legacy_references/TS4MorphMaker/src/Geometry.cs lines
// 1096-1108 applied to RIG.Bone.LocalRotation (RIG.cs lines 285 and 336-340); the joint position is
// RIG.Bone.PositionVector (RIG.cs line 283). Both are the local values that the rig stores, which RigBone.Orientation
// and RigBone.Position give. GEOM.MTNF.chunkSize and toDataArray (GEOM.cs lines 3102-3105 and 3294-3335) give the
// shader lines of the group comment.
//
// Callers in MorphMaker: the head export (MakeBGEO.cs lines 46-118: the four LOD meshes as four groups, UV set 0 or
// 1, vertex IDs on), the body export (MakeDMAP.cs lines 38-108: the body and the head joined into one group, UV set
// 1, no vertex IDs) and the vertex-ID tool (MakeBGEO.cs lines 340-366). The GEOMs and the rig come from the caller
// here; MorphMaker takes them from resources embedded in the program, which this library does not hold.
//
// Planned differences from legacy, each for a case where legacy writes a broken file, shows a dialog or throws:
// - A GEOM that lacks what was asked. With vertex IDs on, legacy skips the check of the UV set and throws for a
//   missing set; on a missing ID it shows a dialog and returns a half-built OBJ; on a missing UV set it offers UV
//   set 0 and then uses it for every later GEOM; the MS3D export writes zeros for a missing UV set. This class
//   throws an ArgumentException in each case, and never takes another UV set.
// - Group names. Legacy reads groupnames[m] with no check. The group carries its name here; the OBJ export
//   refuses a name that the OBJ writer refuses (empty, with a space, a tab or a line break, or the name of another
//   group), and the MS3D export refuses a name of more than 32 UTF-8 bytes or with a NUL char, which legacy cuts
//   to 32 chars (MS3D.cs lines 799-808), so that two names could become one.
// - The vertex extra subversion. Legacy sets it for each vertex, so the last GEOM decides it, and a file of GEOMs
//   with and without tag values stores extras of two sizes under one subversion. This class writes subversion 3
//   when any group has tag values (the vertices of the others get the tag value 0), else 2.
// - Byte casts that wrap. The reference count of a vertex is stored with (byte), so 256 uses read as 0; this class
//   stores at most 255. MilkShape keeps the count for its own use and the readers of the format (MorphMaker,
//   Irrlicht, Blender) do not read it; 255 at least does not call a used vertex unused. The group index of a
//   triangle is stored with (byte); this class refuses more than 256 groups, as the MS3D writer does. The joint
//   index is (sbyte)i (TranslateBone), which is negative from joint 128 on: the horse rigs of the game have 130
//   joints after the filter, so files of MorphMaker hold such indices. The model stores the index as an unsigned
//   byte, which is the same byte in the file, and reads it back as that joint (Ms3dRules.IsJointIndex). A rig with
//   more than 255 joints after the filter is refused, because index 255 is the "no joint" byte.
// - The first weight. Legacy adds (byte)(100 - total) to the first percent weight when the three weights add up to
//   more than 100, which wraps to about 255 when the first weight is smaller than the excess. That happens only
//   for weights that add up to more than 255, which no valid GEOM has. This class gives 0 then.
// - Joint colours. Legacy fills 216 colours (6 x 6 x 6 steps) and gives later joints no colour, which throws in its
//   writer. This class repeats the 216 colours for joint 216 and later.
// - Legacy throws for a rig with no joint after the filter (the colour loop writes color[0] of an empty array).
//   This class writes no colour then.
// - The group comment. Legacy ends each line with Environment.NewLine; this class writes "\r\n", the bytes of
//   MorphMaker on Windows, on every system. For a GEOM with no shader legacy throws (its MTNF is null); this class
//   writes "EmbeddedType: 00000000" and "EmbeddedSize: 0" and no data line.
// - The rotation. Legacy Quaternion.Balance (Geometry.cs lines 1041-1052) sets w to sqrt(1 - (x^2 - y^2 - z^2)) for
//   a quaternion that is not of unit length, which is not a unit quaternion and drops the sign of w. This class
//   divides by the length (legacy Normalize, lines 1032-1039). No quaternion of a game rig is off unit length by
//   more than 1e-6 (2,380 rigs of the game of December 2026), so the result for game rigs is the same. The rule is
//   RigRotations.LocalRotation, which the bone delta builder shares.
// - The bone filter of legacy uses the culture-sensitive string IndexOf; this class compares ordinally. Rig bone
//   names are ASCII.
// - The variable "human" of legacy (MS3D.cs lines 428-431) is computed and not used, so it is not ported.

using TS4Tools.Morphs.Rigs;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Morphs.Meshes;

/// <summary>
/// Makes an OBJ or an MS3D mesh file from GEOM meshes, as TS4 MorphMaker exports a base mesh for a morph.
/// </summary>
/// <remarks>
/// <para>Each <see cref="GeomMeshGroup"/> gives one group of the file. Its meshes are joined as TS4 MorphMaker joins
/// a body and a head: the vertices one after the other, and for the MS3D export one bone list.</para>
/// <para>The head export of MorphMaker gives the four LOD meshes of a head as four groups named
/// <c>TS4Head_lod0</c> to <c>TS4Head_lod3</c>, with UV set 0 or 1 and vertex IDs. The body export gives one group
/// with the body and the head joined, UV set 1 and no vertex IDs (OBJ only).</para>
/// <para>Every GEOM that lacks what the export needs is refused with an <see cref="ArgumentException"/>; no other
/// UV set and no zero is used in its place. The message names the GEOM and the group by their numbers, counted from
/// 1 in the order of the lists (the first GEOM of the second group is "GEOM 1 of group 2"), the group also by its
/// name, and the vertex or face by its number counted from 1. All numbers in the messages follow the rule in the
/// remarks of <see cref="MeshFileException"/>.</para>
/// </remarks>
public static class GeomMeshExporter
{
    private const string NewLine = "\r\n";

    /// <summary>
    /// Makes an OBJ mesh: positions, texture coordinates of one UV set, normals, and optionally the vertex IDs as
    /// <c>#vid</c> comments.
    /// </summary>
    /// <param name="groups">The groups of the file, in file order.</param>
    /// <param name="uvSet">The index of the UV set to write (0 for the first). For a set above 0, U becomes (U + 1) / 2, as
    /// MorphMaker writes it. V becomes 1 - V for every set.</param>
    /// <param name="includeVertexIds">True to write the vertex IDs; every GEOM must have them then.</param>
    /// <returns>The mesh, to be written with <see cref="ObjWriter"/>.</returns>
    /// <exception cref="ArgumentException">A group name cannot be written, or a GEOM lacks a position, a normal, the
    /// UV set or the vertex IDs, or has a face that names no vertex.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="uvSet"/> is negative.</exception>
    // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 349-392
    public static ObjMesh ToObj(IReadOnlyList<GeomMeshGroup> groups, int uvSet, bool includeVertexIds)
    {
        ArgumentNullException.ThrowIfNull(groups);
        CheckUvSet(uvSet);
        CheckGroupNames(NamesOf(groups), ms3d: false);

        var mesh = new ObjMesh();
        int vertexOffset = 1;
        for (int g = 0; g < groups.Count; g++)
        {
            var group = groups[g];
            var join = GeomMeshJoin.Create(group, g + 1, uvSet, bones: false);
            if (includeVertexIds && join.VertexIds is null)
                throw MessageText.ArgumentError($"{Capital(MessageText.Group(g + 1, group.Name))} has no vertex IDs, and the export asks for them.", nameof(groups));

            for (int i = 0; i < join.Positions.Count; i++)
            {
                mesh.Positions.Add(join.Positions[i]);
                mesh.Normals.Add(join.Normals[i]);
                mesh.TextureCoordinates.Add(ObjUv(join.TextureCoordinates![i], uvSet));
                if (includeVertexIds)
                    mesh.VertexIds.Add(join.VertexIds![i]);
            }

            // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 955-966: the position, texture coordinate and
            // normal of a corner have the same index.
            var objGroup = new ObjGroup(group.Name);
            foreach (var (a, b, c) in join.Faces)
                objGroup.Faces.Add(new ObjFace(Corner(a + vertexOffset), Corner(b + vertexOffset), Corner(c + vertexOffset)));
            mesh.Groups.Add(objGroup);
            vertexOffset += join.Positions.Count;
        }

        return mesh;
    }

    /// <summary>
    /// Makes an MS3D model: the vertices with the bones of the rig and their weights, one group for each
    /// <see cref="GeomMeshGroup"/> with a comment that describes its GEOM, and the joints of the rig.
    /// </summary>
    /// <param name="groups">The groups of the file, in file order (at most 256).</param>
    /// <param name="rig">The rig of the meshes. Its bones whose names contain <c>_slot</c>, <c>ExportPole</c> or
    /// <c>Fur</c>, or <c>CAS_</c> with <c>Lip</c> or <c>Brow</c>, are left out, as MorphMaker does.</param>
    /// <param name="uvSet">The index of the UV set to write (0 for the first). For a set above 0, U becomes (U + 1) / 2. V is
    /// not changed.</param>
    /// <returns>The model, to be written with <see cref="Ms3dWriter"/>.</returns>
    /// <exception cref="ArgumentException">A group name cannot be written; a GEOM lacks a position, a normal, the
    /// UV set or bone assignments and weights, or has a face that names no vertex; the meshes have more than 65,535
    /// vertices or triangles; or the rig cannot be written as joints.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="uvSet"/> is negative.</exception>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 425-634
    public static Ms3dModel ToMs3d(IReadOnlyList<GeomMeshGroup> groups, RigResource rig, int uvSet)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(rig);
        CheckUvSet(uvSet);
        CheckGroupNames(NamesOf(groups), ms3d: true);

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 427-437
        // Each kept bone with its number in the rig, counted from 1, for the messages.
        var rigBones = rig.Bones.Select((b, i) => (Bone: b, Number: i + 1))
            .Where(b => b.Bone is not null && KeepBone(b.Bone.Name)).ToList();
        if (rigBones.Count > Ms3dRules.MaxIndexedJoints)
            throw MessageText.ArgumentError(
                $"The rig has {rigBones.Count} bones after the filter, but an MS3D joint index gives at most " +
                $"{Ms3dRules.MaxIndexedJoints}.", nameof(rig));
        var jointOf = new Dictionary<uint, byte>();
        for (int i = 0; i < rigBones.Count; i++)
            jointOf.TryAdd(rigBones[i].Bone.Hash, (byte)i);

        var joins = groups.Select((g, i) => GeomMeshJoin.Create(g, i + 1, uvSet, bones: true)).ToList();

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 442-457
        long totalVertices = 0, totalTriangles = 0;
        foreach (var join in joins)
        {
            if (join.Positions.Count > Ms3dRules.MaxCount)
                throw MessageText.ArgumentError(
                    $"{Capital(MessageText.Group(join.GroupNumber, join.Group.Name))} has {join.Positions.Count} vertices, more than the {Ms3dRules.MaxCount} of an MS3D file.",
                    nameof(groups));
            if (join.Faces.Count > Ms3dRules.MaxCount)
                throw MessageText.ArgumentError(
                    $"{Capital(MessageText.Group(join.GroupNumber, join.Group.Name))} has {join.Faces.Count} triangles, more than the {Ms3dRules.MaxCount} of an MS3D file.",
                    nameof(groups));
            totalVertices += join.Positions.Count;
            totalTriangles += join.Faces.Count;
        }

        if (totalVertices > Ms3dRules.MaxCount)
            throw MessageText.ArgumentError(
                $"The groups have {totalVertices} vertices, more than the {Ms3dRules.MaxCount} of an MS3D file. Export each group on its own.",
                nameof(groups));
        if (totalTriangles > Ms3dRules.MaxCount)
            throw MessageText.ArgumentError(
                $"The groups have {totalTriangles} triangles, more than the {Ms3dRules.MaxCount} of an MS3D file. Export each group on its own.",
                nameof(groups));

        var model = new Ms3dModel { Version = 4, AnimationFps = 24f, CurrentTime = 0f, TotalFrames = 0 };
        int subversion = joins.Any(j => j.HasTagValues) ? 3 : 2;
        model.VertexExtraSubversion = subversion;

        int runningOffset = 0;
        for (int m = 0; m < joins.Count; m++)
        {
            var join = joins[m];
            for (int i = 0; i < join.Positions.Count; i++)
                AddVertex(model, join, i, jointOf, subversion);

            var group = new Ms3dGroup(join.Group.Name);
            foreach (var (a, b, c) in join.Faces)
            {
                // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 527-561 and 710-719
                var triangle = new Ms3dTriangle { GroupIndex = (byte)m };
                int[] corners = [a, b, c];
                for (int k = 0; k < 3; k++)
                {
                    triangle.VertexIndices[k] = (ushort)(corners[k] + runningOffset);
                    triangle.Normals[k] = join.Normals[corners[k]];
                    triangle.TextureCoordinates[k] = Ms3dUv(join.TextureCoordinates![corners[k]], uvSet);
                }

                group.TriangleIndices.Add((ushort)model.Triangles.Count);
                model.Triangles.Add(triangle);
            }

            model.Groups.Add(group);
            runningOffset += join.Positions.Count;
        }

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 564-576
        var references = new int[model.Vertices.Count];
        foreach (var triangle in model.Triangles)
        {
            foreach (ushort index in triangle.VertexIndices)
                references[index]++;
        }

        for (int i = 0; i < references.Length; i++)
            model.Vertices[i].ReferenceCount = (byte)Math.Min(references[i], byte.MaxValue);

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 578-595
        model.CommentSubversion = 1;
        for (int m = 0; m < joins.Count; m++)
            model.GroupComments.Add(new Ms3dComment(m, GroupComment(joins[m])));

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 601-606
        foreach (var (bone, number) in rigBones)
            model.Joints.Add(MakeJoint(rig, bone, number));

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 615-631
        model.JointExtraSubversion = 1;
        var colors = JointColorTable();
        for (int i = 0; i < model.Joints.Count; i++)
            model.JointColors.Add(colors[i % colors.Count]);

        // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 632-633
        model.ModelExtraSubversion = 1;
        model.ModelExtra = new Ms3dModelExtra();
        return model;
    }

    /// <summary>True for a rig bone that the MS3D export keeps.</summary>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 432-435
    internal static bool KeepBone(string name) =>
        !(name.Contains("_slot", StringComparison.Ordinal) || name.Contains("ExportPole", StringComparison.Ordinal) ||
          name.Contains("Fur", StringComparison.Ordinal) ||
          (name.Contains("CAS_", StringComparison.Ordinal) &&
           (name.Contains("Lip", StringComparison.Ordinal) || name.Contains("Brow", StringComparison.Ordinal))));

    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 464-525
    private static void AddVertex(Ms3dModel model, GeomMeshJoin join, int i, Dictionary<uint, byte> jointOf, int subversion)
    {
        byte[] bones = join.Bones![i];
        byte[] weights = join.Weights![i];
        int boneCount = join.BoneHashes.Count;
        byte Translate(byte bone) => bone < boneCount && jointOf.TryGetValue(join.BoneHashes[bone], out byte j) ? j : Ms3dVertex.NoJoint;

        model.Vertices.Add(new Ms3dVertex(join.Positions[i], Translate(bones[0])));

        int[] percent = new int[3];
        int total = 0;
        for (int j = 0; j < 3; j++)
        {
            percent[j] = (int)Math.Round(weights[j] / 255.0 * 100.0);
            total += percent[j];
        }

        if (total > 100)
            percent[0] = Math.Max(0, percent[0] + 100 - total);
        else if (total < 100 && weights[3] == 0)
            percent[0] += 100 - total;

        var extra = new Ms3dVertexExtra
        {
            Weight0 = (byte)percent[0],
            Weight1 = (byte)percent[1],
            Weight2 = (byte)percent[2],
            Bone1 = percent[1] > 0 ? Translate(bones[1]) : Ms3dVertex.NoJoint,
            Bone2 = percent[2] > 0 ? Translate(bones[2]) : Ms3dVertex.NoJoint,
            Bone3 = 100 - total > 0 ? Translate(bones[3]) : Ms3dVertex.NoJoint,
            VertexId = join.HasVertexIds ? join.VertexIds![i] : (uint)i,
            TagValue = subversion == 3 ? (join.HasTagValues ? join.TagValues![i] : 0u) : null,
        };
        model.VertexExtras.Add(extra);
    }

    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 1057-1075 (with the TGI form of TGI.cs line 187, cut
    // to "TTTTTTTT GGGGGGGG IIIIIIIIIIIIIIII" by line 1066) and the FVF count of lines 586-593
    internal static string GroupComment(GeomMeshJoin join)
    {
        var inv = CultureInfo.InvariantCulture;
        var geom = join.First;
        int fvfItems = geom.VertexFormats?.Formats.Select(f => f.Usage).Distinct().Count() ?? 0;
        var sb = new StringBuilder();
        sb.Append("FVFItems: ").Append(fvfItems.ToString(inv)).Append(NewLine);
        sb.Append("HasTagVal: ").Append(join.HasTagValues ? '1' : '0').Append(NewLine);
        sb.Append("TableType: 0").Append(NewLine);
        sb.Append("References: ").Append(geom.TgiBlocks.Count.ToString(inv)).Append(NewLine);
        for (int i = 0; i < geom.TgiBlocks.Count; i++)
        {
            var tgi = geom.TgiBlocks[i];
            sb.Append("TGIRef").Append(i.ToString("D2", inv)).Append(": ")
                .Append(tgi.ResourceType.ToString("X8", inv)).Append(' ')
                .Append(tgi.ResourceGroup.ToString("X8", inv)).Append(' ')
                .Append(tgi.Instance.ToString("X16", inv)).Append(NewLine);
        }

        var (size, words) = ShaderWords(join);
        sb.Append("EmbeddedType: ").Append(geom.Shader.ToString("X8", inv)).Append(NewLine);
        sb.Append("EmbeddedSize: ").Append(size.ToString(inv)).Append(NewLine);
        for (int i = 0; i < words.Length; i++)
            sb.Append("EmbeddedLong").Append(i.ToString("D3", inv)).Append(": ").Append(words[i].ToString("X8", inv)).Append(NewLine);
        return sb.ToString();
    }

    /// <summary>
    /// The chunk size and the words of the MTNF as legacy computes them: the header (magic, zero, data size,
    /// parameter count), four words for each parameter, then the values of the parameters in order, which legacy
    /// reads one after the other from the end of the parameter list.
    /// </summary>
    // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 3102-3105 (chunkSize), 3163-3204 (the read) and
    // 3294-3335 (toDataArray)
    private static (long Size, uint[] Words) ShaderWords(GeomMeshJoin join)
    {
        var geom = join.First;
        if (geom.Shader == 0 || geom.MtnfData is not { } data)
            return (0, []);

        ArgumentException Bad(ref InvariantText text) =>
            MessageText.ArgumentError(
                $"The MTNF of GEOM 1 of {MessageText.Group(join.GroupNumber, join.Group.Name)} {text.ToStringAndClear()}, so its comment cannot be written.",
                null);

        if (data.Length < 16)
            throw Bad($"has {MessageText.Count(data.Length, "byte", "bytes")}, less than its header of 16 bytes");
        int dataSize = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8));
        int paramCount = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(12));
        if (paramCount < 0)
            throw Bad($"has the parameter count {paramCount}, which is negative");
        if (16L + (16L * paramCount) > data.Length)
            throw Bad($"has the parameter count {paramCount}: the header and the parameter entries need {16L + (16L * paramCount)} bytes, more than its {data.Length} bytes");

        long wordCount = 4 + (4L * paramCount);
        for (int i = 0; i < paramCount; i++)
            wordCount += BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16 + (16 * i) + 8));
        if (wordCount * 4 > data.Length)
            throw Bad($"needs {wordCount * 4} bytes for its header, its {MessageText.Count(paramCount, "parameter entry", "parameter entries")} and their values, more than its {data.Length} bytes");

        var words = new uint[wordCount];
        for (int i = 0; i < words.Length; i++)
            words[i] = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4 * i));
        return (16L + (paramCount * 16L) + dataSize, words);
    }

    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 944-966
    /// <param name="rig">The rig.</param>
    /// <param name="bone">The bone.</param>
    /// <param name="number">The number of the bone in <see cref="RigResource.Bones"/>, counted from 1.</param>
    private static Ms3dJoint MakeJoint(RigResource rig, RigBone bone, int number)
    {
        // Source: legacy_references/TS4MorphMaker/src/RIG.cs line 276. The label of the bone is made only for a
        // message.
        string parentName = "";
        if (bone.ParentBoneIndex >= 0)
        {
            if (bone.ParentBoneIndex >= rig.Bones.Count)
                throw MessageText.ArgumentError(
                    $"{Capital(BoneText(number, bone.Name))} has the parent index {bone.ParentBoneIndex}, but the rig has " +
                    $"{MessageText.Count(rig.Bones.Count, "bone", "bones")}, so the parent index must be below {rig.Bones.Count}.",
                    nameof(rig));
            if (rig.Bones[bone.ParentBoneIndex] is null)
                throw MessageText.ArgumentError(
                    $"{Capital(BoneText(number, bone.Name))} has the parent index {bone.ParentBoneIndex}, but the bone list of the rig holds null at that index.",
                    nameof(rig));
            parentName = rig.Bones[bone.ParentBoneIndex].Name;
        }

        CheckJointName(bone.Name, "name", number, bone.Name);
        CheckJointName(parentName, "parent name", number, bone.Name);
        var o = bone.Orientation;
        var p = bone.Position;
        if (!float.IsFinite(o.X) || !float.IsFinite(o.Y) || !float.IsFinite(o.Z) || !float.IsFinite(o.W) ||
            !float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z))
            throw MessageText.ArgumentError($"{Capital(BoneText(number, bone.Name))} has a position or orientation that is not finite.", nameof(rig));

        return new Ms3dJoint(bone.Name, parentName)
        {
            Rotation = EulerOf(o.X, o.Y, o.Z, o.W),
            Position = new Vector3(p.X, p.Y, p.Z),
        };
    }

    /// <summary>
    /// Refuses a joint name that an MS3D name field cannot hold. <paramref name="what"/> is a constant ("name" or
    /// "parent name"); the label of the bone is made only for a message.
    /// </summary>
    private static void CheckJointName(string name, string what, int boneNumber, string boneName)
    {
        int surrogate = MessageText.LoneSurrogateIndex(name);
        if (surrogate >= 0)
            throw SurrogateError(surrogate, "an MS3D joint", null, $"The {what} of {BoneText(boneNumber, boneName)}");
        int nul = name.IndexOf('\0', StringComparison.Ordinal);
        if (nul >= 0)
            throw NulError(nul, "an MS3D joint", null, $"The {what} of {BoneText(boneNumber, boneName)}");
        int bytes = Encoding.UTF8.GetByteCount(name);
        if (bytes > Ms3dText.NameSize)
            throw TooLongError(bytes, "an MS3D joint", null, $"The {what} of {BoneText(boneNumber, boneName)}");
    }

    /// <summary>A name with a NUL char, which ends the text of an MS3D name field.</summary>
    private static ArgumentException NulError(int nul, string where, string? paramName, ref InvariantText what) =>
        MessageText.ArgumentError(
            $"{what.ToStringAndClear()} has a NUL char at char index {nul}, which ends the text of {where} name.", paramName);

    /// <summary>A name with more UTF-8 bytes than an MS3D name field (32, so the count is never 1).</summary>
    private static ArgumentException TooLongError(int bytes, string where, string? paramName, ref InvariantText what) =>
        MessageText.ArgumentError(
            $"{what.ToStringAndClear()} has {bytes} UTF-8 bytes, more than the {Ms3dText.NameSize} bytes of {where} name.", paramName);

    /// <summary>A rig bone for a message: <c>rig bone 3 ('b__Pelvis__')</c>.</summary>
    private static string BoneText(int number, string name) => MessageText.Format($"rig bone {number} ('{MessageText.Quote(name)}')");

    /// <summary>The text with its first letter in upper case, for a label at the start of a message.</summary>
    private static string Capital(string text) =>
        text.Length == 0 ? text : string.Concat(char.ToUpperInvariant(text[0]).ToString(), text.AsSpan(1));

    // Encoding.UTF8 replaces a lone surrogate with U+FFFD, so the byte count of the checks above does not see it:
    // the name would then fail in the Ms3dGroup or Ms3dJoint constructor (strict UTF-8) with another message, or,
    // in OBJ, be written as U+FFFD and read back as another name. So each name check looks for a lone surrogate
    // first (MessageText.LoneSurrogateIndex), and this gives one clear ArgumentException.
    private static ArgumentException SurrogateError(int surrogate, string where, string? paramName, ref InvariantText what) =>
        MessageText.ArgumentError(
            $"{what.ToStringAndClear()} has half of a surrogate pair at char index {surrogate}, which UTF-8, and so {where}, cannot store.",
            paramName);

    /// <summary>
    /// The joint rotation of legacy: the local rotation of the bone (identity for an empty quaternion, scaled to unit
    /// length when it is off by more than 1e-6) as the Euler angles of Quaternion.toEuler, each cast to float.
    /// </summary>
    // Source: legacy_references/TS4MorphMaker/src/RIG.cs lines 338-340 and Geometry.cs lines 1014-1039 and 1096-1108
    internal static Vector3 EulerOf(float qx, float qy, float qz, float qw)
    {
        var (rx, ry, rz) = RigRotations.LocalRotation(new MeshVector4(qx, qy, qz, qw)).ToEuler();
        return new Vector3(rx, ry, rz);
    }

    /// <summary>The 216 joint colours of legacy, in its order.</summary>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 618-631
    internal static List<Vector3> JointColorTable()
    {
        var colors = new List<Vector3>();
        for (float r = 1f; r >= 0f; r -= 0.2f)
        {
            for (float g = 1f; g >= 0f; g -= 0.2f)
            {
                for (float b = 1f; b >= 0f; b -= 0.2f)
                    colors.Add(new Vector3(r, g, b));
            }
        }

        return colors;
    }

    // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 379-381 and 780-791
    private static Vector2 ObjUv(Vector2 uv, int uvSet)
    {
        float u = uvSet > 0 ? (uv.X + 1f) / 2f : uv.X;
        return new Vector2(u, 1f - uv.Y);
    }

    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 534-546
    private static Vector2 Ms3dUv(Vector2 uv, int uvSet) =>
        uvSet > 0 ? new Vector2((uv.X + 1f) / 2f, uv.Y) : uv;

    private static ObjCorner Corner(int index) => new(index, index, index);

    // ArgumentOutOfRangeException.ThrowIfNegative formats the value in the current culture; this message is in the
    // invariant culture, as every message of the library.
    private static void CheckUvSet(int uvSet)
    {
        if (uvSet < 0)
            throw new ArgumentOutOfRangeException(nameof(uvSet), MessageText.Format($"The UV set index is {uvSet}, but it must be 0 or more (0 is the first set)."));
    }

    /// <summary>The names of the groups, after a check that no group is null.</summary>
    private static string[] NamesOf(IReadOnlyList<GeomMeshGroup> groups)
    {
        var names = new string[groups.Count];
        for (int g = 0; g < groups.Count; g++)
            names[g] = (groups[g] ?? throw MessageText.ArgumentError($"Group {g + 1} is null.", nameof(groups))).Name;
        return names;
    }

    /// <summary>
    /// Refuses group names that the file cannot hold: the rules of <see cref="ToObj"/> (<paramref name="ms3d"/> false)
    /// or of <see cref="ToMs3d"/> (true). The exports call it, and so does a caller that checks names before it reads
    /// any GEOM (the <c>morph export-mesh</c> command of the CLI checks its option <c>--names</c> with it), so that
    /// the rules exist one time.
    /// </summary>
    /// <param name="names">The names of the groups, in file order.</param>
    /// <param name="ms3d">True for an MS3D file, false for an OBJ file.</param>
    /// <exception cref="ArgumentException">A name cannot be written, or (MS3D) there are more than
    /// <see cref="Ms3dRules.MaxGroups"/> groups. The parameter name is <c>groups</c>.</exception>
    internal static void CheckGroupNames(IReadOnlyList<string> names, bool ms3d)
    {
        if (ms3d)
            CheckMs3dNames(names);
        else
            CheckObjNames(names);
    }

    private static void CheckObjNames(IReadOnlyList<string> names)
    {
        var numberOf = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int g = 0; g < names.Count; g++)
        {
            int number = g + 1;
            string name = names[g];
            if (name.Length == 0)
                throw MessageText.ArgumentError($"The name of group {number} is empty, which an OBJ group name cannot be.", "groups");
            if (name.AsSpan().IndexOfAny(" \t\r\n") >= 0)
                throw MessageText.ArgumentError(
                    $"The name of {MessageText.Group(number, name)} has a space, a tab or a line break, which an OBJ group name cannot have.",
                    "groups");
            int surrogate = MessageText.LoneSurrogateIndex(name);
            if (surrogate >= 0)
                throw SurrogateError(surrogate, "an OBJ file", "groups", $"The name of group {number}");
            if (!numberOf.TryAdd(name, number))
                throw MessageText.ArgumentError(
                    $"{Capital(MessageText.Group(number, name))} has the name of group {numberOf[name]}; the groups of an OBJ file need different names.",
                    "groups");
        }
    }

    private static void CheckMs3dNames(IReadOnlyList<string> names)
    {
        if (names.Count > Ms3dRules.MaxGroups)
            throw MessageText.ArgumentError(
                $"There are {names.Count} groups, but an MS3D triangle names its group in one byte, so at most {Ms3dRules.MaxGroups}.",
                "groups");
        for (int g = 0; g < names.Count; g++)
        {
            int number = g + 1;
            string name = names[g];
            int surrogate = MessageText.LoneSurrogateIndex(name);
            if (surrogate >= 0)
                throw SurrogateError(surrogate, "an MS3D group name", "groups", $"The name of group {number}");
            int nul = name.IndexOf('\0', StringComparison.Ordinal);
            if (nul >= 0)
                throw NulError(nul, "an MS3D group", "groups", $"The name of {MessageText.Group(number, name)}");
            int bytes = Encoding.UTF8.GetByteCount(name);
            if (bytes > Ms3dText.NameSize)
                throw TooLongError(bytes, "an MS3D group", "groups", $"The name of {MessageText.Group(number, name)}");
        }
    }
}
