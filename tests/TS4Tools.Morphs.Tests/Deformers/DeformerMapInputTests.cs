// Source: legacy_references/TS4MorphMaker/src/MakeDMAP.cs lines 248-310 (the input checks), OBJ.cs lines 437-488
// (DeltaOBJ) and DMAP.cs lines 137-254 (the DMap constructor: the range, the bytes of a pixel, the robe line rules and
// the flip). The expected values are worked out by hand from those lines.

using AwesomeAssertions;
using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Deformers;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Morphs.Tests.Deformers;

public class DeformerMapInputTests
{
    private static readonly ResourceKey Key = new(DeformerMapResource.TypeId, 0, 1);

    private static DeformerMapBuildOptions Options(ObjMesh skinBase, ObjMesh skinMorph, ObjMesh? robeBase = null, ObjMesh? robeMorph = null) =>
        new() { SkinBase = skinBase, SkinMorph = skinMorph, RobeBase = robeBase, RobeMorph = robeMorph, Size = DeformerMapSize.Draft };

    private static Action Building(DeformerMapBuildOptions options) =>
        () => DeformerMapBuilder.Build(options, null, DeformerMapSamplerMode.Fast, CancellationToken.None);

    private static ObjMesh Base() => DeformerTestMesh.Grid(8, 10, seed: 3, holes: false);

    [Fact]
    public void ARobeBaseWithoutARobeMorph_IsRefused()
    {
        var b = Base();
        Building(Options(b, DeformerTestMesh.Morph(b), robeBase: b)).Should().Throw<MorphBuildException>()
            .WithMessage("A robe morph needs both a robe base mesh and a robe morph mesh*");
        Building(Options(b, DeformerTestMesh.Morph(b), robeMorph: b)).Should().Throw<MorphBuildException>()
            .WithMessage("A robe morph needs both*");
    }

    [Fact]
    public void AMorphWithoutNormals_IsRefused()
    {
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        morph.Normals.Clear();

        Building(Options(b, morph)).Should().Throw<MorphBuildException>()
            .WithMessage("The skin-tight morph mesh has no normals. Export it with normals.");
        Building(Options(b, DeformerTestMesh.Morph(b), b, morph)).Should().Throw<MorphBuildException>()
            .WithMessage("The robe morph mesh has no normals. Export it with normals.");
    }

    [Fact]
    public void AnotherNumberOfVertices_IsRefused()
    {
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        morph.Positions.Add(Vector3.One);

        Building(Options(b, morph)).Should().Throw<MorphBuildException>()
            .WithMessage("The base and morph skin-tight meshes have another number of vertices: 80 and 81.");
        Building(Options(b, DeformerTestMesh.Morph(b), b, morph)).Should().Throw<MorphBuildException>()
            .WithMessage("The base and morph robe meshes have another number of vertices: 80 and 81.");
    }

    [Fact]
    public void AnotherNumberOfFaces_IsRefused()
    {
        // OBJ.cs lines 442-443
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        morph.Groups[1].Faces.RemoveAt(0);

        Building(Options(b, morph)).Should().Throw<MorphBuildException>()
            .WithMessage("The base and morph skin-tight meshes have another number of faces: 126 and 125.");
    }

    [Fact]
    public void TheRobeMeshes_AreCheckedBeforeTheSkinTightSampling()
    {
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        morph.Groups[0].Faces.RemoveAt(0);
        var steps = new List<int>();

        var act = () => DeformerMapBuilder.Build(Options(b, DeformerTestMesh.Morph(b), b, morph),
            new Progress(p => steps.Add(p.Step)), DeformerMapSamplerMode.Fast, CancellationToken.None);

        act.Should().Throw<MorphBuildException>().WithMessage("The base and morph robe meshes have another number of faces*");
        // The setup steps only: the skin-tight sampling (step 3 on) did not start.
        steps.Should().Equal(1, 2);
    }

    [Fact]
    public void OtherFacesWithAnotherNormalCount_AreRefused()
    {
        // OBJ.cs lines 459-465: the faces are compared only when the normal counts differ.
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        morph.Normals.Add(Vector3.UnitX);
        var f = morph.Groups[0].Faces[3];
        morph.Groups[0].Faces[3] = f with { A = f.A with { Position = f.A.Position + 1 } };

        Building(Options(b, morph)).Should().Throw<MorphBuildException>()
            .WithMessage("The base and morph skin-tight meshes have other faces: triangle 4 of group 1 ('body') of the morph mesh has other vertices than the same triangle of the base mesh.");
    }

