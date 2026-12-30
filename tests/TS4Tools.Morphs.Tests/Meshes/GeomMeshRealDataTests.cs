// Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 349-392, MS3D.cs lines 425-634 and GEOM.cs lines 975-1179
// and 1960-1987: the export, the import and the vertex IDs of TS4 MorphMaker, run on GEOMs and rigs of the game.

using AwesomeAssertions;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.MeshChunks;
using TS4Tools.Wrappers.Tests.RealData;
using Xunit;

namespace TS4Tools.Morphs.Tests.Meshes;

/// <summary>
/// Exports GEOMs of the game with vertex IDs to OBJ and MS3D, writes and reads the files, imports them again, and
/// numbers their vertices; exports a horse GEOM with the horse rig. Skipped when the game is not installed. Reads the
/// game folder only.
/// </summary>
[Trait("Category", "RealData")]
public class GeomMeshRealDataTests(ITestOutputHelper output)
{
    private const int GeomCount = 20;
    private const ulong AdultHumanRig = 0xD057FCC534C1BCBB;   // auRig: FNV-64 of the name
    private const ulong AdultHorseRig = 0xE96D57C542B56538;   // ahRig

    // A horse GEOM of Horse Ranch (EP14) whose vertices use the rig bone b__R_Hip__, joint 128 of ahRig after the
    // bone filter of the MS3D export. Found with a search that exported the GEOMs of EP14/ClientFullBuild0.package,
    // in the order of their instances, with ahRig and stopped at the first ones with a vertex of joint 128 or more:
    // the four GEOMs of instance EF2EF3DE308363C7 (groups 00B5DB54 to 00B5DB57). This is the smallest of them (566
    // vertices in that package). The resource stays in the game package; the test reads the copy that the game
    // uses, from the delta build of the pack when it holds one.
    private static readonly ResourceKey HorseGeom = new(GeomBlock.TypeId, 0x00B5DB54, 0xEF2EF3DE308363C7);

    // The packages that can hold the horse GEOM, in the order of the game: the delta build of the pack first.
    private static readonly string[] HorsePackages = ["Delta/EP14/ClientDeltaBuild0.package", "EP14/ClientFullBuild0.package"];

