using AwesomeAssertions;
using TS4Tools.Morphs.Meshes;
using Xunit;

namespace TS4Tools.Morphs.Tests.Meshes;

/// <summary>
/// Tests of <see cref="Ms3dReader"/>. The files are built byte by byte from the layout that the legacy reader reads
/// (legacy_references/TS4MorphMaker/src/MS3D.cs lines 236-341 and the nested readers), not with the writer.
/// </summary>
public class Ms3dReaderTests
{
    [Fact]
    public void Read_FileWithEverySection_GivesEveryField()
    {
        var model = Ms3dReader.Read(Ms3dTestFile.Full().Bytes);

        model.Version.Should().Be(4);
        model.Vertices.Should().HaveCount(3);
        model.Vertices[0].Flags.Should().Be(1);
        model.Vertices[0].Position.Should().Be(new Vector3(1f, 2f, 3f));
        model.Vertices[0].BoneId.Should().Be(0);
        model.Vertices[0].ReferenceCount.Should().Be(1);
        model.Vertices[1].Position.Should().Be(new Vector3(-1f, 0.5f, 2f));
        model.Vertices[1].BoneId.Should().Be(1);
        model.Vertices[2].BoneId.Should().Be(Ms3dVertex.NoJoint);

        var triangle = model.Triangles.Should().ContainSingle().Subject;
        triangle.Flags.Should().Be(2);
        triangle.VertexIndices.Should().Equal(0, 1, 2);
        triangle.Normals.Should().Equal(Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX);
        triangle.TextureCoordinates.Should().Equal(new Vector2(0.1f, 0.4f), new Vector2(0.2f, 0.5f), new Vector2(0.3f, 0.6f));
        triangle.SmoothingGroup.Should().Be(1);
        triangle.GroupIndex.Should().Be(0);

        var group = model.Groups.Should().ContainSingle().Subject;
        group.Name.Should().Be("body");
        group.RawName.Should().Equal(Ms3dTestFile.GroupRawName);
        group.TriangleIndices.Should().Equal(0);
        group.MaterialIndex.Should().Be(0);

        var material = model.Materials.Should().ContainSingle().Subject;
        material.Name.Should().Be("skin");
        material.Ambient.Should().Be(new Vector4(0.1f, 0.2f, 0.3f, 1f));
        material.Diffuse.Should().Be(new Vector4(0.4f, 0.5f, 0.6f, 1f));
        material.Specular.Should().Be(new Vector4(0.7f, 0.8f, 0.9f, 1f));
        material.Emissive.Should().Be(new Vector4(0f, 0f, 0f, 1f));
        material.Shininess.Should().Be(8f);
        material.Transparency.Should().Be(1f);
        material.Mode.Should().Be(2);
        material.Texture.Should().Be("tex.png");
        material.AlphaMap.Should().Be("alpha.png");
        material.RawTexture.Should().HaveCount(128);

        model.AnimationFps.Should().Be(30f);
        model.CurrentTime.Should().Be(1.5f);
        model.TotalFrames.Should().Be(60);

        model.Joints.Should().HaveCount(2);
        var root = model.Joints[0];
        root.Flags.Should().Be(8);
        root.Name.Should().Be("root");
        root.ParentName.Should().BeEmpty();
        root.Rotation.Should().Be(new Vector3(0f, 0.5f, 0f));
        root.Position.Should().Be(new Vector3(0f, 1f, 0f));
        root.RotationKeyframes.Should().Equal(new Ms3dKeyframe(0f, new Vector3(0.1f, 0.2f, 0.3f)));
        root.TranslationKeyframes.Should().Equal(
            new Ms3dKeyframe(0f, new Vector3(1f, 2f, 3f)), new Ms3dKeyframe(1f, new Vector3(4f, 5f, 6f)));
        model.Joints[1].Name.Should().Be("spine");
        model.Joints[1].ParentName.Should().Be("root");
        model.Joints[1].RotationKeyframes.Should().BeEmpty();

        model.CommentSubversion.Should().Be(1);
        model.GroupComments.Should().ContainSingle().Which.Text.Should().Be("group note");
        model.MaterialComments.Should().ContainSingle().Which.Text.Should().Be("mat \u00e9");
        model.MaterialComments[0].RawText.Should().HaveCount(6);
        model.JointComments.Should().ContainSingle().Which.Index.Should().Be(1);
        model.ModelComment.Should().NotBeNull();
        model.ModelComment!.Index.Should().Be(7);
        model.ModelComment.Text.Should().Be("model");

        model.VertexExtraSubversion.Should().Be(3);
        model.VertexExtras.Should().HaveCount(3);
        var extra = model.VertexExtras[0];
        extra.Bone1.Should().Be(1);
        extra.Bone2.Should().Be(Ms3dVertex.NoJoint);
        extra.Bone3.Should().Be(Ms3dVertex.NoJoint);
        extra.Weight0.Should().Be(60);
        extra.Weight1.Should().Be(40);
        extra.Weight2.Should().Be(0);
        extra.VertexId.Should().Be(100u);
        extra.TagValue.Should().Be(0xFF000000u);
        model.VertexExtras[2].VertexId.Should().Be(102u);

        model.JointExtraSubversion.Should().Be(1);
        model.JointColors.Should().Equal(Vector3.UnitX, Vector3.UnitY);

        model.ModelExtraSubversion.Should().Be(1);
        model.ModelExtra.Should().NotBeNull();
        model.ModelExtra!.JointSize.Should().Be(0.012f);
        model.ModelExtra.TransparencyMode.Should().Be(1);
        model.ModelExtra.AlphaRef.Should().Be(0.5f);

        model.GetBones(0).Should().Equal(0, 1, -1, -1);
        model.GetBoneWeights(0).Should().Equal(60, 40, 0, 0);
    }

