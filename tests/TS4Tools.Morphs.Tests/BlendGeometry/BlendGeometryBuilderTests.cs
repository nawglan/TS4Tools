// Source: legacy_references/TS4MorphMaker/src/MakeBGEO.cs lines 130-338 with BGEO.cs lines 126-196 and 286-402,
// GEOM.cs lines 372-398, 2068-2071 and 3661-3666, Geometry.cs lines 118-152 and 507-511, and FNV.cs lines 77-88.
// Every expected value is worked out by hand from those lines; the comment of a test shows the steps.

using AwesomeAssertions;
using TS4Tools.Morphs.BlendGeometry;
using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Morphs.Tests.BlendGeometry;

public class BlendGeometryBuilderTests
{
    private static readonly BlendGeometryBuildOptions Plain = new("test_morph");

    /// <summary>A vertex of a test group: ID, position, normal (default straight up the Z axis).</summary>
    private static MorphMeshVertex V(uint? id, float x, float y, float z, float nx = 0f, float ny = 0f, float nz = 1f) =>
        new() { VertexId = id, Position = new Vector3(x, y, z), Normal = new Vector3(nx, ny, nz) };

    private static MorphMeshGroup G(string name, params MorphMeshVertex[] vertices)
    {
        var g = new MorphMeshGroup(name);
        g.Vertices.AddRange(vertices);
        return g;
    }

    private static MorphMesh M(params MorphMeshGroup[] groups)
    {
        var m = new MorphMesh { HasVertexIds = groups.Length > 0 && groups.All(g => g.Vertices.All(v => v.VertexId is not null)) };
        m.Groups.AddRange(groups);
        return m;
    }

    private static Task<BlendGeometryResource> Build(MorphMesh b, MorphMesh m, BlendGeometryBuildOptions? o = null) =>
        BlendGeometryBuilder.BuildAsync(b, m, o ?? Plain);

    private static async Task Refused(MorphMesh b, MorphMesh m, BlendGeometryBuildOptions? o = null, string? containing = null)
    {
        var ex = await Assert.ThrowsAsync<MorphBuildException>(() => Build(b, m, o));
        if (containing is not null)
            ex.Message.Should().Contain(containing);
    }

    // The vector of a delta of 0.125 is 1000 = 0x3E8, with the sign bit flipped 0x83E8; -0.125 is -1000 = 0xFC18,
    // flipped 0x7C18 (BGEO.cs lines 394-402).
    private static readonly BlendVector Plus = new(0x83E8, 0x8000, 0x8000);

    [Fact]
    public async Task Build_OneChangedVertex_GivesTheLodTheEntryAndTheVectors()
    {
        // IDs 10, 11, 12: startVert 10, 3 entries. Vertex 11 moves 0.125 on X and its normal 0.125 on Y: a position
        // vector (index 0) then a normal vector (index 1), 2 vectors. Its entry: offset 0 - 0 = 0, flags 3 -> 0x0003.
        // The others have no flag (0). Lods 1 to 3 are (0, 0, 0).
        var b = M(G("lod0", V(10, 0, 0, 0), V(11, 1, 0, 0), V(12, 2, 0, 0)));
        var m = M(G("lod0", V(10, 0, 0, 0), V(11, 1.125f, 0, 0, 0, 0.125f, 1), V(12, 2, 0, 0)));

        var r = await Build(b, m);

        r.Lods.Should().Equal(new BlendGeometryLod(10, 3, 2), new BlendGeometryLod(0, 0, 0), new BlendGeometryLod(0, 0, 0), new BlendGeometryLod(0, 0, 0));
        r.BlendMap.Select(e => e.Value).Should().Equal(0, 3, 0);
        r.Vectors.Should().Equal(Plus, new BlendVector(0x8000, 0x83E8, 0x8000));
        r.Version.Should().Be(0x600);
        r.ContextData.Version.Should().Be(3);
        r.ContextData.PublicKeys.Should().Equal(r.Key);
    }

    [Fact]
    public async Task Build_IgnoreNormals_DropsTheNormalDelta()
    {
        // Same input with IgnoreNormals: the entry has the position flag only (1), one vector.
        var b = M(G("lod0", V(0, 0, 0, 0)));
        var m = M(G("lod0", V(0, 0.125f, 0, 0, 0, 0.125f, 1)));

        var r = await Build(b, m, Plain with { IgnoreNormals = true });

        r.BlendMap.Select(e => e.Value).Should().Equal(1);
        r.Vectors.Should().Equal(Plus);
        r.Lods[0].Should().Be(new BlendGeometryLod(0, 1, 1));
    }

