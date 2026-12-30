// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1149-1179 (GEOMsFromOBJ) with OBJ.cs lines 135-168,
// 606-609, 668-682 and 1069-1161; GEOM.cs lines 975-1147 (GEOMsFromMS3D) with lines 2057-2060 and 3364-3368, and
// MS3D.cs lines 942 and 1306-1337. Every expected value is derived by hand from those lines.

using AwesomeAssertions;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Wrappers.Hashing;
using Xunit;

namespace TS4Tools.Morphs.Tests.Meshes;

public class MorphMeshImporterTests
{
    // ---- OBJ ----

    private static ObjMesh FivePositions()
    {
        var obj = new ObjMesh();
        for (int i = 1; i <= 5; i++)
        {
            obj.Positions.Add(new Vector3(i, 0f, 0f));
            obj.Normals.Add(new Vector3(0f, i, 0f));
            obj.VertexIds.Add((uint)(10 * i));
        }

        return obj;
    }

    private static ObjFace Face((int P, int N) a, (int P, int N) b, (int P, int N) c) =>
        new(new ObjCorner(a.P, 0, a.N), new ObjCorner(b.P, 0, b.N), new ObjCorner(c.P, 0, c.N));

    [Fact]
    public void FromObj_Group_GivesTheUsedPositionsInIndexOrderWithTheFirstNormal()
    {
        // GroupPointArray (OBJ.cs lines 135-168): one point for each position index that a corner uses, the first
        // corner of an index gives its normal, and the points are sorted by the index (lines 1151-1160). The faces
        // use positions 3, 1, 4 and 4, 1, 5, so the vertices are positions 1, 3, 4, 5. Position 3 first appears with
        // normal 1, position 1 with normal 2, position 4 with normal 3, position 5 with normal 2. The corners give
        // texture coordinate 0, which legacy cannot read and the import does not need.
        var obj = FivePositions();
        var g = new ObjGroup("TS4Head_lod0");
        g.Faces.Add(Face((3, 1), (1, 2), (4, 3)));
        g.Faces.Add(Face((4, 4), (1, 1), (5, 2)));
        obj.Groups.Add(g);

        var mesh = MorphMeshImporter.FromObj(obj);

        mesh.HasVertexIds.Should().BeTrue();
        var group = mesh.Groups.Should().ContainSingle().Subject;
        group.Vertices.Select(v => v.Position.X).Should().Equal(1f, 3f, 4f, 5f);
        group.Vertices.Select(v => v.Normal.Y).Should().Equal(2f, 1f, 3f, 2f);
        group.Vertices.Select(v => v.VertexId).Should().Equal(10u, 30u, 40u, 50u);
        group.Vertices.Should().OnlyContain(v => v.TextureCoordinate == null && v.BoneIndices == null && v.TagValue == null);
        group.Faces.Should().Equal(new MorphMeshFace(1, 0, 2), new MorphMeshFace(2, 0, 3));
        group.BoneHashes.Should().BeEmpty();
    }

    [Fact]
    public void FromObj_GroupNames_AreSortedByLodAndKeepTheirOrderOtherwise()
    {
        // Group.CompareTo (OBJ.cs lines 668-682): "lod0" or "LOD0" to "lod3" or "LOD3", else -1. "Lod1" has neither
        // spelling. The sort keeps the file order of equal keys.
        var obj = FivePositions();
        foreach (string name in new[] { "body", "x_lod2", "LOD0", "Lod1", "y_lod1" })
        {
            var g = new ObjGroup(name);
            g.Faces.Add(Face((1, 1), (2, 1), (3, 1)));
            obj.Groups.Add(g);
        }

        var mesh = MorphMeshImporter.FromObj(obj);

        mesh.Groups.Select(g => g.Name).Should().Equal("body", "Lod1", "LOD0", "y_lod1", "x_lod2");
        // Legacy sorts the list of the OBJ in place; the import leaves it as it is.
        obj.Groups.Select(g => g.Name).Should().Equal("body", "x_lod2", "LOD0", "Lod1", "y_lod1");
    }

