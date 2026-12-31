// Source: legacy_references/TS4MorphMaker/src/MakeDMAP.cs lines 246-560 (the input checks, the progress and MakeMap),
// OBJ.cs lines 437-541 (DeltaOBJ, TrianglesUV1) and DMAP.cs lines 137-254 (the DMap constructor). The expected values
// are worked out from those lines (see each test).

using AwesomeAssertions;
using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Deformers;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Morphs.Tests.Deformers;

public class DeformerMapBuilderTests
{
    private static readonly ObjMesh SkinBase = DeformerTestMesh.Grid(24, 40, seed: 1);
    private static readonly ObjMesh SkinMorph = DeformerTestMesh.Morph(SkinBase);

    private static DeformerMapBuildOptions Options(
        ObjMesh? robeBase = null, ObjMesh? robeMorph = null, bool compress = false, bool robeIsCopy = false,
        bool ignoreNormals = false, Species species = Species.Human, DeformerMapSize size = DeformerMapSize.Draft) =>
        new()
        {
            SkinBase = SkinBase,
            SkinMorph = SkinMorph,
            RobeBase = robeBase,
            RobeMorph = robeMorph,
            Compress = compress,
            RobeIsCopyOfSkin = robeIsCopy,
            IgnoreNormals = ignoreNormals,
            Species = species,
            Size = size,
            AgeGender = AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult | AgeGenderFlags.Adult | AgeGenderFlags.Elder | AgeGenderFlags.Female,
            Physique = Physiques.Fit,
            ShapeKey = new ResourceKey(DeformerMapResource.TypeId, 0, 0x11),
            NormalsKey = new ResourceKey(DeformerMapResource.TypeId, 0, 0x22),
        };

    private static DeformerMapBuildResult Build(DeformerMapBuildOptions options, IProgress<MorphBuildProgress>? progress = null) =>
        DeformerMapBuilder.Build(options, progress, DeformerMapSamplerMode.Fast, CancellationToken.None);

    [Fact]
    public async Task BuildAsync_MakesAShapeAndANormalsMapOfVersion7_WithTheValuesOfTheOptions()
    {
        var result = await DeformerMapBuilder.BuildAsync(Options(), cancellationToken: TestContext.Current.CancellationToken);

        foreach (var (map, kind, instance) in new[] { (result.Shape, ShapeOrNormals.Shape, 0x11UL), (result.Normals, ShapeOrNormals.Normals, 0x22UL) })
        {
            map.Key.Instance.Should().Be(instance);
            map.Version.Should().Be(7);
            map.IsShapeOrNormals.Should().Be(kind);
            map.Species.Should().Be(Species.Human);
            map.AgeGender.Should().Be((AgeGenderFlags)0x2078);
            map.Physique.Should().Be(Physiques.Fit);
            // Draft = Small: 256 x 512 for a human (MakeDMAP.cs lines 449-453); DMap stores the doubled width.
            map.DoubledWidth.Should().Be(512);
            map.Height.Should().Be(512);
            map.HasRobeChannel.Should().Be(RobeChannel.Dropped);
            map.ScanLines.Should().HaveCount((int)(map.MaxRow - map.MinRow + 1));
            map.ScanLines.Should().OnlyContain(l => !l.IsCompressed && !l.IsEmpty && l.RobeChannel == RobeChannel.Dropped);
            map.SkintightDelta.Should().Be(Math.Abs(map.SkintightMinVal) * 2f);
        }

        // Both maps cover the columns and rows of the position deltas (MakeDMAP.cs lines 499-511).
        result.Normals.MinCol.Should().Be(result.Shape.MinCol);
        result.Normals.MaxRow.Should().Be(result.Shape.MaxRow);
        // The bump is around U 0.75, V 0.5 with a radius of 0.2: U 0.55 to 0.95 gives the columns (U * 2 - 1) * 256 =
        // 25.6 to 230.4, V 0.3 to 0.7 the rows 153.6 to 358.4, flipped (512 - 1 - row), and the near branch adds a
        // few pixels around them.
        result.Shape.MinCol.Should().BeInRange(10, 30);
        result.Shape.MaxCol.Should().BeInRange(225, 245);
        result.Shape.MinRow.Should().BeInRange(135, 160);
        result.Shape.MaxRow.Should().BeInRange(350, 375);
    }

