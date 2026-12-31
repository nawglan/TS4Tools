using AwesomeAssertions;
using TS4Tools.Cli.Commands;
using TS4Tools.FileTable;
using TS4Tools.Morphs.BlendGeometry;
using TS4Tools.Morphs.BoneDeltas;
using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Deformers;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Morphs.Tests.Deformers;
using TS4Tools.Morphs.Tests.Meshes;
using TS4Tools.Package;
using TS4Tools.Privacy;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.Hashing;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// <c>ts4tools morph</c>. No legacy counterpart: TS4 MorphMaker is a WinForms program and s4pe has no morph tools. Each
/// action runs on made-up meshes, and its result is compared with what the library (TS4Tools.Morphs) builds from the
/// same input. A test that needs a rig of the game gets a temporary game folder through the test seam of the command.
/// </summary>
public class MorphCommandTests
{
    private const uint StblType = 0x220557DA;
    private static readonly ResourceKey GeomA = new(GeomBlock.TypeId, 0, 0xA);
    private static readonly ResourceKey GeomB = new(GeomBlock.TypeId, 0, 0xB);
    private static readonly ResourceKey Stbl = new(StblType, 0, 0x5);

    /// <summary>The formats of a base mesh with no vertex ID entry and one weights entry: the vertex-ID tool adds it.</summary>
    private static readonly uint[] NoIdFormats = [1, 2, 3, 3, 7, 4, 5, 6];

    // ---- help ----

    [Fact]
    public async Task Help_ListsTheCommand_AndTheCommandHelpNamesEveryAction()
    {
        var general = await CliRunner.RunAsync("--help");
        general.Out.Should().Contain("  morph ");

        var help = await CliRunner.RunAsync("morph", "--help");
        help.ExitCode.Should().Be(ExitCodes.Success);
        help.Out.Should().StartWith("Usage: ts4tools morph");
        foreach (var action in new[] { "export-mesh", "add-ids", "bgeo", "dmap", "bonedelta" })
            help.Out.Should().Contain("morph " + action);
        foreach (var rig in new[] { "iuRig", "puRig", "cuRig", "auRig", "suRig", "cdRig", "adRig", "alRig", "ccRig", "acRig", "chRig", "ahRig", "axRig" })
            help.Out.Should().Contain(rig);
        (await CliRunner.RunAsync("help", "morph")).Out.Should().Be(help.Out);
    }