    [Fact]
    public void FromObj_ThreeGroupsWithEqualLods_KeepTheirFileOrder()
    {
        // Planned difference from legacy: List.Sort sorts 3 items with three compare-and-swap steps (lo with mid, lo
        // with hi, mid with hi), so MorphMaker gives c, b, a: the swap of a and c moves a behind b. The stable sort
        // keeps a before b.
        var obj = FivePositions();
        foreach (string name in new[] { "a_lod1", "b_lod1", "c_lod0" })
        {
            var g = new ObjGroup(name);
            g.Faces.Add(Face((1, 1), (2, 1), (3, 1)));
            obj.Groups.Add(g);
        }

        MorphMeshImporter.FromObj(obj).Groups.Select(g => g.Name).Should().Equal("c_lod0", "a_lod1", "b_lod1");
    }

    [Fact]
    public void FromObj_CornerErrors_NameTheTriangle()
    {
        var obj = FivePositions();
        var g = new ObjGroup("g");
        g.Faces.Add(Face((1, 1), (2, 1), (3, 1)));
        g.Faces.Add(Face((1, 1), (2, 0), (3, 1)));
        obj.Groups.Add(g);

        var noNormal = () => MorphMeshImporter.FromObj(obj);
        noNormal.Should().Throw<MeshFileException>().WithMessage(
            "OBJ mesh cannot be imported: triangle 2 of group 1 ('g') (a face with four corners counts as two triangles) " +
            "has a corner without a normal; export the mesh with normals.");

        g.Faces[1] = Face((1, 1), (9, 1), (3, 1));
        var badPosition = () => MorphMeshImporter.FromObj(obj);
        badPosition.Should().Throw<MeshFileException>().WithMessage(
            "OBJ mesh cannot be imported: triangle 2 of group 1 ('g') (a face with four corners counts as two triangles) " +
            "has the position index 9, but it must be from 1 to 5 (the mesh has 5 positions).");

        // An index below the range gets the same rule, which is true for it too.
        g.Faces[1] = Face((1, 1), (0, 1), (3, 1));
        badPosition.Should().Throw<MeshFileException>().WithMessage(
            "OBJ mesh cannot be imported: triangle 2 of group 1 ('g') (a face with four corners counts as two triangles) " +
            "has the position index 0, but it must be from 1 to 5 (the mesh has 5 positions).");

        // A negative normal index: the import needs a normal, so 0 is not in the rule.
        g.Faces[1] = Face((1, 1), (2, -1), (3, 1));
        badPosition.Should().Throw<MeshFileException>().WithMessage(
            "OBJ mesh cannot be imported: triangle 2 of group 1 ('g') (a face with four corners counts as two triangles) " +
            "has the normal index -1, but it must be from 1 to 5 (the mesh has 5 normals).");

        g.Faces[1] = Face((1, 1), (2, 6), (3, 1));
        badPosition.Should().Throw<MeshFileException>().WithMessage(
            "OBJ mesh cannot be imported: triangle 2 of group 1 ('g') (a face with four corners counts as two triangles) " +
            "has the normal index 6, but it must be from 1 to 5 (the mesh has 5 normals).");
    }

    [Fact]
    public void FromObj_ErrorsOfTwoLongNamesThatDifferInTheSuffix_GiveTwoMessagesWithTheFileNumber()
    {
        // Names of 49 characters that differ only in the LOD suffix. The file has the lod1 group first, and the sort
        // puts the lod0 group first, but a message gives the number of the group in the ObjMesh (counted from 1).
        string prefix = new('h', 44);
        string cut = $"{new string('h', 20)}...{new string('h', 12)}";
        string BadIn(int bad)
        {
            var obj = FivePositions();
            foreach (var (suffix, index) in new[] { ("_lod1", 0), ("_lod0", 1) })
            {
                var group = new ObjGroup(prefix + suffix);
                group.Faces.Add(Face((1, 1), (2, index == bad ? 0 : 1), (3, 1)));
                obj.Groups.Add(group);
            }

            var act = () => MorphMeshImporter.FromObj(obj);
            return act.Should().Throw<MeshFileException>().Which.Message;
        }

        BadIn(0).Should().Be(
            $"OBJ mesh cannot be imported: triangle 1 of group 1 ('{cut}_lod1') (a face with four corners counts as " +
            "two triangles) has a corner without a normal; export the mesh with normals.");
        BadIn(1).Should().Be(
            $"OBJ mesh cannot be imported: triangle 1 of group 2 ('{cut}_lod0') (a face with four corners counts as " +
            "two triangles) has a corner without a normal; export the mesh with normals.");
    }

