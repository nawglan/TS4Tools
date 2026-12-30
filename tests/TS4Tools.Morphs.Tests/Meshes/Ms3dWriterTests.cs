using AwesomeAssertions;
using TS4Tools.Morphs.Meshes;
using Xunit;

namespace TS4Tools.Morphs.Tests.Meshes;

/// <summary>
/// Tests of <see cref="Ms3dWriter"/> and of the model helpers. The expected bytes come from the layout that the
/// legacy writer writes (legacy_references/TS4MorphMaker/src/MS3D.cs lines 343-423), built by hand in
/// <see cref="Ms3dTestFile"/>.
/// </summary>
public class Ms3dWriterTests
{
    /// <summary>A model built in code with every section, as the GEOM export builds one.</summary>
    private static Ms3dModel BuildModel()
    {
        var model = new Ms3dModel();
        model.Vertices.Add(new Ms3dVertex(new Vector3(1f, 2f, 3f), 0) { ReferenceCount = 1 });
        model.Vertices.Add(new Ms3dVertex(new Vector3(4f, 5f, 6f), 1) { ReferenceCount = 1 });
        model.Vertices.Add(new Ms3dVertex(new Vector3(7f, 8f, 9f), Ms3dVertex.NoJoint) { ReferenceCount = 1 });
        var triangle = new Ms3dTriangle { GroupIndex = 0, SmoothingGroup = 1 };
        triangle.VertexIndices[1] = 1;
        triangle.VertexIndices[2] = 2;
        triangle.Normals[0] = Vector3.UnitZ;
        triangle.TextureCoordinates[2] = new Vector2(0.25f, 0.75f);
        model.Triangles.Add(triangle);
        var group = new Ms3dGroup("lod0Morph");
        group.TriangleIndices.Add(0);
        model.Groups.Add(group);
        var root = new Ms3dJoint("b__ROOT__", "");
        root.RotationKeyframes.Add(new Ms3dKeyframe(0f, new Vector3(0.1f, 0f, 0f)));
        root.TranslationKeyframes.Add(new Ms3dKeyframe(0.5f, new Vector3(1f, 2f, 3f)));
        model.Joints.Add(root);
        model.Joints.Add(new Ms3dJoint("b__Pelvis__", "b__ROOT__"));
        model.CommentSubversion = 1;
        model.GroupComments.Add(new Ms3dComment(0, "FVFItems: 5"));
        model.VertexExtraSubversion = 3;
        for (int i = 0; i < 3; i++)
            model.VertexExtras.Add(new Ms3dVertexExtra { Weight0 = 100, VertexId = (uint)i, TagValue = 0xFFu });
        model.JointExtraSubversion = 1;
        model.JointColors.Add(Vector3.One);
        model.JointColors.Add(Vector3.Zero);
        model.ModelExtraSubversion = 1;
        model.ModelExtra = new Ms3dModelExtra();
        return model;
    }

    [Fact]
    public void Write_ReadFileWithEverySection_GivesTheSameBytes()
    {
        byte[] bytes = Ms3dTestFile.Full().Bytes;

        Ms3dWriter.Write(Ms3dReader.Read(bytes)).Should().Equal(bytes);
    }