    [Fact]
    public void AnotherNormalCount_PairsTheNormalsByPosition()
    {
        // OBJ.cs lines 459-478: with another normal count the normal of each morph corner goes to the index of its
        // position. The morph here has its normals in reverse order, the corners pointing at them: paired by position
        // the delta is the same as for the morph with the normals in order.
        var b = Base();
        var ordered = DeformerTestMesh.Morph(b);
        var reversed = DeformerTestMesh.Copy(ordered);
        reversed.Normals.Reverse();
        reversed.Normals.Add(Vector3.UnitX); // one more normal, which no corner names
        int n = ordered.Normals.Count;
        foreach (var g in reversed.Groups)
        {
            for (int i = 0; i < g.Faces.Count; i++)
            {
                var face = g.Faces[i];
                g.Faces[i] = new ObjFace(
                    face.A with { Normal = n + 1 - face.A.Normal },
                    face.B with { Normal = n + 1 - face.B.Normal },
                    face.C with { Normal = n + 1 - face.C.Normal });
            }
        }

        var a = DeltaMesh.Create(b, ordered, "skin-tight");
        var r = DeltaMesh.Create(b, reversed, "skin-tight");

        r.Normals.Should().Equal(a.Normals);
        r.Positions.Should().Equal(a.Positions);
    }

    [Fact]
    public void AnotherNormalCount_WithABaseNormalThatNoCornerGives_IsRefused()
    {
        var b = Base();
        b.Normals.Add(Vector3.UnitZ); // base normal 81: no position 81 exists
        var morph = DeformerTestMesh.Morph(Base());

        Building(Options(b, morph)).Should().Throw<MorphBuildException>()
            .WithMessage("*no face corner of the morph mesh gives a normal for the base normal 81.");
    }