    [Fact]
    public void FromObj_GroupNameOfAMillionChars_IsCutInTheMessage()
    {
        var obj = FivePositions();
        var g = new ObjGroup(new string('g', 1_000_000));
        g.Faces.Add(Face((1, 1), (2, 0), (3, 1)));
        obj.Groups.Add(g);

        var act = () => MorphMeshImporter.FromObj(obj);

        act.Should().Throw<MeshFileException>().WithMessage(
            $"OBJ mesh cannot be imported: triangle 1 of group 1 ('{new string('g', 20)}...{new string('g', 17)}') (a face with four corners " +
            "counts as two triangles) has a corner without a normal; export the mesh with normals.")
            .Which.Message.Length.Should().BeLessThan(300);
    }

    [Fact]
    public void FromObj_CornerWithoutNormal_Throws()
    {
        var obj = FivePositions();
        var g = new ObjGroup("g");
        g.Faces.Add(Face((1, 1), (2, 0), (3, 1)));
        obj.Groups.Add(g);

        var act = () => MorphMeshImporter.FromObj(obj);

        act.Should().Throw<MeshFileException>().WithMessage("*without a normal*");
    }

    [Fact]
    public void FromObj_NoIdsAndAGroupWithNoFace_GivesNoIdsAndAnEmptyGroup()
    {
        var obj = FivePositions();
        obj.VertexIds.Clear();
        obj.Groups.Add(new ObjGroup("default"));
        var g = new ObjGroup("g");
        g.Faces.Add(Face((1, 1), (2, 1), (3, 1)));
        obj.Groups.Add(g);

        var mesh = MorphMeshImporter.FromObj(obj);

        mesh.HasVertexIds.Should().BeFalse();
        mesh.Groups[0].Vertices.Should().BeEmpty();
        mesh.Groups[1].Vertices.Should().OnlyContain(v => v.VertexId == null);
    }

    [Fact]
    public void FromObj_IdCountThatDoesNotMatch_Throws()
    {
        var obj = FivePositions();
        obj.VertexIds.RemoveAt(0);

        var act = () => MorphMeshImporter.FromObj(obj);

        act.Should().Throw<MeshFileException>();
    }

    [Fact]
    public void FromObj_LargeMeshThatPassesTheChecks_MakesNoMessageText()
    {
        // A message is built only when its check fails. The import of review round 4 built the text of the triangle
        // for every corner before the checks. Measured on this mesh (20,000 triangles, a group name of 47 characters):
        // that code allocated 35.7 MiB (37,428,960 bytes), this code 5.5 MiB (5,772,824 bytes). The bound of 12 MiB
        // lies between the two with a margin of more than two times on each side.
        const int triangles = 20_000;
        var obj = new ObjMesh();
        for (int i = 0; i < triangles + 2; i++)
            obj.Positions.Add(new Vector3(i, 0f, 0f));
        obj.Normals.Add(Vector3.UnitZ);
        var group = new ObjGroup("head_with_a_long_group_name_of_47_chars_lod0_ab");
        for (int f = 0; f < triangles; f++)
            group.Faces.Add(Face((f + 1, 1), (f + 2, 1), (f + 3, 1)));
        obj.Groups.Add(group);
        group.Name.Length.Should().Be(47);
        MorphMeshImporter.FromObj(obj);

        long before = GC.GetAllocatedBytesForCurrentThread();
        var mesh = MorphMeshImporter.FromObj(obj);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        mesh.Groups.Single().Faces.Should().HaveCount(triangles);
        allocated.Should().BeLessThan(12 * 1024 * 1024);
    }

    // ---- MS3D ----