    [Theory]
    [InlineData(Species.Human, DeformerMapSize.Draft, 256, 512)]
    [InlineData(Species.Human, DeformerMapSize.Final, 512, 1024)]
    [InlineData(Species.Dog, DeformerMapSize.Draft, 256, 256)]
    [InlineData(Species.Cat, DeformerMapSize.Final, 512, 512)]
    [InlineData(Species.SmallDog, DeformerMapSize.Draft, 256, 256)]
    [InlineData(Species.Horse, DeformerMapSize.Draft, 256, 256)]
    public void Build_TheSizeOfTheMap_FollowsTheSpeciesAndTheSize(Species species, DeformerMapSize size, int width, int height)
    {
        var result = Build(Options(species: species, size: size));

        result.Shape.Species.Should().Be(species);
        result.Shape.DoubledWidth.Should().Be((uint)(width * 2));
        result.Shape.Height.Should().Be((uint)height);
        result.Shape.MaxCol.Should().BeLessThan((uint)width);
        result.Shape.MaxRow.Should().BeLessThan((uint)height);
    }

    [Fact]
    public void Build_TheDataOfEachMap_ReadsBackToTheSameFieldsAndBytes()
    {
        var result = Build(Options(robeBase: SkinBase, robeMorph: DeformerTestMesh.Morph(SkinBase, u0: 0.8f, height: 0.1f)));

        foreach (var map in new[] { result.Shape, result.Normals })
        {
            var bytes = map.Data.ToArray();
            var read = new DeformerMapResource(map.Key, bytes);
            read.Data.ToArray().Should().Equal(bytes);
            read.Should().BeEquivalentTo(map, o => o.Excluding(m => m.IsDirty).Excluding(m => m.Data));
        }
    }

    [Fact]
    public void Build_TheFastSampler_GivesTheBytesOfThePlainSampler()
    {
        var robeMorph = DeformerTestMesh.Morph(SkinBase, u0: 0.65f, v0: 0.3f, height: -0.2f);
        var options = Options(robeBase: SkinBase, robeMorph: robeMorph, compress: true);

        var fast = DeformerMapBuilder.Build(options, null, DeformerMapSamplerMode.Fast, CancellationToken.None);
        var plain = DeformerMapBuilder.Build(options, null, DeformerMapSamplerMode.Plain, CancellationToken.None);

        fast.Shape.Data.ToArray().Should().Equal(plain.Shape.Data.ToArray());
        fast.Normals.Data.ToArray().Should().Equal(plain.Normals.Data.ToArray());
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(5, false)]
    public void GetDeltas_TheFastSampler_GivesThePixelsOfThePlainSamplerBitForBit(int seed, bool holes)
    {
        // A finer grid with holes and jitter, and a few slivers and faces that leave the map, so that both branches of
        // PointInOrNearMesh run (inside a face, and near a face in a hole or at an edge).
        var mesh = DeformerTestMesh.Grid(30, 50, seed, holes: holes);
        var g = mesh.Groups[0];
        int n = mesh.Positions.Count;
        mesh.TextureCoordinates.Add(new Vector2(0.6f, 0.2f));
        mesh.TextureCoordinates.Add(new Vector2(0.95f, 0.2001f));
        mesh.TextureCoordinates.Add(new Vector2(0.6f, 0.20015f));
        mesh.TextureCoordinates.Add(new Vector2(0.4f, 0.9f)); // left of the map: the face is left out
        for (int i = 0; i < 4; i++)
        {
            mesh.Positions.Add(new Vector3(i, 1, 2));
            mesh.Normals.Add(Vector3.UnitZ);
        }

        g.Faces.Add(DeformerTestMesh.Face(n + 1, n + 2, n + 3));
        g.Faces.Add(DeformerTestMesh.Face(n + 1, n + 2, n + 4));
        var delta = DeltaMesh.Create(mesh, DeformerTestMesh.Morph(mesh), "skin-tight");
        var faces = delta.TrianglesUV1(256, 512);

        DeformerMapSampler.GetDeltas(delta.ChangedPointTextureCoordinates(), faces, 256, 512, false,
            DeformerMapSamplerMode.Plain, 2, _ => { }, CancellationToken.None, out var plainDeltas, out var plainNormals);
        DeformerMapSampler.GetDeltas(delta.ChangedPointTextureCoordinates(), faces, 256, 512, false,
            DeformerMapSamplerMode.Fast, 2, _ => { }, CancellationToken.None, out var fastDeltas, out var fastNormals);

        int nonZero = 0;
        for (int r = 0; r < 512; r++)
        {
            for (int c = 0; c < 256; c++)
            {
                Bits(fastDeltas[r][c]).Should().Equal(Bits(plainDeltas[r][c]), $"the delta of pixel {c}, {r}");
                Bits(fastNormals[r][c]).Should().Equal(Bits(plainNormals[r][c]), $"the normal of pixel {c}, {r}");
                if (!DeltaMesh.IsAlmostZero(plainDeltas[r][c]))
                    nonZero++;
            }
        }

        nonZero.Should().BeGreaterThan(5000);
    }

