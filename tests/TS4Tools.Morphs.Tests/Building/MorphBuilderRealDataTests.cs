// Source: legacy_references/TS4MorphMaker/src/MakeBGEO.cs lines 130-324 and BGEO.cs lines 126-140 (the BGEO builder and
// the blend map), MakeDMAP.cs lines 438-560 and DMAP.cs lines 137-254 (the DMAP builder and its encoder) and DMAP.cs
// lines 804-985 (ToMorphMap and GetSkinDelta: how a reader turns a pixel into a delta). The tests run the builders on
// GEOMs of the game, end to end as a user does: GEOM, OBJ file, morph, builder, resource bytes, parse, check.

using AwesomeAssertions;
using TS4Tools.Morphs.BlendGeometry;
using TS4Tools.Morphs.Deformers;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.MeshChunks;
using TS4Tools.Wrappers.Tests.RealData;
using Xunit;

namespace TS4Tools.Morphs.Tests.Building;

/// <summary>
/// Builds a blend geometry and a deformer map from GEOMs of the game and reads the result back through the wrappers.
/// Skipped when the game is not installed. Reads the game folder only.
/// </summary>
[Trait("Category", "RealData")]
public class MorphBuilderRealDataTests(ITestOutputHelper output)
{
    private const int BgeoGeomCount = 5;
    private const int DmapGeomCount = 2;
    private const int DmapSearchLimit = 1500;
    private const int DmapMinVertices = 1500;

    // The delta of the morph: every moved position gets it (a morph minus base).
    private static readonly Vector3 Moved = new(0.01f, -0.02f, 0.005f);