    [Fact]
    public async Task Build_NormalOnlyChange_HasTheNormalFlagAlone()
    {
        // Flag 2 (BGEO.cs FlagNorDelta), one vector at index 0.
        var b = M(G("lod0", V(0, 0, 0, 0)));
        var m = M(G("lod0", V(0, 0, 0, 0, 0.125f, 0, 1)));

        var r = await Build(b, m);

        r.BlendMap.Select(e => e.Value).Should().Equal(2);
        r.Vectors.Should().Equal(Plus);
        r.ResolveVectorIndexes().Should().Equal(0);
    }

    [Theory]
    // AlmostEquals (Geometry.cs lines 507-511): |d| < 0.00005 is no change on that axis; a vertex has a delta when
    // any axis is 0.00005 or more away. 1.00004f - 1f = 3.8e-5 (no change); 1.00006f - 1f = 6.0e-5 (change).
    [InlineData(1.00004f, false)]
    [InlineData(1.00006f, true)]
    [InlineData(0.99996f, false)]
    [InlineData(0.99994f, true)]
    public async Task Build_ToleranceOfTheDifference(float morphX, bool changed)
    {
        var r = await Build(M(G("g", V(0, 1f, 0, 0))), M(G("g", V(0, morphX, 0, 0))));

        r.BlendMap[0].HasPositionDelta.Should().Be(changed);
        r.Vectors.Count.Should().Be(changed ? 1 : 0);
    }

    [Fact]
    public async Task Build_VectorIsRelativeToTheVectorBefore_InIdOrder()
    {
        // The vertices come in the order of the IDs 2, 0, 1, so the vectors are in that order: id 2 has vector 0,
        // id 0 vector 1, id 1 vector 2. The blend map is in ID order: id 0 (vector 1): 1 - 0 = +1 -> (1 << 2) | 1 = 5;
        // id 1 (vector 2): 2 - 1 = +1 -> 5; id 2 (vector 0): 0 - 2 = -2 -> (-8) + 1 = -7 = 0xFFF9.
        var b = M(G("g", V(2, 2, 0, 0), V(0, 0, 0, 0), V(1, 1, 0, 0)));
        var m = M(G("g", V(2, 2.125f, 0, 0), V(0, 0.125f, 0, 0), V(1, 1.125f, 0, 0)));

        var r = await Build(b, m);

        r.BlendMap.Select(e => e.Value).Should().Equal(5, 5, 0xFFF9);
        r.ResolveVectorIndexes().Take(3).Should().Equal(1, 2, 0);
    }

    [Fact]
    public async Task Build_SecondLod_StepsOverTheVectorsOfTheFirst()
    {
        // LOD 0: ids 0 and 1, both move: vectors 0 and 1, 2 vectors; entries 1 and 5 (+1). lastIndex is 1.
        // LOD 1: ids 5 and 6, id 5 moves: its vector index is 2. At the start of the LOD, lastIndex += 2 -> 3, so the
        // offset is 2 - 3 = -1 -> (-4) + 1 = -3 = 0xFFFD (BGEO.cs lines 126-140 add the 2 vectors again). Id 6: 0.
        var b = M(G("lod0", V(0, 0, 0, 0), V(1, 1, 0, 0)), G("lod1", V(5, 0, 5, 0), V(6, 1, 5, 0)));
        var m = M(G("lod0", V(0, 0.125f, 0, 0), V(1, 1.125f, 0, 0)), G("lod1", V(5, 0.125f, 5, 0), V(6, 1, 5, 0)));

        var r = await Build(b, m);

        r.Lods.Should().Equal(new BlendGeometryLod(0, 2, 2), new BlendGeometryLod(5, 2, 1), new BlendGeometryLod(0, 0, 0), new BlendGeometryLod(0, 0, 0));
        r.BlendMap.Select(e => e.Value).Should().Equal(1, 5, 0xFFFD, 0);
        r.ResolveVectorIndexes().Should().Equal(0, 1, 2, -1);
    }

