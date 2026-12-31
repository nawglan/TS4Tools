// Source: legacy_references/TS4MorphMaker/src/MakeBGEO.cs lines 46-103 (the embedded toddler head puHead_lod0 to
// puHead_lod3, ExportFace) and 130-324 (the BGEO builder). MorphMaker issue 13 (toddler faces are sharp and spiky)
// asks whether a blend geometry made from a toddler head addresses other vertices than the game has. These tests build
// one from the toddler head of the game itself, as a user does: GEOM, OBJ file, morph, builder, bytes, parse, check.

using AwesomeAssertions;
using TS4Tools.Morphs.BlendGeometry;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.MeshChunks;
using TS4Tools.Wrappers.Tests.RealData;
using Xunit;

namespace TS4Tools.Morphs.Tests.Building;

/// <summary>
/// Builds a blend geometry from the four LODs of the toddler head of the game. Skipped when the game is not installed.
/// Reads the game folder only.
/// </summary>
[Trait("Category", "RealData")]
public class ToddlerHeadRealDataTests(ITestOutputHelper output)
{
    // The vertex ID range (first, last) of each LOD of the toddler head. The game holds it twice: in the GEOMs of the
    // toddler head, and in the LOD entries of every toddler BGEO of the game (0+1453, 1453+764, 2217+393, 2610+214
    // as first vertex ID + count; 235 BGEOs of the game of December 2026 have exactly these four entries). It is also
    // the range of the embedded puHead_lod0 to puHead_lod3 of MorphMaker. The old embedded mesh (puHead_lod0_old of
    // MorphMaker) numbers LOD 0 as 0 to 1492, as an adult head does, and is not the mesh of the game.
    private static readonly (uint First, uint Last)[] ToddlerLods = [(0, 1452), (1453, 2216), (2217, 2609), (2610, 2823)];

    private static readonly Vector3 Moved = new(0.01f, -0.02f, 0.005f);

    [Fact]
    public async Task Bgeo_FromTheToddlerHeadOfTheGame_CoversTheVertexIdsOfEachLod()
    {
        var packages = GameCopies.ClientPackages(RealDataCorpus.GameDir);
        Assert.SkipWhen(packages.Count == 0, "the game is not installed");

        var heads = await FindToddlerHeadAsync(packages);
        Assert.SkipWhen(heads is null, "the game has no toddler head with the vertex ID ranges of its toddler blend geometries");
        var lods = heads!;

        var groups = lods.Select((l, i) => new GeomMeshGroup($"TS4Head_lod{i}", l.Block)).ToList();
        var baseObj = RoundTrip(GeomMeshExporter.ToObj(groups, 0, includeVertexIds: true));
        baseObj.Groups.Should().HaveCount(4);
        var morphObj = RoundTrip(WithMovedPositions(baseObj, i => i % 5 == 0));
        var baseMesh = MorphMeshImporter.FromObj(baseObj);
        var morphMesh = MorphMeshImporter.FromObj(morphObj);

        var built = await BlendGeometryBuilder.BuildAsync(baseMesh, morphMesh, new BlendGeometryBuildOptions("toddler_face_test"));
        var bgeo = new BlendGeometryResource(built.Key, built.Data);

        // (a) Each LOD entry covers exactly the ID range of that LOD of the game mesh.
        bgeo.Lods.Should().HaveCount(4);
        var indexes = bgeo.ResolveVectorIndexes();
        int blendMapStart = 0;
        for (int g = 0; g < 4; g++)
        {
            var (first, last) = ToddlerLods[g];
            bgeo.Lods[g].FirstVertexId.Should().Be(first, $"LOD {g}: {lods[g].Key}");
            bgeo.Lods[g].VertexCount.Should().Be(last - first + 1, $"LOD {g}: {lods[g].Key}");

            // (b) The IDs that moved carry the delta. As in MorphBuilderRealDataTests, the expectation comes from the
            // imported pair, and a later vertex with the same ID replaces the entry of an earlier one.
            var baseGroup = baseMesh.Groups[g];
            var morphGroup = morphMesh.Groups[g];
            var expected = new Dictionary<uint, Vector3>();
            for (int j = 0; j < baseGroup.Vertices.Count; j++)
            {
                var delta = morphGroup.Vertices[j].Position - baseGroup.Vertices[j].Position;
                if (Math.Abs(delta.X) > 0.00005f || Math.Abs(delta.Y) > 0.00005f || Math.Abs(delta.Z) > 0.00005f)
                    expected[baseGroup.Vertices[j].VertexId!.Value] = delta;
            }

            expected.Should().NotBeEmpty($"LOD {g}: some used vertex moved");
            baseGroup.Vertices.Min(v => v.VertexId!.Value).Should().BeGreaterThanOrEqualTo(first);
            baseGroup.Vertices.Max(v => v.VertexId!.Value).Should().BeLessThanOrEqualTo(last);

            const float Step = 1f / BlendVector.DeltaScale;
            var map = bgeo.GetLodBlendMap(g);
            map.Count.Should().Be((int)(last - first + 1));
            for (uint id = first; id <= last; id++)
            {
                var entry = map[(int)(id - first)];
                if (!expected.TryGetValue(id, out var delta))
                {
                    entry.HasPositionDelta.Should().BeFalse($"LOD {g}: the vertex ID {id} did not move");
                    continue;
                }

                entry.HasPositionDelta.Should().BeTrue($"LOD {g}: the vertex ID {id} moved");
                var (x, y, z) = bgeo.Vectors[indexes[blendMapStart + (int)(id - first)]].ToDelta();
                x.Should().BeApproximately(delta.X, Step, $"LOD {g}, ID {id}, X");
                y.Should().BeApproximately(delta.Y, Step, $"LOD {g}, ID {id}, Y");
                z.Should().BeApproximately(delta.Z, Step, $"LOD {g}, ID {id}, Z");
            }

            blendMapStart += (int)(last - first + 1);
            output.WriteLine($"LOD {g} {lods[g].Key}: {baseGroup.Vertices.Count} vertices, IDs {first} to {last}, {expected.Count} moved IDs");
        }
    }