    /// <summary>Four vertices with IDs 100 to 103 and one joint; the triangles are added by each test.</summary>
    private static Ms3dModel FourVertices(int subversion = 2)
    {
        var model = new Ms3dModel { VertexExtraSubversion = subversion };
        Vector3[] positions = [Vector3.Zero, Vector3.UnitX, Vector3.UnitY, new Vector3(0.00005f, 0f, 0f)];
        for (int i = 0; i < 4; i++)
        {
            model.Vertices.Add(new Ms3dVertex(positions[i], 0));
            model.VertexExtras.Add(new Ms3dVertexExtra
            {
                Weight0 = 100,
                VertexId = 100u + (uint)i,
                TagValue = subversion == 3 ? 0xAB000000u + (uint)i : null,
            });
        }

        model.Joints.Add(new Ms3dJoint("b__ROOT__", ""));
        model.Groups.Add(new Ms3dGroup("g"));
        return model;
    }

    private static void AddTriangle(Ms3dModel model, (int V, Vector3 N, Vector2 Uv) a, (int V, Vector3 N, Vector2 Uv) b, (int V, Vector3 N, Vector2 Uv) c)
    {
        var t = new Ms3dTriangle();
        (int V, Vector3 N, Vector2 Uv)[] corners = [a, b, c];
        for (int k = 0; k < 3; k++)
        {
            t.VertexIndices[k] = (ushort)corners[k].V;
            t.Normals[k] = corners[k].N;
            t.TextureCoordinates[k] = corners[k].Uv;
        }

        model.Groups[0].TriangleIndices.Add((ushort)model.Triangles.Count);
        model.Triangles.Add(t);
    }

    [Fact]
    public void FromMs3d_CornerWithAnotherUv_SplitsTheVertex()
    {
        // GEOMsFromMS3D (GEOM.cs lines 990-1074): the slots are the used vertices 0, 1, 2, 3. Triangle 0 fills 0, 1, 2.
        // In triangle 1, vertex 2 has another UV, no filled slot is equal, so it gets a new vertex 4 with the ID of
        // file vertex 2; vertex 1 is equal to slot 1, vertex 3 fills slot 3.
        var n = Vector3.UnitZ;
        var model = FourVertices();
        AddTriangle(model, (0, n, Vector2.Zero), (1, n, Vector2.UnitX), (2, n, Vector2.UnitY));
        AddTriangle(model, (2, n, new Vector2(0.5f, 0.5f)), (1, n, Vector2.UnitX), (3, n, Vector2.One));

        var group = MorphMeshImporter.FromMs3d(model).Groups.Single();

        group.Faces.Should().Equal(new MorphMeshFace(0, 1, 2), new MorphMeshFace(4, 1, 3));
        group.Vertices.Should().HaveCount(5);
        group.Vertices[4].Position.Should().Be(Vector3.UnitY);
        group.Vertices[4].VertexId.Should().Be(102u);
        group.Vertices[4].TextureCoordinate.Should().Be(new Vector2(0.5f, 0.5f));
        group.Vertices[2].TextureCoordinate.Should().Be(Vector2.UnitY);
    }

    [Fact]
    public void FromMs3d_CornerEqualToAnotherVertexWithinTheTolerance_TakesThatVertex()
    {
        // Vertex 3 is 0.00005 from vertex 0. Triangle 1 fills its slot with another normal. In triangle 2 its corner
        // has the normal and UV of vertex 0: it differs from slot 3, and the search (lines 1046-1054) finds slot 0,
        // which is equal within 1e-4, so the face takes vertex 0 and no vertex is added.
        var n = Vector3.UnitZ;
        var model = FourVertices();
        AddTriangle(model, (0, n, Vector2.Zero), (1, n, Vector2.UnitX), (2, n, Vector2.UnitY));
        AddTriangle(model, (1, n, Vector2.UnitX), (2, n, Vector2.UnitY), (3, Vector3.UnitX, Vector2.One));
        AddTriangle(model, (3, n, Vector2.Zero), (2, n, Vector2.UnitY), (1, n, Vector2.UnitX));

        var group = MorphMeshImporter.FromMs3d(model).Groups.Single();

        group.Vertices.Should().HaveCount(4);
        group.Faces[2].Should().Be(new MorphMeshFace(0, 2, 1));
        group.Vertices[3].Normal.Should().Be(Vector3.UnitX);
    }