    [Fact]
    public void Write_ModelBuiltInCode_ReadsBackEqual()
    {
        var model = BuildModel();

        byte[] bytes = Ms3dWriter.Write(model);
        var back = Ms3dReader.Read(bytes);

        back.Vertices.Select(v => (v.Position, v.BoneId)).Should().Equal(model.Vertices.Select(v => (v.Position, v.BoneId)));
        back.Triangles[0].VertexIndices.Should().Equal(0, 1, 2);
        back.Triangles[0].Normals[0].Should().Be(Vector3.UnitZ);
        back.Triangles[0].TextureCoordinates[2].Should().Be(new Vector2(0.25f, 0.75f));
        back.Groups[0].Name.Should().Be("lod0Morph");
        back.Groups[0].MaterialIndex.Should().Be(-1);
        back.Joints.Select(j => (j.Name, j.ParentName)).Should().Equal(("b__ROOT__", ""), ("b__Pelvis__", "b__ROOT__"));
        back.Joints[0].TranslationKeyframes.Should().Equal(new Ms3dKeyframe(0.5f, new Vector3(1f, 2f, 3f)));
        back.Joints[0].RotationKeyframes.Should().Equal(new Ms3dKeyframe(0f, new Vector3(0.1f, 0f, 0f)));
        back.GroupComments[0].Text.Should().Be("FVFItems: 5");
        back.VertexExtras.Select(e => e.VertexId).Should().Equal(0u, 1u, 2u);
        back.VertexExtras.Should().AllSatisfy(e => e.TagValue.Should().Be(0xFFu));
        back.JointColors.Should().Equal(Vector3.One, Vector3.Zero);
        back.ModelExtra!.JointSize.Should().Be(0.012f);
        back.AnimationFps.Should().Be(24f);
        Ms3dWriter.Write(back).Should().Equal(bytes);
    }

    [Fact]
    public void Write_ModelWithNoOptionalSection_EndsAfterTheJoints()
    {
        var model = new Ms3dModel();

        Ms3dWriter.Write(model).Should().Equal(Ms3dTestFile.Empty().Bytes);
    }

    [Fact]
    public void Write_TranslationKeyframes_AreWritten()
    {
        // Legacy Joint.Write replaces them with nulls and throws (MS3D.cs line 1014).
        var file = Ms3dTestFile.Full();
        var model = Ms3dReader.Read(file.Bytes);
        model.Joints[0].TranslationKeyframes.Should().HaveCount(2);

        Ms3dWriter.Write(model).Should().Equal(file.Bytes);
    }

    [Fact]
    public void Write_NonAsciiComment_WritesTheByteLength()
    {
        var model = new Ms3dModel { CommentSubversion = 1 };
        model.Groups.Add(new Ms3dGroup("g"));
        model.GroupComments.Add(new Ms3dComment(0, "\u00e9\u00e9"));

        byte[] bytes = Ms3dWriter.Write(model);

        var expected = new Ms3dTestFile();
        expected.Raw("MS3D000000"u8).I32(4).U16(0).U16(0).U16(1).U8(0).Text("g", 32).U16(0).I8(-1)
            .U16(0).F32(24f, 0f).I32(0).U16(0)
            .I32(1).U32(1).I32(0).I32(4).Raw("\u00e9\u00e9"u8).U32(0).U32(0).U32(0);
        bytes.Should().Equal(expected.Bytes);
    }

    [Fact]
    public async Task WriteAsync_ToStream_WritesTheSameBytes()
    {
        var model = BuildModel();
        using var stream = new MemoryStream();

        await Ms3dWriter.WriteAsync(model, stream, TestContext.Current.CancellationToken);

        stream.ToArray().Should().Equal(Ms3dWriter.Write(model));
    }

    [Fact]
    public void Write_ToStream_WritesTheSameBytes()
    {
        var model = BuildModel();
        using var stream = new MemoryStream();

        Ms3dWriter.Write(model, stream);

        stream.ToArray().Should().Equal(Ms3dWriter.Write(model));
    }

