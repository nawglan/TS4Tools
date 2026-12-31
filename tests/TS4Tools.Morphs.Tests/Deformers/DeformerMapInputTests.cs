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
        new()
        {
            ShapeKey = DeformerTestMesh.ShapeKey,
            NormalsKey = DeformerTestMesh.NormalsKey,
            SkinBase = skinBase,
            SkinMorph = skinMorph,
            RobeBase = robeBase,
            RobeMorph = robeMorph,
            Size = DeformerMapSize.Draft,
        };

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
    public void ADifferenceThatIsNotFinite_IsRefused()
    {
        // Each number is finite, so the readers take it. The difference of the two is more than a float holds, and
        // the map of such a build had an infinite range: no byte of it decoded to a number, and nothing said so.
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        b.Positions[4] = b.Positions[4] with { Z = -3e38f };
        morph.Positions[4] = morph.Positions[4] with { Z = 3e38f };
        Building(Options(b, morph)).Should().Throw<MorphBuildException>()
            .WithMessage("Vertex 5 of the base and morph skin-tight meshes: the difference of its positions is not a finite number. Correct the coordinates of that vertex in both meshes.");

        var nan = Base();
        var nanMorph = DeformerTestMesh.Morph(nan);
        nanMorph.Positions[0] = nanMorph.Positions[0] with { X = float.NaN };
        Building(Options(nan, nanMorph)).Should().Throw<MorphBuildException>().WithMessage("Vertex 1 of the base and morph skin-tight meshes:*");

        var n = Base();
        var normalMorph = DeformerTestMesh.Morph(n);
        for (int i = 0; i < n.Normals.Count; i++)
            n.Normals[i] = n.Normals[i] with { Y = -3e38f };
        for (int i = 0; i < normalMorph.Normals.Count; i++)
            normalMorph.Normals[i] = normalMorph.Normals[i] with { Y = 3e38f };
        Building(Options(n, normalMorph)).Should().Throw<MorphBuildException>()
            .WithMessage("Normal * of the base skin-tight mesh and normal * of the morph skin-tight mesh, at *: their difference is not a finite number. Correct those normals.");
        // The robe meshes get the same check.
        var robe = Base();
        var robeMorph = DeformerTestMesh.Morph(robe);
        robeMorph.Positions[2] = robeMorph.Positions[2] with { Y = float.PositiveInfinity };
        Building(Options(Base(), DeformerTestMesh.Morph(Base()), robe, robeMorph)).Should().Throw<MorphBuildException>()
            .WithMessage("Vertex 3 of the base and morph robe meshes:*");
    }

    [Fact]
    public void NoBuild_GivesAMapWithARangeThatIsNotFinite_WhateverTheSizeAndThePlaceOfTheDifference()
    {
        // The encoder is the one place that every delta and the range of a map pass. This test goes over the ways in
        // which a large or broken value can get there: its size (from 1e30 to more than a float holds, and no
        // number), the positions or the normals, the pairing of the normals by corner or by index, and the
        // skin-tight or the robe meshes. Each build must give a refusal or two maps with finite ranges.
        float[] values = [1e30f, 1e37f, 8e37f, 9e37f, 1e38f, 3e38f, float.PositiveInfinity, float.NaN];
        int built = 0, refused = 0, cases = 0;
        var wrong = new List<string>();
        foreach (float value in values)
        {
            foreach (bool normals in new[] { false, true })
            {
                foreach (bool byIndex in new[] { false, true })
                {
                    foreach (bool robe in new[] { false, true })
                    {
                        var b = Base();
                        var morph = DeformerTestMesh.Morph(b);
                        var list = normals ? b.Normals : b.Positions;
                        var morphList = normals ? morph.Normals : morph.Positions;
                        for (int i = 0; i < list.Count; i++)
                        {
                            list[i] = list[i] with { Y = value };
                            morphList[i] = morphList[i] with { Y = -value };
                        }
                        if (byIndex)
                        {
                            var f = morph.Groups[0].Faces[3];
                            morph.Groups[0].Faces[3] = f with { A = f.A with { Position = f.A.Position + 1 } };
                        }
                        var plain = Base();
                        var options = robe ? Options(plain, DeformerTestMesh.Morph(plain), b, morph) : Options(b, morph);
                        string name = string.Create(CultureInfo.InvariantCulture,
                            $"{value:R} {(normals ? "normals" : "positions")} {(byIndex ? "by index" : "by corner")} {(robe ? "robe" : "skin-tight")}");
                        cases++;
                        // Twice the value is the difference. More than half of the largest float gives no finite range.
                        bool mustRefuse = !float.IsFinite(value) || value >= 9e37f;
                        try
                        {
                            var result = DeformerMapBuilder.Build(options, null, DeformerMapSamplerMode.Fast, CancellationToken.None);
                            bool finite = new[] { result.Shape, result.Normals }.All(map =>
                                float.IsFinite(map.SkintightMinVal) && float.IsFinite(map.SkintightDelta)
                                && float.IsFinite(map.RobeMinVal) && float.IsFinite(map.RobeDelta));
                            if (!finite || mustRefuse)
                                wrong.Add(name + ": a map");
                            built++;
                        }
                        catch (MorphBuildException)
                        {
                            if (!mustRefuse)
                                wrong.Add(name + ": refused");
                            refused++;
                        }
                    }
                }
            }
        }

        wrong.Should().BeEmpty();
        cases.Should().Be(64);
        built.Should().Be(24);
        refused.Should().Be(40);
    }

    [Fact]
    public void ADifferenceOfNormalsPairedByIndexThatIsNotFinite_IsRefused_AndTheMessageNamesTheNormal()
    {
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        var f = morph.Groups[0].Faces[3];
        morph.Groups[0].Faces[3] = f with { A = f.A with { Position = f.A.Position + 1 } };
        morph.Normals[6] = morph.Normals[6] with { X = float.NaN };

        Building(Options(b, morph)).Should().Throw<MorphBuildException>()
            .WithMessage("Normal 7 of the base and morph skin-tight meshes: the difference of the two normals is not a finite number. Correct those normals.");
    }

    [Fact]
    public void ADifferenceLargerThanHalfOfAFloat_IsRefused_ByTheRangeOfTheMap()
    {
        // Each difference is finite (2e38), so the check of the differences passes. The range of the map is twice
        // the largest difference, which a float does not hold.
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        for (int i = 0; i < b.Positions.Count; i++)
        {
            b.Positions[i] = b.Positions[i] with { Z = 1e38f };
            morph.Positions[i] = morph.Positions[i] with { Z = -1e38f };
        }

        Building(Options(b, morph)).Should().Throw<MorphBuildException>()
            .WithMessage("The base and morph meshes differ too much in their positions for a map: a difference is not a finite number, or it is larger than 1.7e38, half of the largest value that the map holds. Correct the positions of the meshes.");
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
    public void PlannedDifference_ABaseNormalThatNoCornerUses_IsNoError()
    {
        // MorphMaker throws a NullReferenceException for it with another normal count (OBJ.cs lines 466-477): it puts
        // the morph normals at the index of their position, and no position 81 exists. No corner reads the normal.
        var b = Base();
        b.Normals.Add(Vector3.UnitZ);
        var morph = DeformerTestMesh.Morph(Base());

        var delta = DeltaMesh.Create(b, morph, "skin-tight");

        delta.Normals.Should().HaveCount(81);
        delta.Normals[80].Should().Be(Vector3.Zero);
        delta.Normals[..80].Should().Equal(DeltaMesh.Create(Base(), morph, "skin-tight").Normals);
    }

    [Fact]
    public void PlannedDifference_ABaseWhoseNormalIndicesAreNotItsPositionIndices_GetsTheNormalOfEachCorner()
    {
        // MorphMaker (OBJ.cs lines 459-478) puts the morph normal of each corner at the index of its POSITION and then
        // subtracts by the index of the NORMAL, which is right only when base normal i belongs to position i. Here the
        // base has its normals in reverse order, and the morph has one normal more (another normal count): each base
        // normal must get the morph normal of the corners that use it.
        var ordered = Base();
        var morph = DeformerTestMesh.Morph(ordered);
        morph.Normals.Add(Vector3.UnitX);
        var b = WithReversedNormals(ordered);

        var expected = DeltaMesh.Create(ordered, DeformerTestMesh.Morph(ordered), "skin-tight");
        var delta = DeltaMesh.Create(b, morph, "skin-tight");

        int n = ordered.Normals.Count;
        for (int i = 0; i < n; i++)
            delta.Normals[n - 1 - i].Should().Be(expected.Normals[i], $"base normal {n - i} belongs to position {i + 1}");

        // The maps are the maps of the base with the normals in order.
        var maps = Building2(Options(b, morph));
        var expectedMaps = Building2(Options(ordered, DeformerTestMesh.Morph(ordered)));
        maps.Normals.Data.ToArray().Should().Equal(expectedMaps.Normals.Data.ToArray());
        maps.Shape.Data.ToArray().Should().Equal(expectedMaps.Shape.Data.ToArray());
    }

    [Fact]
    public void PlannedDifference_AMorphWithTheSameNormalCountAndOtherNormalIndices_GetsTheNormalOfEachCorner()
    {
        // MorphMaker pairs the normals by index when the counts are the same (OBJ.cs lines 473-478), which is wrong for a
        // morph that numbers its normals in another order (a 3D program that exported it again).
        var b = Base();
        var ordered = DeformerTestMesh.Morph(b);
        var permuted = WithReversedNormals(ordered);

        DeltaMesh.Create(b, permuted, "skin-tight").Normals.Should().Equal(DeltaMesh.Create(b, ordered, "skin-tight").Normals);
        Building2(Options(b, permuted)).Normals.Data.ToArray().Should().Equal(Building2(Options(b, ordered)).Normals.Data.ToArray());
    }

    [Fact]
    public void ABaseNormalThatCornersWithOtherMorphNormalsUse_GetsTheNormalOfTheLastCorner()
    {
        // A morph with split normals: position 12 (used by several faces) gets another normal in each corner. The last
        // corner in face order wins, as MorphMaker overwrites the normal of a position (OBJ.cs lines 461-470).
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        int last = -1;
        int count = 0;
        foreach (var g in morph.Groups)
        {
            for (int i = 0; i < g.Faces.Count; i++)
            {
                var f = g.Faces[i];
                var corners = new[] { f.A, f.B, f.C };
                for (int k = 0; k < 3; k++)
                {
                    if (corners[k].Position != 12)
                        continue;
                    morph.Normals.Add(new Vector3(count, 1, 0));
                    last = count++;
                    corners[k] = corners[k] with { Normal = morph.Normals.Count };
                }

                g.Faces[i] = new ObjFace(corners[0], corners[1], corners[2]);
            }
        }

        count.Should().BeGreaterThan(1);
        var delta = DeltaMesh.Create(b, morph, "skin-tight");

        delta.Normals[11].Should().Be(b.Normals[11] - new Vector3(last, 1, 0));
    }

    [Fact]
    public void OtherFacesWithTheSameNormalCount_PairTheNormalsByIndex()
    {
        // With faces that do not have the same positions no morph corner is known to belong to a base corner: the
        // normals are paired by index, as MorphMaker does with the same normal count (OBJ.cs lines 473-478).
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        var f = morph.Groups[0].Faces[3];
        morph.Groups[0].Faces[3] = f with { A = f.A with { Position = f.A.Position + 1 } };

        var delta = DeltaMesh.Create(b, morph, "skin-tight");

        for (int i = 0; i < b.Normals.Count; i++)
            delta.Normals[i].Should().Be(b.Normals[i] - morph.Normals[i]);
    }

    [Fact]
    public void AMorphCornerWithANormalIndexOutsideItsList_IsRefused()
    {
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        var f = morph.Groups[1].Faces[2];
        morph.Groups[1].Faces[2] = f with { B = f.B with { Normal = 0 } };

        Building(Options(b, morph)).Should().Throw<MorphBuildException>()
            .WithMessage("The normal index 0 of triangle * of group 2 ('other') of the morph skin-tight mesh is not an index of one of its 80 normals.");
    }

    [Fact]
    public void AMorphWithFewerGroups_GivesTheSameMaps()
    {
        // MorphMaker reads the faces of all groups as one list (OBJ.cs lines 440-443) and the groups of the base only;
        // a morph that a 3D program exported as one object (the morph of issue #410) gives the same maps.
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        var joined = DeformerTestMesh.Copy(morph);
        joined.Groups[0].Faces.AddRange(joined.Groups[1].Faces);
        joined.Groups.RemoveAt(1);

        var expected = Building2(Options(b, morph));
        var result = Building2(Options(b, joined));

        result.Shape.Data.ToArray().Should().Equal(expected.Shape.Data.ToArray());
        result.Normals.Data.ToArray().Should().Equal(expected.Normals.Data.ToArray());
    }

    [Fact]
    public void AMorphWithFewerGroupsAndFaces_IsRefusedWithBothCounts()
    {
        // Issue #405: a morph exported with one group of the base (one LOD) gives a MorphBuildException that gives the
        // counts, and the group counts, and no exception of another type.
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        morph.Groups.RemoveAt(1);

        Building(Options(b, morph)).Should().Throw<MorphBuildException>()
            .WithMessage("The base and morph skin-tight meshes have another number of faces: 126 and 70. The base mesh has 2 groups and the morph mesh 1: the morph mesh must hold every group of the base mesh.");
        Building(Options(b, DeformerTestMesh.Morph(b), b, morph)).Should().Throw<MorphBuildException>()
            .WithMessage("The base and morph robe meshes have another number of faces: 126 and 70. The base mesh has 2 groups*");
    }

    [Fact]
    public void AMorphWithFewerGroupsAndVertices_IsRefusedWithBothCounts()
    {
        var b = Base();
        var morph = DeformerTestMesh.Morph(b);
        morph.Groups.RemoveAt(1);
        morph.Positions.RemoveRange(40, 40);

        Building(Options(b, morph)).Should().Throw<MorphBuildException>()
            .WithMessage("The base and morph skin-tight meshes have another number of vertices: 80 and 40. The base mesh has 2 groups and the morph mesh 1: the morph mesh must hold every group of the base mesh.");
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
        Building(new DeformerMapBuildOptions { ShapeKey = DeformerTestMesh.ShapeKey, NormalsKey = DeformerTestMesh.NormalsKey, SkinBase = null!, SkinMorph = b }).Should().Throw<ArgumentNullException>();
        Building(new DeformerMapBuildOptions { ShapeKey = DeformerTestMesh.ShapeKey, NormalsKey = DeformerTestMesh.NormalsKey, SkinBase = b, SkinMorph = null! }).Should().Throw<ArgumentNullException>();
        // BuildAsync checks the options before it starts the task.
        Action start = () => _ = DeformerMapBuilder.BuildAsync(null!);
        start.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ValuesThatMorphMakerDoesNotOffer_AreArgumentErrors()
    {
        var b = Base();
        var m = DeformerTestMesh.Morph(b);
        Building(new DeformerMapBuildOptions { ShapeKey = DeformerTestMesh.ShapeKey, NormalsKey = DeformerTestMesh.ShapeKey, SkinBase = b, SkinMorph = m }).Should()
            .Throw<ArgumentException>().WithParameterName("options")
            .WithMessage("The shape map and the normals map have the same key*Give ShapeKey and NormalsKey different instances.*");
        Building(new DeformerMapBuildOptions { ShapeKey = DeformerTestMesh.ShapeKey, NormalsKey = DeformerTestMesh.NormalsKey, SkinBase = b, SkinMorph = m, Species = Species.Fox }).Should()
            .Throw<ArgumentOutOfRangeException>().WithMessage("The species 5 is not Human, Dog, Cat, SmallDog or Horse*");
        Building(new DeformerMapBuildOptions { ShapeKey = DeformerTestMesh.ShapeKey, NormalsKey = DeformerTestMesh.NormalsKey, SkinBase = b, SkinMorph = m, Species = Species.Invalid }).Should()
            .Throw<ArgumentOutOfRangeException>();
        Building(new DeformerMapBuildOptions { ShapeKey = DeformerTestMesh.ShapeKey, NormalsKey = DeformerTestMesh.NormalsKey, SkinBase = b, SkinMorph = m, AgeGender = (AgeGenderFlags)0x100 }).Should()
            .Throw<ArgumentOutOfRangeException>().WithMessage("The ages and genders 0x00000100 hold a flag*");
        Building(new DeformerMapBuildOptions { ShapeKey = DeformerTestMesh.ShapeKey, NormalsKey = DeformerTestMesh.NormalsKey, SkinBase = b, SkinMorph = m, Physique = (Physiques)10 }).Should()
            .Throw<ArgumentOutOfRangeException>().WithMessage("The physique 10 is not 0 to 9 or 100*");
        Building(new DeformerMapBuildOptions { ShapeKey = DeformerTestMesh.ShapeKey, NormalsKey = DeformerTestMesh.NormalsKey, SkinBase = b, SkinMorph = m, Size = (DeformerMapSize)2 }).Should()
            .Throw<ArgumentOutOfRangeException>().WithMessage("The size 2 is not Draft or Final*");
        // The message holds the value one time, in the invariant culture: .NET adds no "Actual value" line, which it
        // formats in the current culture.
        Building(new DeformerMapBuildOptions { ShapeKey = DeformerTestMesh.ShapeKey, NormalsKey = DeformerTestMesh.NormalsKey, SkinBase = b, SkinMorph = m, Size = (DeformerMapSize)(-5) }).Should()
            .Throw<ArgumentOutOfRangeException>().Which.ActualValue.Should().BeNull();
    }

    [Theory]
    [InlineData(Physiques.Ignore)]
    [InlineData(Physiques.Average)]
    [InlineData(Physiques.Heavy)]
    public void ThePhysiquesOfMorphMaker_AreTaken(Physiques physique)
    {
        var b = Base();
        var result = DeformerMapBuilder.Build(
            new DeformerMapBuildOptions { ShapeKey = DeformerTestMesh.ShapeKey, NormalsKey = DeformerTestMesh.NormalsKey, SkinBase = b, SkinMorph = DeformerTestMesh.Morph(b), Physique = physique, Size = DeformerMapSize.Draft },
            null, DeformerMapSamplerMode.Fast, CancellationToken.None);

        result.Shape.Physique.Should().Be(physique);
        result.Normals.Physique.Should().Be(physique);
    }

    [Theory]
    // minVal -1.05f, deltaVal 2.1f (the largest value 1, DMAP.cs lines 179-182). MorphMaker's rule:
    // (v + minVal) * 255 / deltaVal in double, truncated to an int, low byte:
    [InlineData(0.5f, 190)]   // (0.5 - 1.05) * 255 / 2.1 = -66.79 -> -66 -> 256 - 66
    [InlineData(-1f, 8)]      // -2.05 * 255 / 2.1 = -248.93 -> -248 -> 8
    [InlineData(1f, 250)]     // -0.05 * 255 / 2.1 = -6.07 -> -6 -> 250
    [InlineData(0f, 0x80)]    // |v| <= 0.0001: no delta (lines 233-235)
    [InlineData(0.0001f, 0x80)]
    [InlineData(-0.0001f, 0x80)]
    [InlineData(0.0002f, 129)] // (0.0002 - 1.05) * 255 / 2.1 = -127.47 -> -127 -> 129
    public void Quantize_MorphMakerRule_GivesTheByteOfMorphMakerOnNetFramework(float v, int expected)
    {
        float minVal = -(1f + 0.05f);
        float deltaVal = Math.Abs(minVal) * 2.0f;

        DeformerMapEncoder.Quantize(v, minVal, deltaVal, DeformerMapRules.MorphMaker).Should().Be((byte)expected);
    }

    [Theory]
    // minVal -1.05f, deltaVal 2.1f. The byte nearest to the delta: round((v - minVal) * 255 / deltaVal).
    [InlineData(0.5f, 188)]   // 1.55 * 255 / 2.1 = 188.21
    [InlineData(-1f, 6)]      // 0.05 * 255 / 2.1 = 6.07
    [InlineData(1f, 249)]     // 2.05 * 255 / 2.1 = 248.93
    [InlineData(-1.05f, 0)]
    [InlineData(1.05f, 255)]
    [InlineData(0f, 0x80)]    // no delta, as in the game maps
    [InlineData(0.0001f, 0x80)]
    [InlineData(-0.0001f, 0x80)]
    [InlineData(-0.0002f, 127)] // 1.0498 * 255 / 2.1 = 127.48
    [InlineData(0.0002f, 128)]  // 127.52
    public void Quantize_PlannedDifference_GivesTheNearestByte(float v, int expected)
    {
        float minVal = -(1f + 0.05f);
        float deltaVal = Math.Abs(minVal) * 2.0f;

        DeformerMapEncoder.Quantize(v, minVal, deltaVal).Should().Be((byte)expected);
    }

    [Fact]
    public void Quantize_PlannedDifference_EachDeltaReadsBackWithinHalfAStep()
    {
        // The reading of MorphMaker and of the game data: minVal + byte * deltaVal / 255 (DMAP.cs lines 886-890).
        // MorphMaker's rule is 1 to 2 steps above the delta.
        foreach (float largest in new[] { 0.01f, 0.09f, 0.5f, 1.9f })
        {
            float minVal = -(largest + 0.05f);
            float deltaVal = Math.Abs(minVal) * 2.0f;
            double step = deltaVal / 255d;
            for (int i = -1000; i <= 1000; i++)
            {
                float v = largest * i / 1000f;
                if (Math.Abs(v) <= 0.0001f)
                    continue;
                double read = minVal + (DeformerMapEncoder.Quantize(v, minVal, deltaVal) * (double)deltaVal / 255d);
                Math.Abs(read - v).Should().BeLessThanOrEqualTo(step / 2 * (1 + 1e-6), $"v {v}, range {minVal} + {deltaVal}");
                double legacy = minVal + (DeformerMapEncoder.Quantize(v, minVal, deltaVal, DeformerMapRules.MorphMaker) * (double)deltaVal / 255d);
                ((legacy - v) / step).Should().BeInRange(0.99, 2.01, $"v {v}: MorphMaker's byte");
            }
        }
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
        // The first line is row 2 of the texture space: pixel (1, 2) no delta, pixel (2, 2) Y = -1 -> 6 (the nearest
        // byte, see Quantize).
        map.ScanLines[0].UncompressedPixels.Should().Equal(0x80, 0x80, 0x80, 0x80, 6, 0x80);
        map.ScanLines[1].UncompressedPixels.Should().Equal(188, 0x80, 0x80, 0x80, 0x80, 0x80);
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
        // zero -> Dropped. Row 3 lies outside the rows with data.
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
    public void Encode_PlannedDifference_ARobeRowThatDiffersOnlyOutsideTheStoredColumns_IsACopy()
    {
        // MorphMaker compares the whole row (DMAP.cs lines 212-227). In the builder the columns outside MinCol to
        // MaxCol hold deltas within 0.00005 of 0, which can still differ by 0.00005 or more.
        var skin = Deltas(3, 1);
        var robe = Deltas(3, 1);
        skin[0][0] = new Vector3(0.1f, 0, 0);
        robe[0][0] = new Vector3(0.1f, 0, 0);
        skin[0][2] = new Vector3(0.00004f, 0, 0); // column 2 is outside MinCol 0 to MaxCol 1
        robe[0][2] = new Vector3(-0.00004f, 0, 0);

        var map = DeformerMapEncoder.Encode(Key, Species.Human, 0, 0, RobeChannel.Present, ShapeOrNormals.Shape, 0, 1, 0, 0, skin, robe);

        map.ScanLines[0].RobeChannel.Should().Be(RobeChannel.IsCopy);
        map.ScanLines[0].UncompressedPixels.Should().HaveCount(6);
    }

    private static DeformerMapBuildResult Building2(DeformerMapBuildOptions options) =>
        DeformerMapBuilder.Build(options, null, DeformerMapSamplerMode.Fast, CancellationToken.None);

    // A copy of the mesh with its normals in reverse order and each corner pointing at the same normal as before.
    private static ObjMesh WithReversedNormals(ObjMesh mesh)
    {
        var copy = DeformerTestMesh.Copy(mesh);
        copy.Normals.Reverse();
        int n = copy.Normals.Count;
        foreach (var g in copy.Groups)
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

        return copy;
    }

    private static Vector3[][] Deltas(int width, int height) =>
        [.. Enumerable.Range(0, height).Select(_ => new Vector3[width])];

    private sealed class Progress(Action<MorphBuildProgress> report) : IProgress<MorphBuildProgress>
    {
        public void Report(MorphBuildProgress value) => report(value);
    }
}