    [Fact]
    public void FromMs3d_Joints_GiveTheHashesOfTheTrimmedNames()
    {
        // GEOM.cs lines 1126-1131: FNV32 of JointName, which trims chars that are not letters, digits, punctuation or
        // separators from both ends (MS3D.cs lines 1306-1337): "\x01bone+" gives "bone" ('+' is a math symbol), an
        // empty name gives "(none)", and a NUL inside the name stays.
        var n = Vector3.UnitZ;
        var model = FourVertices();
        AddTriangle(model, (0, n, Vector2.Zero), (1, n, Vector2.UnitX), (2, n, Vector2.UnitY));
        model.Joints.Add(new Ms3dJoint { RawName = Field("\u0001bone+") });
        model.Joints.Add(new Ms3dJoint { RawName = Field("") });
        model.Joints.Add(new Ms3dJoint { RawName = Field("a\0b") });

        var group = MorphMeshImporter.FromMs3d(model).Groups.Single();

        group.BoneHashes.Should().Equal(
            FnvHash.Fnv32("b__ROOT__"), FnvHash.Fnv32("bone"), FnvHash.Fnv32("(none)"), FnvHash.Fnv32("a\0b"));
    }

    private static byte[] Field(string text)
    {
        var raw = new byte[32];
        Encoding.ASCII.GetBytes(text).CopyTo(raw, 0);
        return raw;
    }

    [Fact]
    public void FromMs3d_BonesAndWeights_AreConvertedAsLegacyDoes()
    {
        // Lines 1026-1027: bone = max(0, joint), weight = round(percent / 100 * 255). Vertex 0: joints 0, 1, none,
        // none with 60 %, 40 %, 0, 0 -> bones 0, 1, 0, 0 and weights 153, 102, 0, 0. Vertex 1: a stored weight of
        // 200 % gives 510, which legacy wraps to 254; the import gives 255.
        var n = Vector3.UnitZ;
        var model = FourVertices();
        model.Joints.Add(new Ms3dJoint("b__Spine0__", "b__ROOT__"));
        AddTriangle(model, (0, n, Vector2.Zero), (1, n, Vector2.UnitX), (2, n, Vector2.UnitY));
        model.VertexExtras[0].Bone1 = 1;
        model.VertexExtras[0].Weight0 = 60;
        model.VertexExtras[0].Weight1 = 40;
        model.VertexExtras[1].Weight0 = 200;

        var vertices = MorphMeshImporter.FromMs3d(model).Groups.Single().Vertices;

        vertices[0].BoneIndices.Should().Equal((byte)0, (byte)1, (byte)0, (byte)0);
        vertices[0].BoneWeights.Should().Equal((byte)153, (byte)102, (byte)0, (byte)0);
        vertices[1].BoneWeights![0].Should().Be(255);
        vertices[0].TagValue.Should().BeNull();
        vertices[0].VertexId.Should().Be(100u);
    }

    [Fact]
    public void FromMs3d_Subversion3_GivesTheTagValues()
    {
        var n = Vector3.UnitZ;
        var model = FourVertices(subversion: 3);
        AddTriangle(model, (0, n, Vector2.Zero), (1, n, Vector2.UnitX), (2, n, Vector2.UnitY));

        var vertices = MorphMeshImporter.FromMs3d(model).Groups.Single().Vertices;

        vertices.Select(v => v.TagValue).Should().Equal(0xAB000000u, 0xAB000001u, 0xAB000002u);
    }