    /// <summary>A text of the message, and the change that the writer must refuse.</summary>
    public static TheoryData<string, Action<Ms3dModel>> RefusedModels() => new()
    {
        { "Version is 5", m => m.Version = 5 },
        { "Triangles[0].VertexIndices[0] is 3", m => m.Triangles[0].VertexIndices[0] = 3 },
        { "Triangles[0].GroupIndex is 1", m => m.Triangles[0].GroupIndex = 1 },
        { "Groups[0].TriangleIndices[1] is 1", m => m.Groups[0].TriangleIndices.Add(1) },
        { "Groups[0].MaterialIndex is 0", m => m.Groups[0].MaterialIndex = 0 },
        { "Groups[0].MaterialIndex is -2", m => m.Groups[0].MaterialIndex = -2 },
        { "Vertices[0].BoneId is 2", m => m.Vertices[0].BoneId = 2 },
        { "Vertices[0].BoneId is 254", m => m.Vertices[0].BoneId = 254 },
        { "VertexExtras[1].Bone3 is 2", m => m.VertexExtras[1].Bone3 = 2 },
        { "GroupComments[0].Index is 1", m => m.GroupComments[0].Index = 1 },
        { "MaterialComments[0].Index is 0", m => m.MaterialComments.Add(new Ms3dComment(0, "x")) },
        { "JointComments[0].Index is -1", m => m.JointComments.Add(new Ms3dComment(-1, "x")) },
        { "Vertices[0].Position has a value", m => m.Vertices[0].Position = new Vector3(float.NaN, 0f, 0f) },
        { "Triangles[0].Normals[1] has a value", m => m.Triangles[0].Normals[1] = new Vector3(0f, float.PositiveInfinity, 0f) },
        { "Triangles[0].TextureCoordinates[0] has a value", m => m.Triangles[0].TextureCoordinates[0] = new Vector2(0f, float.NaN) },
        { "AnimationFps has a value", m => m.AnimationFps = float.NaN },
        { "Joints[0].RotationKeyframes[0] has a value", m => m.Joints[0].RotationKeyframes[0] = new Ms3dKeyframe(float.NaN, Vector3.Zero) },
        { "JointColors[0] has a value", m => m.JointColors[0] = new Vector3(float.NaN) },
        { "ModelExtra.JointSize has a value", m => m.ModelExtra!.JointSize = float.NegativeInfinity },
        { "Materials[0].Shininess has a value", m => m.Materials.Add(new Ms3dMaterial { Shininess = float.NaN }) },
        { "Vertices has 65536 items", m => m.Vertices.AddRange(Enumerable.Range(0, 65533).Select(_ => new Ms3dVertex())) },
        { "Groups has 257 items", m => m.Groups.AddRange(Enumerable.Range(0, 256).Select(_ => new Ms3dGroup())) },
        { "Joints[1].TranslationKeyframes has 65536 items", m => m.Joints[1].TranslationKeyframes.AddRange(new Ms3dKeyframe[65536]) },
        { "VertexExtras has 2 extras", m => m.VertexExtras.RemoveAt(2) },
        { "VertexExtraSubversion is null", m => { m.ModelExtraSubversion = null; m.JointExtraSubversion = null; m.VertexExtraSubversion = null; m.ModelExtra = null; m.JointColors.Clear(); } },
        { "VertexExtraSubversion is 0", m => m.VertexExtraSubversion = 0 },
        { "VertexExtras[0].VertexId is null", m => { m.VertexExtraSubversion = 2; foreach (var e in m.VertexExtras) e.TagValue = null; m.VertexExtras[0].VertexId = null; } },
        { "VertexExtras[0].TagValue is set", m => m.VertexExtraSubversion = 2 },
        { "VertexExtras[0].VertexId is set", m => { m.VertexExtraSubversion = 1; foreach (var e in m.VertexExtras) e.TagValue = null; } },
        { "VertexExtras[0].TagValue is null", m => m.VertexExtras[0].TagValue = null },
        { "VertexExtraSubversion is 4", m => m.VertexExtraSubversion = 4 },
        { "CommentSubversion is 2", m => m.CommentSubversion = 2 },
        { "CommentSubversion is 0", m => m.CommentSubversion = 0 },
        { "CommentSubversion is 0", m => { m.CommentSubversion = 0; m.GroupComments.Clear(); m.ModelComment = new Ms3dComment(); } },
        { "JointExtraSubversion is 2", m => m.JointExtraSubversion = 2 },
        { "JointColors has 1 colour, but the model has 2 joints", m => m.JointColors.RemoveAt(0) },
        { "JointExtraSubversion is 0", m => m.JointExtraSubversion = 0 },
        { "ModelExtraSubversion is 2", m => m.ModelExtraSubversion = 2 },
        { "ModelExtra is null", m => m.ModelExtra = null },
        { "ModelExtraSubversion is 0", m => m.ModelExtraSubversion = 0 },
        { "ModelExtraSubversion is null", m => m.ModelExtraSubversion = null },
        { "VertexExtraSubversion is set, but CommentSubversion is null", m => { m.CommentSubversion = null; m.GroupComments.Clear(); } },
        { "Vertices[3] is null", m => m.Vertices.Add(null!) },
        { "Triangles[1] is null", m => m.Triangles.Add(null!) },
        { "Groups[1] is null", m => m.Groups.Add(null!) },
        { "Joints[2] is null", m => m.Joints.Add(null!) },
        { "GroupComments[1] is null", m => m.GroupComments.Add(null!) },
        { "VertexExtras[0] is null", m => m.VertexExtras[0] = null! },
    };