    private static int[] Bits(Vector3 v) =>
        [BitConverter.SingleToInt32Bits(v.X), BitConverter.SingleToInt32Bits(v.Y), BitConverter.SingleToInt32Bits(v.Z)];

    private static readonly UvTriangle Corner = new(
        [new(0, 0), new(10, 0), new(0, 10)],
        [new(10, 0, 0), new(0, 10, 0), new(0, 0, 10)],
        [new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)]);

    [Fact]
    public void PointInOrNearMesh_APixelNearAnEdge_WeightsTheEdgeCornersByTheirDistance()
    {
        // (7, 5) is outside the face, beyond the edge (10, 0)-(0, 10). Weights (Geometry.cs lines 792-795): -0.2, 0.7,
        // 0.5, all within -0.75 to 1.75, so the near branch runs (MakeDMAP.cs line 667). The corners with a weight of
        // 0 or more are (10, 0) and (0, 10); the pixel projects onto their edge at 0.4, (6, 4), at a distance of
        // sqrt(2), below maxDistance 5 (lines 675-701). GetInterpolatedDeltas weights them by 1 / d^3 with d = sqrt(34)
        // and sqrt(74) (lines 725-742).
        bool found = DeformerMapSampler.PointInOrNearMesh(7, 5, [Corner], null, 5f, out var pos, out var norm);

        float d1 = 1f / (float)Math.Pow(DeformerMapSampler.Distance(new(10, 0), new(7, 5)), 3d);
        float d2 = 1f / (float)Math.Pow(DeformerMapSampler.Distance(new(0, 10), new(7, 5)), 3d);
        float dt = d1 + d2;
        found.Should().BeTrue();
        pos.Should().Be(new Vector3(0f, 10f * (d1 / dt), 10f * (d2 / dt)));
        pos.Y.Should().BeApproximately(7.6252f, 0.0001f);
        norm.Should().Be(new Vector3(0f, d1 / dt, d2 / dt));
    }

    [Fact]
    public void PointInOrNearMesh_APixelBeyondACorner_TakesTheDeltasOfThatCorner()
    {
        // (12, -2): weights 0, 1.2, -0.2. The corners (0, 0) and (10, 0) have a weight of 0 or more; the projection
        // onto their edge is at 1.2, beyond (10, 0), so that corner alone is the reference point (lines 678-683), at a
        // distance of sqrt(8) < 5, and one point gives its deltas as they are (line 713).
        bool found = DeformerMapSampler.PointInOrNearMesh(12, -2, [Corner], null, 5f, out var pos, out var norm);

        found.Should().BeTrue();
        pos.Should().Be(new Vector3(0, 10, 0));
        norm.Should().Be(new Vector3(0, 1, 0));
    }

    [Fact]
    public void PointInOrNearMesh_NearButFartherThanMaxDistance_GivesNothing()
    {
        // (12, -2) is sqrt(8) = 2.83 from the corner (10, 0).
        DeformerMapSampler.PointInOrNearMesh(12, -2, [Corner], null, 2.8f, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void PointInOrNearMesh_InsideAFace_GivesTheBarycentricMeanOfItsCorners()
    {
        var face = new UvTriangle([new(0, 0), new(10, 0), new(0, 10)], [new(10, 0, 0), new(0, 10, 0), new(0, 0, 10)], [new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)]);

        bool found = DeformerMapSampler.PointInOrNearMesh(2, 3, [face], null, 5f, out var pos, out var norm);

        // Weights (Geometry.cs lines 792-795): w1 = 0.5, w2 = 0.2, w3 = 0.3.
        found.Should().BeTrue();
        pos.X.Should().Be(5f);
        pos.Y.Should().BeApproximately(2f, 1e-6f);
        pos.Z.Should().BeApproximately(3f, 1e-6f);
        norm.X.Should().Be(0.5f);
        norm.Y.Should().BeApproximately(0.2f, 1e-7f);
        norm.Z.Should().BeApproximately(0.3f, 1e-7f);
    }

    [Fact]
    public void PointInOrNearMesh_FarFromEveryFace_GivesNothing()
    {
        var face = new UvTriangle([new(0, 0), new(10, 0), new(0, 10)], [Vector3.One, Vector3.One, Vector3.One], [Vector3.One, Vector3.One, Vector3.One]);

        DeformerMapSampler.PointInOrNearMesh(100, 100, [face], null, 5f, out var pos, out _).Should().BeFalse();
        pos.Should().Be(Vector3.Zero);
    }

    [Fact]
    public void UvFaceGrid_LeavesOutAFaceOnlyWhereItPassesNeitherTest()
    {
        // Random faces of all shapes, slivers included, on a small map: wherever Classify puts the pixel outside the
        // box, the weights of the float test must fail the near range -0.75 to 1.75 (which the inside test needs too).
        var random = new Random(11);
        int boxes = 0, everywhere = 0, none = 0;
        for (int f = 0; f < 3000; f++)
        {
            Vector2 P() => new((float)((random.NextDouble() * 80) - 10), (float)((random.NextDouble() * 80) - 10));
            var p1 = P();
            var p2 = f % 5 == 0 ? p1 + new Vector2((float)random.NextDouble() * 1e-3f, (float)random.NextDouble() * 1e-3f) : P();
            var p3 = f % 7 == 0 ? p1 + ((p2 - p1) * (float)random.NextDouble()) : P(); // on the line through p1 and p2
            var face = new UvTriangle([p1, p2, p3], [Vector3.Zero, Vector3.Zero, Vector3.Zero], [Vector3.Zero, Vector3.Zero, Vector3.Zero]);
            var reach = UvFaceGrid.Classify(face, 64, 64, out int c0, out int c1, out int r0, out int r1);
            switch (reach)
            {
                case UvFaceGrid.Reach.Everywhere: everywhere++; continue;
                case UvFaceGrid.Reach.None: none++; break;
                default: boxes++; break;
            }

            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    if (reach == UvFaceGrid.Reach.Box && x >= c0 && x <= c1 && y >= r0 && y <= r1)
                        continue;
                    face.PointInUV1Triangle(new Vector2(x, y), out float w1, out float w2, out float w3);
                    bool near = -0.75f <= w1 && w1 <= 1.75f && -0.75f <= w2 && w2 <= 1.75f && -0.75f <= w3 && w3 <= 1.75f;
                    near.Should().BeFalse($"face {f} passes the near test at {x}, {y} outside its box");
                }
            }
        }

        boxes.Should().BeGreaterThan(2000);
        (everywhere + none).Should().BeGreaterThan(0);
    }

    [Fact]
    public void Build_Progress_HasTheStepsOfMorphMakerInIncreasingOrder()
    {
        var reports = new List<MorphBuildProgress>();
        Build(Options(), new SyncProgress(reports.Add));

        // MorphMaker: bar value 1, then ReportProgress(1), (2 to 11), (22): steps 2 to 13 (MakeDMAP.cs lines 441-545).
        reports.Select(r => r.Step).Should().Equal(Enumerable.Range(1, 13));
        reports.Should().OnlyContain(r => r.Total == 13);
        reports.Select(r => r.Stage).Should().Equal(
            [MorphBuildStage.SettingUp, MorphBuildStage.SettingUp, .. Enumerable.Repeat(MorphBuildStage.Skintight, 10), MorphBuildStage.Creating]);
    }

    [Fact]
    public void Build_Progress_WithRobeAndCompression_Has24Steps()
    {
        var reports = new List<MorphBuildProgress>();
        Build(Options(robeBase: SkinBase, robeMorph: SkinMorph, compress: true), new SyncProgress(reports.Add));

        reports.Select(r => r.Step).Should().Equal(Enumerable.Range(1, 24));
        reports.Should().OnlyContain(r => r.Total == 24);
        reports.Select(r => r.Stage).Should().Equal(
            [MorphBuildStage.SettingUp, MorphBuildStage.SettingUp, .. Enumerable.Repeat(MorphBuildStage.Skintight, 10),
             .. Enumerable.Repeat(MorphBuildStage.Robe, 10), MorphBuildStage.Creating, MorphBuildStage.Compressing]);
    }

    [Fact]
    public void Build_Progress_WithCompressionAndNoRobe_Has14Steps()
    {
        var reports = new List<MorphBuildProgress>();
        Build(Options(compress: true), new SyncProgress(reports.Add));

        reports.Select(r => r.Step).Should().Equal(Enumerable.Range(1, 14));
        reports[^1].Should().Be(new MorphBuildProgress(14, 14, MorphBuildStage.Compressing));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(12)]
    [InlineData(18)]
    public void Build_ACancelDuringTheBuild_StopsIt(int atStep)
    {
        using var cts = new CancellationTokenSource();
        int last = 0;
        var progress = new SyncProgress(p =>
        {
            last = p.Step;
            if (p.Step == atStep)
                cts.Cancel();
        });

        var act = () => DeformerMapBuilder.Build(Options(robeBase: SkinBase, robeMorph: SkinMorph), progress, DeformerMapSamplerMode.Fast, cts.Token);

        act.Should().Throw<OperationCanceledException>();
        // The builder looks for a cancel before each step, so no later step comes.
        last.Should().Be(atStep);
    }

    [Fact]
    public async Task BuildAsync_ACancelledToken_GivesACancelledTask()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var act = () => DeformerMapBuilder.BuildAsync(Options(), cancellationToken: cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void Build_WithoutRobe_MarksTheRobeAsDroppedOrAsACopy()
    {
        var dropped = Build(Options());
        var copy = Build(Options(robeIsCopy: true));

        // MakeDMAP.cs line 540
        dropped.Shape.HasRobeChannel.Should().Be(RobeChannel.Dropped);
        copy.Shape.HasRobeChannel.Should().Be(RobeChannel.IsCopy);
        copy.Normals.HasRobeChannel.Should().Be(RobeChannel.IsCopy);
        copy.Shape.ScanLines.Should().OnlyContain(l => l.RobeChannel == RobeChannel.IsCopy);
        copy.Shape.ScanLines.Select(l => l.UncompressedPixels).Should().BeEquivalentTo(
            dropped.Shape.ScanLines.Select(l => l.UncompressedPixels), o => o.WithStrictOrdering());
    }

    [Fact]
    public void Build_WithRobe_GivesEachLinePresentCopyOrDropped()
    {
        // The robe morph moves only the upper half of the bump area, the same as the skin there; below it the robe is
        // unchanged. So: rows where only the skin moves are Present (the robe differs), rows where neither moves in
        // the robe nor in the skin are Dropped, and with a robe morph equal to the skin morph every row is a copy
        // (DMAP.cs lines 207-228).
        var same = Build(Options(robeBase: SkinBase, robeMorph: SkinMorph));
        same.Shape.HasRobeChannel.Should().Be(RobeChannel.Present);
        same.Shape.ScanLines.Should().OnlyContain(l => l.RobeChannel == RobeChannel.IsCopy || l.RobeChannel == RobeChannel.Dropped);
        same.Shape.ScanLines.Should().Contain(l => l.RobeChannel == RobeChannel.IsCopy);
        same.Shape.RobeMinVal.Should().Be(same.Shape.SkintightMinVal);

        var unchangedRobe = Build(Options(robeBase: SkinBase, robeMorph: DeformerTestMesh.Copy(SkinBase)));
        var lines = unchangedRobe.Shape.ScanLines;
        lines.Should().Contain(l => l.RobeChannel == RobeChannel.Present);
        foreach (var line in lines)
        {
            if (line.RobeChannel == RobeChannel.Present)
            {
                line.UncompressedPixels.Length.Should().Be((int)(unchangedRobe.Shape.MaxCol - unchangedRobe.Shape.MinCol + 1) * 6);
                // the robe layer of each pixel has no delta
                for (int i = 3; i < line.UncompressedPixels.Length; i += 6)
                    line.UncompressedPixels.AsSpan(i, 3).ToArray().Should().Equal(0x80, 0x80, 0x80);
            }
            else
            {
                // a row where the skin does not move either: robe equal to skin, both zero
                line.RobeChannel.Should().Be(RobeChannel.Dropped);
                line.UncompressedPixels.Should().OnlyContain(b => b == 0x80);
            }
        }
    }

    [Fact]
    public void Build_IgnoreNormals_GivesANormalsMapWithNoDelta()
    {
        var result = Build(Options(ignoreNormals: true));

        result.Normals.ScanLines.Should().OnlyContain(l => l.UncompressedPixels.All(b => b == 0x80));
        result.Shape.ScanLines.Should().Contain(l => l.UncompressedPixels.Any(b => b != 0x80));
        // MinVal of an all-zero map: -(0 + 0.05) (DMAP.cs lines 179-182)
        result.Normals.SkintightMinVal.Should().Be(-0.05f);
        result.Normals.SkintightDelta.Should().Be(0.1f);
    }

    [Fact]
    public void Build_Compress_GivesThePixelsOfTheUncompressedMaps()
    {
        var plain = Build(Options());
        var compressed = Build(Options(compress: true));

        compressed.Shape.ScanLines.Should().Contain(l => l.IsCompressed);
        compressed.Shape.Data.Length.Should().BeLessThan(plain.Shape.Data.Length);
        foreach (var (a, b) in new[] { (plain.Shape, compressed.Shape), (plain.Normals, compressed.Normals) })
        {
            var read = new DeformerMapResource(b.Key, b.Data);
            read.Uncompress();
            foreach (var type in new[] { DeformerMapImageType.Skin, DeformerMapImageType.Robe })
                DeformerMapImageConverter.ToImage(read, type)!.Pixels.Should().Equal(DeformerMapImageConverter.ToImage(a, type)!.Pixels);
        }
    }

    [Fact]
    public void Build_DoesNotChangeTheMeshes()
    {
        var baseMesh = DeformerTestMesh.Grid(10, 12, seed: 4, holes: false);
        var morph = OnExistingNormals(DeformerTestMesh.Morph(baseMesh));
        var before = DeformerTestMesh.Copy(morph);

        DeformerMapBuilder.Build(new DeformerMapBuildOptions { ShapeKey = DeformerTestMesh.ShapeKey, NormalsKey = DeformerTestMesh.NormalsKey, SkinBase = baseMesh, SkinMorph = morph, Size = DeformerMapSize.Draft },
            null, DeformerMapSamplerMode.Fast, CancellationToken.None);

        morph.Normals.Should().Equal(before.Normals);
    }

    [Fact]
    public void GetInterpolatedDeltas_PlannedDifference_OfTwoPointsAtTheSameDistanceTheFirstCounts()
    {
        // MakeDMAP.cs lines 711-744 sort the points with List.Sort, which is not stable, and weight the first two by
        // 1 / distance^3. For the distances 1, 1, 0.5, .NET sorts to c, b, a (it swaps a and c, and then not b and a), so
        // MorphMaker takes b. A stable order takes c and a: the weights 8/9 and 1/9.
        var point = new Vector2(10, 10);
        List<DeformerMapSampler.DeltaPoint> points =
        [
            new(new Vector2(11, 10), new Vector3(1, 0, 0), new Vector3(0, 0, 1)),   // a, distance 1
            new(new Vector2(10, 11), new Vector3(0, 1, 0), new Vector3(0, 1, 0)),   // b, distance 1
            new(new Vector2(10, 9.5f), new Vector3(0, 0, 0), new Vector3(0, 0, 0)), // c, distance 0.5
        ];

        DeformerMapSampler.GetInterpolatedDeltas(point, points, out var pos, out var norm);

        pos.X.Should().BeApproximately(1f / 9f, 1e-6f);
        pos.Y.Should().Be(0f);
        norm.Should().Be(new Vector3(0, 0, pos.X));
    }

    [Fact]
    public void TrianglesUV1_PlannedDifference_ACornerAFloatStepLeftOfTheSeamIsOnTheSeam()
    {
        // The base mesh of issue #410 (the adult horse): the centre line has a copy of each vertex for each half of
        // the texture, and the right half uses the copies at U = 0.5 - 1.01E-06 (x = -0.0005 pixels in a map of 256).
        // MorphMaker leaves out every face with such a corner (OBJ.cs lines 526-531); the builder keeps the faces of
        // the right half and leaves out those of the left half.
        var (mesh, rightFaces, leftFaces) = SeamMesh(centreOffset: 1.01e-6f);
        var delta = DeltaMesh.Create(mesh, Crest(mesh), "skin-tight");

        var faces = delta.TrianglesUV1(256, 512);

        faces.Should().HaveCount(rightFaces);
        leftFaces.Should().BePositive();
        faces.Should().OnlyContain(f => f.P1.X >= 0 && f.P2.X >= 0 && f.P3.X >= 0);
        faces.Select(f => Math.Min(f.P1.X, Math.Min(f.P2.X, f.P3.X))).Min().Should().BeApproximately(0.0005f, 0.0001f, "a corner on the seam is put at its mirror image");

        // More than half a pixel left of the seam (0.0025 in U is 1.28 pixels) is the left half: the 22 faces of the right
        // half at the centre line (2 in each of the 11 rows of faces) are left out.
        var (far, farRight, _) = SeamMesh(centreOffset: 0.0025f);
        DeltaMesh.Create(far, Crest(far), "skin-tight").TrianglesUV1(256, 512).Should().HaveCount(farRight - 22);
    }

    [Fact]
    public void Build_PlannedDifference_TheCentreLineOfAMirroredBodyKeepsItsDelta()
    {
        // The report of issue #410: a crest along the centre line of the neck. MorphMaker's map of the reporter's horse
        // starts at column 13, so the vertices of the centre line (column 0) get no delta and the neck shows a dip.
        var (mesh, _, _) = SeamMesh(centreOffset: 1.01e-6f);
        var morph = Crest(mesh);

        var map = Build(new DeformerMapBuildOptions { ShapeKey = DeformerTestMesh.ShapeKey, NormalsKey = DeformerTestMesh.NormalsKey, SkinBase = mesh, SkinMorph = morph, Size = DeformerMapSize.Draft }).Shape;

        map.MinCol.Should().Be(0, "the centre line is column 0");
        float step = map.SkintightDelta / 255f;
        int checkedPixels = 0;
        for (int i = 0; i < mesh.Positions.Count; i++)
        {
            var uv = mesh.TextureCoordinates[i];
            if (uv.X >= 0.5f || mesh.Positions[i].X != 0f || mesh.Positions[i].Y == 0f || mesh.Positions[i].Y > 0.5f)
                continue; // the copies of the centre line that the right half uses, not at the ends of the strip
            int row = 511 - (int)MathF.Round(uv.Y * 512f) - (int)map.MinRow;
            if (row < 0 || row >= map.ScanLines.Count)
                continue;
            var pixel = map.ScanLines[row].UncompressedPixels;
            var expected = mesh.Positions[i] - morph.Positions[i];
            float z = map.SkintightMinVal + (pixel[2] * map.SkintightDelta / 255f);
            pixel[0].Should().Be(0x80, $"vertex {i}: no X delta");
            z.Should().BeApproximately(expected.Z, (step / 2f) + 1e-6f, $"vertex {i}: the Z delta of the crest");
            checkedPixels++;
        }

        checkedPixels.Should().BeGreaterThan(5);
    }

    // A strip of a mirrored body, modelled on the base mesh of issue #410: the right half (positions X >= 0) at U 0.5 to
    // 0.6, the left half (X <= 0) at U 0.4 to 0.5, each with its own copies of the centre line (X = 0). The copies of
    // the right half lie centreOffset below U 0.5, those of the left half centreOffset above it. Every corner uses the
    // same index for its position, texture coordinate and normal. Returns the faces of each half.
    private static (ObjMesh Mesh, int RightFaces, int LeftFaces) SeamMesh(float centreOffset)
    {
        const int Columns = 6;
        const int Rows = 12;
        var mesh = new ObjMesh();
        var group = new ObjGroup("body");
        mesh.Groups.Add(group);
        int faces = 0;
        foreach (int side in new[] { 1, -1 })
        {
            int first = mesh.Positions.Count + 1;
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Columns; c++)
                {
                    float u = c == 0 ? 0.5f - (side * centreOffset) : 0.5f + (side * c * 0.02f);
                    mesh.TextureCoordinates.Add(new Vector2(u, 0.3f + (r * 0.03f)));
                    mesh.Positions.Add(new Vector3(side * c * 0.05f, r * 0.05f, 0));
                    mesh.Normals.Add(Vector3.UnitZ);
                }
            }

            for (int r = 0; r < Rows - 1; r++)
            {
                for (int c = 0; c < Columns - 1; c++)
                {
                    int i = first + (r * Columns) + c;
                    group.Faces.Add(DeformerTestMesh.Face(i, i + 1, i + Columns));
                    group.Faces.Add(DeformerTestMesh.Face(i + 1, i + Columns + 1, i + Columns));
                }
            }

            if (side == 1)
                faces = group.Faces.Count;
        }

        return (mesh, faces, group.Faces.Count - faces);
    }

    // The morph of the report: the top of the neck raised most at the centre line (0.03) and less towards the sides.
    private static ObjMesh Crest(ObjMesh mesh)
    {
        var morph = DeformerTestMesh.Copy(mesh);
        for (int i = 0; i < morph.Positions.Count; i++)
        {
            var p = mesh.Positions[i];
            morph.Positions[i] = p with { Z = p.Z + (0.03f * MathF.Max(0f, 1f - (MathF.Abs(p.X) / 0.2f))) };
        }

        return morph;
    }

    // Another normal count (DeltaOBJ then replaces the normal list of the morph mesh, OBJ.cs line 471): the last
    // normal is removed, and each corner is put on a normal that exists.
    private static ObjMesh OnExistingNormals(ObjMesh morph)
    {
        morph.Normals.RemoveAt(morph.Normals.Count - 1);
        foreach (var g in morph.Groups)
        {
            for (int i = 0; i < g.Faces.Count; i++)
            {
                var f = g.Faces[i];
                g.Faces[i] = new ObjFace(Clamp(f.A), Clamp(f.B), Clamp(f.C));
            }
        }

        return morph;

        ObjCorner Clamp(ObjCorner c) => c with { Normal = Math.Min(c.Normal, morph.Normals.Count) };
    }

    private sealed class SyncProgress(Action<MorphBuildProgress> report) : IProgress<MorphBuildProgress>
    {
        public void Report(MorphBuildProgress value) => report(value);
    }
}