    [Fact]
    public void FromMs3d_ModelWithoutExtras_GivesNoIdAndNoTag()
    {
        // Legacy throws here (getVertexExtra(v).VertexColor of a null extra, GEOM.cs line 1030). The import gives no ID
        // and no tag value; GetBoneWeights gives 100 % for the vertex joint, so weight 255.
        var n = Vector3.UnitZ;
        var model = FourVertices();
        model.VertexExtras.Clear();
        model.VertexExtraSubversion = null;
        AddTriangle(model, (0, n, Vector2.Zero), (1, n, Vector2.UnitX), (2, n, Vector2.UnitY));

        var mesh = MorphMeshImporter.FromMs3d(model);

        mesh.HasVertexIds.Should().BeFalse();
        mesh.Groups[0].Vertices.Should().OnlyContain(v => v.VertexId == null && v.TagValue == null && v.BoneWeights![0] == 255);
    }

    // ---- Round trips ----

    [Fact]
    public void ObjRoundTrip_GivesThePositionsNormalsAndIdsOfTheGeom()
    {
        var geom = GeomTestMesh.Triangle();
        var obj = GeomMeshExporter.ToObj([new GeomMeshGroup("TS4Head_lod0", geom.Block())], 0, includeVertexIds: true);
        using var stream = new MemoryStream();
        ObjWriter.Write(obj, stream);
        stream.Position = 0;

        var mesh = MorphMeshImporter.FromObj(ObjReader.Read(stream));

        // The OBJ writer writes as many decimals as a value needs to read back as the same float.
        var group = mesh.Groups.Single();
        group.Vertices.Should().HaveCount(3);
        for (int i = 0; i < 3; i++)
        {
            group.Vertices[i].Position.Should().Be(geom.Vertices[i].Position);
            group.Vertices[i].Normal.Should().Be(geom.Vertices[i].Normal);
            group.Vertices[i].VertexId.Should().Be(geom.Vertices[i].Id);
        }

        group.Faces.Should().Equal(new MorphMeshFace(0, 1, 2));
    }

    private static GeomTestMesh WeightedMesh()
    {
        // Five triangles of distinct vertices, with weights that add up to 255 as in game GEOMs.
        byte[][] weights = [[255, 0, 0, 0], [128, 127, 0, 0], [100, 100, 55, 0], [85, 85, 85, 0], [64, 64, 64, 63]];
        var mesh = new GeomTestMesh();
        for (int i = 0; i < 15; i++)
        {
            mesh.Vertices.Add(new GeomTestVertex
            {
                Position = new Vector3(i, i * 0.5f, -i),
                Normal = Vector3.Normalize(new Vector3(1f, i, 2f)),
                Uvs = [new Vector2(i / 16f, 1f - (i / 16f)), new Vector2(0f, 0f)],
                Bones = [(byte)(i % 3), (byte)((i + 1) % 3), (byte)((i + 2) % 3), 0],
                Weights = weights[i % 5],
                Tag = 0xFF000000u | (uint)i,
                Id = 500u + (uint)i,
            });
        }

        for (int t = 0; t < 5; t++)
            mesh.Faces.Add(((ushort)(3 * t), (ushort)((3 * t) + 1), (ushort)((3 * t) + 2)));
        mesh.BoneHashes.AddRange([TestRig.Hash("b__ROOT__"), TestRig.Hash("b__Spine0__"), TestRig.Hash("b__Head__")]);
        return mesh;
    }

    [Fact]
    public void Ms3dRoundTrip_GivesTheValuesOfTheGeom()
    {
        var geom = WeightedMesh();
        var model = GeomMeshExporter.ToMs3d([new GeomMeshGroup("TS4Head_lod0", geom.Block())], TestRig.Create(), 0);

        var mesh = MorphMeshImporter.FromMs3d(Ms3dReader.Read(Ms3dWriter.Write(model)));

        var group = mesh.Groups.Single();
        mesh.HasVertexIds.Should().BeTrue();
        group.Vertices.Should().HaveCount(15);
        group.Faces.Select(f => (f.A, f.B, f.C)).Should().Equal(geom.Faces.Select(f => ((int)f.A, (int)f.B, (int)f.C)));
        for (int i = 0; i < 15; i++)
        {
            var v = group.Vertices[i];
            var g = geom.Vertices[i];
            v.Position.Should().Be(g.Position);
            v.Normal.Should().Be(g.Normal);
            v.TextureCoordinate.Should().Be(g.Uvs[0]);
            v.VertexId.Should().Be(g.Id);
            v.TagValue.Should().Be(g.Tag);

            // The weight bound: the export rounds w / 2.55 to a whole percent (off by at most 0.5) and may move the
            // first percent by 1 so that the three add up to 100 (MS3D.cs lines 483-487 and 503-510), or gives the fourth as the
            // rest of 100, which carries the rounding of the other three (at most 1.5 percent). The import multiplies
            // by 2.55 and rounds (0.5 more). So each weight is within 1.5 * 2.55 + 0.5 = 4.325, that is 4.
            for (int k = 0; k < 4; k++)
            {
                ((int)v.BoneWeights![k]).Should().BeInRange(g.Weights[k] - 4, g.Weights[k] + 4, $"weight {k} of vertex {i}");
                if (g.Weights[k] > 0)
                    group.BoneHashes[v.BoneIndices![k]].Should().Be(geom.BoneHashes[g.Bones[k]], $"bone {k} of vertex {i}");
            }
        }
    }