    [Theory]
    [MemberData(nameof(RefusedModels))]
    public void Write_ModelThatTheReaderWouldRefuse_Throws(string message, Action<Ms3dModel> change)
    {
        var model = BuildModel();
        change(model);

        var act = () => Ms3dWriter.Write(model);

        var e = act.Should().Throw<MeshFileException>().Which;
        e.Message.Should().Contain(message);
        e.Offset.Should().BeNull();
    }

    /// <summary>
    /// The full text of each refused index, for a value below and above the range and for a model with none of the
    /// kind. The model of BuildModel has 1 group, no material and 2 joints. The texts are those of
    /// <see cref="Ms3dReader"/> for the same rule.
    /// </summary>
    public static TheoryData<string, Action<Ms3dModel>> RefusedIndexTexts() => new()
    {
        { "Groups[0].MaterialIndex is 0, but it must be -1 (none), because the model has no materials", m => m.Groups[0].MaterialIndex = 0 },
        { "Groups[0].MaterialIndex is -2, but it must be -1 (none), because the model has no materials", m => m.Groups[0].MaterialIndex = -2 },
        { "Groups[0].MaterialIndex is 1, but it must be -1 (none) or an index below the 1 material of the model", m => { m.Materials.Add(new Ms3dMaterial()); m.Groups[0].MaterialIndex = 1; } },
        { "Groups[0].MaterialIndex is -2, but it must be -1 (none) or an index below the 1 material of the model", m => { m.Materials.Add(new Ms3dMaterial()); m.Groups[0].MaterialIndex = -2; } },
        { "Vertices[0].BoneId is 2, but it must be 255 (none) or an index below the 2 joints of the model", m => m.Vertices[0].BoneId = 2 },
        { "Vertices[0].BoneId is 0, but it must be 255 (none), because the model has no joints", m => { m.Joints.Clear(); m.JointColors.Clear(); } },
        { "VertexExtras[1].Bone3 is 2, but it must be 255 (none) or an index below the 2 joints of the model", m => m.VertexExtras[1].Bone3 = 2 },
        { "GroupComments[0].Index is -1, but it must be an index below the 1 group of the model", m => m.GroupComments[0].Index = -1 },
        { "GroupComments[0].Index is 1, but it must be an index below the 1 group of the model", m => m.GroupComments[0].Index = 1 },
        { "MaterialComments[0].Index is 0, but the model has no materials", m => m.MaterialComments.Add(new Ms3dComment(0, "x")) },
        { "JointComments[0].Index is -1, but it must be an index below the 2 joints of the model", m => m.JointComments.Add(new Ms3dComment(-1, "x")) },
        { "JointComments[0].Index is 2, but it must be an index below the 2 joints of the model", m => m.JointComments.Add(new Ms3dComment(2, "x")) },
    };

    [Theory]
    [MemberData(nameof(RefusedIndexTexts))]
    public void Write_RefusedIndex_GivesTheRuleOfTheIndex(string text, Action<Ms3dModel> change)
    {
        var model = BuildModel();
        change(model);

        var act = () => Ms3dWriter.Write(model);

        act.Should().Throw<MeshFileException>().Which.Message.Should().Be($"MS3D model cannot be written: {text}.");
    }

    [Fact]
    public void Write_RefusedModel_WritesNothingToTheStream()
    {
        var model = BuildModel();
        model.Vertices[0].BoneId = 5;
        using var stream = new MemoryStream();

        var act = () => Ms3dWriter.Write(model, stream);

        act.Should().Throw<MeshFileException>();
        stream.Length.Should().Be(0);
    }