    [Fact]
    public async Task GameGeomsWithVertexIds_ExportAndImport_KeepTheValues()
    {
        var packages = GameCopies.ClientPackages(RealDataCorpus.GameDir);
        Assert.SkipWhen(packages.Count == 0, "the game is not installed");

        var geoms = await ReadGeomsAsync(packages);
        var humanRig = await ReadRigAsync(AdultHumanRig);
        var horseRig = await ReadRigAsync(AdultHorseRig);
        geoms.Count.Should().Be(GeomCount);
        humanRig.Should().NotBeNull();
        horseRig.Should().NotBeNull();

        long vertices = 0, faces = 0;
        foreach (var (key, block) in geoms)
        {
            // The form that AddVertexIds makes for a GEOM with one weights entry (DECISIONS.md D-0026 and D-0027): the
            // game GEOM has exactly one weights entry and the VertexID entry right after it.
            block.GetVertexIdState().Should().Be(GeomVertexIdState.HasVertexIdEntry, $"the state of {key}");
            var usages = block.VertexFormats!.Formats.Select(f => f.Usage).ToList();
            usages.Count(u => u == GeomUsageType.Weights).Should().Be(1, $"the weights entries of {key}");
            usages.IndexOf(GeomUsageType.VertexID).Should().Be(usages.IndexOf(GeomUsageType.Weights) + 1, $"the place of the VertexID entry of {key}");

            uint[] ids = Ids(block);
            int[] used = [.. block.Faces!.Faces.SelectMany(f => new[] { f.VertexIndex0, f.VertexIndex1, f.VertexIndex2 }).Select(i => (int)i).Distinct().Order()];
            vertices += ids.Length;
            faces += block.FaceCount;

            // OBJ: the import gives the used vertices in index order, with their IDs and positions.
            var obj = GeomMeshExporter.ToObj([new GeomMeshGroup("g", block)], 0, includeVertexIds: true);
            using var objStream = new MemoryStream();
            ObjWriter.Write(obj, objStream);
            objStream.Position = 0;
            var fromObj = MorphMeshImporter.FromObj(ObjReader.Read(objStream)).Groups.Single();
            fromObj.Vertices.Select(v => v.VertexId!.Value).Should().Equal(used.Select(i => ids[i]), $"OBJ of {key}");
            fromObj.Faces.Should().HaveCount(block.FaceCount);

            // MS3D: each corner of a file vertex has the values of that vertex, so no vertex is split.
            var model = GeomMeshExporter.ToMs3d([new GeomMeshGroup("g", block)], humanRig!, 0);
            var fromMs3d = MorphMeshImporter.FromMs3d(Ms3dReader.Read(Ms3dWriter.Write(model))).Groups.Single();
            fromMs3d.Vertices.Select(v => v.VertexId!.Value).Should().Equal(used.Select(i => ids[i]), $"MS3D of {key}");
            fromMs3d.Faces.Should().HaveCount(block.FaceCount);

            // Vertex IDs: number a copy, write it and read it again. The numbers are those of the legacy scan
            // (GEOM.cs lines 1964-1985), which this test runs on the same positions and normals.
            var copy = new GeomBlock(block.Serialize().Span);
            int next = GeomVertexIds.AddIdNumbers(copy, 0);
            var again = new GeomBlock(copy.Serialize().Span);
            uint[] numbered = Ids(again);
            numbered.Distinct().Count().Should().Be(next);
            numbered.Should().Equal(LegacyScan(block), $"the numbers of {key}");

            // The game gives one ID to more vertices than the tool does: in 2 of these 20 GEOMs, vertices at one
            // position with different normals (a seam) share a game ID, and the tool, which also compares the
            // normals, gives them two numbers. The other way round holds for all 20: vertices that get one number
            // from the tool have one game ID.
            CoarserOrEqual(ids, numbered).Should().BeTrue($"each number of the tool has one game ID in {key}");
        }

        // The horse rig has 130 joints after the filter, and the hip of the horse GEOM is joint 128: the export
        // writes the byte 0x80, which a signed reading would give as -128.
        var (horseBlock, horsePackage) = await ReadHorseGeomAsync();
        var horse = GeomMeshExporter.ToMs3d([new GeomMeshGroup("g", horseBlock)], horseRig!, 0);
        var horseBack = Ms3dReader.Read(Ms3dWriter.Write(horse));
        horseBack.Joints.Should().HaveCount(130);
        int high = 0;
        for (int v = 0; v < horseBack.Vertices.Count; v++)
        {
            int[] bones = horseBack.GetBones(v);
            byte[] weights = horseBack.GetBoneWeights(v);
            for (int k = 0; k < 4; k++)
            {
                if (bones[k] < 128 || weights[k] == 0)
                    continue;
                bones[k].Should().BeLessThan(130);
                horseBack.Joints[bones[k]].Name.Should().Be(GeomBoneName(horseBlock, horseRig!, v, k), $"joint {k} of vertex {v}");
                high++;
            }
        }

        high.Should().BeGreaterThan(0, "the horse GEOM has vertices of joint 128 or 129");

        output.WriteLine($"{geoms.Count} GEOMs with vertex IDs from Data/Client, {vertices:N0} vertices, {faces:N0} faces");
        output.WriteLine($"auRig: {humanRig!.Bones.Count} bones, {GeomMeshExporter.ToMs3d([new GeomMeshGroup("g", geoms[0].Block)], humanRig, 0).Joints.Count} joints after the filter");
        output.WriteLine($"ahRig: {horseRig!.Bones.Count} bones, {horse.Joints.Count} joints after the filter; {high} weights of the horse GEOM {HorseGeom} on joint 128 or 129 (from {horsePackage})");
        foreach (var (key, block) in geoms.Take(5))
            output.WriteLine($"  {key}: version {block.Version}, {block.Vertices!.Count} vertices, {Ids(block).Distinct().Count()} distinct game IDs");
    }

