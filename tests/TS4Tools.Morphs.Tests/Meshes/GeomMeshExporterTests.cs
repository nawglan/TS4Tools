// Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 349-392 and MS3D.cs lines 425-634, 944-966, 1057-1075,
// 1339-1346, with Geometry.cs lines 1096-1108. MorphMaker is a WinForms program that cannot run here, so every
// expected value is derived by hand from those lines; each test says how.

using AwesomeAssertions;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Morphs.Tests.Meshes;

public class GeomMeshExporterTests
{
    private static GeomMeshGroup Group(string name, params GeomTestMesh[] meshes) =>
        new(name, meshes.Select(m => m.Block()));

    // ---- OBJ ----

    [Fact]
    public void CheckGroupNames_GivesTheErrorsOfTheExports_ForNamesAlone()
    {
        // The command line checks --names with this method before it reads a GEOM; the exports call it too.
        var obj = () => GeomMeshExporter.CheckGroupNames(["a", "a"], ms3d: false);
        obj.Should().Throw<ArgumentException>().WithMessage("Group 2 ('a') has the name of group 1; the groups of an OBJ file need different names.*")
            .Which.ParamName.Should().Be("groups");
        var ms3d = () => GeomMeshExporter.CheckGroupNames(["a", new string('x', 33)], ms3d: true);
        ms3d.Should().Throw<ArgumentException>().WithMessage("The name of group 2 (*) has 33 UTF-8 bytes, more than the 32 bytes of an MS3D group name.*");
        GeomMeshExporter.CheckGroupNames(["a", "a"], ms3d: true); // MS3D names need not differ
        GeomMeshExporter.CheckGroupNames(["TS4Mesh_lod0", "TS4Mesh_lod1"], ms3d: false);
        var many = () => GeomMeshExporter.CheckGroupNames([.. Enumerable.Repeat("g", 257)], ms3d: true);
        many.Should().Throw<ArgumentException>().WithMessage("There are 257 groups*");
    }

    [Fact]
    public void ToObj_HeadMeshWithIds_GivesEveryValue()
    {
        var geom = GeomTestMesh.Triangle();

        var obj = GeomMeshExporter.ToObj([Group("TS4Head_lod0", geom)], 0, includeVertexIds: true);

        // OBJ.cs lines 375-383: one v, vt, vn and #vid for each GEOM vertex; the UV of set 0 with V = 1 - V (UV(uv, true),
        // lines 780-791).
        obj.Positions.Should().Equal(geom.Vertices.Select(v => v.Position));
        obj.Normals.Should().Equal(geom.Vertices.Select(v => v.Normal));
        obj.TextureCoordinates.Should().Equal(new Vector2(0.125f, 1f), new Vector2(0.25f, 0.75f), new Vector2(0.375f, 0.5f));
        obj.VertexIds.Should().Equal(100u, 101u, 102u);
        // Lines 385-388 with Face(int[], int), lines 955-966: the three indices of a corner are the vertex + 1.
        obj.Groups.Should().ContainSingle().Which.Name.Should().Be("TS4Head_lod0");
        obj.Groups[0].Faces.Should().Equal(new ObjFace(new ObjCorner(1, 1, 1), new ObjCorner(2, 2, 2), new ObjCorner(3, 3, 3)));
    }

    [Fact]
    public void ToObj_UvSet1_MapsUAndFlipsV()
    {
        var geom = GeomTestMesh.Triangle();

        var obj = GeomMeshExporter.ToObj([Group("body", geom)], 1, includeVertexIds: false);

        // Line 380: U = (U + 1) / 2 for a set above 0, then V = 1 - V: (-0.5, 0.75) -> (0.25, 0.25), and so on.
        obj.TextureCoordinates.Should().Equal(new Vector2(0.25f, 0.25f), new Vector2(0.375f, 0.25f), new Vector2(0.5f, 0.25f));
        obj.VertexIds.Should().BeEmpty();
    }

    [Fact]
    public void ToObj_TwoGroups_OffsetsTheFacesOfTheSecond()
    {
        var obj = GeomMeshExporter.ToObj(
            [Group("TS4Head_lod0", GeomTestMesh.Triangle()), Group("TS4Head_lod1", GeomTestMesh.Triangle(idBase: 200))],
            0, includeVertexIds: true);

        // Line 389: vertOffset grows by the vertices of each GEOM, so the second triangle is 4, 5, 6.
        obj.Positions.Should().HaveCount(6);
        obj.VertexIds.Should().Equal(100u, 101u, 102u, 200u, 201u, 202u);
        obj.Groups.Select(g => g.Name).Should().Equal("TS4Head_lod0", "TS4Head_lod1");
        obj.Groups[1].Faces.Should().Equal(new ObjFace(new ObjCorner(4, 4, 4), new ObjCorner(5, 5, 5), new ObjCorner(6, 6, 6)));
    }

    [Fact]
    public void ToObj_JoinedGroup_GivesOneGroupWithTheFacesOfBoth()
    {
        // MakeDMAP.cs lines 82-84: body.AppendMesh(head), then one group. AppendMesh (GEOM.cs lines 1909-1916) adds the
        // vertex count of the first mesh to the faces of the second.
        var body = GeomTestMesh.Triangle();
        var head = GeomTestMesh.Triangle(idBase: 7);
        head.Vertices[0].Position = new Vector3(9f, 9f, 9f);

        var obj = GeomMeshExporter.ToObj([Group("yfBody", body, head)], 1, includeVertexIds: false);

        obj.Groups.Should().ContainSingle();
        obj.Positions.Should().HaveCount(6);
        obj.Positions[3].Should().Be(new Vector3(9f, 9f, 9f));
        obj.Groups[0].Faces.Should().Equal(
            new ObjFace(new ObjCorner(1, 1, 1), new ObjCorner(2, 2, 2), new ObjCorner(3, 3, 3)),
            new ObjFace(new ObjCorner(4, 4, 4), new ObjCorner(5, 5, 5), new ObjCorner(6, 6, 6)));
    }