    [Fact]
    public async Task Build_IdsWithAGap_GiveAnEntryWithNoFlag()
    {
        // Ids 3 and 6: 4 entries (3, 4, 5, 6); only the two vertices of the base mesh can have a flag.
        var b = M(G("g", V(3, 0, 0, 0), V(6, 1, 0, 0)));
        var m = M(G("g", V(3, 0.125f, 0, 0), V(6, 1.125f, 0, 0)));

        var r = await Build(b, m);

        r.Lods[0].Should().Be(new BlendGeometryLod(3, 4, 2));
        r.BlendMap.Select(e => e.Value).Should().Equal(1, 0, 0, 5);
    }

    [Fact]
    public async Task Build_MorphVerticesInAnotherOrder_AreMatchedByVertexId()
    {
        // MakeBGEO.cs lines 238-241: vertex j of the base is paired with the morph vertex that has its ID when the IDs
        // at j differ. Base ids 5, 6, 7 at X 0, 1, 2; the morph has them in the order 7, 5, 6 at X 2.125, 0, 1.125.
        // Id 5 has no change (found at index 1), ids 6 and 7 move 0.125. Vectors in vertex order: id 6, id 7.
        var b = M(G("g", V(5, 0, 0, 0), V(6, 1, 0, 0), V(7, 2, 0, 0)));
        var m = M(G("g", V(7, 2.125f, 0, 0), V(5, 0, 0, 0), V(6, 1.125f, 0, 0)));

        var r = await Build(b, m);

        r.Lods[0].Should().Be(new BlendGeometryLod(5, 3, 2));
        r.BlendMap.Select(e => e.Value).Should().Equal(0, 1, 5);
        r.Vectors.Should().Equal(Plus, Plus);
    }

    [Fact]
    public async Task Build_AnIdThatTheMorphMeshLacks_LeavesTheVertexOut()
    {
        // vertexIDsearch gives -1 (GEOM.cs line 2070) and MakeBGEO.cs line 242 skips the vertex: no flag, no vector.
        var b = M(G("g", V(5, 0, 0, 0), V(6, 1, 0, 0)));
        var m = M(G("g", V(5, 0, 0, 0), V(9, 1.125f, 0, 0)));

        var r = await Build(b, m);

        r.BlendMap.Select(e => e.Value).Should().Equal(0, 0);
        r.Vectors.Should().BeEmpty();
    }

    [Fact]
    public async Task Build_MorphMeshWithNoIds_PairsByIndex()
    {
        // hasVertexIDs of the morph GEOM is false: ind stays j (MakeBGEO.cs lines 238-241).
        var b = M(G("g", V(5, 0, 0, 0), V(6, 1, 0, 0)));
        var m = M(G("g", V(null, 0, 0, 0), V(null, 1.125f, 0, 0)));

        var r = await Build(b, m);

        r.BlendMap.Select(e => e.Value).Should().Equal(0, 1);
    }

    [Fact]
    public async Task Build_Mirror_TakesTheLeftFromTheRight()
    {
        // MirrorRightToLeft: A (id 0, X -1) is mirrored by B (id 1, X +1). The morph moves B to X 1.5 with its normal
        // to (0.25, 0, 1). A takes the mirror of B': position (-1.5, 0, 0) and normal (-0.25, 0, 1). Deltas:
        // A (-0.5, 0, 0) and (-0.25, 0, 0); B (0.5, 0, 0) and (0.25, 0, 0). 0.5 * 8000 = 4000 = 0x0FA0 -> 0x8FA0;
        // -4000 = 0xF060 -> 0x7060; 0.25 * 8000 = 2000 = 0x07D0 -> 0x87D0; -2000 = 0xF830 -> 0x7830.
        // C (id 2, X 0) is not below 0, so it is not mirrored: no change. Vectors in vertex order A pos, A norm, B pos, B norm.
        var b = M(G("g", V(0, -1, 0, 0), V(1, 1, 0, 0), V(2, 0, 5, 0)));
        var m = M(G("g", V(0, -1, 0, 0), V(1, 1.5f, 0, 0, 0.25f, 0, 1), V(2, 0, 5, 0)));

        var r = await Build(b, m, Plain with { MirrorRightToLeft = true });

        r.Vectors.Should().Equal(
            new BlendVector(0x7060, 0x8000, 0x8000), new BlendVector(0x7830, 0x8000, 0x8000),
            new BlendVector(0x8FA0, 0x8000, 0x8000), new BlendVector(0x87D0, 0x8000, 0x8000));
        r.BlendMap.Select(e => e.Value).Should().Equal(3, 0x0B, 0);
        // B: first vector at index 2, the vector before is 0: offset +2 -> (2 << 2) | 3 = 0x0B.
        r.Lods[0].Should().Be(new BlendGeometryLod(0, 3, 4));

        // Without the option A does not change.
        var plain = await Build(b, m);
        plain.BlendMap.Select(e => e.Value).Should().Equal(0, 3, 0);
    }