    [Fact]
    public void Help_NamesEveryRigOfTheLibrary()
    {
        // The table of the help lists the rigs of MorphRigs.GetRigName for each species and age.
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var species in new[] { Species.Human, Species.Dog, Species.Cat, Species.SmallDog, Species.Horse, Species.Fox })
        {
            foreach (var age in new[] { AgeGenderFlags.Infant, AgeGenderFlags.Toddler, AgeGenderFlags.Child, AgeGenderFlags.Adult })
                names.Add(MorphRigs.GetRigName(species, age));
        }
        names.Add(MorphRigs.GetRigName(Species.Human, AgeGenderFlags.Adult, werewolf: true));
        foreach (var name in names)
            MorphCommand.Spec.Help.Should().Contain(name + "  ");
    }

    // ---- export-mesh ----

    [Fact]
    public async Task ExportMesh_Obj_WritesWhatTheLibraryWrites_WithVertexIds()
    {
        using var scratch = new Scratch();
        var package = await GeomPackageAsync(scratch.PathOf("in.package"), (GeomA, GeomTestMesh.Triangle()));
        var output = scratch.PathOf("base.obj");

        var run = await CliRunner.RunAsync("morph", "export-mesh", package, output, KeyFormat.Compact(GeomA));

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().BeEmpty();
        run.Out.Should().Be($"Wrote {output}: 1 groups, 3 vertices, 1 triangles, with vertex IDs" + Environment.NewLine);
        var groups = new[] { new GeomMeshGroup("TS4Mesh_lod0", await ReadGeomAsync(package, GeomA)) };
        File.ReadAllBytes(output).Should().Equal(ObjBytes(GeomMeshExporter.ToObj(groups, 0, includeVertexIds: true)));
        File.ReadAllText(output).Should().Contain("#vid 100");
        NoTemporaryFiles(scratch);
    }

    [Fact]
    public async Task ExportMesh_JoinsKeysWithPlus_AndNamesTheGroups()
    {
        using var scratch = new Scratch();
        var package = await GeomPackageAsync(scratch.PathOf("in.package"),
            (GeomA, GeomTestMesh.Triangle()), (GeomB, GeomTestMesh.Triangle(idBase: 200)));
        var a = KeyFormat.Compact(GeomA);
        var b = KeyFormat.Compact(GeomB);

        var run = await CliRunner.RunAsync("morph", "export-mesh", package, scratch.PathOf("default.obj"), a + "+" + b, b, "--uv-set", "1");
        var named = await CliRunner.RunAsync("morph", "export-mesh", package, scratch.PathOf("named.obj"), a + "+" + b, b, "--names", "body,tail");

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        named.ExitCode.Should().Be(ExitCodes.Success, named.Err);
        var blockA = await ReadGeomAsync(package, GeomA);
        var blockB = await ReadGeomAsync(package, GeomB);
        File.ReadAllBytes(scratch.PathOf("default.obj")).Should().Equal(ObjBytes(GeomMeshExporter.ToObj(
            [new GeomMeshGroup("TS4Mesh_lod0", blockA, blockB), new GeomMeshGroup("TS4Mesh_lod1", blockB)], 1, true)));
        using var file = File.OpenRead(scratch.PathOf("named.obj"));
        var obj = ObjReader.Read(file);
        obj.Groups.Select(g => g.Name).Should().Equal("body", "tail");
        obj.Positions.Should().HaveCount(9);
    }

    [Fact]
    public async Task ExportMesh_GeomWithoutIds_WritesANote_UnlessNoVertexIds()
    {
        using var scratch = new Scratch();
        var package = await GeomPackageAsync(scratch.PathOf("in.package"),
            (GeomA, GeomTestMesh.Triangle()), (GeomB, GeomTestMesh.Triangle(usages: NoIdFormats)));

        var run = await CliRunner.RunAsync("morph", "export-mesh", package, scratch.PathOf("a.obj"),
            KeyFormat.Compact(GeomA), KeyFormat.Compact(GeomB));
        var quiet = await CliRunner.RunAsync("morph", "export-mesh", package, scratch.PathOf("b.obj"),
            KeyFormat.Compact(GeomA), KeyFormat.Compact(GeomB), "--no-vertex-ids");

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Be(
            $"note: group 2 ('TS4Mesh_lod1', GEOM {KeyFormat.Compact(GeomB)}) has no vertex IDs, so the OBJ file has no #vid lines; 'morph bgeo' needs them in the base mesh: number the GEOMs with 'morph add-ids' first (--no-vertex-ids leaves out this note)"
            + Environment.NewLine);
        run.Out.Should().EndWith("no vertex IDs" + Environment.NewLine);
        File.ReadAllText(scratch.PathOf("a.obj")).Should().NotContain("#vid");
        quiet.ExitCode.Should().Be(ExitCodes.Success, quiet.Err);
        quiet.Err.Should().BeEmpty();
        File.ReadAllBytes(scratch.PathOf("b.obj")).Should().Equal(File.ReadAllBytes(scratch.PathOf("a.obj")));
    }

    [Fact]
    public async Task ExportMesh_Ms3d_ReadsTheRigFromTheGameFolder_AndWritesWhatTheLibraryWrites()
    {
        using var scratch = new Scratch();
        var package = await GeomPackageAsync(scratch.PathOf("in.package"), (GeomA, GeomTestMesh.Triangle()));
        var install = await GameWithRigAsync(scratch, "auRig");
        var output = scratch.PathOf("base.ms3d");

        var run = await RunWithGameAsync(() => install, "export-mesh", package, output, KeyFormat.Compact(GeomA), "--rig", "auRig");

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Be($"note: rig auRig from the game folder {install.Path} (test)" + Environment.NewLine);
        var rig = new RigResource(MorphRigs.GetRigKey("auRig"), TestRig.Create().Data);
        var groups = new[] { new GeomMeshGroup("TS4Mesh_lod0", await ReadGeomAsync(package, GeomA)) };
        File.ReadAllBytes(output).Should().Equal(Ms3dWriter.Write(GeomMeshExporter.ToMs3d(groups, rig, 0)));
        run.Out.Should().StartWith($"Wrote {output}: 1 groups, 3 vertices, 1 triangles, 3 joints");

        // --game names the folder, and the search for the install does not run.
        var given = await RunWithGameAsync(() => throw new InvalidOperationException("not searched"), "export-mesh", package,
            scratch.PathOf("given.ms3d"), KeyFormat.Compact(GeomA), "--rig", "AURIG", "--game", install.Path);
        given.ExitCode.Should().Be(ExitCodes.Success, given.Err);
        given.Err.Should().Be($"note: rig AURIG from the game folder {install.Path} (--game)" + Environment.NewLine);
        File.ReadAllBytes(scratch.PathOf("given.ms3d")).Should().Equal(File.ReadAllBytes(output));
    }

    [Fact]
    public async Task ExportMesh_Ms3d_NoGameFolder_OrNoRig_IsAnError_AndWritesNothing()
    {
        using var scratch = new Scratch();
        var package = await GeomPackageAsync(scratch.PathOf("in.package"), (GeomA, GeomTestMesh.Triangle()));
        var install = await GameWithRigAsync(scratch, "cuRig");

        var none = await RunWithGameAsync(() => null, "export-mesh", package, scratch.PathOf("a.ms3d"), KeyFormat.Compact(GeomA), "--rig", "auRig");
        var noRig = await RunWithGameAsync(() => install, "export-mesh", package, scratch.PathOf("b.ms3d"), KeyFormat.Compact(GeomA), "--rig", "auRig");

        none.ExitCode.Should().Be(ExitCodes.Failure);
        none.Err.Should().Contain("error: rig auRig: no game folder was found").And.Contain("give --game <folder> or set TS4TOOLS_GAME_DIR");
        noRig.ExitCode.Should().Be(ExitCodes.Failure);
        noRig.Err.Should().Be(
            $"error: the game has no rig auRig ({KeyFormat.Compact(MorphRigs.GetRigKey("auRig"))}) in the game folder {install.Path} (test)" + Environment.NewLine);
        File.Exists(scratch.PathOf("a.ms3d")).Should().BeFalse();
        File.Exists(scratch.PathOf("b.ms3d")).Should().BeFalse();
        NoTemporaryFiles(scratch);
    }

    [Fact]
    public async Task ExportMesh_UnreadablePackageInTheGameFolder_GetsAWarning_AndTheSearchGoesOn()
    {
        using var scratch = new Scratch();
        var package = await GeomPackageAsync(scratch.PathOf("in.package"), (GeomA, GeomTestMesh.Triangle()));
        var install = await GameWithRigAsync(scratch, "auRig");
        var junk = Path.Combine(install.Path, "Data", "Client", "ClientDeltaBuild0.package");
        await File.WriteAllBytesAsync(junk, [1, 2, 3, 4]);

        var run = await RunWithGameAsync(() => install, "export-mesh", package, scratch.PathOf("a.ms3d"), KeyFormat.Compact(GeomA), "--rig", "auRig");

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().StartWith($"warning: {junk}: not a valid package, skipped: ");
    }

    [Theory]
    [InlineData("out.txt", "--rig", "auRig")]
    [InlineData("out.ms3d")]
    [InlineData("out.obj", "--rig", "auRig")]
    [InlineData("out.ms3d", "--rig", "auRig", "--no-vertex-ids")]
    [InlineData("out.obj", "--names", "a,b")]
    [InlineData("out.obj", "--uv-set", "-1")]
    [InlineData("out.obj", "--uv-set", "x")]
    [InlineData("out.obj", "--game", "/tmp")]
    [InlineData("out.obj", "--output", "x.package")]
    [InlineData("out.obj", "--mirror")]
    public async Task ExportMesh_BadCommandLine_IsAUsageError(params string[] tail)
    {
        using var scratch = new Scratch();
        var run = await CliRunner.RunAsync(["morph", "export-mesh", scratch.PathOf("in.package"), scratch.PathOf(tail[0]),
            KeyFormat.Compact(GeomA), .. tail[1..]]);
        run.ExitCode.Should().Be(ExitCodes.Usage, run.Err);
        run.Err.Should().StartWith("error: ");
    }

    [Fact]
    public async Task ExportMesh_GroupArguments_AreChecked()
    {
        using var scratch = new Scratch();
        string a = KeyFormat.Compact(GeomA);
        var empty = await CliRunner.RunAsync("morph", "export-mesh", "in.package", scratch.PathOf("o.obj"), a + "+");
        var five = await CliRunner.RunAsync("morph", "export-mesh", "in.package", scratch.PathOf("o.obj"), a, a, a, a, a);
        var bad = await CliRunner.RunAsync("morph", "export-mesh", "in.package", scratch.PathOf("o.obj"), "nokey");

        empty.ExitCode.Should().Be(ExitCodes.Usage);
        empty.Err.Should().Contain($"the group '{a}+' has an empty key");
        five.ExitCode.Should().Be(ExitCodes.Usage);
        five.Err.Should().Contain("5 groups need --names");
        bad.ExitCode.Should().Be(ExitCodes.Usage);
        bad.Err.Should().Contain("invalid resource key 'nokey'");
    }

    [Fact]
    public async Task ExportMesh_KeyThatIsNoGeom_NamesTheKey()
    {
        using var scratch = new Scratch();
        var package = await TestPackages.CreateAsync(scratch.PathOf("in.package"),
        [
            new(Stbl, TestPackages.ValidStbl()),
            new(GeomB, TestPackages.ValidStbl()),
        ]);

        var missing = await CliRunner.RunAsync("morph", "export-mesh", package, scratch.PathOf("a.obj"), KeyFormat.Compact(GeomA));
        var wrongType = await CliRunner.RunAsync("morph", "export-mesh", package, scratch.PathOf("a.obj"), KeyFormat.Compact(Stbl));
        var junk = await CliRunner.RunAsync("morph", "export-mesh", package, scratch.PathOf("a.obj"), KeyFormat.Compact(GeomB));

        missing.ExitCode.Should().Be(ExitCodes.Failure);
        missing.Err.Should().Be($"error: GEOM {KeyFormat.Compact(GeomA)} not found in {package}" + Environment.NewLine);
        wrongType.ExitCode.Should().Be(ExitCodes.Failure);
        wrongType.Err.Should().Be($"error: {KeyFormat.Compact(Stbl)} is not a GEOM key (type 0x015A1849)" + Environment.NewLine);
        junk.ExitCode.Should().Be(ExitCodes.Failure);
        junk.Err.Should().StartWith($"error: GEOM {KeyFormat.Compact(GeomB)} in {package} is not an RCOL with one GEOM chunk");
        File.Exists(scratch.PathOf("a.obj")).Should().BeFalse();
    }

    // ---- add-ids ----

    [Fact]
    public async Task AddIds_NumbersEachGeomInOrder_KeepsTheRest_AndExportWritesTheIds()
    {
        using var scratch = new Scratch();
        var package = await GeomPackageAsync(scratch.PathOf("in.package"),
            (GeomA, GeomTestMesh.Triangle(usages: NoIdFormats)), (GeomB, GeomTestMesh.Triangle()));
        await AddStblAsync(package);
        var before = File.ReadAllBytes(package);
        var output = scratch.PathOf("numbered.package");

        var run = await CliRunner.RunAsync("morph", "add-ids", package, KeyFormat.Compact(GeomB), KeyFormat.Compact(GeomA),
            "--output", output, "--start", "10");

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Out.Should().Be(string.Join(Environment.NewLine,
            $"{KeyFormat.Compact(GeomB)}: IDs 10 to 12",
            $"{KeyFormat.Compact(GeomA)}: IDs 13 to 15",
            $"Wrote {output}: 2 GEOMs numbered, next free ID 16") + Environment.NewLine);
        File.ReadAllBytes(package).Should().Equal(before);

        // The library gives the same GEOMs.
        var a = await ReadGeomResourceAsync(package, GeomA);
        var b = await ReadGeomResourceAsync(package, GeomB);
        GeomVertexIds.AddIdNumbers((GeomBlock)b.Chunks[0].Block, 10).Should().Be(13);
        GeomVertexIds.AddIdNumbers((GeomBlock)a.Chunks[0].Block, 13).Should().Be(16);
        var written = await ReadAllAsync(output);
        written.Keys.Should().BeEquivalentTo([GeomA, GeomB, Stbl]);
        written[GeomA].Should().Equal(a.Data.ToArray());
        written[GeomB].Should().Equal(b.Data.ToArray());
        written[Stbl].Should().Equal(TestPackages.ValidStbl());

        var export = await CliRunner.RunAsync("morph", "export-mesh", output, scratch.PathOf("a.obj"), KeyFormat.Compact(GeomA));
        export.ExitCode.Should().Be(ExitCodes.Success, export.Err);
        File.ReadAllLines(scratch.PathOf("a.obj")).Where(l => l.StartsWith("#vid", StringComparison.Ordinal))
            .Should().Equal("#vid 13", "#vid 14", "#vid 15");
    }

    [Fact]
    public async Task AddIds_RefusedGeom_StopsTheRunBeforeAnythingIsWritten()
    {
        using var scratch = new Scratch();
        // Position, normal and vertex ID: a morph mesh, which the tool refuses.
        var package = await GeomPackageAsync(scratch.PathOf("in.package"),
            (GeomA, GeomTestMesh.Triangle(usages: NoIdFormats)), (GeomB, GeomTestMesh.Triangle(usages: [1, 2, 10])));
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("morph", "add-ids", package, KeyFormat.Compact(GeomA), KeyFormat.Compact(GeomB), "--output", output);

        run.ExitCode.Should().Be(ExitCodes.Failure);
        var geom = await ReadGeomAsync(package, GeomB);
        run.Err.Should().Be($"error: GEOM {KeyFormat.Compact(GeomB)}: {geom.DescribeVertexIdState()}" + Environment.NewLine);
        run.Out.Should().BeEmpty();
        File.Exists(output).Should().BeFalse();
        NoTemporaryFiles(scratch);
    }

    [Fact]
    public async Task AddIds_BadCommandLines()
    {
        using var scratch = new Scratch();
        var package = await GeomPackageAsync(scratch.PathOf("in.package"), (GeomA, GeomTestMesh.Triangle(usages: NoIdFormats)));
        string a = KeyFormat.Compact(GeomA);
        File.WriteAllText(scratch.PathOf("exists.package"), "x");

        var twice = await CliRunner.RunAsync("morph", "add-ids", package, a, a, "--output", scratch.PathOf("o.package"));
        var noOutput = await CliRunner.RunAsync("morph", "add-ids", package, a);
        var same = await CliRunner.RunAsync("morph", "add-ids", package, a, "--output", package, "--force");
        var exists = await CliRunner.RunAsync("morph", "add-ids", package, a, "--output", scratch.PathOf("exists.package"));
        var negative = await CliRunner.RunAsync("morph", "add-ids", package, a, "--output", scratch.PathOf("o.package"), "--start", "-1");
        var folder = await CliRunner.RunAsync("morph", "add-ids", package, a, "--output", scratch.Root);

        twice.ExitCode.Should().Be(ExitCodes.Usage);
        twice.Err.Should().Contain($"the GEOM {a} is given more than once");
        noOutput.ExitCode.Should().Be(ExitCodes.Usage);
        noOutput.Err.Should().Contain("'morph add-ids' needs --output <new.package>");
        same.ExitCode.Should().Be(ExitCodes.Usage);
        same.Err.Should().Contain("--output is the same file as");
        exists.ExitCode.Should().Be(ExitCodes.Failure);
        exists.Err.Should().Contain("output exists:").And.Contain("--force");
        File.ReadAllText(scratch.PathOf("exists.package")).Should().Be("x");
        negative.ExitCode.Should().Be(ExitCodes.Usage);
        folder.ExitCode.Should().Be(ExitCodes.Failure);
        folder.Err.Should().Contain("the output is a folder");
    }

    // ---- bgeo ----

    [Fact]
    public async Task Bgeo_FromObjFilesOfExportMesh_EqualsTheLibrary()
    {
        using var scratch = new Scratch();
        var (baseObj, morphObj) = await ExportPairAsync(scratch, "obj");
        var output = scratch.PathOf("morph.package");

        var run = await CliRunner.RunAsync("morph", "bgeo", baseObj, morphObj, "--name", "MyMod_LongNose", "--output", output);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        var key = new ResourceKey(BlendGeometryResource.TypeId, 0, FnvHash.Fnv64Lower("mymod_longnose") | 0x8000000000000000UL);
        var expected = await BlendGeometryBuilder.BuildAsync(Import(baseObj), Import(morphObj), new BlendGeometryBuildOptions("MyMod_LongNose"));
        expected.Key.Should().Be(key);
        run.Out.Should().Be($"Wrote {output}: {KeyFormat.Compact(key)}, 1 LODs, {expected.Vectors.Count} vectors" + Environment.NewLine);
        var written = await ReadAllAsync(output);
        written.Keys.Should().Equal(key);
        written[key].Should().Equal(expected.Data.ToArray());
        new BlendGeometryResource(key, written[key]).Vectors.Should().NotBeEmpty();
        await using var opened = await DbpfPackage.OpenAsync(output, readWrite: false);
        opened.Find(key)!.CompressionType.Should().Be(0x5A42);
    }

    [Fact]
    public async Task Bgeo_FromMs3dFiles_WithMirrorAndIgnoreNormals_EqualsTheLibrary()
    {
        using var scratch = new Scratch();
        var (baseFile, morphFile) = await ExportPairAsync(scratch, "ms3d");
        var output = scratch.PathOf("morph.package");

        var run = await CliRunner.RunAsync("morph", "bgeo", baseFile, morphFile, "--name", "m", "--output", output, "--mirror", "--ignore-normals");

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        var expected = await BlendGeometryBuilder.BuildAsync(Import(baseFile), Import(morphFile),
            new BlendGeometryBuildOptions("m") { MirrorRightToLeft = true, IgnoreNormals = true });
        (await ReadAllAsync(output))[expected.Key].Should().Equal(expected.Data.ToArray());
    }

    [Fact]
    public async Task Bgeo_WithPackage_KeepsTheOtherResources_ReplacesTheSameKey_AndLeavesThePackageAsItWas()
    {
        using var scratch = new Scratch();
        var (baseObj, morphObj) = await ExportPairAsync(scratch, "obj");
        var key = new ResourceKey(BlendGeometryResource.TypeId, 0, FnvHash.Fnv64Lower("m") | 0x8000000000000000UL);
        var package = await TestPackages.CreateAsync(scratch.PathOf("mod.package"),
            [new(Stbl, TestPackages.ValidStbl()), new(key, [1, 2, 3])]);
        var before = File.ReadAllBytes(package);
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("morph", "bgeo", baseObj, morphObj, "--name", "m", "--output", output, "--package", package);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Be($"note: {package} holds {KeyFormat.Compact(key)} already; the output holds the new resource in its place" + Environment.NewLine);
        File.ReadAllBytes(package).Should().Equal(before);
        var written = await ReadAllAsync(output);
        written[Stbl].Should().Equal(TestPackages.ValidStbl());
        written[key].Should().Equal((await BlendGeometryBuilder.BuildAsync(Import(baseObj), Import(morphObj),
            new BlendGeometryBuildOptions("m"))).Data.ToArray());

        var into = await CliRunner.RunAsync("morph", "bgeo", baseObj, morphObj, "--name", "m", "--output", package, "--package", package, "--force");
        into.ExitCode.Should().Be(ExitCodes.Usage);
        into.Err.Should().Contain("--output is the same file as");
        var overMesh = await CliRunner.RunAsync("morph", "bgeo", baseObj, morphObj, "--name", "m", "--output", baseObj, "--force");
        overMesh.ExitCode.Should().Be(ExitCodes.Usage);
        overMesh.Err.Should().Contain($"the output is the same file as the input {baseObj}");
    }

    [Fact]
    public async Task Bgeo_OtherNumberOfGroups_GivesTheSentenceOfTheLibrary_AndLeavesNoFile()
    {
        using var scratch = new Scratch();
        var package = await GeomPackageAsync(scratch.PathOf("in.package"), (GeomA, GeomTestMesh.Triangle()));
        string a = KeyFormat.Compact(GeomA);
        (await CliRunner.RunAsync("morph", "export-mesh", package, scratch.PathOf("base.obj"), a, a)).ExitCode.Should().Be(0);
        (await CliRunner.RunAsync("morph", "export-mesh", package, scratch.PathOf("morph.obj"), a)).ExitCode.Should().Be(0);
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("morph", "bgeo", scratch.PathOf("base.obj"), scratch.PathOf("morph.obj"), "--name", "m", "--output", output);

        var sentence = await Assert.ThrowsAsync<MorphBuildException>(() => BlendGeometryBuilder.BuildAsync(
            Import(scratch.PathOf("base.obj")), Import(scratch.PathOf("morph.obj")), new BlendGeometryBuildOptions("m")));
        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Be("error: " + sentence.Message + Environment.NewLine);
        File.Exists(output).Should().BeFalse();
        NoTemporaryFiles(scratch);
    }

    [Fact]
    public async Task Bgeo_BadFilesAndNames()
    {
        using var scratch = new Scratch();
        var (baseObj, _) = await ExportPairAsync(scratch, "obj");
        File.WriteAllText(scratch.PathOf("bad.obj"), "v 1 2 3\nf 1 2 9\n");
        File.WriteAllBytes(scratch.PathOf("bad.ms3d"), [.. "MS3D000000"u8, 9, 0, 0, 0]);

        var badObj = await CliRunner.RunAsync("morph", "bgeo", baseObj, scratch.PathOf("bad.obj"), "--name", "m", "--output", scratch.PathOf("o.package"));
        var badMs3d = await CliRunner.RunAsync("morph", "bgeo", baseObj, scratch.PathOf("bad.ms3d"), "--name", "m", "--output", scratch.PathOf("o.package"));
        var missing = await CliRunner.RunAsync("morph", "bgeo", baseObj, scratch.PathOf("none.obj"), "--name", "m", "--output", scratch.PathOf("o.package"));
        var wide = await CliRunner.RunAsync("morph", "bgeo", baseObj, baseObj, "--name", "naïve", "--output", scratch.PathOf("o.package"));
        var blank = await CliRunner.RunAsync("morph", "bgeo", baseObj, baseObj, "--name", " ", "--output", scratch.PathOf("o.package"));
        var noName = await CliRunner.RunAsync("morph", "bgeo", baseObj, baseObj, "--output", scratch.PathOf("o.package"));
        var noOutput = await CliRunner.RunAsync("morph", "bgeo", baseObj, baseObj, "--name", "m");

        badObj.ExitCode.Should().Be(ExitCodes.Failure);
        badObj.Err.Should().StartWith($"error: {scratch.PathOf("bad.obj")}: OBJ line 2: ");
        badMs3d.ExitCode.Should().Be(ExitCodes.Failure);
        badMs3d.Err.Should().StartWith($"error: {scratch.PathOf("bad.ms3d")}: MS3D file cannot be read: ").And.Contain("(offset 10)");
        missing.ExitCode.Should().Be(ExitCodes.Failure);
        missing.Err.Should().Contain("file not found");
        wide.ExitCode.Should().Be(ExitCodes.Usage);
        wide.Err.Should().StartWith("error: --name: The name of a blend geometry has the char U+00EF at char index 2.").And.NotContain("(Parameter");
        blank.ExitCode.Should().Be(ExitCodes.Usage);
        noName.ExitCode.Should().Be(ExitCodes.Usage);
        noName.Err.Should().Contain("'morph bgeo' needs --name <name>");
        noOutput.ExitCode.Should().Be(ExitCodes.Usage);
        File.Exists(scratch.PathOf("o.package")).Should().BeFalse();
    }

    // ---- dmap ----

    [Fact]
    public async Task Dmap_WithName_HasTheKeysOfMorphMaker_AndEqualsTheLibraryWithTheDefaultsOfMorphMaker()
    {
        using var scratch = new Scratch();
        var (baseObj, morphObj) = DmapPair(scratch);
        var output = scratch.PathOf("maps.package");

        var run = await CliRunner.RunAsync("morph", "dmap", baseObj, morphObj, "--name", "MyMod_Belly", "--output", output, "--size", "DRAFT");

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        // EditPackage.cs lines 485-500 of MorphMaker: FNV64 of the lower-case "<name>_Shape" and "<name>_Normals", high bit set.
        var shape = new ResourceKey(DeformerMapResource.TypeId, 0, FnvHash.Fnv64Lower("mymod_belly_shape") | 0x8000000000000000UL);
        var normals = new ResourceKey(DeformerMapResource.TypeId, 0, FnvHash.Fnv64Lower("mymod_belly_normals") | 0x8000000000000000UL);
        var expected = await DeformerMapBuilder.BuildAsync(new DeformerMapBuildOptions
        {
            SkinBase = ReadObj(baseObj),
            SkinMorph = ReadObj(morphObj),
            Species = Species.Human,
            AgeGender = AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult | AgeGenderFlags.Adult | AgeGenderFlags.Elder | AgeGenderFlags.Female,
            Physique = Physiques.Ignore,
            Size = DeformerMapSize.Draft,
            RobeIsCopyOfSkin = true,
            Compress = true,
            ShapeKey = shape,
            NormalsKey = normals,
        });
        var written = await ReadAllAsync(output);
        written.Keys.Should().BeEquivalentTo([shape, normals]);
        written[shape].Should().Equal(expected.Shape.Data.ToArray());
        written[normals].Should().Equal(expected.Normals.Data.ToArray());
        new DeformerMapResource(shape, written[shape]).Physique.Should().Be(Physiques.Ignore);
        run.Out.Should().Be($"Wrote {output}: {KeyFormat.Compact(shape)} (shape), {KeyFormat.Compact(normals)} (normals), Human, draft size" + Environment.NewLine);
    }

    [Fact]
    public async Task Dmap_WithKeysAndOptions_EqualsTheLibrary()
    {
        using var scratch = new Scratch();
        var (baseObj, morphObj) = DmapPair(scratch);
        var output = scratch.PathOf("maps.package");
        var shape = new ResourceKey(DeformerMapResource.TypeId, 1, 0x11);
        var normals = new ResourceKey(DeformerMapResource.TypeId, 1, 0x22);

        var run = await CliRunner.RunAsync("morph", "dmap", baseObj, morphObj, "--shape-key", KeyFormat.Compact(shape),
            "--normals-key", KeyFormat.Compact(normals), "--output", output, "--species", "smalldog", "--age-gender", "child, Male",
            "--physique", "HEAVY", "--size", "draft", "--ignore-normals", "--no-robe-copy-of-skin", "--no-compress");

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        var expected = await DeformerMapBuilder.BuildAsync(new DeformerMapBuildOptions
        {
            SkinBase = ReadObj(baseObj),
            SkinMorph = ReadObj(morphObj),
            Species = Species.SmallDog,
            AgeGender = AgeGenderFlags.Child | AgeGenderFlags.Male,
            Physique = Physiques.Heavy,
            Size = DeformerMapSize.Draft,
            IgnoreNormals = true,
            ShapeKey = shape,
            NormalsKey = normals,
        });
        var written = await ReadAllAsync(output);
        written[shape].Should().Equal(expected.Shape.Data.ToArray());
        written[normals].Should().Equal(expected.Normals.Data.ToArray());
    }

    [Fact]
    public async Task Dmap_WithRobeMeshes_EqualsTheLibrary()
    {
        using var scratch = new Scratch();
        var (baseObj, morphObj) = DmapPair(scratch);
        var output = scratch.PathOf("maps.package");

        var run = await CliRunner.RunAsync("morph", "dmap", baseObj, morphObj, "--name", "r", "--output", output, "--size", "draft",
            "--robe-base", baseObj, "--robe-morph", morphObj);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        var shape = new ResourceKey(DeformerMapResource.TypeId, 0, FnvHash.Fnv64Lower("r_shape") | 0x8000000000000000UL);
        var expected = await DeformerMapBuilder.BuildAsync(new DeformerMapBuildOptions
        {
            SkinBase = ReadObj(baseObj),
            SkinMorph = ReadObj(morphObj),
            RobeBase = ReadObj(baseObj),
            RobeMorph = ReadObj(morphObj),
            AgeGender = AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult | AgeGenderFlags.Adult | AgeGenderFlags.Elder | AgeGenderFlags.Female,
            Physique = Physiques.Ignore,
            Size = DeformerMapSize.Draft,
            RobeIsCopyOfSkin = true,
            Compress = true,
            ShapeKey = shape,
            NormalsKey = new ResourceKey(DeformerMapResource.TypeId, 0, FnvHash.Fnv64Lower("r_normals") | 0x8000000000000000UL),
        });
        (await ReadAllAsync(output))[shape].Should().Equal(expected.Shape.Data.ToArray());
    }

    [Theory]
    [InlineData("give --name or --shape-key and --normals-key, not both", "--name", "m", "--shape-key", "DB43E069:00000000:0000000000000001")]
    [InlineData("needs --name <name>, or both --shape-key", "--shape-key", "DB43E069:00000000:0000000000000001")]
    [InlineData("needs --name <name>, or both --shape-key")]
    [InlineData("is not a deformer map key (type 0xDB43E069)", "--shape-key", "220557DA:00000000:0000000000000001", "--normals-key", "DB43E069:00000000:0000000000000002")]
    [InlineData("are the same key", "--shape-key", "DB43E069:00000000:0000000000000001", "--normals-key", "DB43E069:00000000:0000000000000001")]
    [InlineData("--species: 'fox' is not a name of Human, Dog, Cat, SmallDog, Horse", "--name", "m", "--species", "fox")]
    [InlineData("--age-gender: 'old' is not a name of Baby, Toddler, Child, Teen, YoungAdult, Adult, Elder, Infant, Male, Female", "--name", "m", "--age-gender", "adult,old")]
    [InlineData("--physique: 'slim' is not a name of Heavy", "--name", "m", "--physique", "slim")]
    [InlineData("--size must be draft or final", "--name", "m", "--size", "large")]
    [InlineData("give both --robe-base and --robe-morph, or neither", "--name", "m", "--robe-base", "r.obj")]
    [InlineData("--no-robe-copy-of-skin is for maps with no robe meshes", "--name", "m", "--robe-base", "r.obj", "--robe-morph", "r.obj", "--no-robe-copy-of-skin")]
    [InlineData("option --mirror is not used by 'morph dmap'", "--name", "m", "--mirror")]
    public async Task Dmap_BadCommandLine_IsAUsageError(string message, params string[] options)
    {
        using var scratch = new Scratch();
        var run = await CliRunner.RunAsync(["morph", "dmap", "a.obj", "b.obj", "--output", scratch.PathOf("o.package"), .. options]);
        run.ExitCode.Should().Be(ExitCodes.Usage, run.Err);
        run.Err.Should().Contain(message);
    }

    [Fact]
    public async Task Dmap_Ms3dFile_IsAnError()
    {
        using var scratch = new Scratch();
        var (baseFile, _) = await ExportPairAsync(scratch, "ms3d");
        var run = await CliRunner.RunAsync("morph", "dmap", baseFile, baseFile, "--name", "m", "--output", scratch.PathOf("o.package"));
        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Be($"error: {baseFile} is an MS3D file, and 'morph dmap' reads OBJ files only" + Environment.NewLine);
    }

    // ---- bonedelta ----

    [Fact]
    public async Task BoneDelta_LocalSpace_EqualsTheLibrary()
    {
        using var scratch = new Scratch();
        var json = WriteJson(scratch, """
            { "bones": [
              { "bone": "b__Head__", "offset": [0, 0.02, 0], "rotation": [5, 0, 10] },
              { "hash": "0x1234abcd", "scale": [0.1, 0.2, 0.3] },
              { "hash": 42 }
            ] }
            """);
        var output = scratch.PathOf("bond.package");

        var run = await CliRunner.RunAsync("morph", "bonedelta", json, "--name", "MyMod_Head", "--output", output, "--space", "LOCAL", "--unit", "degrees");

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        BoneEdit[] edits =
        [
            new() { BoneHash = BoneDeltaBuilder.BoneHash("b__Head__"), OffsetY = 0.02, RotationX = 5, RotationZ = 10 },
            new() { BoneHash = 0x1234ABCD, ScaleX = 0.1, ScaleY = 0.2, ScaleZ = 0.3 },
            new() { BoneHash = 42 },
        ];
        var expected = BoneDeltaBuilder.Build("MyMod_Head",
            edits.Select(e => BoneDeltaBuilder.ToAdjustment(e, BoneAngleUnit.Degrees, BoneSpace.Local, null)));
        expected.Key.Instance.Should().Be(FnvHash.Fnv64Lower("mymod_head") | 0x8000000000000000UL);
        var written = await ReadAllAsync(output);
        written.Keys.Should().Equal(expected.Key);
        written[expected.Key].Should().Equal(expected.Data.ToArray());
        ((BondBlock)new RcolResource(expected.Key, written[expected.Key]).Chunks[0].Block).Adjustments.Should().HaveCount(3);
        run.Out.Should().Be($"Wrote {output}: {KeyFormat.Compact(expected.Key)}, 3 adjustments" + Environment.NewLine);
    }

    [Fact]
    public async Task BoneDelta_GlobalSpace_ByDefault_TurnsByTheRig_AndWarnsForABoneThatTheRigDoesNotHold()
    {
        using var scratch = new Scratch();
        var install = await GameWithRigAsync(scratch, "cuRig");
        var json = WriteJson(scratch, """{ "bones": [ { "bone": "b__Head__", "offset": [0, 0.5, 0], "rotation": [0.1, 0, 0] }, { "bone": "b__Tail__", "offset": [1, 0, 0] } ] }""");
        var output = scratch.PathOf("bond.package");

        var run = await RunWithGameAsync(() => install, "bonedelta", json, "--name", "n", "--output", output, "--rig", "cuRig");

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Be(string.Join(Environment.NewLine,
            $"note: rig cuRig from the game folder {install.Path} (test)",
            "warning: bone entry 2 ('b__Tail__'): the rig cuRig has no such bone, so the values are not turned (no rotation)") + Environment.NewLine);
        var rig = new RigResource(MorphRigs.GetRigKey("cuRig"), TestRig.Create().Data);
        BoneEdit[] edits =
        [
            new() { BoneHash = BoneDeltaBuilder.BoneHash("b__Head__"), OffsetY = 0.5, RotationX = 0.1 },
            new() { BoneHash = BoneDeltaBuilder.BoneHash("b__Tail__"), OffsetX = 1 },
        ];
        var expected = BoneDeltaBuilder.Build("n", edits.Select(e => BoneDeltaBuilder.ToAdjustment(e, BoneAngleUnit.Radians, BoneSpace.Global, rig)));
        (await ReadAllAsync(output))[expected.Key].Should().Equal(expected.Data.ToArray());
        // The global result differs from the local one: the rig turned the values.
        var local = BoneDeltaBuilder.Build("n", edits.Select(e => BoneDeltaBuilder.ToAdjustment(e, BoneAngleUnit.Radians, BoneSpace.Local, null)));
        expected.Data.ToArray().Should().NotEqual(local.Data.ToArray());
    }

    [Theory]
    [InlineData("--space global (the default, as in TS4 MorphMaker) needs --rig <name>")]
    [InlineData("--rig is for --space global", "--space", "local", "--rig", "auRig")]
    [InlineData("--game is read only with --rig", "--space", "local", "--game", "/tmp")]
    [InlineData("--unit must be degrees or radians", "--space", "local", "--unit", "grad")]
    [InlineData("--space must be local or global", "--space", "world")]
    [InlineData("option --start is not used by 'morph bonedelta'", "--space", "local", "--start", "1")]
    public async Task BoneDelta_BadCommandLine_IsAUsageError(string message, params string[] options)
    {
        using var scratch = new Scratch();
        var run = await CliRunner.RunAsync(["morph", "bonedelta", "e.json", "--name", "n", "--output", scratch.PathOf("o.package"), .. options]);
        run.ExitCode.Should().Be(ExitCodes.Usage, run.Err);
        run.Err.Should().Contain(message);
    }

    [Theory]
    [InlineData("[]", "the file must hold one JSON object with the property \"bones\"")]
    [InlineData("{}", "the file has no property \"bones\"")]
    [InlineData("{ \"bones\": [] }", "\"bones\" has no bone")]
    [InlineData("{ \"bones\": {} }", "\"bones\" must be an array of objects")]
    [InlineData("{ \"bones\": [], \"x\": 1 }", "the file has the property \"x\"; the only property is \"bones\"")]
    [InlineData("{ \"bones\": [], \"bones\": [] }", "the file has the property \"bones\" more than once")]
    [InlineData("{ \"bones\": [ 1 ] }", "bone entry 1: an entry of \"bones\" must be an object")]
    [InlineData("{ \"bones\": [ { \"offset\": [0, 0, 0] } ] }", "bone entry 1: give \"bone\" (a name) or \"hash\", exactly one of them")]
    [InlineData("{ \"bones\": [ { \"bone\": \"a\", \"hash\": 1 } ] }", "bone entry 1: give \"bone\" (a name) or \"hash\", exactly one of them")]
    [InlineData("{ \"bones\": [ { \"bone\": \"a\" }, { \"bone\": \"a\", \"bone\": \"b\" } ] }", "bone entry 2: the property \"bone\" is given more than once")]
    [InlineData("{ \"bones\": [ { \"bone\": \"a\", \"size\": 1 } ] }", "bone entry 1: the property \"size\" is not known")]
    [InlineData("{ \"bones\": [ { \"bone\": 7 } ] }", "bone entry 1: \"bone\" must be a text, the bone name")]
    [InlineData("{ \"bones\": [ { \"bone\": \"\" } ] }", "bone entry 1: \"bone\" is empty")]
    [InlineData("{ \"bones\": [ { \"hash\": -1 } ] }", "bone entry 1: \"hash\" must be a number from 0 to 4294967295")]
    [InlineData("{ \"bones\": [ { \"hash\": \"12\" } ] }", "bone entry 1: \"hash\" must be a number from 0 to 4294967295")]
    [InlineData("{ \"bones\": [ { \"hash\": \"0x123456789\" } ] }", "bone entry 1: \"hash\" must be a number from 0 to 4294967295")]
    [InlineData("{ \"bones\": [ { \"bone\": \"a\", \"offset\": [0, 0] } ] }", "bone entry 1: \"offset\" must be an array of 3 numbers, and it has 2")]
    [InlineData("{ \"bones\": [ { \"bone\": \"a\", \"scale\": [0, 0, 0, 0] } ] }", "bone entry 1: \"scale\" must be an array of 3 numbers, and it has more")]
    [InlineData("{ \"bones\": [ { \"bone\": \"a\", \"rotation\": [0, \"1\", 0] } ] }", "bone entry 1: \"rotation\" must be an array of 3 numbers")]
    [InlineData("{ \"bones\": [ { \"bone\": \"a\", \"rotation\": 1 } ] }", "bone entry 1: \"rotation\" must be an array of 3 numbers")]
    [InlineData("{ \"bones\": [ { \"bone\": \"a\", \"offset\": [1e999, 0, 0] } ] }", "bone entry 1: \"offset\" has a number that is too large for a double")]
    [InlineData("{ \"bones\": [ { \"bone\": \"b__Head__\" }, { \"hash\": 261599771 } ] }", "bone entry 2 (hash 0x0F97B21B): the bone of bone entry 1 again (the same hash)")]
    [InlineData("{ \"bones\": [ { \"bone\": \"a\" } ], }", "not valid JSON")]
    [InlineData("{ \"bones\": [ { \"bone\": \"a\" } ] } x", "not valid JSON")]
    [InlineData("{ \"bones\": [ { \"bone\": \"a\" } ] // c\n}", "not valid JSON")]
    [InlineData("{ \"bones\": [ ", "not valid JSON")]
    public async Task BoneDelta_BadFile_NamesTheEntryAndTheProperty_AndWritesNothing(string json, string message)
    {
        using var scratch = new Scratch();
        var file = WriteJson(scratch, json);
        var output = scratch.PathOf("o.package");

        var run = await CliRunner.RunAsync("morph", "bonedelta", file, "--name", "n", "--output", output, "--space", "local");

        run.ExitCode.Should().Be(ExitCodes.Failure, run.Err);
        run.Err.Should().StartWith($"error: {file}: ").And.Contain(message);
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void BoneHash_OfTheDuplicateCase_IsTheHashOfTheName() =>
        // The duplicate case of the theory above gives the hash of b__Head__ as a number.
        BoneDeltaBuilder.BoneHash("b__Head__").Should().Be(261599771);

    [Fact]
    public async Task BoneDelta_MoreBonesThanABondHolds_IsAnError_AndAFileWithTheMostIsTaken()
    {
        using var scratch = new Scratch();
        string Bones(int count) => "{ \"bones\": [" + string.Join(",", Enumerable.Range(0, count).Select(i => $"{{\"hash\":{i}}}")) + "] }";
        var tooMany = WriteJson(scratch, Bones(10001), "many.json");
        var most = WriteJson(scratch, Bones(10000), "most.json");

        var run = await CliRunner.RunAsync("morph", "bonedelta", tooMany, "--name", "n", "--output", scratch.PathOf("a.package"), "--space", "local");
        var ok = await CliRunner.RunAsync("morph", "bonedelta", most, "--name", "n", "--output", scratch.PathOf("b.package"), "--space", "local");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Contain("bone entry 10001: \"bones\" has more than 10000 bones, the most that a BOND holds");
        ok.ExitCode.Should().Be(ExitCodes.Success, ok.Err);
        ok.Out.Should().Contain("10000 adjustments");
    }

    [Fact]
    public async Task BoneDelta_TooLargeFile_IsRefusedBeforeItIsRead()
    {
        using var scratch = new Scratch();
        var file = scratch.PathOf("big.json");
        await using (var stream = File.Create(file))
            stream.SetLength(MorphBoneFile.MaxFileBytes + 1);

        var run = await CliRunner.RunAsync("morph", "bonedelta", file, "--name", "n", "--output", scratch.PathOf("o.package"), "--space", "local");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Contain("16777217 bytes is more than the 16777216 bytes of a bone file");
    }

    [Fact]
    public void BoneFile_TakesAByteOrderMark()
    {
        var bones = MorphBoneFile.Parse([0xEF, 0xBB, 0xBF, .. """{ "bones": [ { "hash": 1 } ] }"""u8]);
        bones.Should().ContainSingle().Which.Label.Should().Be("bone entry 1 (hash 0x00000001)");
    }

    // ---- shared ----

    [Fact]
    public async Task Cancel_BeforeTheRun_EndsWithCancelled_AndWritesNoFile()
    {
        using var scratch = new Scratch();
        var (baseObj, morphObj) = await ExportPairAsync(scratch, "obj");
        var output = scratch.PathOf("o.package");
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int code = await CliApp.RunAsync(["morph", "bgeo", baseObj, morphObj, "--name", "m", "--output", output], stdout, stderr,
            PathRedactor.None, cancellationToken: cancel.Token);

        code.Should().Be(ExitCodes.Failure);
        stderr.ToString().Should().Be("error: cancelled" + Environment.NewLine);
        File.Exists(output).Should().BeFalse();
        NoTemporaryFiles(scratch);
    }

    [Fact]
    public async Task Cancel_DuringTheRun_WritesNoFile()
    {
        using var scratch = new Scratch();
        var package = await GeomPackageAsync(scratch.PathOf("in.package"), (GeomA, GeomTestMesh.Triangle()));
        var install = await GameWithRigAsync(scratch, "auRig");
        var json = WriteJson(scratch, """{ "bones": [ { "bone": "b__Head__" } ] }""");
        using var cancel = new CancellationTokenSource();
        // The search for the game install runs after the checks of the output and before the write: cancel there.
        GameInstall? Cancel()
        {
            cancel.Cancel();
            return install;
        }

        var mesh = await RunWithGameAsync(Cancel, cancel.Token, "export-mesh", package, scratch.PathOf("a.ms3d"), KeyFormat.Compact(GeomA), "--rig", "auRig");
        var bond = await RunWithGameAsync(Cancel, cancel.Token, "bonedelta", json, "--name", "n", "--output", scratch.PathOf("b.package"), "--rig", "auRig");

        mesh.Err.Should().Be("error: cancelled" + Environment.NewLine);
        bond.Err.Should().Be("error: cancelled" + Environment.NewLine);
        File.Exists(scratch.PathOf("a.ms3d")).Should().BeFalse();
        File.Exists(scratch.PathOf("b.package")).Should().BeFalse();
        NoTemporaryFiles(scratch);
    }

    [Fact]
    public async Task Output_ExistsWithForce_IsReplaced()
    {
        using var scratch = new Scratch();
        var json = WriteJson(scratch, """{ "bones": [ { "hash": 1 } ] }""");
        var output = scratch.PathOf("o.package");
        File.WriteAllText(output, "old");

        var refused = await CliRunner.RunAsync("morph", "bonedelta", json, "--name", "n", "--output", output, "--space", "local");
        var forced = await CliRunner.RunAsync("morph", "bonedelta", json, "--name", "n", "--output", output, "--space", "local", "--force");

        refused.ExitCode.Should().Be(ExitCodes.Failure);
        refused.Err.Should().Contain("output exists:");
        forced.ExitCode.Should().Be(ExitCodes.Success, forced.Err);
        (await ReadAllAsync(output)).Should().ContainSingle();
    }

    [Fact]
    public async Task UnknownAction_IsAUsageError()
    {
        var run = await CliRunner.RunAsync("morph", "sculpt");
        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().Contain("unknown action 'sculpt' for 'morph' (export-mesh, add-ids, bgeo, dmap, bonedelta)");
    }

    [Fact]
    public async Task RealData_BoneDeltaInGlobalSpace_WithTheAdultRigOfTheGame_EqualsTheLibrary()
    {
        var install = GameInstallLocator.Find();
        Assert.SkipWhen(install is null, "no game install is found (TS4TOOLS_GAME_DIR)");
        using var scratch = new Scratch();
        var json = WriteJson(scratch, """{ "bones": [ { "bone": "b__Head__", "offset": [0, 0.02, 0], "scale": [0.1, 0, 0], "rotation": [5, 0, 0] } ] }""");
        var output = scratch.PathOf("bond.package");

        var run = await CliRunner.RunAsync("morph", "bonedelta", json, "--name", "mymod_longneck", "--output", output, "--rig", "auRig", "--unit", "degrees");

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Contain($"note: rig auRig from the game folder {install!.Path}").And.NotContain("warning:");
        var rig = await MorphRigs.FindAsync("auRig", install.Path);
        var edit = new BoneEdit { BoneHash = BoneDeltaBuilder.BoneHash("b__Head__"), OffsetY = 0.02, ScaleX = 0.1, RotationX = 5 };
        var expected = BoneDeltaBuilder.Build("mymod_longneck", [BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Global, rig)]);
        (await ReadAllAsync(output))[expected.Key].Should().Equal(expected.Data.ToArray());
    }

    // ---- helpers ----

    private static void NoTemporaryFiles(Scratch scratch) =>
        Directory.GetFiles(scratch.Root, "*.tmp-*", SearchOption.AllDirectories).Should().BeEmpty();

    /// <summary>The bytes of a GEOM resource (an RCOL with one GEOM chunk) with the block of <paramref name="mesh"/>.</summary>
    private static byte[] GeomData(ResourceKey key, GeomTestMesh mesh)
    {
        var rcol = (RcolResource)new GeomResourceFactory().Create(key, ReadOnlyMemory<byte>.Empty);
        rcol.ReplaceChunk(0, rcol.Chunks[0].TgiBlock, mesh.Block());
        return rcol.Data.ToArray();
    }

    private static Task<string> GeomPackageAsync(string path, params (ResourceKey Key, GeomTestMesh Mesh)[] geoms) =>
        TestPackages.CreateAsync(path, geoms.Select(g => new TestResource(g.Key, GeomData(g.Key, g.Mesh))));

    private static async Task AddStblAsync(string package)
    {
        await using var opened = await DbpfPackage.OpenAsync(package, readWrite: true);
        opened.AddResource(Stbl, TestPackages.ValidStbl());
        await opened.SaveAsync();
    }

    private static async Task<RcolResource> ReadGeomResourceAsync(string package, ResourceKey key)
    {
        await using var opened = await DbpfPackage.OpenAsync(package, readWrite: false);
        var data = await opened.GetResourceDataAsync(opened.Find(key)!);
        return (RcolResource)new GeomResourceFactory().Create(key, data);
    }

    private static async Task<GeomBlock> ReadGeomAsync(string package, ResourceKey key) =>
        (GeomBlock)(await ReadGeomResourceAsync(package, key)).Chunks[0].Block;

    private static async Task<Dictionary<ResourceKey, byte[]>> ReadAllAsync(string package)
    {
        await using var opened = await DbpfPackage.OpenAsync(package, readWrite: false);
        var result = new Dictionary<ResourceKey, byte[]>();
        foreach (var entry in opened.FindAll(_ => true))
            result.Add(entry.Key, (await opened.GetResourceDataAsync(entry)).ToArray());
        return result;
    }

    private static byte[] ObjBytes(ObjMesh mesh)
    {
        using var stream = new MemoryStream();
        ObjWriter.Write(mesh, stream);
        return stream.ToArray();
    }

    private static ObjMesh ReadObj(string path)
    {
        using var file = File.OpenRead(path);
        return ObjReader.Read(file);
    }

    /// <summary>The import of a mesh file, as the command reads it.</summary>
    private static MorphMesh Import(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.AsSpan().StartsWith("MS3D000000"u8))
            return MorphMeshImporter.FromMs3d(Ms3dReader.Read(bytes));
        using var stream = new MemoryStream(bytes);
        return MorphMeshImporter.FromObj(ObjReader.Read(stream));
    }

    /// <summary>A game folder with a package that holds the test rig under the key of <paramref name="rigName"/>.</summary>
    private static async Task<GameInstall> GameWithRigAsync(Scratch scratch, string rigName)
    {
        string gameDir = scratch.PathOf("game");
        Directory.CreateDirectory(Path.Combine(gameDir, "Data", "Client"));
        await TestPackages.CreateAsync(Path.Combine(gameDir, "Data", "Client", "ClientFullBuild0.package"),
            [new(MorphRigs.GetRigKey(rigName), TestRig.Create().Data.ToArray())]);
        return new GameInstall(gameDir, [gameDir], "test");
    }

    /// <summary>
    /// Exports a base GEOM and the same GEOM with moved vertices to two files of the format (obj or ms3d) with the
    /// command: the input of a blend geometry, made by the command line only.
    /// </summary>
    private static async Task<(string Base, string Morph)> ExportPairAsync(Scratch scratch, string format)
    {
        var morph = GeomTestMesh.Triangle();
        foreach (var vertex in morph.Vertices)
            vertex.Position += new Vector3(0.1f, 0.25f, -0.05f);
        var package = await GeomPackageAsync(scratch.PathOf("pair.package"), (GeomA, GeomTestMesh.Triangle()), (GeomB, morph));
        var install = await GameWithRigAsync(scratch, "auRig");
        string baseFile = scratch.PathOf("base." + format);
        string morphFile = scratch.PathOf("morph." + format);
        string[] rig = format == "ms3d" ? ["--rig", "auRig"] : [];
        foreach (var (key, file) in new[] { (GeomA, baseFile), (GeomB, morphFile) })
        {
            var run = await RunWithGameAsync(() => install, ["export-mesh", package, file, KeyFormat.Compact(key), .. rig]);
            run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        }
        return (baseFile, morphFile);
    }

    /// <summary>A base OBJ and a morph OBJ for a deformer map, written with the OBJ writer.</summary>
    private static (string Base, string Morph) DmapPair(Scratch scratch)
    {
        var mesh = DeformerTestMesh.Grid(12, 10, seed: 3);
        string baseFile = scratch.PathOf("base.obj");
        string morphFile = scratch.PathOf("morph.obj");
        File.WriteAllBytes(baseFile, ObjBytes(mesh));
        File.WriteAllBytes(morphFile, ObjBytes(DeformerTestMesh.Morph(mesh)));
        return (baseFile, morphFile);
    }

    private static string WriteJson(Scratch scratch, string json, string name = "edits.json")
    {
        string path = scratch.PathOf(name);
        File.WriteAllText(path, json);
        return path;
    }

    private static Task<CliRun> RunWithGameAsync(Func<GameInstall?> findGame, params string[] args) =>
        RunWithGameAsync(findGame, CancellationToken.None, args);

    /// <summary>
    /// Runs <c>morph</c> with <paramref name="findGame"/> in place of the search for the game install, and maps the
    /// exceptions to exit codes and error lines as the program does.
    /// </summary>
    private static async Task<CliRun> RunWithGameAsync(Func<GameInstall?> findGame, CancellationToken token, params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var context = CliApp.CreateContext(stdout, stderr, PathRedactor.None, token);
        int code;
        try
        {
            code = await MorphCommand.RunAsync(ParsedArgs.Parse(MorphCommand.Spec, args), context, findGame);
        }
        catch (UsageException ex)
        {
            context.Err.WriteLine("error: " + ex.Message);
            code = ExitCodes.Usage;
        }
        catch (CliException ex)
        {
            context.Err.WriteLine("error: " + ex.Message);
            code = ExitCodes.Failure;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            context.Err.WriteLine("error: cancelled");
            code = ExitCodes.Failure;
        }
        context.Err.Flush();
        return new CliRun(code, stdout.ToString(), stderr.ToString());
    }
}