    [Fact]
    public void Write_256Groups_IsWritten()
    {
        var model = new Ms3dModel();
        model.Groups.AddRange(Enumerable.Range(0, 256).Select(_ => new Ms3dGroup()));

        Ms3dReader.Read(Ms3dWriter.Write(model)).Groups.Should().HaveCount(256);
    }

    [Fact]
    public void Name_32Bytes_IsKeptWithNoNul()
    {
        var group = new Ms3dGroup { Name = new string('a', 32) };

        group.RawName.Should().OnlyContain(b => b == (byte)'a');
        group.Name.Should().Be(new string('a', 32));
    }

    [Theory]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\u00e9")]
    [InlineData("a\0b")]
    public void Name_ThatTheFieldCannotHold_Throws(string name)
    {
        var joint = new Ms3dJoint();

        var act = () => joint.Name = name;

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Name_LoneSurrogate_Throws()
    {
        // Built in code: test data with a lone surrogate does not survive the serialization of the test runner.
        string name = "a" + (char)0xD800;
        var joint = new Ms3dJoint();

        var act = () => joint.ParentName = name;

        act.Should().Throw<ArgumentException>();
        var comment = new Ms3dComment();
        comment.Invoking(c => c.Text = name).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Texture_129Bytes_Throws()
    {
        var material = new Ms3dMaterial();

        var act = () => material.Texture = new string('t', 129);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RawName_OfAnotherLength_Throws()
    {
        var act = () => new Ms3dGroup { RawName = new byte[31] };

        act.Should().Throw<ArgumentException>().Which.Message.Should().Be(
            "The array has 31 bytes, but the MS3D field has 32 bytes. (Parameter 'RawName')");
    }

    [Fact]
    public void GetBoneWeights_Subversion1_ConvertsWeightsOf255ToPercent()
    {
        var model = new Ms3dModel { VertexExtraSubversion = 1 };
        model.Vertices.Add(new Ms3dVertex());
        model.VertexExtras.Add(new Ms3dVertexExtra { Weight0 = 153, Weight1 = 51, Weight2 = 0 });

        model.GetBoneWeights(0).Should().Equal(60, 20, 0, 20);
    }

    [Fact]
    public void GetBoneWeights_WeightsAbove100_GiveNoNegativeRest()
    {
        // Legacy computes (byte)(100 - 150) = 206 (MS3D.cs line 1226).
        var model = new Ms3dModel { VertexExtraSubversion = 2 };
        model.Vertices.Add(new Ms3dVertex());
        model.VertexExtras.Add(new Ms3dVertexExtra { Weight0 = 100, Weight1 = 50, VertexId = 0 });

        model.GetBoneWeights(0).Should().Equal(100, 50, 0, 0);
    }

    [Fact]
    public void GetBones_IndexOutOfRange_Throws()
    {
        var model = new Ms3dModel();

        model.Invoking(m => m.GetBones(0)).Should().Throw<ArgumentOutOfRangeException>();
        model.Invoking(m => m.GetBoneWeights(-1)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Write_ManyJointsThatPassTheChecks_MakesNoMessageText()
    {
        // A message is built only when its check fails. The writer of review round 4 built the property paths of the
        // key frame lists of each joint ("Joints[5].RotationKeyframes") before it checked them. Measured on this model
        // of 3,000 joints, without the bytes of the file: that code allocated 520,140 bytes, this code 140.
        const int joints = 3_000;
        var model = new Ms3dModel { Version = 4, AnimationFps = 24f };
        for (int i = 0; i < joints; i++)
            model.Joints.Add(new Ms3dJoint("j", string.Empty));
        Ms3dWriter.Write(model);

        long before = GC.GetAllocatedBytesForCurrentThread();
        byte[] file = Ms3dWriter.Write(model);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before - file.Length;

        Ms3dReader.Read(file).Joints.Should().HaveCount(joints);
        allocated.Should().BeLessThan(64 * 1024);
    }
}