    [Fact]
    public async Task Build_Mirror_TheLastMatchWins()
    {
        // MakeBGEO.cs lines 260-274 have no break. A (X -1, Z 0) matches B1 (X 1, Z 0) and B2 (X 1, Z 0.00003, within
        // 0.00005). B2 is the later one: A takes the mirror of B2'. B1' moves by 0.125, B2' by 0.25 (by 2000 -> 0x87D0).
        var b = M(G("g", V(0, -1, 0, 0), V(1, 1, 0, 0), V(2, 1, 0, 0.00003f)));
        var m = M(G("g", V(0, -1, 0, 0), V(1, 1.125f, 0, 0), V(2, 1.25f, 0, 0.00003f)));

        var r = await Build(b, m, Plain with { MirrorRightToLeft = true, IgnoreNormals = true });

        // A: morph (-1.25, 0, 0.00003) - (-1, 0, 0) = (-0.25, 0, 0.00003): z is below the tolerance but is part of
        // the vector: 0.00003 * 8000 = 0.24 -> 0. -2000 = 0xF830 -> 0x7830.
        r.Vectors[0].Should().Be(new BlendVector(0x7830, 0x8000, 0x8000));
    }

    [Fact]
    public async Task Build_Mirror_AMirrorVertexWithNoPartnerInTheMorphMesh_IsRefused()
    {
        // The match B (id 1) has no vertex with its ID in the morph mesh at the same index, and none by search:
        // MorphMaker reads getPosition(-1) (MakeBGEO.cs lines 262-270).
        var b = M(G("g", V(0, -1, 0, 0), V(1, 1, 0, 0)));
        var m = M(G("g", V(0, -1, 0, 0), V(9, 1.5f, 0, 0)));

        await Refused(b, m, Plain with { MirrorRightToLeft = true }, "the mirror of the vertex 1");
    }

    [Fact]
    public async Task Build_Mirror_MorphMeshWithNoIds_IsRefusedOnlyWhenAMirrorVertexExists()
    {
        var b = M(G("g", V(0, -1, 0, 0), V(1, 1, 0, 0)));
        var m = M(G("g", V(null, -1, 0, 0), V(null, 1.5f, 0, 0)));
        await Refused(b, m, Plain with { MirrorRightToLeft = true }, "needs vertex IDs in the morph mesh");

        // No vertex at the mirror position: no match, no read of the IDs, as in MorphMaker.
        var b2 = M(G("g", V(0, -1, 0, 0), V(1, 2, 0, 0)));
        var m2 = M(G("g", V(null, -1, 0, 0), V(null, 2.5f, 0, 0)));
        var r = await Build(b2, m2, Plain with { MirrorRightToLeft = true });
        r.BlendMap.Select(e => e.Value).Should().Equal(0, 1);
    }

    [Fact]
    public void MirrorIndex_FindsTheSameVerticesAsAScanOfAllVertices()
    {
        // The window search must give the vertices that Vector3.== of MorphMaker accepts, for every point.
        var rng = new Random(20261231);
        var g = new MorphMeshGroup("g");
        float[] special = [float.NaN, float.PositiveInfinity, float.NegativeInfinity, 0f, -0f];
        for (int i = 0; i < 400; i++)
        {
            float Coord() => rng.Next(5) == 0 ? special[rng.Next(special.Length)] : (rng.Next(40) * 0.00002f) - 0.0004f + (rng.Next(3) * 0.5f);
            g.Vertices.Add(V((uint)i, Coord(), Coord(), Coord()));
        }

        var index = new BlendGeometryBuilder.MirrorIndex(g);
        var found = new List<int>();
        for (int q = 0; q < 400; q++)
        {
            var point = g.Vertices[rng.Next(g.Vertices.Count)].Position + new Vector3(rng.Next(7) * 0.00002f, 0, rng.Next(3) * 0.00002f);
            index.Find(point, found);
            var expected = Enumerable.Range(0, g.Vertices.Count).Where(m =>
            {
                var p = g.Vertices[m].Position;
                return MathF.Abs(point.X - p.X) < 0.00005f && MathF.Abs(point.Y - p.Y) < 0.00005f && MathF.Abs(point.Z - p.Z) < 0.00005f;
            });
            found.Order().Should().Equal(expected);
        }
    }