    [Fact]
    public void ToObj_WrittenAndRead_GivesTheSameMesh()
    {
        var obj = GeomMeshExporter.ToObj([Group("TS4Head_lod0", GeomTestMesh.Triangle())], 0, includeVertexIds: true);
        using var stream = new MemoryStream();
        ObjWriter.Write(obj, stream);
        stream.Position = 0;

        var back = ObjReader.Read(stream);

        back.VertexIds.Should().Equal(obj.VertexIds);
        back.Groups[0].Faces.Should().Equal(obj.Groups[0].Faces);
        back.Positions.Should().Equal(obj.Positions);
        back.TextureCoordinates.Should().Equal(obj.TextureCoordinates);
        back.Normals.Should().Equal(obj.Normals);
    }

    public static TheoryData<string, Func<IReadOnlyList<GeomMeshGroup>>, int, bool> RefusedObjExports() => new()
    {
        // A missing UV set is refused also with vertex IDs, where legacy skips the check (OBJ.cs lines 361-374).
        // uvSet is an index (0 for the first set), and the message calls it one.
        { "GEOM 1 of group 1 ('a') has no UV set with the index 2: its 2 UV sets have the indices 0 to 1.", () => [Group("a", GeomTestMesh.Triangle())], 2, true },
        { "GEOM 1 of group 1 ('a') has no UV set with the index 2: its 2 UV sets have the indices 0 to 1.", () => [Group("a", GeomTestMesh.Triangle())], 2, false },
        { "GEOM 1 of group 1 ('a') has no UV set with the index 1: its one UV set has the index 0.", () => [Group("a", GeomTestMesh.Triangle(usages: [1, 2, 3, 4, 5]))], 1, false },
        { "GEOM 1 of group 1 ('a') has no UV set with the index 0: it has no UV sets.", () => [Group("a", GeomTestMesh.Triangle(usages: [1, 2, 4, 5]))], 0, false },
        { "Group 1 ('a') has no vertex IDs, and the export asks for them.", () => [Group("a", GeomTestMesh.Triangle(usages: [1, 2, 3, 3, 4, 5]))], 0, true },
        { "The name of group 1 is empty, which an OBJ group name cannot be. (Parameter 'groups')", () => [Group("", GeomTestMesh.Triangle())], 0, false },
        { "The name of group 1 ('a b') has a space, a tab or a line break, which an OBJ group name cannot have. (Parameter 'groups')", () => [Group("a b", GeomTestMesh.Triangle())], 0, false },
        { "Group 2 ('a') has the name of group 1; the groups of an OBJ file need different names.", () => [Group("a", GeomTestMesh.Triangle()), Group("a", GeomTestMesh.Triangle())], 0, false },
        // ObjWriter would write U+FFFD in place of a lone surrogate, and the name would read back as another one.
        { "The name of group 2 has half of a surrogate pair at char index 2, which UTF-8, and so an OBJ file, cannot store.", () => [Group("ok", GeomTestMesh.Triangle()), Group("ab\uD800c", GeomTestMesh.Triangle())], 0, false },
        { "The name of group 1 has half of a surrogate pair at char index 0, which UTF-8, and so an OBJ file, cannot store.", () => [Group("\uDC00", GeomTestMesh.Triangle())], 0, false },
        { "GEOM 1 of group 1 ('a') has no normal at vertex 1.", () => [Group("a", GeomTestMesh.Triangle(usages: [1, 3, 3, 4, 5]))], 0, false },
        { "GEOM 1 of group 1 ('a') has face 1 with a vertex index that is not below its", () => [Group("a", BadFace())], 0, false },
        { "GEOM 2 of group 1 ('a') and GEOM 1 differ: one has vertex IDs and the other has none", () => [Group("a", GeomTestMesh.Triangle(), GeomTestMesh.Triangle(usages: [1, 2, 3, 3, 7, 4, 5]))], 0, false },
    };

    [Theory]
    [MemberData(nameof(RefusedObjExports))]
    public void ToObj_GeomThatCannotBeExported_Throws(string message, Func<IReadOnlyList<GeomMeshGroup>> groups, int uvSet, bool ids)
    {
        var act = () => GeomMeshExporter.ToObj(groups(), uvSet, ids);

        act.Should().Throw<ArgumentException>().WithMessage($"*{message}*");
    }