    [Fact]
    public void Ms3dRoundTrip_CornerWithAnotherUv_IsSplitOnImport()
    {
        var geom = WeightedMesh();
        geom.Faces.Add((2, 1, 3));
        var model = GeomMeshExporter.ToMs3d([new GeomMeshGroup("g", geom.Block())], TestRig.Create(), 0);
        // The last triangle uses vertex 2 again; give that corner another texture coordinate, as an editor that cuts a
        // UV seam does.
        model.Triangles[^1].TextureCoordinates[0] = new Vector2(0.9f, 0.9f);

        var group = MorphMeshImporter.FromMs3d(Ms3dReader.Read(Ms3dWriter.Write(model))).Groups.Single();

        group.Vertices.Should().HaveCount(16);
        group.Faces[^1].Should().Be(new MorphMeshFace(15, 1, 3));
        group.Vertices[15].VertexId.Should().Be(502u);
        group.Vertices[15].Position.Should().Be(geom.Vertices[2].Position);
        group.Vertices[15].TextureCoordinate.Should().Be(new Vector2(0.9f, 0.9f));
    }

    [Fact]
    public void FromMs3d_TriangleInTwoGroups_IsRefused()
    {
        // Planned difference from legacy: legacy imports the triangle once for each group that lists it.
        var n = Vector3.UnitZ;
        var model = FourVertices();
        AddTriangle(model, (0, n, Vector2.Zero), (1, n, Vector2.UnitX), (2, n, Vector2.UnitY));
        AddTriangle(model, (1, n, Vector2.UnitX), (2, n, Vector2.UnitY), (3, n, Vector2.One));
        var second = new Ms3dGroup("second");
        second.TriangleIndices.Add(1);
        model.Groups.Add(second);

        var act = () => MorphMeshImporter.FromMs3d(model);

        act.Should().Throw<MeshFileException>().WithMessage(
            "MS3D model cannot be imported: the triangle index 1 is listed in group 1 and in group 2; each triangle " +
            "must be in one group, one time.");
        // The model is a valid file: the writer and the reader keep it as it is.
        model.CommentSubversion = 1; // the vertex extras of the file follow the comment section
        var bytes = Ms3dWriter.Write(model);
        Ms3dWriter.Write(Ms3dReader.Read(bytes)).Should().Equal(bytes);
    }

    [Fact]
    public void FromMs3d_TriangleTwiceInOneGroup_IsRefused()
    {
        var n = Vector3.UnitZ;
        var model = FourVertices();
        AddTriangle(model, (0, n, Vector2.Zero), (1, n, Vector2.UnitX), (2, n, Vector2.UnitY));
        model.Groups[0].TriangleIndices.Add(0);

        var act = () => MorphMeshImporter.FromMs3d(model);

        act.Should().Throw<MeshFileException>().WithMessage(
            "MS3D model cannot be imported: group 1 lists the triangle index 0 twice; each triangle must be in one " +
            "group, one time.");
    }