    [Fact]
    public async Task Build_Key_IsTheFnv64OfTheLowerCaseNameWithTheHighBit()
    {
        // FNV.cs lines 77-88: FNV-1 (multiply, then xor) of the ASCII bytes of the lower-case name.
        ulong hash = 0xCBF29CE484222325UL;
        foreach (byte c in "my_morph"u8)
        {
            hash *= 0x00000100000001B3UL;
            hash ^= c;
        }

        var b = M(G("g", V(0, 0, 0, 0)));
        var r = await Build(b, b, new BlendGeometryBuildOptions("My_Morph"));

        r.Key.ResourceType.Should().Be(0x067CAA11u);
        r.Key.ResourceGroup.Should().Be(0u);
        r.Key.Instance.Should().Be(hash | 0x8000000000000000UL);
        (await Build(b, b, new BlendGeometryBuildOptions("MY_MORPH"))).Key.Should().Be(r.Key);
    }

    [Fact]
    public async Task Build_WithAKey_TakesTheKeyAsItIs_AndStoresItAsThePublicKey()
    {
        var b = M(G("g", V(0, 0, 0, 0), V(1, 1, 0, 0)));
        var m = M(G("g", V(0, 0, 0.1f, 0), V(1, 1, 0, 0)));
        var key = new ResourceKey(0x067CAA11, 0x00001234, 0x0000000000000042UL);

        var withKey = await Build(b, m, new BlendGeometryBuildOptions(key) { IgnoreNormals = true });
        var named = await Build(b, m, new BlendGeometryBuildOptions("test_morph") { IgnoreNormals = true });

        withKey.Key.Should().Be(key);
        withKey.ContextData.PublicKeys.Should().Equal(key);
        var back = new BlendGeometryResource(key, withKey.Data.ToArray());
        back.ContextData.PublicKeys.Should().Equal(key);
        back.Vectors.Should().Equal(named.Vectors);
        back.BlendMap.Should().Equal(named.BlendMap);
        back.Lods.Should().Equal(named.Lods);
    }

    [Fact]
    public void Build_WithAKeyOfAnotherType_IsRefusedBeforeTheTaskStarts()
    {
        var b = M(G("g", V(0, 0, 0, 0)));
        var act = () => { _ = BlendGeometryBuilder.BuildAsync(b, b, new BlendGeometryBuildOptions(new ResourceKey(0x0355E0A6, 0, 1))); };
        act.Should().Throw<ArgumentException>()
            .WithMessage("The key has the type 0x0355E0A6, and a blend geometry has the type 0x067CAA11.*");
    }

