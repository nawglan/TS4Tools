using AwesomeAssertions;
using TS4Tools.Morphs.Tests.Meshes;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// A --package (or the &lt;package&gt; of add-ids) that holds two or more entries under the key of a new resource: the
/// output holds exactly one entry under the key, the new resource, in the place of the first entry, and a note gives
/// the number of entries that it replaced. No legacy equivalent: TS4 MorphMaker writes loose files, and s4pe adds a
/// resource to an open package.
/// </summary>
public class MorphDuplicateKeyTests
{
    private const uint StblType = 0x220557DA;
    private static readonly ResourceKey Stbl = new(StblType, 0, 0x1);
    private static readonly ResourceKey Geom = new(GeomBlock.TypeId, 0, 0xA);
    private static readonly ResourceKey BgeoKey = new(BlendGeometryResource.TypeId, 0x7, 0x1122334455667788);
    private static readonly ResourceKey BondKey = new(0x0355E0A6, 0x7, 0x1122334455667788);
    private static readonly ResourceKey ShapeKey = new(0xDB43E069, 0, 0x1);
    private static readonly ResourceKey NormalsKey = new(0xDB43E069, 0, 0x2);

    /// <summary>The entries of a package in index order, with their data.</summary>
    private static async Task<List<(ResourceKey Key, byte[] Data)>> EntriesAsync(string package)
    {
        await using var opened = await DbpfPackage.OpenAsync(package, readWrite: false);
        List<(ResourceKey, byte[])> entries = [];
        foreach (var entry in opened.FindAll(_ => true))
            entries.Add((entry.Key, (await opened.GetResourceDataAsync(entry)).ToArray()));
        return entries;
    }

    [Theory]
    [InlineData("bgeo")]
    [InlineData("bonedelta")]
    [InlineData("dmap")]
    public async Task APackageWithTheKeyTwiceOrMore_GivesOneEntryUnderTheKey_AndANoteWithTheCount(string action)
    {
        using var scratch = new Scratch();
        string output = scratch.PathOf("out.package");
        ResourceKey[] keys = action switch
        {
            "bgeo" => [BgeoKey],
            "bonedelta" => [BondKey],
            _ => [ShapeKey, NormalsKey],
        };
        // Each new key is in the package three times, between and after other resources.
        List<TestResource> resources = [new(Stbl, TestPackages.ValidStbl())];
        foreach (var key in keys)
            resources.AddRange([new(key, [1]), new(Stbl with { Instance = 2 }, TestPackages.ValidStbl()), new(key, [2]), new(key, [3])]);
        // The STBL with instance 2 is there once for each new key: a duplicate of another key stays as it is.
        string package = await TestPackages.CreateAsync(scratch.PathOf("mod.package"), resources);
        var before = File.ReadAllBytes(package);
        string[] args = action switch
        {
            "bgeo" => ["bgeo", .. await PairAsync(scratch), "--key", KeyFormat.Compact(BgeoKey)],
            "bonedelta" => ["bonedelta", MorphCommandTests.WriteJson(scratch, """{ "bones": [ { "bone": "b__Head__", "offset": [0, 1, 0] } ] }"""),
                "--key", KeyFormat.Compact(BondKey), "--space", "local"],
            _ => ["dmap", .. DmapPair(scratch), "--shape-key", KeyFormat.Compact(ShapeKey), "--normals-key", KeyFormat.Compact(NormalsKey)],
        };

        var run = await CliRunner.RunAsync(["morph", .. args, "--package", package, "--output", output]);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Be(string.Concat(keys.Select(k =>
            $"note: {package} holds 3 entries under {KeyFormat.Compact(k)}; the output holds the new resource in their place, as one entry{Environment.NewLine}")));
        File.ReadAllBytes(package).Should().Equal(before);
        var written = await EntriesAsync(output);
        foreach (var key in keys)
        {
            written.Count(e => e.Key == key).Should().Be(1, KeyFormat.Compact(key));
            written.Single(e => e.Key == key).Data.Length.Should().BeGreaterThan(1, "the entry holds the new resource");
        }
        // The other resources stay, in their order, with their duplicates. The new resource takes the place of the first entry.
        written.Select(e => e.Key).Should().Equal(keys.Length == 1
            ? [Stbl, keys[0], Stbl with { Instance = 2 }]
            : [Stbl, keys[0], Stbl with { Instance = 2 }, keys[1], Stbl with { Instance = 2 }]);
    }

    [Fact]
    public async Task AddIds_AGeomThatThePackageHoldsTwice_IsNumberedFromTheFirst_AndTheOutputHoldsItOnce()
    {
        using var scratch = new Scratch();
        // The two copies differ: the first has 3 vertices and no vertex IDs, the second has 4 vertices and IDs. The output
        // tells which copy was numbered: the first gives 3 vertices and new IDs, the second would give 4.
        var first = GeomTestMesh.Triangle(usages: [1, 2, 3, 3, 7, 4, 5, 6]);
        var second = GeomTestMesh.Triangle();
        var last = second.Vertices[2];
        second.Vertices.Add(new GeomTestVertex
        {
            Position = last.Position + Vector3.One,
            Normal = last.Normal,
            Uvs = last.Uvs,
            Bones = last.Bones,
            Weights = last.Weights,
            Tag = last.Tag,
            Id = 999,
        });
        var package = await MorphCommandTests.GeomPackageAsync(scratch.PathOf("g.package"), (Geom, first), (Geom, second));
        string output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("morph", "add-ids", package, KeyFormat.Compact(Geom), "--output", output);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Be(
            $"note: {package} holds 2 entries under {KeyFormat.Compact(Geom)}; the numbered GEOM comes from the first of them in index order, and the output holds it in their place, as one entry" + Environment.NewLine);
        var written = await EntriesAsync(output);
        written.Select(e => e.Key).Should().Equal([Geom]);
        var geom = (GeomBlock)new RcolResource(Geom, written[0].Data).Chunks[0].Block;
        geom.VertexCount.Should().Be(3, "the entry is the first copy, which has 3 vertices");
        geom.VertexFormats!.Formats.Should().Contain(f => f.Usage == GeomUsageType.VertexID);
        run.Out.Should().StartWith($"{KeyFormat.Compact(Geom)}: IDs ");
    }

    [Fact]
    public async Task APackageWithTheKeyOnce_KeepsTheNoteOfOneEntry()
    {
        using var scratch = new Scratch();
        string package = await TestPackages.CreateAsync(scratch.PathOf("mod.package"), [new(BondKey, [1]), new(Stbl, TestPackages.ValidStbl())]);
        string json = MorphCommandTests.WriteJson(scratch, """{ "bones": [ { "bone": "b__Head__" } ] }""");
        string output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("morph", "bonedelta", json, "--key", KeyFormat.Compact(BondKey), "--space", "local",
            "--package", package, "--output", output);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Be($"note: {package} holds {KeyFormat.Compact(BondKey)} already; the output holds the new resource in its place" + Environment.NewLine);
        (await EntriesAsync(output)).Select(e => e.Key).Should().Equal([BondKey, Stbl]);
    }

    private static async Task<string[]> PairAsync(Scratch scratch)
    {
        var (baseObj, morphObj) = await MorphCommandTests.ExportPairAsync(scratch, "obj");
        return [baseObj, morphObj];
    }

    private static string[] DmapPair(Scratch scratch)
    {
        var (baseObj, morphObj) = MorphCommandTests.DmapPair(scratch);
        return [baseObj, morphObj];
    }
}