    [Fact]
    public void Read_EveryCutLength_ReadsOnlyAtTheStartOfAnOptionalSection()
    {
        var file = Ms3dTestFile.Full();
        byte[] full = file.Bytes;
        var accepted = new List<int>();
        for (int length = 0; length <= full.Length; length++)
        {
            byte[] cut = full[..length];
            try
            {
                var model = Ms3dReader.Read(cut);
                accepted.Add(length);
                Ms3dWriter.Write(model).Should().Equal(cut, $"a read of {length} bytes writes them back");
            }
            catch (MeshFileException e)
            {
                e.Offset.Should().NotBeNull();
                e.Offset!.Value.Should().BeInRange(0, length);
            }
        }

        accepted.Should().Equal(file.Boundaries);
    }

    [Fact]
    public void Read_CutInsideTheVertexExtras_SaysHowManyBytesTheyNeed()
    {
        // Subversion 3: 3 vertex extras of 14 bytes each; the cut leaves 10 of the 42 bytes.
        var file = Ms3dTestFile.Full();
        int extras = file.Marks["extras"];
        var act = () => Ms3dReader.Read(file.Bytes.AsSpan(0, extras + 10).ToArray());

        var error = act.Should().Throw<MeshFileException>().Which;

        error.Offset.Should().Be(extras);
        error.Message.Should().Be(
            "MS3D file cannot be read: the file ends inside the vertex extras: 3 vertex extras of 14 bytes each need " +
            $"42 bytes, but 10 bytes remain (offset {extras}).");
    }