    [Fact]
    public void ToObj_NegativeUvSet_Throws()
    {
        var act = () => GeomMeshExporter.ToObj([Group("a", GeomTestMesh.Triangle())], -1, false);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static GeomTestMesh BadFace()
    {
        var mesh = GeomTestMesh.Triangle();
        mesh.Faces[0] = (0, 1, 3);
        return mesh;
    }

    // ---- MS3D ----

    [Fact]
    public void ToMs3d_HeadMesh_GivesEveryValue()
    {
        var geom = GeomTestMesh.Triangle();

        var model = GeomMeshExporter.ToMs3d([Group("TS4Head_lod0", geom)], TestRig.Create(), 0);

        // MS3D.cs lines 439-440 and 596-600: version 4, 24 frames per second, no material.
        model.Version.Should().Be(4);
        model.AnimationFps.Should().Be(24f);
        model.Materials.Should().BeEmpty();

        // Lines 466-474: the position and the joint of bone 0. The filter (lines 432-435) drops b__ROOT_slot and
        // b__CAS_LowerLip__, so the joints are ROOT, Spine0, Head, and the GEOM bones 0, 1, 2 are joints 0, 1, 2.
        model.Vertices.Select(v => v.Position).Should().Equal(geom.Vertices.Select(v => v.Position));
        model.Vertices.Select(v => v.BoneId).Should().Equal((byte)0, (byte)1, (byte)2);
        // Lines 564-576: each vertex is used by one corner.
        model.Vertices.Should().OnlyContain(v => v.ReferenceCount == 1);

        // Lines 476-510 for weights {255, 0, 0, 0}: percent {100, 0, 0}, total 100, no other joint; lines 511-516: the
        // GEOM has tag values, so subversion 3 with the ID and the tag value.
        model.VertexExtraSubversion.Should().Be(3);
        model.VertexExtras.Select(e => (e.Weight0, e.Weight1, e.Weight2))
            .Should().AllBeEquivalentTo(((byte)100, (byte)0, (byte)0));
        model.VertexExtras.Select(e => (e.Bone1, e.Bone2, e.Bone3))
            .Should().AllBeEquivalentTo((Ms3dVertex.NoJoint, Ms3dVertex.NoJoint, Ms3dVertex.NoJoint));
        model.VertexExtras.Select(e => e.VertexId).Should().Equal(100u, 101u, 102u);
        model.VertexExtras.Select(e => e.TagValue).Should().Equal(0xFF000000u, 0xFF000001u, 0xFF000002u);

        // Lines 527-559: the normals of the corners are the vertex normals, the UV of set 0 is not flipped.
        var triangle = model.Triangles.Should().ContainSingle().Subject;
        triangle.VertexIndices.Should().Equal((ushort)0, (ushort)1, (ushort)2);
        triangle.Normals.Should().Equal(geom.Vertices.Select(v => v.Normal));
        triangle.TextureCoordinates.Should().Equal(new Vector2(0.125f, 0f), new Vector2(0.25f, 0.25f), new Vector2(0.375f, 0.5f));
        triangle.GroupIndex.Should().Be(0);

        model.Groups.Should().ContainSingle().Which.Name.Should().Be("TS4Head_lod0");
        model.Groups[0].TriangleIndices.Should().Equal((ushort)0);
        model.Groups[0].MaterialIndex.Should().Be(-1);
        model.CommentSubversion.Should().Be(1);
        model.GroupComments.Should().ContainSingle().Which.Index.Should().Be(0);
        model.ModelComment.Should().BeNull();
        model.JointExtraSubversion.Should().Be(1);
        model.ModelExtraSubversion.Should().Be(1);
        model.ModelExtra!.JointSize.Should().Be(0.012f);
    }

    [Fact]
    public void ToMs3d_TestRig_GivesTheJointsWithEulerAngles()
    {
        var model = GeomMeshExporter.ToMs3d([Group("g", GeomTestMesh.Triangle())], TestRig.Create(), 0);

        // Joint (MS3D.cs lines 944-966): the local rotation as toEuler (Geometry.cs lines 1096-1108) and the local
        // position. Spine0 (x = w = sqrt(0.5)): atan2(2(yz + wx), w^2 - x^2 - y^2 + z^2) = atan2(1, 0) = pi/2, the
        // other two angles 0. Head (z = w = sqrt(0.5)): the third angle atan2(2(xy + wz), w^2 + x^2 - y^2 - z^2) = pi/2.
        float halfPi = (float)(Math.PI / 2);
        model.Joints.Select(j => (j.Name, j.ParentName)).Should().Equal(
            ("b__ROOT__", ""), ("b__Spine0__", "b__ROOT__"), ("b__Head__", "b__Spine0__"));
        model.Joints[0].Rotation.Should().Be(Vector3.Zero);
        model.Joints[1].Rotation.Should().Be(new Vector3(halfPi, 0f, 0f));
        model.Joints[1].Position.Should().Be(new Vector3(0f, 1f, 0.25f));
        model.Joints[2].Rotation.Should().Be(new Vector3(0f, 0f, halfPi));
        model.Joints.Should().OnlyContain(j => j.RotationKeyframes.Count == 0 && j.TranslationKeyframes.Count == 0);

        // Lines 618-631: r, g and b step down from 1 by 0.2, b fastest.
        model.JointColors.Should().HaveCount(3);
        model.JointColors[0].Should().Be(new Vector3(1f, 1f, 1f));
        model.JointColors[1].Should().Be(new Vector3(1f, 1f, 0.8f));
        model.JointColors[2].Z.Should().BeApproximately(0.6f, 1e-6f);
    }

    [Fact]
    public void ToMs3d_GroupComment_HasTheLinesOfLegacyWithCrLf()
    {
        var geom = GeomTestMesh.Triangle();
        geom.Shader = 0x12345678;
        geom.Mtnf = GeomTestMesh.TwoParameterMtnf();

        var model = GeomMeshExporter.ToMs3d([Group("g", geom)], TestRig.Create(), 0);

        // MS3D.cs lines 1057-1075 and the FVF count of lines 586-593: 8 distinct usages of 1,2,3,3,7,4,5,10,6; the TGI
        // as "T G I" (TGI.cs line 187, "0x" and "-0x" cut); EmbeddedSize is chunkSize = 16 + 2 * 16 + 12 (GEOM.cs lines
        // 3102-3105); the words are toDataArray (lines 3294-3335): the header, the two parameters and the values
        // 0.5f (3F000000), -1f (BF800000) and 7.
        string expected =
            "FVFItems: 8\r\nHasTagVal: 1\r\nTableType: 0\r\nReferences: 1\r\n" +
            "TGIRef00: 00B2D882 00000000 44197BC66DBFC80D\r\n" +
            "EmbeddedType: 12345678\r\nEmbeddedSize: 60\r\n" +
            "EmbeddedLong000: 464E544D\r\nEmbeddedLong001: 00000000\r\nEmbeddedLong002: 0000000C\r\nEmbeddedLong003: 00000002\r\n" +
            "EmbeddedLong004: 11111111\r\nEmbeddedLong005: 00000001\r\nEmbeddedLong006: 00000002\r\nEmbeddedLong007: 00000030\r\n" +
            "EmbeddedLong008: 22222222\r\nEmbeddedLong009: 00000002\r\nEmbeddedLong010: 00000001\r\nEmbeddedLong011: 00000038\r\n" +
            "EmbeddedLong012: 3F000000\r\nEmbeddedLong013: BF800000\r\nEmbeddedLong014: 00000007\r\n";
        model.GroupComments[0].Text.Should().Be(expected);
    }

    [Fact]
    public void ToMs3d_GeomWithNoShader_WritesSizeZeroAndNoData()
    {
        var model = GeomMeshExporter.ToMs3d([Group("g", GeomTestMesh.Triangle(usages: [1, 2, 3, 4, 5]))], TestRig.Create(), 0);

        model.GroupComments[0].Text.Should().Be(
            "FVFItems: 5\r\nHasTagVal: 0\r\nTableType: 0\r\nReferences: 1\r\n" +
            "TGIRef00: 00B2D882 00000000 44197BC66DBFC80D\r\nEmbeddedType: 00000000\r\nEmbeddedSize: 0\r\n");
    }

    /// <summary>
    /// Each way the MTNF of the 60 bytes of <see cref="GeomTestMesh.TwoParameterMtnf"/> can fail the checks, with the
    /// text for that way: fewer bytes than the header, a negative parameter count, more parameter entries than the
    /// bytes hold, and parameter values that the bytes do not hold.
    /// </summary>
    public static TheoryData<string, Func<byte[]>> UnreadableMtnfs() => new()
    {
        { "has 8 bytes, less than its header of 16 bytes", () => GeomTestMesh.TwoParameterMtnf()[..8] },
        { "has the parameter count -1, which is negative", () => WithInt(12, -1) },
        { "has the parameter count 99: the header and the parameter entries need 1600 bytes, more than its 60 bytes", () => WithInt(12, 99) },
        // The first parameter has 1000 values in place of 1: 4 header words, 8 entry words, 1000 + 1 value words.
        { "needs 4052 bytes for its header, its 2 parameter entries and their values, more than its 60 bytes", () => WithInt(24, 1000) },
    };

    private static byte[] WithInt(int offset, int value)
    {
        byte[] mtnf = GeomTestMesh.TwoParameterMtnf();
        BinaryPrimitives.WriteInt32LittleEndian(mtnf.AsSpan(offset), value);
        return mtnf;
    }

    [Theory]
    [MemberData(nameof(UnreadableMtnfs))]
    public void ToMs3d_MtnfThatCannotBeRead_Throws(string text, Func<byte[]> mtnf)
    {
        var geom = GeomTestMesh.Triangle();
        geom.Shader = 1;
        geom.Mtnf = mtnf();

        var act = () => GeomMeshExporter.ToMs3d([Group("g", geom)], TestRig.Create(), 0);

        act.Should().Throw<ArgumentException>()
            .Which.Message.Should().Be($"The MTNF of GEOM 1 of group 1 ('g') {text}, so its comment cannot be written.");
    }

    /// <summary>
    /// The weight cases of MS3D.cs lines 476-510. Percent = round(w / 255 * 100) with Math.Round (to even); the GEOM
    /// bones are ROOT, Spine0, Head and a hash that the rig does not have.
    /// </summary>
    public static TheoryData<byte[], byte[], byte[], byte[]> WeightCases() => new()
    {
        // 128, 64, 63 -> 50.2, 25.1, 24.7 -> 50, 25, 25: total 100, no change; the fourth joint has weight 0.
        { [128, 64, 63, 0], [0, 1, 2, 3], [50, 25, 25], [0, 1, 2, 255] },
        // 85 x 3 -> 33 x 3 = 99 < 100 and weight 3 is 0: the first takes the rest, 34 (line 487). The fourth joint has
        // 100 - 99 > 0 (line 503, the total before the change), so it is translated: Spine0.
        { [85, 85, 85, 0], [2, 1, 0, 1], [34, 33, 33], [2, 1, 0, 1] },
        // 130, 127 -> 51, 50 = 101 > 100: the first becomes 51 + 100 - 101 = 50 (line 486); joint 2 has weight 0.
        { [130, 127, 0, 0], [1, 0, 2, 2], [50, 50, 0], [1, 0, 255, 255] },
        // 200 -> 78; weight 3 is 55, so no change; bone 3 is a hash that the rig lacks (none); the fourth joint has
        // 22 > 0: Head.
        { [200, 0, 0, 55], [3, 0, 0, 2], [78, 0, 0], [255, 255, 255, 2] },
        // Bone index 9 is not below the 4 bones of the GEOM (line 467): no joint.
        { [255, 0, 0, 0], [9, 0, 0, 0], [100, 0, 0], [255, 255, 255, 255] },
        // Weights that add up to more than 255: 0, 78, 78 = 156. Legacy adds (byte)(100 - 156) to 0, which wraps to
        // 200; the port gives 0 (planned difference).
        { [0, 200, 200, 0], [0, 1, 2, 0], [0, 78, 78], [0, 1, 2, 255] },
    };

    [Theory]
    [MemberData(nameof(WeightCases))]
    public void ToMs3d_Weights_FollowTheRulesOfLegacy(byte[] weights, byte[] bones, byte[] percent, byte[] joints)
    {
        var geom = GeomTestMesh.Triangle();
        geom.BoneHashes.Add(0xDEADBEEF);
        geom.Vertices[0].Weights = weights;
        geom.Vertices[0].Bones = bones;

        var model = GeomMeshExporter.ToMs3d([Group("g", geom)], TestRig.Create(), 0);

        var extra = model.VertexExtras[0];
        new[] { extra.Weight0, extra.Weight1, extra.Weight2 }.Should().Equal(percent);
        new[] { model.Vertices[0].BoneId, extra.Bone1, extra.Bone2, extra.Bone3 }.Should().Equal(joints);
    }

    [Fact]
    public void ToMs3d_Version5FloatWeights_AreConvertedAsLegacyReadsThem()
    {
        var geom = GeomTestMesh.Triangle(GeomBlock.Version5, [1, 2, 3, 3, 4, 5, 10]);
        // Bones.ReadWeights (GEOM.cs lines 2427-2431): (byte)min(w * 255, 255): 127.5 -> 127, 63.75 -> 63. Percent
        // 49.8 -> 50, 24.7 -> 25, 25: total 100.
        geom.Vertices[0].FloatWeights = [0.5f, 0.25f, 0.25f, 0f];
        // A negative weight and NaN give 0 (planned difference: the cast is not defined there); 2 gives 255.
        geom.Vertices[1].FloatWeights = [-0.5f, float.NaN, 2f, 0f];

        var model = GeomMeshExporter.ToMs3d([Group("g", geom)], TestRig.Create(), 0);

        model.VertexExtraSubversion.Should().Be(2);
        var e0 = model.VertexExtras[0];
        (e0.Weight0, e0.Weight1, e0.Weight2).Should().Be(((byte)50, (byte)25, (byte)25));
        var e1 = model.VertexExtras[1];
        (e1.Weight0, e1.Weight1, e1.Weight2).Should().Be(((byte)0, (byte)0, (byte)100));
        e1.TagValue.Should().BeNull();
    }

    [Fact]
    public void ToMs3d_GroupsWithAndWithoutTagValues_WriteSubversion3WithTag0()
    {
        // Legacy sets the subversion for each vertex (lines 511-522), so the last GEOM decides; the port writes 3
        // when any group has tag values.
        var model = GeomMeshExporter.ToMs3d(
            [Group("a", GeomTestMesh.Triangle()), Group("b", GeomTestMesh.Triangle(usages: [1, 2, 3, 3, 4, 5]))],
            TestRig.Create(), 0);

        model.VertexExtraSubversion.Should().Be(3);
        model.VertexExtras.Select(e => e.TagValue).Should().Equal(0xFF000000u, 0xFF000001u, 0xFF000002u, 0u, 0u, 0u);
        // Lines 514 and 520: with no vertex IDs the ID is the index of the vertex in its GEOM.
        model.VertexExtras.Select(e => e.VertexId).Should().Equal(100u, 101u, 102u, 0u, 1u, 2u);
        model.Triangles[1].VertexIndices.Should().Equal((ushort)3, (ushort)4, (ushort)5);
        model.Triangles[1].GroupIndex.Should().Be(1);
        model.GroupComments.Select(c => c.Index).Should().Equal(0, 1);
    }

    [Fact]
    public void ToMs3d_UvSet1_MapsUAndKeepsV()
    {
        var model = GeomMeshExporter.ToMs3d([Group("g", GeomTestMesh.Triangle())], TestRig.Create(), 1);

        // Lines 540-545: U = (U + 1) / 2, V as stored.
        model.Triangles[0].TextureCoordinates.Should().Equal(new Vector2(0.25f, 0.75f), new Vector2(0.375f, 0.75f), new Vector2(0.5f, 0.75f));
    }

    [Fact]
    public void ToMs3d_JoinedGroup_RemapsTheBonesAsAppendMesh()
    {
        // AppendMesh (GEOM.cs lines 1817-1868): the joined list is ROOT, Spine0 (the first mesh), then Head (the hash
        // of the second mesh that the list lacks). An assignment with weight 0 becomes 0, so the last vertex, whose
        // bone 0 has weight 0, gets bone 0 = ROOT, which the MS3D export translates (MS3D.cs line 469) to joint 0.
        var first = GeomTestMesh.Triangle();
        first.BoneHashes.Clear();
        first.BoneHashes.AddRange([TestRig.Hash("b__ROOT__"), TestRig.Hash("b__Spine0__")]);
        foreach (var v in first.Vertices)
        {
            v.Bones = [0, 1, 0, 0];
            v.Weights = [200, 55, 0, 0];
        }

        var second = GeomTestMesh.Triangle();
        second.BoneHashes.Clear();
        second.BoneHashes.AddRange([TestRig.Hash("b__Head__"), TestRig.Hash("b__Spine0__")]);
        second.Vertices[0].Bones = [0, 1, 0, 0];
        second.Vertices[0].Weights = [255, 0, 0, 0];
        second.Vertices[2].Bones = [1, 0, 0, 0];
        second.Vertices[2].Weights = [0, 255, 0, 0];

        var model = GeomMeshExporter.ToMs3d([Group("yfBody", first, second)], TestRig.Create(), 0);

        // First mesh: 200, 55 -> 78, 22 = 100; ROOT and Spine0.
        model.Vertices[0].BoneId.Should().Be(0);
        model.VertexExtras[0].Bone1.Should().Be(1);
        (model.VertexExtras[0].Weight0, model.VertexExtras[0].Weight1).Should().Be(((byte)78, (byte)22));
        // Second mesh, vertex 0: Head.
        model.Vertices[3].BoneId.Should().Be(2);
        // Second mesh, vertex 2: bone 0 (weight 0) -> 0 = ROOT; bone 1 (weight 255, hash Head) -> Head. Alone, the GEOM
        // would give its bone 1 = Spine0 for the vertex joint.
        model.Vertices[5].BoneId.Should().Be(0);
        model.VertexExtras[5].Bone1.Should().Be(2);
        model.Groups.Should().ContainSingle();
        model.Triangles[1].VertexIndices.Should().Equal((ushort)3, (ushort)4, (ushort)5);
    }

    [Fact]
    public void ToMs3d_RigWith130Joints_WritesJoint128AsByte0x80AndReadsItBack()
    {
        // The horse rigs of the game have 130 joints after the filter. TranslateBone returns (sbyte)128 = -128, the
        // byte 0x80, for joint 128.
        var rig = new RigResource(new TS4Tools.ResourceKey(RigResource.TypeId, 0, 2), ReadOnlyMemory<byte>.Empty);
        for (int i = 0; i < 130; i++)
            rig.AddBone(TestRig.Bone($"b__J{i:D3}__", i - 1));
        var geom = GeomTestMesh.Triangle();
        geom.BoneHashes.Clear();
        geom.BoneHashes.AddRange([TestRig.Hash("b__J128__"), TestRig.Hash("b__J129__")]);
        foreach (var v in geom.Vertices)
        {
            v.Bones = [0, 1, 0, 0];
            v.Weights = [128, 127, 0, 0];
        }

        var model = GeomMeshExporter.ToMs3d([Group("horse", geom)], rig, 0);
        byte[] bytes = Ms3dWriter.Write(model);
        var back = Ms3dReader.Read(bytes);

        model.Joints.Should().HaveCount(130);
        model.Vertices[0].BoneId.Should().Be(0x80);
        model.VertexExtras[0].Bone1.Should().Be(0x81);
        back.GetBones(0).Should().Equal(128, 129, -1, -1);
    }

    [Fact]
    public void ToMs3d_RigWith256JointsAfterTheFilter_Throws()
    {
        var rig = new RigResource(new TS4Tools.ResourceKey(RigResource.TypeId, 0, 3), ReadOnlyMemory<byte>.Empty);
        for (int i = 0; i < 256; i++)
            rig.AddBone(TestRig.Bone($"b{i}", -1));

        var act = () => GeomMeshExporter.ToMs3d([Group("g", GeomTestMesh.Triangle())], rig, 0);

        act.Should().Throw<ArgumentException>().WithMessage("*256 bones after the filter*");
    }

    [Fact]
    public void ToMs3d_JointColours_RepeatAfter216()
    {
        // Lines 618-631 give 6 steps for each of r, g and b (1, 0.8, 0.6, 0.4, 0.2 and the float rest of 1 - 5 * 0.2,
        // which is not below 0): 216 colours. Legacy gives later joints none; the port repeats them.
        var table = GeomMeshExporter.JointColorTable();
        table.Should().HaveCount(216);
        table[5].Z.Should().BeInRange(0f, 1e-6f);

        var rig = new RigResource(new TS4Tools.ResourceKey(RigResource.TypeId, 0, 4), ReadOnlyMemory<byte>.Empty);
        for (int i = 0; i < 220; i++)
            rig.AddBone(TestRig.Bone($"b{i}", -1));
        var model = GeomMeshExporter.ToMs3d([Group("g", GeomTestMesh.Triangle())], rig, 0);

        model.JointColors.Should().HaveCount(220);
        model.JointColors[216].Should().Be(table[0]);
        model.JointColors[219].Should().Be(table[3]);
    }

    [Fact]
    public void ToMs3d_RigWithNoJointAfterTheFilter_WritesNoColour()
    {
        var rig = new RigResource(new TS4Tools.ResourceKey(RigResource.TypeId, 0, 5), ReadOnlyMemory<byte>.Empty);
        rig.AddBone(TestRig.Bone("b__ROOT_slot", -1));

        var model = GeomMeshExporter.ToMs3d([Group("g", GeomTestMesh.Triangle())], rig, 0);

        model.Joints.Should().BeEmpty();
        model.JointColors.Should().BeEmpty();
        model.Vertices.Should().OnlyContain(v => v.BoneId == Ms3dVertex.NoJoint);
        Ms3dWriter.Write(model).Should().NotBeEmpty();
    }

    public static TheoryData<string, Func<Ms3dModel>> RefusedMs3dExports() => new()
    {
        { "GEOM 1 of group 1 ('a') has no UV set with the index 2: its 2 UV sets have the indices 0 to 1.", () => GeomMeshExporter.ToMs3d([Group("a", GeomTestMesh.Triangle())], TestRig.Create(), 2) },
        { "has no bone assignments", () => GeomMeshExporter.ToMs3d([Group("a", GeomTestMesh.Triangle(usages: [1, 2, 3, 5]))], TestRig.Create(), 0) },
        { "has no bone weights", () => GeomMeshExporter.ToMs3d([Group("a", GeomTestMesh.Triangle(usages: [1, 2, 3, 4]))], TestRig.Create(), 0) },
        { "The name of group 1 ('xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx') has 33 UTF-8 bytes, more than the 32 bytes of an MS3D group name. (Parameter 'groups')", () => GeomMeshExporter.ToMs3d([Group(new string('x', 33), GeomTestMesh.Triangle())], TestRig.Create(), 0) },
        { "The name of group 1 ('a\0b') has a NUL char at char index 1, which ends the text of an MS3D group name. (Parameter 'groups')", () => GeomMeshExporter.ToMs3d([Group("a\0b", GeomTestMesh.Triangle())], TestRig.Create(), 0) },
        // Without the check of the exporter, the Ms3dGroup and Ms3dJoint constructors refuse the name with another text.
        { "The name of group 1 has half of a surrogate pair at char index 2, which UTF-8, and so an MS3D group name, cannot store.", () => GeomMeshExporter.ToMs3d([Group("ab\uD800c", GeomTestMesh.Triangle())], TestRig.Create(), 0) },
        { "The name of rig bone 1 ('b\uDC00') has half of a surrogate pair at char index 1, which UTF-8, and so an MS3D joint, cannot store.", () => GeomMeshExporter.ToMs3d([Group("a", GeomTestMesh.Triangle())], RigWith(TestRig.Bone("b\uDC00", -1)), 0) },
        { "at most 256", () => GeomMeshExporter.ToMs3d([.. Enumerable.Range(0, 257).Select(i => Group($"g{i}", GeomTestMesh.Triangle()))], TestRig.Create(), 0) },
        // The two ways the parent index can name no bone: past the list, or an entry of the list that is null.
        { "Rig bone 1 ('b') has the parent index 7, but the rig has 1 bone, so the parent index must be below 1. (Parameter 'rig')", () => GeomMeshExporter.ToMs3d([Group("a", GeomTestMesh.Triangle())], RigWith(TestRig.Bone("b", 7)), 0) },
        { "Rig bone 1 ('b') has the parent index 1, but the bone list of the rig holds null at that index. (Parameter 'rig')", () => GeomMeshExporter.ToMs3d([Group("a", GeomTestMesh.Triangle())], RigWithNullAfter(TestRig.Bone("b", 1)), 0) },
        { "The name of rig bone 1 ('bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb') has 33 UTF-8 bytes, more than the 32 bytes of an MS3D joint name.", () => GeomMeshExporter.ToMs3d([Group("a", GeomTestMesh.Triangle())], RigWith(TestRig.Bone(new string('b', 33), -1)), 0) },
        { "The name of rig bone 1 ('b\0') has a NUL char at char index 1, which ends the text of an MS3D joint name.", () => GeomMeshExporter.ToMs3d([Group("a", GeomTestMesh.Triangle())], RigWith(TestRig.Bone("b\0", -1)), 0) },
        { "not finite", () => GeomMeshExporter.ToMs3d([Group("a", GeomTestMesh.Triangle())], RigWith(TestRig.Bone("b", -1, new Vector3(float.NaN, 0f, 0f))), 0) },
    };

    private static RigResource RigWithNullAfter(RigBone bone)
    {
        var rig = RigWith(bone);
        rig.Bones.Add(null!);
        return rig;
    }

    [Theory]
    [MemberData(nameof(RefusedMs3dExports))]
    public void ToMs3d_InputThatCannotBeExported_Throws(string message, Func<Ms3dModel> export)
    {
        export.Should().Throw<ArgumentException>().WithMessage($"*{message}*");
    }

    [Fact]
    public void ToMs3d_TooManyVertices_Throws()
    {
        var mesh = new GeomTestMesh { Usages = [1, 2, 3, 4, 5] };
        for (int i = 0; i < 40000; i++)
            mesh.Vertices.Add(new GeomTestVertex { Position = new Vector3(i, 0f, 0f) });
        var block = mesh.Block();

        // Lines 442-457: each GEOM fits, the two together do not.
        var act = () => GeomMeshExporter.ToMs3d([new GeomMeshGroup("a", block), new GeomMeshGroup("b", block)], TestRig.Create(), 0);

        act.Should().Throw<ArgumentException>().WithMessage("*80000 vertices*");
    }

    [Theory]
    // toEuler of a quaternion of unit length: no rotation, and the clamp of r21 for a quaternion just past 90
    // degrees about Y (r21 = -2(xz - wy) = 2wy = 1 within rounding).
    [InlineData(0f, 0f, 0f, 1f, 0f, 0f, 0f)]
    [InlineData(0f, 0f, 0f, 0f, 0f, 0f, 0f)]
    public void EulerOf_SimpleQuaternions_GivesTheAnglesOfLegacy(float x, float y, float z, float w, float ex, float ey, float ez)
    {
        GeomMeshExporter.EulerOf(x, y, z, w).Should().Be(new Vector3(ex, ey, ez));
    }

    [Fact]
    public void EulerOf_QuarterTurnAboutY_ClampsTheSine()
    {
        // (0, 1, 0, 1) is scaled to y = w = sqrt(0.5) in double; r21 = -2(xz - wy) = 2wy is 1 within one rounding,
        // and the clamp of Geometry.cs lines 1102-1103 keeps a value a hair above 1 at 1, so the angle is pi/2 and
        // not NaN.
        var e = GeomMeshExporter.EulerOf(0f, 1f, 0f, 1f);

        e.Y.Should().BeApproximately((float)(Math.PI / 2), 1e-6f);
    }

    [Fact]
    public void EulerOf_QuaternionNotOfUnitLength_IsScaledFirst()
    {
        // (0, 0, 0, 2): legacy Balance gives w = sqrt(1 - 0) = 1 here too. (2, 0, 0, 2) is rotation pi/2 about X once
        // scaled; legacy Balance (Geometry.cs lines 1041-1052) would take m = x^2 = 4 > 1 and normalize as well.
        GeomMeshExporter.EulerOf(0f, 0f, 0f, 2f).Should().Be(Vector3.Zero);
        GeomMeshExporter.EulerOf(2f, 0f, 0f, 2f).X.Should().BeApproximately((float)(Math.PI / 2), 1e-6f);
        // (0.5, 0, 0, 0.5): legacy Balance takes m = 0.25 and sets w = sqrt(0.75), a quaternion of length 0.9 for an
        // angle of 60 degrees; the port scales it to 90 degrees (planned difference).
        GeomMeshExporter.EulerOf(0.5f, 0f, 0f, 0.5f).X.Should().BeApproximately((float)(Math.PI / 2), 1e-6f);
    }

    [Fact]
    public void Export_NamesOfAMillionChars_AreCutInTheMessages()
    {
        string name = new('x', 1_000_000);
        string cut = $"'{new string('x', 20)}...{new string('x', 17)}'";
        (Action Export, string Cut)[] exports =
        [
            (() => GeomMeshExporter.ToObj([Group(name, GeomTestMesh.Triangle(usages: [1, 2, 3, 3, 7, 4, 5, 6]))], 0, true), cut),
            // The tail of the quote keeps the end of the name, here the " b" that the writer refuses.
            (() => GeomMeshExporter.ToObj([Group(name + " b", GeomTestMesh.Triangle())], 0, false), $"'{new string('x', 20)}...{new string('x', 15)} b'"),
            (() => GeomMeshExporter.ToObj([Group(name, GeomTestMesh.Triangle()), Group(name, GeomTestMesh.Triangle())], 0, false), cut),
            (() => GeomMeshExporter.ToMs3d([Group(name, GeomTestMesh.Triangle())], TestRig.Create(), 0), cut),
            (() => GeomMeshExporter.ToMs3d([Group("a", GeomTestMesh.Triangle())], RigWith(TestRig.Bone(name, -1)), 0), cut),
            (() => GeomMeshExporter.ToMs3d([Group("a", GeomTestMesh.Triangle())], RigWith(TestRig.Bone(name, 7)), 0), cut),
        ];

        foreach (var (export, expected) in exports)
        {
            var message = export.Should().Throw<ArgumentException>().Which.Message;
            message.Should().Contain(expected);
            message.Length.Should().BeLessThan(300);
        }
    }

    // Two names of 49 characters that differ only in the last one: the quote of each keeps its tail, and the number
    // of the group (counted from 1, in the order of the list) tells them apart too.
    private static readonly string LongName1 = new string('h', 48) + "1";
    private static readonly string LongName2 = new string('h', 48) + "2";

    [Fact]
    public void ToObj_JoinErrorsOfTwoLongNamesThatDifferInTheLastChar_GiveTwoMessages()
    {
        var good = GeomTestMesh.Triangle();
        var noNormal = GeomTestMesh.Triangle(usages: [1, 3, 3, 4, 5]);

        var first = () => GeomMeshExporter.ToObj([Group(LongName1, noNormal), Group(LongName2, good)], 0, false);
        var second = () => GeomMeshExporter.ToObj([Group(LongName1, good), Group(LongName2, noNormal)], 0, false);

        string a = first.Should().Throw<ArgumentException>().Which.Message;
        string b = second.Should().Throw<ArgumentException>().Which.Message;
        a.Should().Be($"GEOM 1 of group 1 ('{new string('h', 20)}...{new string('h', 16)}1') has no normal at vertex 1.");
        b.Should().Be($"GEOM 1 of group 2 ('{new string('h', 20)}...{new string('h', 16)}2') has no normal at vertex 1.");
        a.Should().NotBe(b);
    }

    [Fact]
    public void ToObj_VertexIdErrorsOfTwoLongNamesThatDifferInTheLastChar_GiveTwoMessages()
    {
        var withIds = GeomTestMesh.Triangle();
        var withoutIds = GeomTestMesh.Triangle(usages: [1, 2, 3, 3, 4, 5]);

        var first = () => GeomMeshExporter.ToObj([Group(LongName1, withoutIds), Group(LongName2, withIds)], 0, true);
        var second = () => GeomMeshExporter.ToObj([Group(LongName1, withIds), Group(LongName2, withoutIds)], 0, true);

        string a = first.Should().Throw<ArgumentException>().Which.Message;
        string b = second.Should().Throw<ArgumentException>().Which.Message;
        a.Should().Be($"Group 1 ('{new string('h', 20)}...{new string('h', 16)}1') has no vertex IDs, and the export asks for them. (Parameter 'groups')");
        b.Should().Be($"Group 2 ('{new string('h', 20)}...{new string('h', 16)}2') has no vertex IDs, and the export asks for them. (Parameter 'groups')");
    }

    private static RigResource RigWith(RigBone bone)
    {
        var rig = new RigResource(new TS4Tools.ResourceKey(RigResource.TypeId, 0, 9), ReadOnlyMemory<byte>.Empty);
        rig.AddBone(bone);
        return rig;
    }
}