    // ---------------------------------------------------------------------------------------------------------
    // BGEO
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Bgeo_FromGameGeoms_HasTheDeltasOfTheMovedVertexIds()
    {
        var packages = GameCopies.ClientPackages(RealDataCorpus.GameDir);
        Assert.SkipWhen(packages.Count == 0, "the game is not installed");

        // The same selection as GeomMeshRealDataTests: GEOMs with a VertexID entry and faces, in game package order.
        var geoms = await FindGeomsAsync(packages, BgeoGeomCount, int.MaxValue,
            b => b.VertexFormats?.Formats.Any(f => f.Usage == GeomUsageType.VertexID) == true && b.FaceCount > 0);
        geoms.Should().HaveCount(BgeoGeomCount);

        foreach (var (key, block) in geoms)
        {
            var baseObj = RoundTrip(GeomMeshExporter.ToObj([new GeomMeshGroup("g", block)], 0, includeVertexIds: true));
            var morphObj = RoundTrip(WithMovedPositions(baseObj, i => i % 7 == 0));
            var baseMesh = MorphMeshImporter.FromObj(baseObj);
            var morphMesh = MorphMeshImporter.FromObj(morphObj);

            var built = await BlendGeometryBuilder.BuildAsync(baseMesh, morphMesh, new BlendGeometryBuildOptions("goldenmorph"));
            var bgeo = new BlendGeometryResource(built.Key, built.Data);

            // The expectation comes from the imported pair, not from the positions that were moved: the importer
            // keeps the vertices that a face uses, and several vertices can share an ID. The builder writes one entry
            // for each ID, and a later vertex with the same ID replaces the entry of an earlier one, but only a vertex
            // with a delta writes an entry (MakeBGEO.cs lines 227-322). So the expected delta of an ID is the delta
            // of the last vertex with that ID whose position moved; an ID with no such vertex has no position delta.
            var baseGroup = baseMesh.Groups.Single();
            var morphGroup = morphMesh.Groups.Single();
            var expected = new Dictionary<uint, Vector3>();
            for (int j = 0; j < baseGroup.Vertices.Count; j++)
            {
                var delta = morphGroup.Vertices[j].Position - baseGroup.Vertices[j].Position;
                if (Math.Abs(delta.X) > 0.00005f || Math.Abs(delta.Y) > 0.00005f || Math.Abs(delta.Z) > 0.00005f)
                    expected[baseGroup.Vertices[j].VertexId!.Value] = delta;
            }

            expected.Should().NotBeEmpty($"{key}: some used vertex moved");
            uint minId = baseGroup.Vertices.Min(v => v.VertexId!.Value);
            uint maxId = baseGroup.Vertices.Max(v => v.VertexId!.Value);
            bgeo.Lods[0].FirstVertexId.Should().Be(minId, $"{key}");
            bgeo.Lods[0].VertexCount.Should().Be(maxId - minId + 1, $"{key}");

            var map = bgeo.GetLodBlendMap(0);
            var indexes = bgeo.ResolveVectorIndexes();
            map.Count.Should().Be((int)(maxId - minId + 1));
            const float Step = 1f / BlendVector.DeltaScale;
            for (uint id = minId; id <= maxId; id++)
            {
                var entry = map[(int)(id - minId)];
                if (!expected.TryGetValue(id, out var delta))
                {
                    entry.HasPositionDelta.Should().BeFalse($"{key}: the vertex ID {id} did not move");
                    continue;
                }

                entry.HasPositionDelta.Should().BeTrue($"{key}: the vertex ID {id} moved");
                var (x, y, z) = bgeo.Vectors[indexes[id - minId]].ToDelta();
                x.Should().BeApproximately(delta.X, Step, $"{key}, ID {id}, X");
                y.Should().BeApproximately(delta.Y, Step, $"{key}, ID {id}, Y");
                z.Should().BeApproximately(delta.Z, Step, $"{key}, ID {id}, Z");
            }

            output.WriteLine($"{key}: {baseGroup.Vertices.Count} vertices, {expected.Count} moved IDs of {maxId - minId + 1}, {bgeo.Vectors.Count} vectors");
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // DMAP
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Dmap_FromGameGeoms_HasTheDeltaAtTheMovedVertices(int index)
    {
        var packages = GameCopies.ClientPackages(RealDataCorpus.GameDir);
        Assert.SkipWhen(packages.Count == 0, "the game is not installed");

        // GEOMs with a second UV set (the set of the deformer map), as many vertices as a body or head has. The search
        // is bounded: it looks at the first DmapSearchLimit GEOMs of the packages.
        var geoms = await FindGeomsAsync(packages, DmapGeomCount, DmapSearchLimit, b => b.FaceCount > 0 && b.Vertices!.Count >= DmapMinVertices && HasUvSet1(b));
        Assert.SkipWhen(geoms.Count <= index, $"no GEOM with a second UV set and {DmapMinVertices} vertices in the first {DmapSearchLimit} GEOMs of the game");
        var (key, block) = geoms[index];

        // UV set 1 (U becomes (U + 1) / 2, so U is in 0.5 to 1, the right half of the map as MakeDMAP.cs lines 513-541
        // want), no vertex IDs.
        var baseObj = RoundTrip(GeomMeshExporter.ToObj([new GeomMeshGroup("g", block)], 1, includeVertexIds: false));

        // The vertices that a face uses, and the median of their Y: the vertices above it move.
        var used = new HashSet<int>(baseObj.Groups.SelectMany(g => g.Faces).SelectMany(f => new[] { f.A, f.B, f.C }).Select(c => c.Position - 1));
        float median = used.Select(i => baseObj.Positions[i].Y).Order().ElementAt(used.Count / 2);
        bool Above(int i) => baseObj.Positions[i].Y > median;
        var morphObj = RoundTrip(WithMovedPositions(baseObj, Above));

        async Task<DeformerMapResource> BuildAsync(bool compress)
        {
            var result = await DeformerMapBuilder.BuildAsync(new DeformerMapBuildOptions
            {
                SkinBase = baseObj,
                SkinMorph = morphObj,
                Species = Species.Human,
                AgeGender = (AgeGenderFlags)0x3020,
                Physique = Physiques.Average,
                Size = DeformerMapSize.Draft,
                Compress = compress,
            });
            var map = new DeformerMapResource(result.Shape.Key, result.Shape.Data);
            if (compress)
                map.Uncompress();
            return map;
        }

        var plain = await BuildAsync(false);
        var compressed = await BuildAsync(true);

        // (a) The header: version 7, a Human map of the Draft size is 256 pixels wide (the header holds the doubled
        // width) and 512 high, and the columns and rows with data lie inside the map.
        foreach (var map in new[] { plain, compressed })
        {
            map.Version.Should().Be(7);
            map.DoubledWidth.Should().Be(512);
            map.Height.Should().Be(512);
            map.Species.Should().Be(Species.Human);
            map.AgeGender.Should().Be((AgeGenderFlags)0x3020);
            map.IsShapeOrNormals.Should().Be(ShapeOrNormals.Shape);
            map.MinCol.Should().BeLessThanOrEqualTo(map.MaxCol);
            map.MaxCol.Should().BeLessThan(256);
            map.MinRow.Should().BeLessThanOrEqualTo(map.MaxRow);
            map.MaxRow.Should().BeLessThan(512);
        }

        // The compressed map holds the same pixels once it is uncompressed.
        var image = DeformerMapImageConverter.ToImage(plain, DeformerMapImageType.Skin)!;
        DeformerMapImageConverter.ToImage(compressed, DeformerMapImageType.Skin)!.Pixels.Should().Equal(image.Pixels);

        // The pixel of a vertex. The sampler puts the point (c, r) of the pixel c, r at x = (U * 2 - 1) * 256 and
        // y = V * 512 (MakeDMAP.cs lines 614-637 and OBJ.cs lines 513-541, with the V of the OBJ file), and the encoder
        // flips the rows: the row r of the texture is the row 511 - r of the map, and MinRow is already flipped
        // (DMAP.cs lines 246-252).
        (int X, int Y) Pixel(int i)
        {
            var uv = baseObj.TextureCoordinates[i];
            int px = (int)MathF.Round((uv.X * 2f - 1f) * 256f);
            int py = (int)MathF.Round(uv.Y * 512f);
            return (px - (int)plain.MinCol, (511 - py) - (int)plain.MinRow);
        }

        // The decoding of a byte (DMAP.cs lines 886-890 and 907-909, ToMorphMap): 0x80 is no delta; any other byte b is
        // b * SkinTightDelta / 255 + SkinTightMinVal. The map holds base minus morph (OBJ.cs lines 442-477), so a
        // vertex that moved by Moved has the delta -Moved.
        float min = plain.EffectiveSkintightMinVal;
        float step = plain.EffectiveSkintightDelta / 255f;
        Vector3 Decode((int X, int Y) p)
        {
            int at = ((p.Y * image.Width) + p.X) * 3;
            float C(byte b) => b == 0x80 ? 0f : (float)((b * (double)plain.EffectiveSkintightDelta / 255d) + min);
            return new Vector3(C(image.Pixels[at]), C(image.Pixels[at + 1]), C(image.Pixels[at + 2]));
        }

        bool Inside((int X, int Y) p) => p.X >= 0 && p.X < image.Width && p.Y >= 0 && p.Y < image.Height;

        // A vertex is a good sample when its pixel is in the middle of an area of one kind: each used vertex within 4
        // pixels of its pixel, and each face around such a vertex, has the same state (all moved or all not moved), so that
        // the interpolation gives the delta of that state. Cells of 8 pixels find the neighbours.
        var cells = new Dictionary<(int, int), List<int>>();
        foreach (int i in used)
        {
            var p = RawPixel(baseObj, i);
            if (!cells.TryGetValue((p.X / 8, p.Y / 8), out var list))
                cells[(p.X / 8, p.Y / 8)] = list = [];
            list.Add(i);
        }

        var faceCorners = new Dictionary<int, List<int>>();
        foreach (var f in baseObj.Groups.SelectMany(g => g.Faces))
        {
            foreach (var c in new[] { f.A, f.B, f.C })
            {
                if (!faceCorners.TryGetValue(c.Position - 1, out var l))
                    faceCorners[c.Position - 1] = l = [];
                l.AddRange([f.A.Position - 1, f.B.Position - 1, f.C.Position - 1]);
            }
        }

        var allFaces = baseObj.Groups.SelectMany(g => g.Faces).Select(f => new[] { f.A.Position - 1, f.B.Position - 1, f.C.Position - 1 }).ToList();

        bool Isolated(int i)
        {
            bool state = Above(i);
            var p = RawPixel(baseObj, i);

            // The game UV sets also use U below 0.5 after the export (mirrored parts): the builder leaves out each face
            // with such a corner. So a sample lies in the map (2 to 253 and 2 to 509, away from its border) and has only
            // faces with all corners at U of 0.5 or more.
            if (p.X < 2 || p.X > 253 || p.Y < 2 || p.Y > 509 || faceCorners[i].Any(n => RawPixel(baseObj, n).X < 0))
                return false;
            for (int cx = (p.X / 8) - 1; cx <= (p.X / 8) + 1; cx++)
            {
                for (int cy = (p.Y / 8) - 1; cy <= (p.Y / 8) + 1; cy++)
                {
                    if (!cells.TryGetValue((cx, cy), out var near))
                        continue;
                    foreach (int n in near)
                    {
                        var q = RawPixel(baseObj, n);
                        if (Math.Abs(q.X - p.X) <= 4 && Math.Abs(q.Y - p.Y) <= 4 && (Above(n) != state || faceCorners[n].Any(m => Above(m) != state)))
                            return false;
                    }
                }
            }


            // The faces that hold the pixel (the faces of the map, with no corner at U below 0.5) must have all their
            // corners in the same state: the sampler takes the first face that holds a pixel, and the UV sets of the
            // game overlap in places and have long faces.
            foreach (var f in allFaces)
            {
                var a = RawPixel(baseObj, f[0]);
                var b = RawPixel(baseObj, f[1]);
                var c = RawPixel(baseObj, f[2]);
                if (a.X < 0 || b.X < 0 || c.X < 0)
                    continue;
                if (Contains(p, a, b, c) && f.Any(n => Above(n) != state))
                    return false;
            }

            return true;
        }

        var movedSamples = used.Where(i => Above(i) && Isolated(i)).Order().ToList();
        var restSamples = used.Where(i => !Above(i) && Isolated(i)).Order().ToList();
        movedSamples.Count.Should().BeGreaterThan(20, $"{key}: vertices well inside the moved area");
        restSamples.Count.Should().BeGreaterThan(20, $"{key}: vertices well inside the area that did not move");

        // (b) The moved area: the pixel of the vertex has the delta of the map.
        int checkedMoved = 0, checkedRest = 0;
        foreach (int i in Spread(movedSamples, 200))
        {
            var p = Pixel(i);
            Inside(p).Should().BeTrue($"{key}: the pixel {p} of the moved vertex {i} is in the map");
            int at = ((p.Y * image.Width) + p.X) * 3;
            float[] expected = [-Moved.X, -Moved.Y, -Moved.Z];
            var d = Decode(p);
            float[] decoded = [d.X, d.Y, d.Z];
            for (int k = 0; k < 3; k++)
            {
                // The byte is the one that MorphMaker's encoder makes for the delta (one byte of tolerance for the
                // float interpolation of the pixel).
                byte exact = DeformerMapEncoder.Quantize(expected[k], plain.SkintightMinVal, plain.SkintightDelta);
                Math.Abs(image.Pixels[at + k] - exact).Should().BeLessThanOrEqualTo(1, $"{key}, vertex {i}, pixel {p}, component {k}");

                // FINDING (inherited from MorphMaker, DMAP.cs lines 233-241): the encoder computes
                // (v + minVal) * 255 / delta, where the decoder (DMAP.cs lines 886-890) inverts (v - minVal) * 255 /
                // delta. With minVal negative the byte is 255 below the right one, so it wraps (the cast keeps the low
                // 8 bits) and ends 1 above it, plus the truncation: the decoded value is 1 to 2 steps
                // (delta / 255) above the delta that went in. Example here: X of -0.01 decodes to -0.00906 (step
                // 0.000555). The port keeps the bytes of MorphMaker (the golden tests), so the decoded value is
                // checked against that bias, and not against the exact delta.
                float bias = (decoded[k] - expected[k]) / step;
                bias.Should().BeInRange(0.9f, 2.1f, $"{key}, vertex {i}, pixel {p}, component {k}: decoded {decoded[k]}, delta {expected[k]}, step {step}");
            }

            checkedMoved++;
        }

        // (c) The area that did not move: no delta (0x80 in the three components). A sample is in the map; a pixel of the map
        // outside the rows and columns with data would be no pixel of the image, so the check skips it.
        foreach (int i in Spread(restSamples, 200))
        {
            var p = Pixel(i);
            if (!Inside(p))
                continue;
            int at = ((p.Y * image.Width) + p.X) * 3;
            image.Pixels.AsSpan(at, 3).ToArray().Should().Equal(new byte[] { 0x80, 0x80, 0x80 }, $"{key}, vertex {i}, pixel {p}");
            checkedRest++;
        }

        output.WriteLine($"{key}: {block.Vertices!.Count} vertices, map {image.Width}x{image.Height}, range {min:F4} + {plain.EffectiveSkintightDelta:F4}; checked {checkedMoved} moved and {checkedRest} unmoved vertices");
    }

    // ---------------------------------------------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------------------------------------------

    private static (int X, int Y) RawPixel(ObjMesh mesh, int vertex)
    {
        var uv = mesh.TextureCoordinates[vertex];
        return ((int)MathF.Round((uv.X * 2f - 1f) * 256f), (int)MathF.Round(uv.Y * 512f));
    }

    /// <summary>Whether the point is in the triangle or at most 1 pixel from it.</summary>
    private static bool Contains((int X, int Y) point, (int X, int Y) a, (int X, int Y) b, (int X, int Y) c)
    {
        static double Side((int X, int Y) p, (int X, int Y) q, (int X, int Y) r, out double length)
        {
            double dx = q.X - p.X, dy = q.Y - p.Y;
            length = Math.Sqrt((dx * dx) + (dy * dy));
            return ((dx * (r.Y - p.Y)) - (dy * (r.X - p.X)));
        }

        // A face with no area (a line or a point in the texture) holds no pixel.
        if (Math.Abs(Side(a, b, c, out _)) < 1.0)
            return false;

        double s1 = Side(a, b, point, out double l1) / Math.Max(l1, 1e-9);
        double s2 = Side(b, c, point, out double l2) / Math.Max(l2, 1e-9);
        double s3 = Side(c, a, point, out double l3) / Math.Max(l3, 1e-9);
        const double Margin = 1.5; // the distances are from the sides, in pixels
        bool allNegative = s1 <= Margin && s2 <= Margin && s3 <= Margin;
        bool allPositive = s1 >= -Margin && s2 >= -Margin && s3 >= -Margin;
        return allNegative || allPositive;
    }

    /// <summary>At most <paramref name="count"/> items, evenly spread over the list.</summary>
    private static IEnumerable<int> Spread(List<int> list, int count)
    {
        int stride = Math.Max(1, list.Count / count);
        for (int i = 0; i < list.Count; i += stride)
            yield return list[i];
    }

    /// <summary>The mesh as a user has it: written to an OBJ file and read again.</summary>
    private static ObjMesh RoundTrip(ObjMesh mesh)
    {
        using var stream = new MemoryStream();
        ObjWriter.Write(mesh, stream);
        stream.Position = 0;
        return ObjReader.Read(stream);
    }

    /// <summary>A copy of the mesh in which each position whose index (from 0) passes the test is moved by <see cref="Moved"/>.</summary>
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

    private static bool HasUvSet1(GeomBlock block)
    {
        try
        {
            GeomMeshExporter.ToObj([new GeomMeshGroup("g", block)], 1, includeVertexIds: false);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// The first GEOMs that pass the test, in the order of the game packages and of the instances, each key one time (the
    /// copy that the game uses); at most <paramref name="limit"/> GEOMs are looked at.
    /// </summary>
    private static async Task<List<(ResourceKey Key, GeomBlock Block)>> FindGeomsAsync(
        IReadOnlyList<string> files, int count, int limit, Func<GeomBlock, bool> accept)
    {
        var result = new List<(ResourceKey, GeomBlock)>();
        var seen = new HashSet<ResourceKey>();
        var factory = new GeomResourceFactory();
        int looked = 0;
        foreach (var file in files)
        {
            await using var package = await DbpfPackage.OpenAsync(file, readWrite: false);
            foreach (var entry in package.FindAll(e => e.Key.ResourceType == GeomBlock.TypeId).OrderBy(e => e.Key.Instance))
            {
                if (!seen.Add(entry.Key))
                    continue;
                if (++looked > limit)
                    return result;
                var data = await package.GetResourceDataAsync(entry);
                if (data.Length == 0)
                    continue;
                using var resource = (RcolResource)factory.Create(entry.Key, data);
                var block = (GeomBlock)resource.Chunks[0].Block;
                if (block.Vertices is null || !accept(block))
                    continue;
                result.Add((entry.Key, new GeomBlock(block.Serialize().Span)));
                if (result.Count == count)
                    return result;
            }
        }

        return result;
    }
}