    /// <summary>
    /// The name of the rig bone that slot <paramref name="slot"/> of GEOM vertex <paramref name="vertex"/> names: the
    /// assignment byte indexes the bone hashes of the GEOM, and the hash names a rig bone.
    /// </summary>
    private static string GeomBoneName(GeomBlock block, RigResource rig, int vertex, int slot)
    {
        var assignment = (BoneAssignmentElement)block.Vertices![vertex].GetElement(GeomUsageType.BoneAssignment)!;
        int index = (int)((assignment.Id >> (8 * slot)) & 0xFF);
        uint hash = block.BoneHashes!.Hashes[index];
        return rig.Bones.Single(b => b is not null && b.Hash == hash).Name;
    }

    /// <summary>The numbers of the legacy scan (GEOM.cs lines 1964-1985) for the positions and normals of the GEOM.</summary>
    private static uint[] LegacyScan(GeomBlock block)
    {
        var vertices = block.Vertices!.Vertices;
        var p = vertices.Select(v => new Vector3(v.Position!.X, v.Position.Y, v.Position.Z)).ToArray();
        var n = vertices.Select(v => new Vector3(v.Normal!.X, v.Normal.Y, v.Normal.Z)).ToArray();
        static bool Equal(Vector3 a, Vector3 b) =>
            MathF.Abs(a.X - b.X) < 1e-4f && MathF.Abs(a.Y - b.Y) < 1e-4f && MathF.Abs(a.Z - b.Z) < 1e-4f;
        var ids = new uint[p.Length];
        uint next = 0;
        for (int i = 0; i < p.Length; i++)
        {
            int j = 0;
            while (j < i && !(Equal(p[i], p[j]) && Equal(n[i], n[j])))
                j++;
            ids[i] = j < i ? ids[j] : next++;
        }

        return ids;
    }

    private static async Task<(GeomBlock Block, string Package)> ReadHorseGeomAsync()
    {
        foreach (string relative in HorsePackages)
        {
            string file = RealDataCorpus.GamePath(relative);
            if (!File.Exists(file))
                continue;
            await using var package = await DbpfPackage.OpenAsync(file, readWrite: false);
            if (package.Find(HorseGeom) is not { } entry)
                continue;
            using var resource = (RcolResource)new GeomResourceFactory().Create(HorseGeom, await package.GetResourceDataAsync(entry));
            return (new GeomBlock(((GeomBlock)resource.Chunks[0].Block).Serialize().Span), relative);
        }

        Assert.Skip("the Horse Ranch pack (EP14) is not installed");
        return default;
    }

    private static uint[] Ids(GeomBlock block) =>
        [.. block.Vertices!.Vertices.Select(v => ((VertexIDElement)v.GetElement(GeomUsageType.VertexID)!).Id)];

    /// <summary>True when two vertices with one ID in <paramref name="fine"/> always have one ID in <paramref name="coarse"/>.</summary>
    private static bool CoarserOrEqual(uint[] coarse, uint[] fine)
    {
        var coarseOf = new Dictionary<uint, uint>();
        for (int i = 0; i < fine.Length; i++)
        {
            if (coarseOf.TryGetValue(fine[i], out uint c) ? c != coarse[i] : !coarseOf.TryAdd(fine[i], coarse[i]))
                return false;
        }

        return true;
    }

    /// <summary>
    /// The first <see cref="GeomCount"/> GEOMs with vertex IDs and faces, in the order of the game packages and of the
    /// instances, each key one time (the copy that the game uses). ClientFullBuild0 alone holds 15 such GEOMs.
    /// </summary>
    private static async Task<List<(ResourceKey Key, GeomBlock Block)>> ReadGeomsAsync(IReadOnlyList<string> files)
    {
        var result = new List<(ResourceKey, GeomBlock)>();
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
                if (block.VertexFormats?.Formats.Any(f => f.Usage == GeomUsageType.VertexID) != true || block.FaceCount == 0)
                    continue;
                result.Add((entry.Key, new GeomBlock(block.Serialize().Span)));
                if (result.Count == GeomCount)
                    return result;
            }
        }

        return result;
    }

    private static async Task<RigResource?> ReadRigAsync(ulong instance)
    {
        foreach (var file in GameCopies.ClientPackages(RealDataCorpus.GameDir))
        {
            await using var package = await DbpfPackage.OpenAsync(file, readWrite: false);
            if (package.Find(e => e.Key.ResourceType == RigResource.TypeId && e.Key.Instance == instance) is { } entry)
                return (RigResource)await package.GetResourceAsync(entry);
        }

        return null;
    }
}