    /// <summary>
    /// The four LODs of the toddler head: the first GEOM of the game (in the order of the game packages) for each
    /// vertex ID range of <see cref="ToddlerLods"/>. Null when one is missing.
    /// </summary>
    private static async Task<List<(ResourceKey Key, GeomBlock Block)>?> FindToddlerHeadAsync(IReadOnlyList<string> files)
    {
        var found = new (ResourceKey Key, GeomBlock Block)?[4];
        var seen = new HashSet<ResourceKey>();
        var factory = new GeomResourceFactory();
        foreach (var file in files)
        {
            await using var package = await DbpfPackage.OpenAsync(file, readWrite: false);
            foreach (var entry in package.FindAll(e => e.Key.ResourceType == GeomBlock.TypeId).OrderBy(e => e.Key.Instance))
            {
                if (!seen.Add(entry.Key))
                    continue;
                var data = await package.GetResourceDataAsync(entry);
                if (data.Length == 0)
                    continue;
                using var resource = (RcolResource)factory.Create(entry.Key, data);
                var block = (GeomBlock)resource.Chunks[0].Block;
                if (block.Vertices is null || block.FaceCount == 0 || block.VertexFormats?.Formats.Any(f => f.Usage == GeomUsageType.VertexID) != true)
                    continue;
                var copy = new GeomBlock(block.Serialize().Span);
                var obj = GeomMeshExporter.ToObj([new GeomMeshGroup("g", copy)], 0, includeVertexIds: true);
                if (obj.VertexIds.Count == 0)
                    continue;
                var range = (obj.VertexIds.Min(), obj.VertexIds.Max());
                int lod = Array.IndexOf(ToddlerLods, range);
                if (lod >= 0 && found[lod] is null)
                {
                    found[lod] = (entry.Key, copy);
                    if (found.All(f => f is not null))
                        return [.. found.Select(f => f!.Value)];
                }
            }
        }

        return null;
    }

    private static ObjMesh RoundTrip(ObjMesh mesh)
    {
        using var stream = new MemoryStream();
        ObjWriter.Write(mesh, stream);
        stream.Position = 0;
        return ObjReader.Read(stream);
    }

    private static ObjMesh WithMovedPositions(ObjMesh mesh, Func<int, bool> move)
    {
        var copy = new ObjMesh();
        for (int i = 0; i < mesh.Positions.Count; i++)
            copy.Positions.Add(move(i) ? mesh.Positions[i] + Moved : mesh.Positions[i]);
        copy.TextureCoordinates.AddRange(mesh.TextureCoordinates);
        copy.Normals.AddRange(mesh.Normals);
        copy.VertexIds.AddRange(mesh.VertexIds);
        copy.Groups.AddRange(mesh.Groups);
        return copy;
    }
}