    [Fact]
    public void FromMs3d_GroupListThatDiffersFromTheGroupIndexOfTheTriangle_IsImportedByTheList()
    {
        // Legacy reads the triangles of a group from the list of the group (GEOM.cs line 1014) and never reads
        // Ms3dTriangle.GroupIndex, so the import does not require that the two agree.
        var n = Vector3.UnitZ;
        var model = FourVertices();
        AddTriangle(model, (0, n, Vector2.Zero), (1, n, Vector2.UnitX), (2, n, Vector2.UnitY));
        model.Triangles[0].GroupIndex = 7;

        MorphMeshImporter.FromMs3d(model).Groups.Single().Faces.Should().Equal(new MorphMeshFace(0, 1, 2));
    }

    [Fact]
    public void FromMs3d_JointIndexThatNamesNoJoint_GivesTheRuleOfTheIndex()
    {
        var n = Vector3.UnitZ;
        var model = FourVertices();
        AddTriangle(model, (0, n, Vector2.Zero), (1, n, Vector2.UnitX), (2, n, Vector2.UnitY));
        model.Vertices[0].BoneId = 5;

        var act = () => MorphMeshImporter.FromMs3d(model);
        act.Should().Throw<MeshFileException>().Which.Message.Should().Be(
            "MS3D model cannot be imported: vertex 1 has the joint index 5, but it must be 255 (none) or an index below " +
            "the 1 joint of the model.");

        // A joint of the vertex extra: the message names the extra and its property.
        model.Vertices[0].BoneId = 0;
        model.VertexExtras[1].Bone2 = 7;
        act.Should().Throw<MeshFileException>().Which.Message.Should().Be(
            "MS3D model cannot be imported: vertex extra 2 (Bone2) has the joint index 7, but it must be 255 (none) or " +
            "an index below the 1 joint of the model.");

        // A model with no joint.
        model.VertexExtras[1].Bone2 = Ms3dVertex.NoJoint;
        model.Joints.Clear();
        act.Should().Throw<MeshFileException>().Which.Message.Should().Be(
            "MS3D model cannot be imported: vertex 1 has the joint index 0, but it must be 255 (none), because the model " +
            "has no joints.");
    }

    [Fact]
    public void FromMs3d_SplitVertex_HasItsOwnBoneArrays()
    {
        // The bones and weights of a kept vertex are copies: a change of one vertex does not change another.
        var n = Vector3.UnitZ;
        var model = FourVertices();
        AddTriangle(model, (0, n, Vector2.Zero), (1, n, Vector2.UnitX), (2, n, Vector2.UnitY));
        AddTriangle(model, (2, n, new Vector2(0.5f, 0.5f)), (1, n, Vector2.UnitX), (3, n, Vector2.One));

        var vertices = MorphMeshImporter.FromMs3d(model).Groups.Single().Vertices;

        vertices[4].BoneIndices.Should().Equal(vertices[2].BoneIndices);
        vertices[4].BoneIndices.Should().NotBeSameAs(vertices[2].BoneIndices);
        vertices[4].BoneWeights.Should().NotBeSameAs(vertices[2].BoneWeights);
        vertices.Should().OnlyContain(v => v.BoneIndices != null && v.BoneWeights != null);
    }

    [Fact]
    public void FromMs3d_JointIndex128_GivesBone128()
    {
        // Legacy reads the byte 0x80 as -128 and gives bone max(0, -128) = 0 (GEOM.cs line 1026); the model reads the
        // joint that MorphMaker wrote.
        var n = Vector3.UnitZ;
        var model = FourVertices();
        model.CommentSubversion = 1; // the vertex extras of the file follow the comment section
        for (int i = 1; i < 130; i++)
            model.Joints.Add(new Ms3dJoint($"j{i}", ""));
        model.Vertices[0].BoneId = 0x80;
        AddTriangle(model, (0, n, Vector2.Zero), (1, n, Vector2.UnitX), (2, n, Vector2.UnitY));

        var group = MorphMeshImporter.FromMs3d(Ms3dReader.Read(Ms3dWriter.Write(model))).Groups.Single();

        group.Vertices[0].BoneIndices![0].Should().Be(128);
        group.BoneHashes[128].Should().Be(FnvHash.Fnv32("j128"));
    }
}