    [Fact]
    public async Task Build_Data_ParsesBackToTheSameContentAndBytes()
    {
        var b = M(G("lod0", V(0, 0, 0, 0), V(1, 1, 0, 0)), G("lod1", V(5, 0, 5, 0), V(6, 1, 5, 0)));
        var m = M(G("lod0", V(0, 0.125f, 0, 0), V(1, 1.125f, 0, 0, 0.25f, 0, 1)), G("lod1", V(5, 0.125f, 5, 0), V(6, 1, 5, 0)));
        var r = await Build(b, m);

        var data = r.Data.ToArray();
        var parsed = new BlendGeometryResource(r.Key, data);

        parsed.Lods.Should().Equal(r.Lods);
        parsed.BlendMap.Should().Equal(r.BlendMap);
        parsed.Vectors.Should().Equal(r.Vectors);
        parsed.Version.Should().Be(0x600);
        parsed.ContextData.Version.Should().Be(3);
        parsed.ContextData.PublicKeys.Should().Equal(r.Key);
        parsed.Data.ToArray().Should().Equal(data);
        // MakeBGEO.cs line 328: 20 + 12 * 4 LODs + 2 * 4 entries + 6 * 4 vectors = 100, at offset 44.
        parsed.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 100));
        data.Length.Should().Be(44 + 100);
    }

    [Fact]
    public async Task Build_LargestOffset_IsStoredAndOneMoreIsRefused()
    {
        // The vertices come in the reverse order of their IDs, so the vector of id 0 is the last one: with n vertices
        // its offset is n - 1 from 0. 8191 (n = 8192) fits 14 bits; 8192 (n = 8193) does not (BGEO.cs line 334).
        (MorphMesh, MorphMesh) Reversed(int n)
        {
            var b = G("g");
            var m = G("g");
            for (int k = n - 1; k >= 0; k--)
            {
                b.Vertices.Add(V((uint)k, k, 0, 0));
                m.Vertices.Add(V((uint)k, k + 0.125f, 0, 0));
            }

            return (M(b), M(m));
        }

        var (b1, m1) = Reversed(8192);
        var ok = await Build(b1, m1);
        ok.BlendMap[0].IndexOffset.Should().Be(8191);
        ok.BlendMap[0].Value.Should().Be(0x7FFD);
        ok.ResolveVectorIndexes()[0].Should().Be(8191);

        var (b2, m2) = Reversed(8193);
        await Refused(b2, m2, null, "8192 away");
    }

    [Fact]
    public async Task Build_ADeltaThatDoesNotFit_IsRefused()
    {
        // 4.096 * 8000 = 32768, which MorphMaker wraps to 0x0000 in silence.
        await Refused(M(G("g", V(0, 0, 0, 0))), M(G("g", V(0, 4.096f, 0, 0))), null, "-4.096 to 4.0959");
        await Refused(M(G("g", V(0, 0, 0, 0))), M(G("g", V(0, float.NaN, 0, 0))), null, "position delta");
    }

    [Fact]
    public async Task Build_ANormalDeltaThatDoesNotFit_IsRefusedUnlessNormalsAreIgnored()
    {
        var b = M(G("g", V(0, 0, 0, 0)));
        var m = M(G("g", V(0, 0, 0, 0, 5f, 0, 1)));

        await Refused(b, m, null, "normal delta");
        (await Build(b, m, Plain with { IgnoreNormals = true })).Vectors.Should().BeEmpty();
    }

    [Fact]
    public async Task Build_Quantization_RoundsAHalfToEven()
    {
        // 1/128 * 8000 = 62.5 -> 62 (0x803E); 3/128 * 8000 = 187.5 -> 188 (0x80BC); -1/128 -> -62.
        var b = M(G("g", V(0, 0, 0, 0), V(1, 0, 0, 0), V(2, 0, 0, 0)));
        var m = M(G("g", V(0, 0.0078125f, 0, 0), V(1, 0.0234375f, 0, 0), V(2, -0.0078125f, 0, 0)));

        var r = await Build(b, m);

        r.Vectors.Select(v => v.X).Should().Equal(0x803E, 0x80BC, 0x7FC2);
    }

    // Planned difference from legacy (MorphNames gives the two reasons): the hash does not keep a char above U+007F, so
    // two such names give one instance, and a control char does not show in a name. The check runs before the task
    // starts, as for a null argument.
    [Theory]
    [InlineData("", "empty or only white space")]
    [InlineData(" \t ", "empty or only white space")]
    [InlineData("caf\u00e9", "the char U+00E9 at char index 3. The hash does not keep a char above U+007F (it reads it as '?', and U+212A as 'k')")]
    [InlineData("a\u0080", "the char U+0080 at char index 1. The hash does not keep a char above U+007F (it reads it as '?', and U+212A as 'k')")]
    [InlineData("\u212Aelvin", "the char U+212A at char index 0. The hash does not keep a char above U+007F (it reads it as '?', and U+212A as 'k')")]
    [InlineData("a\tb", "the control char U+0009 at char index 1, which does not show in a name")]
    [InlineData("a\u007fb", "the control char U+007F at char index 1, which does not show in a name")]
    public void Build_RefusesANameThatGivesNoUniqueInstance(string name, string containing)
    {
        var one = M(G("g", V(0, 0, 0, 0)));

        var act = () => { _ = BlendGeometryBuilder.BuildAsync(one, one, new BlendGeometryBuildOptions(name)); };

        act.Should().Throw<ArgumentException>().WithParameterName("options")
            .Which.Message.Should().Contain("The name of a blend geometry").And.Contain(containing);
    }

    [Fact]
    public async Task Build_TakesEachPrintableAsciiCharInAName()
    {
        var one = M(G("g", V(0, 0, 0, 0)));
        string name = new([.. Enumerable.Range(0x20, 0x7F - 0x20).Select(c => (char)c)]);

        var resource = await Build(one, one, new BlendGeometryBuildOptions(name));

        // The key that the code of MorphMaker gives for the lower-case name: FNV-64 with the high bit.
        ulong hash = 0xCBF29CE484222325;
        foreach (char c in name.ToLowerInvariant())
            hash = (hash * 0x100000001B3) ^ c;
        resource.Key.Instance.Should().Be(hash | 0x8000000000000000);
    }

    [Fact]
    public async Task Build_Refusals()
    {
        var one = M(G("g", V(0, 0, 0, 0)));
        await Refused(one, M(), null, "1 group and the morph mesh has 0 groups");
        await Refused(M(), M(), null, "no group");
        await Refused(M(G("a", V(0, 0, 0, 0)), G("b", V(0, 0, 0, 0))), one, null, "2 groups and the morph mesh has 1 group");
        var five = M(Enumerable.Range(0, 5).Select(i => G("g" + i, V(0, 0, 0, 0))).ToArray());
        await Refused(five, five, null, "5 groups, and a blend geometry holds 4 LODs");
        await Refused(one, M(G("g", V(0, 0, 0, 0), V(1, 1, 0, 0))), null, "1 vertex and group 1 ('g') of the morph mesh has 2 vertices");
        await Refused(M(G("g")), M(G("g")), null, "has no vertex");
        await Refused(M(G("g", V(null, 0, 0, 0))), one, null, "no vertex IDs");
    }

    [Fact]
    public async Task Build_MorphMeshWithOneGroupForFour_IsRefusedWithBothCountsBeforeAnyGroupIsRead()
    {
        // MorphMaker issues 7 and 11: an OBJ with only LOD 0 for a base with 4 LODs gave an IndexOutOfRangeException.
        // The morph mesh here has no vertex IDs at all, so a read of a group would throw another exception.
        MorphMesh Base() => M(Enumerable.Range(0, 4).Select(i => G("lod" + i, V(0, 0, 0, 0))).ToArray());
        var morph = new MorphMesh();
        morph.Groups.Add(G("lod0", V(null, 0, 0, 0)));

        var ex = await Assert.ThrowsAsync<MorphBuildException>(() => Build(Base(), morph));

        ex.Message.Should().Contain("the base mesh has 4 groups and the morph mesh has 1 group")
            .And.Contain("must hold each LOD group of the base mesh");
    }

    [Fact]
    public async Task Build_VertexCountMessage_NamesTheGroupAndGivesBothCounts()
    {
        var b = M(G("a", V(0, 0, 0, 0)), G("TS4Head_lod1", V(0, 0, 0, 0), V(1, 0, 0, 0)));
        var m = M(G("a", V(0, 0, 0, 0)), G("TS4Head_lod1", V(0, 0, 0, 0)));

        await Refused(b, m, null, "group 2 ('TS4Head_lod1') of the base mesh has 2 vertices and group 2 ('TS4Head_lod1') of the morph mesh has 1 vertex");
    }

    [Fact]
    public async Task Build_RefusesIdsThatDoNotFit()
    {
        var big = M(G("g", V(0x80000000, 0, 0, 0)));
        await Refused(big, big, null, "2147483648");
        var wide = M(G("g", V(0, 0, 0, 0), V((uint)BlendGeometryBuilder.MaxIdSpan, 0, 0, 0)));
        await Refused(wide, wide, null, "1048577 entries");
        var edge = M(G("g", V(0, 0, 0, 0), V((uint)BlendGeometryBuilder.MaxIdSpan - 1, 0, 0, 0)));
        (await Build(edge, edge)).BlendMap.Should().HaveCount(BlendGeometryBuilder.MaxIdSpan);
    }

    [Fact]
    public async Task Build_ObjMorphMesh_DropsAnEmptyFirstGroup()
    {
        // MakeBGEO.cs lines 183-189: the morph mesh has 3 groups for 2, and the first has no vertex.
        var b = M(G("a", V(0, 0, 0, 0)), G("b", V(0, 5, 0, 0)));
        var m = M(G("empty"), G("a", V(0, 0.125f, 0, 0)), G("b", V(0, 5, 0, 0)));

        var r = await Build(b, m);

        r.Lods.Take(2).Should().Equal(new BlendGeometryLod(0, 1, 1), new BlendGeometryLod(0, 1, 0));
        r.BlendMap.Select(e => e.Value).Should().Equal(1, 0);
    }

    [Fact]
    public async Task Build_ObjMorphMesh_SortsTheGroupsByVertexCountWhenTheyDoNotFall()
    {
        // MakeBGEO.cs lines 190-203. The morph groups come as 1, 2, 2 vertices; sorted by count (most first, a stable
        // sort keeps the two of 2 in order): "x" (X 0.125), "y", then the one of 1. The base has 2, 2, 1.
        var b = M(G("a", V(0, 0, 0, 0), V(1, 1, 0, 0)), G("b", V(0, 0, 0, 0), V(1, 1, 0, 0)), G("c", V(0, 0, 0, 0)));
        var m = M(G("one", V(0, 0, 0, 0.125f)), G("x", V(0, 0.125f, 0, 0), V(1, 1, 0, 0)), G("y", V(0, 0, 0.125f, 0), V(1, 1, 0, 0)));

        var r = await Build(b, m);

        r.Vectors.Should().Equal(Plus, new BlendVector(0x8000, 0x83E8, 0x8000), new BlendVector(0x8000, 0x8000, 0x83E8));
        r.Lods.Take(3).Should().Equal(new BlendGeometryLod(0, 2, 1), new BlendGeometryLod(0, 2, 1), new BlendGeometryLod(0, 1, 1));
    }

    [Fact]
    public async Task Build_Ms3dMesh_KeepsTheOrderOfTheGroups()
    {
        // A vertex with a texture coordinate marks an MS3D mesh: no fix, so 3 groups for 2 stay a mismatch.
        MorphMeshVertex Tex(uint id) { var v = V(id, 0, 0, 0); v.TextureCoordinate = new Vector2(0, 0); return v; }
        var b = M(G("a", Tex(0)), G("b", Tex(0)));
        var m = M(G("empty"), G("a", Tex(0)), G("b", Tex(0)));

        await Refused(b, m, null, "3 groups");
    }

    [Fact]
    public async Task Build_Reports_TheStepsAndTheStages()
    {
        var reports = new List<MorphBuildProgress>();
        var b = M(G("a", V(0, 0, 0, 0)), G("b", V(0, 0, 0, 0)));

        await BlendGeometryBuilder.BuildAsync(b, b, Plain, new ListProgress(reports));

        reports.Should().Equal(
            new MorphBuildProgress(0, 3, MorphBuildStage.SettingUp), new MorphBuildProgress(1, 3, MorphBuildStage.Creating),
            new MorphBuildProgress(2, 3, MorphBuildStage.Creating), new MorphBuildProgress(3, 3, MorphBuildStage.Creating));
    }

    [Fact]
    public async Task Build_ACancelledToken_StopsTheBuild()
    {
        var b = M(G("a", V(0, 0, 0, 0)));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => BlendGeometryBuilder.BuildAsync(b, b, Plain, null, cts.Token));
    }

    [Fact]
    public async Task Build_CancelledBetweenGroups_StopsTheBuild()
    {
        // The report after the first group cancels; the build stops before the second group.
        var b = M(G("a", V(0, 0, 0, 0)), G("b", V(0, 0, 0, 0)));
        using var cts = new CancellationTokenSource();
        var progress = new ActionProgress(p => { if (p.Step == 1) cts.Cancel(); });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => BlendGeometryBuilder.BuildAsync(b, b, Plain, progress, cts.Token));
    }

    [Fact]
    public async Task Build_NullArguments_GiveArgumentNullException()
    {
        var b = M(G("a", V(0, 0, 0, 0)));
        await Assert.ThrowsAsync<ArgumentNullException>(() => BlendGeometryBuilder.BuildAsync(null!, b, Plain));
        await Assert.ThrowsAsync<ArgumentNullException>(() => BlendGeometryBuilder.BuildAsync(b, null!, Plain));
        await Assert.ThrowsAsync<ArgumentNullException>(() => BlendGeometryBuilder.BuildAsync(b, b, null!));
        await Assert.ThrowsAsync<ArgumentNullException>(() => BlendGeometryBuilder.BuildAsync(b, b, new BlendGeometryBuildOptions(null!)));
    }

    private sealed class ListProgress(List<MorphBuildProgress> list) : IProgress<MorphBuildProgress>
    {
        public void Report(MorphBuildProgress value) => list.Add(value);
    }

    private sealed class ActionProgress(Action<MorphBuildProgress> action) : IProgress<MorphBuildProgress>
    {
        public void Report(MorphBuildProgress value) => action(value);
    }
}
