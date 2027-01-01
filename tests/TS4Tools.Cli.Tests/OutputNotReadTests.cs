using AwesomeAssertions;
using TS4Tools.FileTable;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Morphs.Tests.Meshes;
using TS4Tools.Privacy;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// The output check of 'blender' and 'morph' (<c>PackageSearch.CheckOutputNotRead</c>): with <c>--force</c>, an
/// output that is a package that a search of the run can read is refused before anything is written. The table runs
/// each command that searches for a rig or a clip against each kind of place that the search reads, and the target is
/// always a package that the search did not need to open (a later package of a folder, a later path, another package
/// of the game), because the search can still read it. No legacy equivalent: s4pe writes one package that the user
/// picks in a save dialog. The check runs before Blender is looked for, so no row needs Blender.
/// </summary>
public class OutputNotReadTests
{
    private static readonly string[] RigSources = ["rigs-file", "rigs-folder", "rigs-two-paths", "game"];
    private static readonly string[] BaseSources = ["base-file", "base-folder", "base-two-paths", "game"];
    private static readonly string[] RigCommands = ["blender-export", "blender-export-rig", "morph-export-mesh", "morph-bonedelta"];
    private static readonly ResourceKey Geom = new(GeomBlock.TypeId, 0, 0xA);

    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();
        foreach (var command in RigCommands)
        {
            foreach (var source in RigSources)
                data.Add(command, source);
        }
        foreach (var source in BaseSources)
            data.Add("blender-import", source);
        // The clip comes from the game and the rig from --rigs: the game was searched, so its packages count too.
        data.Add("blender-export-clip-from-game", "rigs-file");
        return data;
    }

    [Fact]
    public void TheTable_HasEveryCommandAndSource() => Cases().Count.Should().Be(21);

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task AnOutputThatASearchCanRead_IsRefused_WithForce_AndKeepsItsBytes(string command, string source)
    {
        // The link that the row makes needs a privilege on Windows (the tests of the project skip there).
        Assert.SkipWhen(command == "morph-export-mesh" && OperatingSystem.IsWindows(), "the test makes a symbolic link");
        using var scratch = new Scratch();
        var (args, target, output, game) = await ScenarioAsync(scratch, command, source);
        byte[] before = File.ReadAllBytes(target);

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var context = CliApp.CreateContext(stdout, stderr, PathRedactor.None, CancellationToken.None) with
        {
            FindGame = () => game,
        };
        int code = await CliApp.RunAsync(args, context);

        string err = stderr.ToString();
        code.Should().Be(ExitCodes.Usage, err);
        err.Should().Contain("error: the output is the same file as the input ");
        err.Should().NotContain("Blender", "the check runs before Blender is looked for");
        File.ReadAllBytes(target).Should().Equal(before);
        Directory.GetFiles(scratch.Root, "*.tmp-*", SearchOption.AllDirectories).Should().BeEmpty();
        // The output is the target itself, or a link to it for an action whose output needs another extension.
        FileIdentityOf(output).Should().Be(FileIdentityOf(target));
    }

    private static string FileIdentityOf(string path) => new FileInfo(path).ResolveLinkTarget(true)?.FullName ?? Path.GetFullPath(path);

    /// <summary>The command line of a row, the package that the output must not replace, the output path, and the
    /// game install of the test seam (null for a row that does not search the game).</summary>
    private static async Task<(string[] Args, string Target, string Output, GameInstall? Game)> ScenarioAsync(Scratch scratch,
        string command, string source)
    {
        string[] noBlender = ["--blender", "/no/such/blender"];
        if (command == "blender-import")
        {
            var (baseArgs, baseTarget, baseGame) = await ClipSourceAsync(scratch, source);
            string blend = scratch.PathOf("in.blend");
            File.WriteAllText(blend, "not read");
            string empty = await TestPackages.StblPackageAsync(scratch.PathOf("mod.package"), 1);
            return (["blender", "import", blend, empty, "a_test", "--output", baseTarget, .. baseArgs, "--force", .. noBlender],
                baseTarget, baseTarget, baseGame);
        }
        if (command == "blender-export-clip-from-game")
        {
            string gameDir = scratch.PathOf("game");
            string client = Path.Combine(gameDir, "Data", "Client");
            Directory.CreateDirectory(client);
            await BlenderCommandTests.ClipPackageAsync(Path.Combine(client, "ClientFullBuild0.package"), "a_test", withRig: false);
            string other = await TestPackages.StblPackageAsync(Path.Combine(client, "Other.package"), 1);
            string rigs = await RigPackageAsync(scratch.PathOf("rigs.package"));
            return (["blender", "export", "a_test", other, "--rigs", rigs, "--force", .. noBlender], other, other,
                new GameInstall(gameDir, [gameDir], "test"));
        }

        var (rigArgs, target, game) = await RigSourceAsync(scratch, source);
        switch (command)
        {
            case "blender-export":
            {
                string clip = await BlenderCommandTests.ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: false);
                return (["blender", "export", clip, "a_test", target, .. rigArgs, "--force", .. noBlender], target, target, game);
            }
            case "blender-export-rig":
                return (["blender", "export-rig", "auRig", target, .. rigArgs, "--force", .. noBlender], target, target, game);
            case "morph-export-mesh":
            {
                // An MS3D output needs the extension .ms3d, and the search lists *.package files: the output is a
                // link with that extension to the package.
                string geoms = await MorphCommandTests.GeomPackageAsync(scratch.PathOf("geoms.package"), (Geom, GeomTestMesh.Triangle()));
                string link = scratch.PathOf("out.ms3d");
                File.CreateSymbolicLink(link, target);
                return (["morph", "export-mesh", geoms, link, KeyFormat.Compact(Geom), "--rig", "auRig", .. rigArgs, "--force"],
                    target, link, game);
            }
            default:
            {
                string json = MorphCommandTests.WriteJson(scratch, """{ "bones": [ { "bone": "b__Head__" } ] }""");
                return (["morph", "bonedelta", json, "--name", "n", "--rig", "auRig", .. rigArgs, "--output", target, "--force"],
                    target, target, game);
            }
        }
    }

    /// <summary>A place that holds the rig auRig, the options that name it, and a package that the search can read
    /// and that does not hold the rig.</summary>
    private static async Task<(string[] Args, string Target, GameInstall? Game)> RigSourceAsync(Scratch scratch, string source)
    {
        switch (source)
        {
            case "rigs-file":
            {
                // The file that holds the rig: the search read it.
                string rigs = await RigPackageAsync(scratch.PathOf("rigs.package"));
                return (["--rigs", rigs], rigs, null);
            }
            case "rigs-folder":
            {
                string folder = scratch.PathOf("rigs");
                Directory.CreateDirectory(folder);
                await RigPackageAsync(Path.Combine(folder, "ClientFullBuild0.package"));
                string other = await TestPackages.StblPackageAsync(Path.Combine(folder, "Other.package"), 1);
                return (["--rigs", folder], other, null);
            }
            case "rigs-two-paths":
            {
                string first = await RigPackageAsync(scratch.PathOf("first.package"));
                string second = await TestPackages.StblPackageAsync(scratch.PathOf("second.package"), 1);
                return (["--rigs", first + "," + second], second, null);
            }
            default:
            {
                string gameDir = scratch.PathOf("game");
                string client = Path.Combine(gameDir, "Data", "Client");
                Directory.CreateDirectory(client);
                await RigPackageAsync(Path.Combine(client, "ClientFullBuild0.package"));
                string other = await TestPackages.StblPackageAsync(Path.Combine(client, "Other.package"), 1);
                return ([], other, new GameInstall(gameDir, [gameDir], "test"));
            }
        }
    }

    /// <summary>A place that holds the clip a_test for 'blender import', the options that name it, and a package
    /// that the search can read.</summary>
    private static async Task<(string[] Args, string Target, GameInstall? Game)> ClipSourceAsync(Scratch scratch, string source)
    {
        switch (source)
        {
            case "base-file":
            {
                string file = await BlenderCommandTests.ClipPackageAsync(scratch.PathOf("base.package"), "a_test", withRig: false);
                return (["--base", file], file, null);
            }
            case "base-folder":
            {
                string folder = scratch.PathOf("base");
                Directory.CreateDirectory(folder);
                await BlenderCommandTests.ClipPackageAsync(Path.Combine(folder, "ClientFullBuild0.package"), "a_test", withRig: false);
                string other = await TestPackages.StblPackageAsync(Path.Combine(folder, "Other.package"), 1);
                return (["--base", folder], other, null);
            }
            case "base-two-paths":
            {
                string first = await BlenderCommandTests.ClipPackageAsync(scratch.PathOf("first.package"), "a_test", withRig: false);
                string second = await TestPackages.StblPackageAsync(scratch.PathOf("second.package"), 1);
                return (["--base", first + "," + second], second, null);
            }
            default:
            {
                string gameDir = scratch.PathOf("game");
                string client = Path.Combine(gameDir, "Data", "Client");
                Directory.CreateDirectory(client);
                await BlenderCommandTests.ClipPackageAsync(Path.Combine(client, "ClientFullBuild0.package"), "a_test", withRig: false);
                string other = await TestPackages.StblPackageAsync(Path.Combine(client, "Other.package"), 1);
                return ([], other, new GameInstall(gameDir, [gameDir], "test"));
            }
        }
    }

    private static Task<string> RigPackageAsync(string path) =>
        TestPackages.CreateAsync(path, [new(MorphRigs.GetRigKey("auRig"), TestRig.Create().Data.ToArray())]);
}
