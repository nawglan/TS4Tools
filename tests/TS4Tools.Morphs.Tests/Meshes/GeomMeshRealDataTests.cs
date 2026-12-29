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
/// numbers their vertices. Skipped when the game is not installed. Reads the game folder only.
/// </summary>
[Trait("Category", "RealData")]
public class GeomMeshRealDataTests(ITestOutputHelper output)
{
    private const int GeomCount = 20;
    private const ulong AdultHumanRig = 0xD057FCC534C1BCBB;   // auRig: FNV-64 of the name
    private const ulong AdultHorseRig = 0xE96D57C542B56538;   // ahRig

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

        int sameNumbering = 0;
        long vertices = 0, faces = 0;
        foreach (var (key, block) in geoms)
        {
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

            // Vertex IDs: number a copy, write it and read it again.
            var copy = new GeomBlock(block.Serialize().Span);
            int next = GeomVertexIds.AddIdNumbers(copy, 0);
            var again = new GeomBlock(copy.Serialize().Span);
            uint[] numbered = Ids(again);
            numbered.Distinct().Count().Should().Be(next);
            if (SamePartition(ids, numbered))
                sameNumbering++;
        }

        // The horse rig has 130 joints after the filter: joint indices 128 and 129 need the unsigned byte.
        var horse = GeomMeshExporter.ToMs3d([new GeomMeshGroup("g", geoms[0].Block)], horseRig!, 0);
        var horseBack = Ms3dReader.Read(Ms3dWriter.Write(horse));
        horseBack.Joints.Should().HaveCount(horse.Joints.Count);

        output.WriteLine($"{geoms.Count} GEOMs with vertex IDs from Data/Client, {vertices:N0} vertices, {faces:N0} faces");
        output.WriteLine($"auRig: {humanRig!.Bones.Count} bones, {GeomMeshExporter.ToMs3d([new GeomMeshGroup("g", geoms[0].Block)], humanRig, 0).Joints.Count} joints after the filter");
        output.WriteLine($"ahRig: {horseRig!.Bones.Count} bones, {horse.Joints.Count} joints after the filter, written and read back");
        output.WriteLine($"{sameNumbering} of {geoms.Count} GEOMs: AddIdNumbers shares IDs between the same vertices as the game IDs");
        foreach (var (key, block) in geoms.Take(5))
            output.WriteLine($"  {key}: version {block.Version}, {block.Vertices!.Count} vertices, {Ids(block).Distinct().Count()} distinct game IDs");
    }

    private static uint[] Ids(GeomBlock block) =>
        [.. block.Vertices!.Vertices.Select(v => ((VertexIDElement)v.GetElement(GeomUsageType.VertexID)!).Id)];

    /// <summary>True when two vertices share an ID in one list exactly when they share one in the other.</summary>
    private static bool SamePartition(uint[] a, uint[] b)
    {
        var map = new Dictionary<uint, uint>();
        var back = new Dictionary<uint, uint>();
        for (int i = 0; i < a.Length; i++)
        {
            if (map.TryGetValue(a[i], out uint x) ? x != b[i] : !map.TryAdd(a[i], b[i]))
                return false;
            if (back.TryGetValue(b[i], out uint y) ? y != a[i] : !back.TryAdd(b[i], a[i]))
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