    [Fact]
    public void Read_CutAfterTheJoints_HasNoOptionalSection()
    {
        var file = Ms3dTestFile.Full();
        var model = Ms3dReader.Read(file.Bytes.AsSpan(0, file.Boundaries[0]));

        model.CommentSubversion.Should().BeNull();
        model.VertexExtraSubversion.Should().BeNull();
        model.JointExtraSubversion.Should().BeNull();
        model.ModelExtraSubversion.Should().BeNull();
        model.ModelExtra.Should().BeNull();
        model.GetBones(1).Should().Equal(1, -1, -1, -1);
        model.GetBoneWeights(1).Should().Equal(100, 0, 0, 0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Read_EachVertexExtraSubversion_GivesTheValuesThatItStores(int subversion)
    {
        byte[] bytes = Ms3dTestFile.Full(subversion).Bytes;
        var model = Ms3dReader.Read(bytes);

        model.VertexExtraSubversion.Should().Be(subversion);
        model.VertexExtras.Should().HaveCount(subversion == 0 ? 0 : 3);
        foreach (var extra in model.VertexExtras)
        {
            extra.VertexId.HasValue.Should().Be(subversion >= 2);
            extra.TagValue.HasValue.Should().Be(subversion == 3);
        }

        model.JointColors.Should().HaveCount(2, "the sections after the vertex extras start at the right place");
        model.ModelExtra.Should().NotBeNull();
        for (int i = 0; i < 3; i++)
        {
            model.Invoking(m => m.GetBones(i)).Should().NotThrow();
            model.Invoking(m => m.GetBoneWeights(i)).Should().NotThrow();
        }

        Ms3dWriter.Write(model).Should().Equal(bytes);
    }

    [Fact]
    public void Read_Version3_IsRead()
    {
        byte[] bytes = Ms3dTestFile.Empty(version: 3).Bytes;

        var model = Ms3dReader.Read(bytes);

        model.Version.Should().Be(3);
        Ms3dWriter.Write(model).Should().Equal(bytes);
    }

    [Fact]
    public void Read_EmptyModel_IsRead()
    {
        var model = Ms3dReader.Read(Ms3dTestFile.Empty().Bytes);

        model.Vertices.Should().BeEmpty();
        model.Joints.Should().BeEmpty();
        model.AnimationFps.Should().Be(24f);
    }

    [Fact]
    public void Read_NameWithMultiByteChar_KeepsTheLaterFieldsInPlace()
    {
        // Legacy reads 32 UTF-8 chars (ReadChars(32), MS3D.cs line 821), which takes 33 bytes here.
        var f = new Ms3dTestFile();
        f.Raw("MS3D000000"u8).I32(4).U16(0).U16(0).U16(1);
        f.U8(0).Text("gr\u00fcn", 32).U16(0).I8(-1);
        f.U16(0).F32(24f, 0f).I32(0).U16(0);

        var model = Ms3dReader.Read(f.Bytes);

        model.Groups.Should().ContainSingle().Which.Name.Should().Be("gr\u00fcn");
        model.Groups[0].MaterialIndex.Should().Be(-1);
    }

    [Fact]
    public void Read_FromStream_GivesTheSameModel()
    {
        byte[] bytes = Ms3dTestFile.Full().Bytes;
        using var stream = new MemoryStream(bytes);

        var model = Ms3dReader.Read(stream);

        Ms3dWriter.Write(model).Should().Equal(bytes);
    }

    [Fact]
    public async Task ReadAsync_FromStream_GivesTheSameModel()
    {
        byte[] bytes = Ms3dTestFile.Full().Bytes;
        using var stream = new MemoryStream(bytes);

        var model = await Ms3dReader.ReadAsync(stream, TestContext.Current.CancellationToken);

        Ms3dWriter.Write(model).Should().Equal(bytes);
    }

    public static TheoryData<string, string, int> RefusedForms() => new()
    {
        // name, mark, value written as int32 at the mark (or the field width that the case gives)
        { "version 5", "version", 5 },
        { "version 2", "version", 2 },
        { "comment subversion 2", "commentSubversion", 2 },
        { "comment subversion -1", "commentSubversion", -1 },
        { "vertex extra subversion 4", "vertexExtraSubversion", 4 },
        { "vertex extra subversion -1", "vertexExtraSubversion", -1 },
        { "joint extra subversion 2", "jointExtraSubversion", 2 },
        { "model extra subversion 2", "modelExtraSubversion", 2 },
        { "model comment flag 2", "hasModelComment", 2 },
        { "group comment count too large", "groupCommentCount", -1 },
        { "group comment index past the groups", "groupComment0.index", 1 },
        { "negative group comment index", "groupComment0.index", -1 },
        { "material comment index past the materials", "materialComment0.index", 1 },
        { "joint comment index past the joints", "jointComment0.index", 2 },
        { "comment length past the end", "materialComment0.length", 100000 },
        { "negative comment length", "materialComment0.length", -1 },
    };

    [Theory]
    [MemberData(nameof(RefusedForms))]
    public void Read_RefusedInt32Field_ThrowsWithItsOffset(string name, string mark, int value)
    {
        var file = Ms3dTestFile.Full();
        byte[] bytes = file.Patch(mark, p => p.I32(value));

        var act = () => Ms3dReader.Read(bytes);

        act.Should().Throw<MeshFileException>(name).Which.Offset.Should().Be(file.Marks[mark]);
    }

    [Theory]
    [InlineData("t0.index2", 3)]
    [InlineData("g0.triangle0", 1)]
    [InlineData("vertexCount", 0xFFFF)]
    [InlineData("triangleCount", 0xFFFF)]
    [InlineData("groupCount", 0xFFFF)]
    [InlineData("materialCount", 0xFFFF)]
    [InlineData("jointCount", 0xFFFF)]
    [InlineData("g0.triangleCount", 0xFFFF)]
    [InlineData("j0.rotationCount", 0xFFFF)]
    public void Read_RefusedUInt16Field_ThrowsWithItsOffset(string mark, int value)
    {
        var file = Ms3dTestFile.Full();
        byte[] bytes = file.Patch(mark, p => p.U16((ushort)value));

        var act = () => Ms3dReader.Read(bytes);

        act.Should().Throw<MeshFileException>().Which.Offset.Should().Be(file.Marks[mark]);
    }

    [Theory]
    [InlineData("t0.group", 1)]
    [InlineData("g0.material", 1)]
    [InlineData("g0.material", -2)]
    [InlineData("v0.bone", 2)]
    [InlineData("v2.bone", -2)]
    [InlineData("e1.bone1", 2)]
    [InlineData("e1.bone1", -5)]
    public void Read_RefusedIndexByte_ThrowsWithItsOffset(string mark, int value)
    {
        var file = Ms3dTestFile.Full();
        byte[] bytes = file.Patch(mark, p => p.U8(unchecked((byte)value)));

        var act = () => Ms3dReader.Read(bytes);

        act.Should().Throw<MeshFileException>().Which.Offset.Should().Be(file.Marks[mark]);
    }

    /// <summary>
    /// The text of each refused index, for a value below and above the range. The file has 1 group, 1 material,
    /// 2 joints and one comment in each list. The texts give the rule, which is true for every value that breaks it,
    /// and are the same as those of <see cref="Ms3dWriter"/> for the same rule.
    /// </summary>
    public static TheoryData<string, int, bool, string> RefusedIndexTexts() => new()
    {
        { "g0.material", -2, true, "group 1 has the material index -2, but it must be -1 (none) or an index below the 1 material of the file" },
        { "g0.material", 1, true, "group 1 has the material index 1, but it must be -1 (none) or an index below the 1 material of the file" },
        { "v0.bone", 2, true, "vertex 1 has the joint index 2, but it must be 255 (none) or an index below the 2 joints of the file" },
        { "e1.bone1", 254, true, "vertex extra 2 has the joint index 254 in Bone1, but it must be 255 (none) or an index below the 2 joints of the file" },
        { "groupComment0.index", -1, false, "group comment 1 has the index -1, but it must be an index below the 1 group of the file" },
        { "groupComment0.index", 1, false, "group comment 1 has the index 1, but it must be an index below the 1 group of the file" },
        { "jointComment0.index", 2, false, "joint comment 1 has the index 2, but it must be an index below the 2 joints of the file" },
        { "materialComment0.length", -1, false, "material comment 1 has the length -1, but a length cannot be negative" },
    };

    [Theory]
    [MemberData(nameof(RefusedIndexTexts))]
    public void Read_RefusedIndex_GivesTheRuleOfTheIndex(string mark, int value, bool isByte, string text)
    {
        var file = Ms3dTestFile.Full();
        byte[] bytes = file.Patch(mark, p => { if (isByte) p.U8(unchecked((byte)value)); else p.I32(value); });

        var act = () => Ms3dReader.Read(bytes);

        act.Should().Throw<MeshFileException>().Which.Message.Should().Be(
            $"MS3D file cannot be read: {text} (offset {file.Marks[mark]}).");
    }

    [Fact]
    public void Read_CommentLengthPastTheEnd_GivesTheBytesThatRemain()
    {
        var file = Ms3dTestFile.Full();
        int at = file.Marks["materialComment0.length"];
        byte[] bytes = file.Patch("materialComment0.length", p => p.I32(100000));

        var act = () => Ms3dReader.Read(bytes);

        act.Should().Throw<MeshFileException>().Which.Message.Should().Be(
            $"MS3D file cannot be read: material comment 1 has a length of 100000 bytes, but {bytes.Length - at - 4} " +
            $"bytes remain (offset {at}).");
    }

    [Fact]
    public void Read_LargeCountInSmallFile_FailsAtTheCount()
    {
        var f = new Ms3dTestFile();
        f.Raw("MS3D000000"u8).I32(4).U16(0).U16(0xFFFF).Raw(new byte[100]);

        var act = () => Ms3dReader.Read(f.Bytes);

        act.Should().Throw<MeshFileException>().Which.Offset.Should().Be(16);
    }

    [Fact]
    public void Read_WrongId_Throws()
    {
        byte[] bytes = Ms3dTestFile.Full().Bytes;
        bytes[9] = (byte)'1';

        var act = () => Ms3dReader.Read(bytes);

        act.Should().Throw<MeshFileException>().Which.Offset.Should().Be(0);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void Read_NonFiniteFloat_ThrowsWithItsOffset(float value)
    {
        var file = Ms3dTestFile.Full();
        foreach (string mark in new[] { "v2.position", "t0.normals", "fps", "colors", "jointSize" })
        {
            byte[] bytes = file.Patch(mark, p => p.F32(value));

            var act = () => Ms3dReader.Read(bytes);

            act.Should().Throw<MeshFileException>(mark).Which.Offset.Should().Be(file.Marks[mark]);
        }
    }

    [Fact]
    public void Read_ByteAfterTheLastSection_Throws()
    {
        byte[] full = Ms3dTestFile.Full().Bytes;
        byte[] bytes = [.. full, 0];

        var act = () => Ms3dReader.Read(bytes);

        act.Should().Throw<MeshFileException>().Which.Offset.Should().Be(full.Length);
    }

    [Fact]
    public void Read_MoreThan256Groups_Throws()
    {
        var f = new Ms3dTestFile();
        f.Raw("MS3D000000"u8).I32(4).U16(0).U16(0).Mark("groupCount").U16(257);
        for (int i = 0; i < 257; i++)
            f.U8(0).Text("g", 32).U16(0).I8(-1);
        f.U16(0).F32(24f, 0f).I32(0).U16(0);

        var act = () => Ms3dReader.Read(f.Bytes);

        act.Should().Throw<MeshFileException>().Which.Offset.Should().Be(f.Marks["groupCount"]);
    }

    [Fact]
    public void Read_256Groups_IsRead()
    {
        var f = new Ms3dTestFile();
        f.Raw("MS3D000000"u8).I32(4).U16(0).U16(0).U16(256);
        for (int i = 0; i < 256; i++)
            f.U8(0).Text("g", 32).U16(0).I8(-1);
        f.U16(0).F32(24f, 0f).I32(0).U16(0);

        Ms3dReader.Read(f.Bytes).Groups.Should().HaveCount(256);
    }

    [Fact]
    public void Read_SubversionZeroSections_StoreNoData()
    {
        var f = Ms3dTestFile.Empty();
        f.I32(0).I32(0).I32(0).I32(0);
        byte[] bytes = f.Bytes;

        var model = Ms3dReader.Read(bytes);

        model.CommentSubversion.Should().Be(0);
        model.VertexExtraSubversion.Should().Be(0);
        model.JointExtraSubversion.Should().Be(0);
        model.ModelExtraSubversion.Should().Be(0);
        model.ModelExtra.Should().BeNull();
        Ms3dWriter.Write(model).Should().Equal(bytes);
    }

    [Fact]
    public void Read_ManyCommentsThatPassTheChecks_MakesNoMessageText()
    {
        // A message is built only when its check fails. The reader of review round 4 built the label of each comment
        // ("group comment 5") before it read the comment. Measured on this file of 5,000 comments: that code allocated
        // 633,592 bytes, this code 320,840 bytes, which is the comments and their list. The labels are short beside
        // the comments, so the bound lies between the two with a margin of about 1.4 times on each side.
        const int comments = 5_000;
        var model = new Ms3dModel { Version = 4, AnimationFps = 24f, CommentSubversion = 1 };
        model.Groups.Add(new Ms3dGroup("g"));
        for (int i = 0; i < comments; i++)
            model.GroupComments.Add(new Ms3dComment(0, string.Empty));
        byte[] file = Ms3dWriter.Write(model);
        Ms3dReader.Read(file);

        long before = GC.GetAllocatedBytesForCurrentThread();
        var read = Ms3dReader.Read(file);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        read.GroupComments.Should().HaveCount(comments);
        allocated.Should().BeLessThan(450_000);
    }
}