    [Fact]
    public void AnotherNormalCount_WithAPositionAboveTheBaseNormals_IsRefused()
    {
        var b = Base();
        b.Normals.RemoveAt(b.Normals.Count - 1);
        foreach (var g in b.Groups)
        {
            for (int i = 0; i < g.Faces.Count; i++)
            {
                var face = g.Faces[i];
                g.Faces[i] = new ObjFace(Clamp(face.A), Clamp(face.B), Clamp(face.C));
            }
        }

        Building(Options(b, DeformerTestMesh.Morph(Base()))).Should().Throw<MorphBuildException>()
            .WithMessage("*the position index 80 of triangle * of group 2 ('other') of the morph mesh is not an index of a base normal.");

        static ObjCorner Clamp(ObjCorner c) => c with { Normal = Math.Min(c.Normal, 79) };
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABaseCornerWithoutATextureCoordinateOrNormal_IsRefused(bool textureCoordinate)
    {
        // OBJ.cs lines 532-535 read the texture coordinate and the normal of every corner of the base mesh.
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        var f = b.Groups[1].Faces[0];
        b.Groups[1].Faces[0] = f with { B = textureCoordinate ? f.B with { TextureCoordinate = 0 } : f.B with { Normal = 0 } };

        Building(Options(b, morph)).Should().Throw<MorphBuildException>().WithMessage(textureCoordinate
            ? "The texture coordinate index 0 of triangle 1 of group 2 ('other') of the base skin-tight mesh is not an index of one of its 80 texture coordinates. Export the mesh with texture coordinates."
            : "The normal index 0 of triangle 1 of group 2 ('other') of the base skin-tight mesh is not an index of one of its 80 normals. Export the mesh with normals.");
    }

    [Fact]
    public void ABasePositionIndexOutsideItsList_IsRefused()
    {
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        var f = b.Groups[0].Faces[0];
        b.Groups[0].Faces[0] = f with { C = f.C with { Position = 99 } };
        var g = morph.Groups[0].Faces[0];
        morph.Groups[0].Faces[0] = g with { C = g.C with { Position = 99 } };

        Building(Options(b, morph)).Should().Throw<MorphBuildException>()
            .WithMessage("The position index 99 of triangle 1 of group 1 ('body') of the base skin-tight mesh is not an index of one of its 80 positions.");
    }

    [Fact]
    public void AMorphThatDoesNotMove_IsRefused()
    {
        var b = Base();

        Building(Options(b, DeformerTestMesh.Copy(b))).Should().Throw<MorphBuildException>()
            .WithMessage("The morph mesh gives no pixel of the map * a position delta of 0.00005 or more, so the maps would hold no data.");
    }

    [Fact]
    public void AMorphLeftOfTheMap_IsRefused()
    {
        // The bump is at U 0.3: the faces there have x < 0 (OBJ.cs lines 526-531) and are left out.
        var b = DeformerTestMesh.Grid(8, 10, seed: 3, uFrom: 0.05f, holes: false);
        var morph = DeformerTestMesh.Morph(b, u0: 0.2f, radius: 0.1f);

        Building(Options(b, morph)).Should().Throw<MorphBuildException>().WithMessage("The morph mesh gives no pixel*");
    }

    [Fact]
    public void NullMeshes_AreArgumentErrors()
    {
        var b = Base();
        Building(null!).Should().Throw<ArgumentNullException>();
        Building(new DeformerMapBuildOptions { SkinBase = null!, SkinMorph = b }).Should().Throw<ArgumentNullException>();
        Building(new DeformerMapBuildOptions { SkinBase = b, SkinMorph = null! }).Should().Throw<ArgumentNullException>();
        // BuildAsync checks the options before it starts the task.
        Action start = () => _ = DeformerMapBuilder.BuildAsync(null!);
        start.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ValuesThatMorphMakerDoesNotOffer_AreArgumentErrors()
    {
        var b = Base();
        var m = DeformerTestMesh.Morph(b);
        Building(new DeformerMapBuildOptions { SkinBase = b, SkinMorph = m, Species = Species.Fox }).Should()
            .Throw<ArgumentOutOfRangeException>().WithMessage("The species 5 is not Human, Dog, Cat, SmallDog or Horse*");
        Building(new DeformerMapBuildOptions { SkinBase = b, SkinMorph = m, Species = Species.Invalid }).Should()
            .Throw<ArgumentOutOfRangeException>();
        Building(new DeformerMapBuildOptions { SkinBase = b, SkinMorph = m, AgeGender = (AgeGenderFlags)0x100 }).Should()
            .Throw<ArgumentOutOfRangeException>().WithMessage("The ages and genders 0x00000100 hold a flag*");
        Building(new DeformerMapBuildOptions { SkinBase = b, SkinMorph = m, Physique = (Physiques)10 }).Should()
            .Throw<ArgumentOutOfRangeException>().WithMessage("The physique 10 is not 0 to 9 or 100*");
        Building(new DeformerMapBuildOptions { SkinBase = b, SkinMorph = m, Size = (DeformerMapSize)2 }).Should()
            .Throw<ArgumentOutOfRangeException>().WithMessage("The size 2 is not Draft or Final*");
    }

    [Theory]
    [InlineData(Physiques.Ignore)]
    [InlineData(Physiques.Average)]
    [InlineData(Physiques.Heavy)]
    public void ThePhysiquesOfMorphMaker_AreTaken(Physiques physique)
    {
        var b = Base();
        var result = DeformerMapBuilder.Build(
            new DeformerMapBuildOptions { SkinBase = b, SkinMorph = DeformerTestMesh.Morph(b), Physique = physique, Size = DeformerMapSize.Draft },
            null, DeformerMapSamplerMode.Fast, CancellationToken.None);

        result.Shape.Physique.Should().Be(physique);
        result.Normals.Physique.Should().Be(physique);
    }

    [Theory]
    // minVal -1.05f, deltaVal 2.1f (the largest value 1, DMAP.cs lines 179-182). (v + minVal) * 255 / deltaVal in
    // double, truncated to an int, low byte:
    [InlineData(0.5f, 190)]   // (0.5 - 1.05) * 255 / 2.1 = -66.79 -> -66 -> 256 - 66
    [InlineData(-1f, 8)]      // -2.05 * 255 / 2.1 = -248.93 -> -248 -> 8
    [InlineData(1f, 250)]     // -0.05 * 255 / 2.1 = -6.07 -> -6 -> 250
    [InlineData(0f, 0x80)]    // |v| <= 0.0001: no delta (lines 233-235)
    [InlineData(0.0001f, 0x80)]
    [InlineData(-0.0001f, 0x80)]
    [InlineData(0.0002f, 129)] // (0.0002 - 1.05) * 255 / 2.1 = -127.47 -> -127 -> 129
    public void Quantize_GivesTheByteOfMorphMakerOnNetFramework(float v, int expected)
    {
        float minVal = -(1f + 0.05f);
        float deltaVal = Math.Abs(minVal) * 2.0f;

        DeformerMapEncoder.Quantize(v, minVal, deltaVal).Should().Be((byte)expected);
    }

    [Fact]
    public void Encode_FlipsTheRows_AndSetsTheRangeOfTheData()
    {
        // A map of 4 columns and 8 rows with data in rows 1 and 2, columns 1 to 2.
        var skin = Deltas(4, 8);
        skin[1][1] = new Vector3(0.5f, 0, 0);
        skin[2][2] = new Vector3(0, -1f, 0);

        var map = DeformerMapEncoder.Encode(Key, Species.Dog, AgeGenderFlags.Child, Physiques.Lean, RobeChannel.Dropped,
            ShapeOrNormals.Shape, 1, 2, 1, 2, skin, null);

        map.DoubledWidth.Should().Be(8);
        map.Height.Should().Be(8);
        map.MinCol.Should().Be(1);
        map.MaxCol.Should().Be(2);
        // flip (lines 246-252): MinRow = 8 - 2 - 1 = 5, MaxRow = 5 + (2 - 1) = 6
        map.MinRow.Should().Be(5);
        map.MaxRow.Should().Be(6);
        map.SkintightMinVal.Should().Be(-1.05f);
        map.SkintightDelta.Should().Be(2.1f);
        // The first line is row 2 of the texture space: pixel (1, 2) no delta, pixel (2, 2) Y = -1 -> 8.
        map.ScanLines[0].UncompressedPixels.Should().Equal(0x80, 0x80, 0x80, 0x80, 8, 0x80);
        map.ScanLines[1].UncompressedPixels.Should().Equal(0x80 + 62, 0x80, 0x80, 0x80, 0x80, 0x80);
        map.ScanLines.Should().OnlyContain(l => l.RobeChannel == RobeChannel.Dropped && !l.IsCompressed);
        new DeformerMapResource(Key, map.Data).ScanLines.Should().HaveCount(2);
    }

    [Fact]
    public void Encode_OneColumnOfData_WritesTheRangeOfThePixels()
    {
        // MorphMaker writes -0.75 and 1.5 when MinCol is not below MaxCol (lines 187-191), also for one column of
        // data, whose pixels it makes with the range of the data. The port writes the range of the data.
        var skin = Deltas(4, 4);
        skin[0][2] = new Vector3(0.2f, 0, 0);

        var map = DeformerMapEncoder.Encode(Key, Species.Human, 0, 0, RobeChannel.Dropped, ShapeOrNormals.Shape, 2, 2, 0, 0, skin, null);

        map.SkintightMinVal.Should().Be(-0.25f);
        map.SkintightDelta.Should().Be(0.5f);
    }

    [Fact]
    public void Encode_TheRobeOfEachLine_IsPresentACopyOrDropped()
    {
        // Row 0: skin and robe differ -> Present (6 bytes a pixel). Row 1: equal within 0.00005 -> IsCopy. Row 2: both
        // zero -> Dropped. The whole row is compared, also outside the columns with data (lines 212-227).
        var skin = Deltas(3, 4);
        var robe = Deltas(3, 4);
        skin[0][0] = new Vector3(0.1f, 0, 0);
        robe[0][0] = new Vector3(0.2f, 0, 0);
        skin[1][1] = new Vector3(0.3f, 0, 0);
        robe[1][1] = new Vector3(0.30004f, 0, 0);
        robe[3][2] = new Vector3(0.1f, 0, 0); // row 3, outside the rows with data

        var map = DeformerMapEncoder.Encode(Key, Species.Human, 0, 0, RobeChannel.Present, ShapeOrNormals.Shape, 0, 1, 0, 2, skin, robe);

        map.HasRobeChannel.Should().Be(RobeChannel.Present);
        map.RobeMinVal.Should().Be(map.SkintightMinVal);
        map.RobeDelta.Should().Be(map.SkintightDelta);
        // flipped: line 0 is row 2
        map.ScanLines.Select(l => l.RobeChannel).Should().Equal(RobeChannel.Dropped, RobeChannel.IsCopy, RobeChannel.Present);
        map.ScanLines.Select(l => l.UncompressedPixels.Length).Should().Equal(6, 6, 12);
        // The range comes from both layers: the largest value 0.30004 + 0.05.
        map.SkintightMinVal.Should().Be(-(0.30004f + 0.05f));
    }

    [Fact]
    public void Encode_AWholeRowOfTheRobeThatDiffersOutsideTheData_IsPresent()
    {
        var skin = Deltas(3, 1);
        var robe = Deltas(3, 1);
        skin[0][0] = new Vector3(0.1f, 0, 0);
        robe[0][0] = new Vector3(0.1f, 0, 0);
        robe[0][2] = new Vector3(0.1f, 0, 0); // column 2 is outside MinCol 0 to MaxCol 1

        var map = DeformerMapEncoder.Encode(Key, Species.Human, 0, 0, RobeChannel.Present, ShapeOrNormals.Shape, 0, 1, 0, 0, skin, robe);

        map.ScanLines[0].RobeChannel.Should().Be(RobeChannel.Present);
    }

    private static Vector3[][] Deltas(int width, int height) =>
        [.. Enumerable.Range(0, height).Select(_ => new Vector3[width])];

    private sealed class Progress(Action<MorphBuildProgress> report) : IProgress<MorphBuildProgress>
    {
        public void Report(MorphBuildProgress value) => report(value);
    }
}
