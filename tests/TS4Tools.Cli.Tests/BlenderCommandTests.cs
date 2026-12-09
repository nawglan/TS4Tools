using AwesomeAssertions;
using TS4Tools.Blender;
using TS4Tools.Blender.Tests;
using TS4Tools.Cli.Commands;
using TS4Tools.FileTable;
using TS4Tools.Package;
using TS4Tools.Privacy;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Hashing;
using TS4Tools.Wrappers.Tests;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// <c>ts4tools blender</c>. No legacy counterpart: s4pe has no Blender support. The tests that need Blender read
/// <c>TS4TOOLS_BLENDER</c> and skip without it; no test changes the environment, because tests run in parallel.
/// </summary>
public class BlenderCommandTests
{
    private const string DanceKey = "6B20C4F3:00000000:2200D68D84C323C0";
    private const ulong DanceInstance = 0x2200D68D84C323C0;
    private const string DanceName = "a_motive_bladder_idle_dance_x";
    private const string GameRelative = "Data/Client/ClientFullBuild0.package";

    private static string? BlenderPath
    {
        get
        {
            var path = Environment.GetEnvironmentVariable(BlenderLocator.EnvironmentVariable);
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;
        }
    }

    [Fact]
    public async Task Check_WithoutBlender_ExitsOneAndNamesThePlaces()
    {
        var run = await CliRunner.RunAsync("blender", "check", "--blender", "/no/such/file");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Out.Should().BeEmpty();
        run.Err.Should().StartWith("error: ").And.Contain("/no/such/file").And.Contain("--blender")
            .And.Contain(BlenderLocator.EnvironmentVariable).And.Contain("PATH").And.Contain("4.5");
    }

    [Fact]
    public async Task Check_WithBlender_PrintsVersion()
    {
        var blender = BlenderPath;
        Assert.SkipWhen(blender is null, $"{BlenderLocator.EnvironmentVariable} is not set");

        var run = await CliRunner.RunAsync("blender", "check", "--blender", blender!);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Out.Should().BeEmpty();
        run.Err.Should().MatchRegex(@"^Blender \d+\.\d+\.\d+ at ").And.Contain(Path.GetFullPath(blender!));
    }

    [Fact]
    public async Task UnknownAction_IsUsageError()
    {
        var run = await CliRunner.RunAsync("blender", "no-such-action");

        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().Contain("unknown action 'no-such-action'");
    }

    [Fact]
    public async Task OtherCommands_DoNotNeedBlender()
    {
        var help = await CliRunner.RunAsync("--help");
        help.ExitCode.Should().Be(ExitCodes.Success);
        help.Out.Should().Contain("  blender ");

        using var scratch = new Scratch();
        var package = await TestPackages.StblPackageAsync(scratch.PathOf("one.package"), 1);
        var info = await CliRunner.RunAsync("info", package);
        info.ExitCode.Should().Be(ExitCodes.Success, info.Err);
        info.Err.Should().NotContain("Blender", "only the blender command looks for Blender");
    }

    [Fact]
    public async Task Export_GameClip_WritesBlend()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var output = scratch.PathOf("my files é", "dance.blend");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);

        var run = await CliRunner.RunAsync("blender", "export", game, DanceKey, output, "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Out.Should().MatchRegex($@"^Wrote {Regex.Escape(output)}: 165 bones, \d+ bones with curves, 166 ticks\r?\n$");
        var content = await ReadBlendAsync(blender, output);
        content.Animation.TickCount.Should().Be(166);
        content.Action.Should().Be(DanceName);
    }

    [Fact]
    public async Task Export_ByClipName()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var output = scratch.PathOf("dance.blend");

        var run = await CliRunner.RunAsync("blender", "export", game, DanceName, output, "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Out.Should().Contain(", 166 ticks");
        File.Exists(output).Should().BeTrue();
    }

    [Fact]
    public async Task Export_WithoutPackage_FindsTheClipInTheGameInstall()
    {
        var blender = BlenderPath;
        Assert.SkipWhen(blender is null, $"{BlenderLocator.EnvironmentVariable} is not set");
        var install = GameInstallLocator.Find();
        Assert.SkipWhen(install is null, "no game install is found (TS4TOOLS_GAME_DIR)");
        using var scratch = new Scratch();
        var output = scratch.PathOf("dance.blend");

        var run = await CliRunner.RunAsync("blender", "export", DanceName, output, "--blender", blender!);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Contain($"note: clip {DanceKey} from {Path.Combine(install!.Path, "Data", "Client", "ClientFullBuild0.package")}");
        run.Out.Should().Contain(", 166 ticks");
    }

    [Fact]
    public async Task Export_WithoutPackage_NoGame_AsksForThePackage()
    {
        using var scratch = new Scratch();

        var act = () => RunWithGameAsync(() => null, "export", DanceName, scratch.PathOf("dance.blend"));

        (await act.Should().ThrowAsync<CliException>()).Which.Message.Should()
            .Contain("give the package of the clip, or set TS4TOOLS_GAME_DIR");
    }

    [Fact]
    public async Task Export_ExistingOutput_NeedsForce()
    {
        using var scratch = new Scratch();
        var output = scratch.PathOf("dance.blend");
        await File.WriteAllTextAsync(output, "keep");

        var run = await CliRunner.RunAsync("blender", "export", scratch.PathOf("no.package"), DanceName, output);

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: ").And.Contain(output).And.Contain("--force");
        (await File.ReadAllTextAsync(output)).Should().Be("keep");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("86401")]
    [InlineData("1.5")]
    public async Task Export_BadTimeout_IsUsageError(string timeout)
    {
        // The output exists: the timeout is checked first, so the usage error is not hidden by the output check.
        using var scratch = new Scratch();
        var output = scratch.PathOf("out.blend");
        await File.WriteAllTextAsync(output, "keep");

        var run = await CliRunner.RunAsync("blender", "export", scratch.PathOf("a.package"), DanceName, output,
            "--timeout", timeout);

        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().Contain("--timeout");
    }

    [Fact]
    public async Task Export_OutputIsAFolder_IsRefusedBeforeBlender()
    {
        using var scratch = new Scratch();
        var output = scratch.PathOf("folder.blend");
        Directory.CreateDirectory(output);
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true);

        var run = await CliRunner.RunAsync("blender", "export", package, "a_test", output, "--force",
            "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: ").And.Contain("is a folder").And.Contain(output).And.NotContain("Blender");
    }

    [Fact]
    public async Task Export_UnknownPrefix_AsksForRig()
    {
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "zz_x", withRig: false);

        var run = await CliRunner.RunAsync("blender", "export", package, "zz_x", scratch.PathOf("out.blend"));

        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().Contain("zz_x").And.Contain("--rig");
    }

    [Fact]
    public async Task Export_ActorBeforeTwo_GivesTheRigOfTheActor()
    {
        // "a2o_" (adult with an object): the actor is 'a', so the rig is auRig. The clip cannot be decoded, which shows
        // that the rig was found (the decode needs it) with no Blender.
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a2o_test", withRig: true,
            ClipChannelType.F4HighPrecisionNormalizedQuaternion);

        var run = await CliRunner.RunAsync("blender", "export", package, "a2o_test", scratch.PathOf("out.blend"));

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Contain("F4HighPrecisionNormalizedQuaternion");
    }

    [Fact]
    public async Task Export_RigNotFound_NamesThePlaces()
    {
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: false);
        await TestPackages.StblPackageAsync(scratch.PathOf("rigs", "other.package"), 1);

        var run = await CliRunner.RunAsync("blender", "export", package, "a_test", scratch.PathOf("out.blend"),
            "--rigs", scratch.PathOf("rigs"));

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: ").And.Contain("auRig").And.Contain(package)
            .And.Contain(scratch.PathOf("rigs")).And.Contain("--rigs").And.Contain("TS4TOOLS_GAME_DIR");
        File.Exists(scratch.PathOf("out.blend")).Should().BeFalse();
    }

    [Fact]
    public async Task Export_NoRigAnywhere_NamesTheOptionAndTheVariable()
    {
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: false);

        var act = () => RunWithGameAsync(() => null, "export", package, "a_test", scratch.PathOf("out.blend"));

        (await act.Should().ThrowAsync<CliException>()).Which.Message.Should()
            .Contain("auRig").And.Contain(package).And.Contain("give --rigs <path> or set TS4TOOLS_GAME_DIR");
    }

    [Fact]
    public async Task Export_UndecodableChannel_NamesTheType()
    {
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true,
            ClipChannelType.F4HighPrecisionNormalizedQuaternion);

        var run = await CliRunner.RunAsync("blender", "export", package, "a_test", scratch.PathOf("out.blend"));

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: ").And.Contain("F4HighPrecisionNormalizedQuaternion");
    }

    [Fact]
    public async Task ExportRig_WritesRig()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var output = scratch.PathOf("child.blend");

        var run = await CliRunner.RunAsync("blender", "export-rig", "cuRig", output, "--rigs", game, "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Out.Should().MatchRegex($@"^Wrote {Regex.Escape(output)}: \d+ bones, 0 bones with curves, 0 ticks\r?\n$");
        run.Err.Should().NotContain("note: rig");
        var content = await ReadBlendAsync(blender, output);
        content.Action.Should().BeNull();
        content.Animation.Bones.Should().Contain(b => b.Name == "b__ROOT_bind__");
    }

    [Fact]
    public async Task ExportRig_WithoutRigs_FindsTheGameInstall()
    {
        var blender = BlenderPath;
        Assert.SkipWhen(blender is null, $"{BlenderLocator.EnvironmentVariable} is not set");
        var install = GameInstallLocator.Find();
        Assert.SkipWhen(install is null, "no game install is found (TS4TOOLS_GAME_DIR)");
        using var scratch = new Scratch();
        var output = scratch.PathOf("child.blend");

        var run = await CliRunner.RunAsync("blender", "export-rig", "cuRig", output, "--blender", blender!);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Contain($"note: rig cuRig from the game folder {install!.Path} ({install.Source})");
        File.Exists(output).Should().BeTrue();
    }

    [Fact]
    public void DanceClipName_HashesToTheGameInstance()
    {
        FNV64CLIP.GetHash(DanceName).Should().Be(DanceInstance);
    }

    [Fact]
    public async Task ExportThenImport_KeepsTheBoneValues()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var package = await DancePackageAsync(game, scratch.PathOf("dance.package"));
        var blend = await ExportDanceAsync(blender, package, scratch.PathOf("dance.blend"));
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Out.Should().MatchRegex($@"^Wrote {Regex.Escape(output)}: {DanceKey}, 166 ticks, \d+ bone channels\r?\n$");
        run.Err.Should().Contain("note: removed 45 IK channels (use --keep-ik to keep them)")
            .And.NotContain("warning:");
        var result = await ReadClipAsync(output, DanceInstance);
        result.CodecData.Channels.Should().NotContain(c => IsIk(c.SubTarget));
        var rig = await ReadRigAsync(package);
        BlendComparison.AssertClipValuesEqual(
            ClipAnimation.FromClip(await ReadClipAsync(package, DanceInstance), rig),
            ClipAnimation.FromClip(result, rig), 1e-3f, []);
    }

    [Fact]
    public async Task Import_KeepIk_KeepsTheIkChannels()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var package = await DancePackageAsync(game, scratch.PathOf("dance.package"));
        var blend = await ExportDanceAsync(blender, package, scratch.PathOf("dance.blend"));
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--keep-ik", "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().NotContain("IK channels");
        var original = await ReadClipAsync(package, DanceInstance);
        var result = await ReadClipAsync(output, DanceInstance);
        var ik = original.CodecData.Channels.Where(c => IsIk(c.SubTarget)).ToList();
        ik.Should().HaveCount(45);
        result.CodecData.Channels.Where(c => IsIk(c.SubTarget)).Select(ChannelText)
            .Should().Equal(ik.Select(ChannelText));
    }

    [Fact]
    public async Task Import_Name_AddsTheClipUnderTheNewInstance()
    {
        const string name = "c_test_blender_import_x";
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var package = await DancePackageAsync(game, scratch.PathOf("dance.package"));
        var blend = await ExportDanceAsync(blender, package, scratch.PathOf("dance.blend"));
        var output = scratch.PathOf("out.package");
        ulong instance = FNV64CLIP.GetHash(name);

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--name", name, "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Out.Should().Contain($": {ClipResource.TypeId:X8}:00000000:{instance:X16}, 166 ticks");
        var result = await ReadClipAsync(output, instance);
        result.ClipName.Should().Be(name);
        result.CodecData.ClipName.Should().Be(name);
        var header = await ReadHeaderAsync(output, instance);
        header.Should().NotBeNull("the dance clip has a header, which is stored under the new instance too");
        header!.ClipName.Should().Be(name);
        header.CodecData.ClipName.Should().Be(name);
        header.CodecData.NumTicks.Should().Be(166);

        // The old clip and its header are still there, unchanged.
        await using var before = await DbpfPackage.OpenAsync(package);
        await using var after = await DbpfPackage.OpenAsync(output);
        after.ResourceCount.Should().Be(before.ResourceCount + 2);
        foreach (var entry in before.Resources)
        {
            var copy = after.Find(entry.Key);
            copy.Should().NotBeNull();
            (await after.GetResourceDataAsync(copy!)).ToArray().Should()
                .Equal((await before.GetResourceDataAsync(entry)).ToArray());
        }
    }

    [Fact]
    public async Task Import_Base_AddsTheGameClipToAnotherPackage()
    {
        const string name = "c_test_blender_base_x";
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var blend = await ExportDanceAsync(blender, game, scratch.PathOf("dance.blend"));
        var package = await TestPackages.StblPackageAsync(scratch.PathOf("mod.package"), 7);
        var output = scratch.PathOf("out.package");
        var gameInfo = new FileInfo(game);
        long length = gameInfo.Length;
        var written = gameInfo.LastWriteTimeUtc;
        ulong instance = FNV64CLIP.GetHash(name);

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--base", game, "--name", name, "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        await using (var result = await DbpfPackage.OpenAsync(output))
        {
            var keys = result.Resources.Select(e => e.Key).ToList();
            keys.Should().Contain(new ResourceKey(TestPackages.StblType, 0, 7));
            keys.Should().Contain(new ResourceKey(ClipResource.TypeId, 0, instance));
            bool hasHeader = keys.Contains(new ResourceKey(ClipHeaderResource.TypeId, 0, instance));
            keys.Should().HaveCount(hasHeader ? 3 : 2, "nothing else of the game package is copied");
            keys.Should().NotContain(k => k.Instance == DanceInstance);
        }
        var after = new FileInfo(game);
        after.Length.Should().Be(length);
        after.LastWriteTimeUtc.Should().Be(written);
    }

    [Fact]
    public async Task Import_ClipInNeitherPlace_NamesThePlaces()
    {
        using var scratch = new Scratch();
        var blend = scratch.PathOf("in.blend");
        await File.WriteAllTextAsync(blend, "Blender does not start: the clip is looked for first");
        var package = await TestPackages.StblPackageAsync(scratch.PathOf("mod.package"), 1);
        var basePackage = await TestPackages.StblPackageAsync(scratch.PathOf("base", "other.package"), 2);

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceName, "--output",
            scratch.PathOf("out.package"), "--base", scratch.PathOf("base"), "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: ").And.Contain(DanceKey).And.Contain(package)
            .And.Contain(scratch.PathOf("base")).And.NotContain("Blender");
        File.Exists(scratch.PathOf("out.package")).Should().BeFalse();
        File.Exists(basePackage).Should().BeTrue();
    }

    [Fact]
    public async Task Import_ClipInNeitherPlace_NoGame_NamesTheOptionAndTheVariable()
    {
        using var scratch = new Scratch();
        var blend = scratch.PathOf("in.blend");
        await File.WriteAllTextAsync(blend, "not read");
        var package = await TestPackages.StblPackageAsync(scratch.PathOf("mod.package"), 1);

        var act = () => RunWithGameAsync(() => null, "import", blend, package, DanceName, "--output",
            scratch.PathOf("out.package"));

        (await act.Should().ThrowAsync<CliException>()).Which.Message.Should()
            .Contain(DanceKey).And.Contain(package).And.Contain("no game folder was found")
            .And.Contain("--base").And.Contain("TS4TOOLS_GAME_DIR");
    }

    [Fact]
    public async Task Import_WithoutBase_FindsTheClipInTheGameInstall()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var blend = await ExportDanceAsync(blender, game, scratch.PathOf("dance.blend"));
        var package = await TestPackages.StblPackageAsync(scratch.PathOf("mod.package"), 1);
        var output = scratch.PathOf("out.package");
        var gameDir = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(game)))!;
        var install = new GameInstall(gameDir, [gameDir], "test");

        var run = await RunWithGameCapturedAsync(() => install, "import", blend, package, DanceKey,
            "--output", output, "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Contain($"note: clip {DanceKey} from {Path.GetFullPath(game)}")
            .And.Contain($"the game folder {gameDir} (test)");
        await using var result = await DbpfPackage.OpenAsync(output);
        result.Find(new ResourceKey(ClipResource.TypeId, 0, DanceInstance)).Should().NotBeNull();
        result.Find(new ResourceKey(ClipHeaderResource.TypeId, 0, DanceInstance)).Should().NotBeNull();
        result.ResourceCount.Should().Be(3);
    }

    [Fact]
    public async Task Import_Output_PassesScanRoundtrip()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var package = await DancePackageAsync(game, scratch.PathOf("dance.package"));
        var blend = await ExportDanceAsync(blender, package, scratch.PathOf("dance.blend"));
        var output = scratch.PathOf("out.package");
        var import = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--name", "a_test_blender_scan_x", "--blender", blender);
        import.ExitCode.Should().Be(ExitCodes.Success, import.Err);
        var json = scratch.PathOf("scan.json");

        var scan = await CliRunner.RunAsync("scan", output, "--roundtrip", "--quiet", "--json", json);

        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(json));
        var totals = doc.RootElement.GetProperty("totals");
        totals.GetProperty("parse-error").GetInt64().Should().Be(0, scan.Out);
        totals.GetProperty("roundtrip-mismatch").GetInt64().Should().Be(0, scan.Out);
    }

    [Fact]
    public async Task Import_StudioFile_Works()
    {
        // Sims 4 Studio writes no scale curves, so the two scale channels of the game clip (the skirt bones, scale
        // 0.9975 at some ticks) come back as 1: the scale is not compared, as in BlendReadTests.
        var (blender, game) = RequireBlenderAndGame();
        var sample = BlenderTestEnv.Sample(BlendComparison.DanceSample);
        Assert.SkipWhen(sample is null, $"the sample {BlendComparison.DanceSample} is not found");
        using var scratch = new Scratch();
        var package = await DancePackageAsync(game, scratch.PathOf("dance.package"));
        var output = scratch.PathOf("out.package");
        long sampleLength = new FileInfo(sample!).Length;

        var run = await CliRunner.RunAsync("blender", "import", sample!, package, DanceKey, "--output", output,
            "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        var rig = await ReadRigAsync(package);
        BlendComparison.AssertClipValuesEqual(
            ClipAnimation.FromClip(await ReadClipAsync(package, DanceInstance), rig),
            ClipAnimation.FromClip(await ReadClipAsync(output, DanceInstance), rig), 2e-3f,
            BlendComparison.EyelidBones, withScale: false);
        new FileInfo(sample!).Length.Should().Be(sampleLength);
    }

    [Fact]
    public async Task Import_WithoutOutput_IsUsageError()
    {
        using var scratch = new Scratch();
        var package = await TestPackages.StblPackageAsync(scratch.PathOf("mod.package"), 1);

        var run = await CliRunner.RunAsync("blender", "import", scratch.PathOf("in.blend"), package, DanceKey);

        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().Contain("--output");
    }

    [Fact]
    public async Task Import_OutputSameAsPackage_IsUsageError()
    {
        using var scratch = new Scratch();
        var package = await TestPackages.StblPackageAsync(scratch.PathOf("mod.package"), 1);
        var bytes = await File.ReadAllBytesAsync(package);

        var run = await CliRunner.RunAsync("blender", "import", scratch.PathOf("in.blend"), package, DanceKey,
            "--output", Path.Combine(scratch.Root, ".", "mod.package"), "--force");

        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().Contain("--output").And.Contain("same file");
        (await File.ReadAllBytesAsync(package)).Should().Equal(bytes);
    }

    [Fact]
    public async Task Import_ExistingOutput_NeedsForce()
    {
        using var scratch = new Scratch();
        var package = await TestPackages.StblPackageAsync(scratch.PathOf("mod.package"), 1);
        var output = scratch.PathOf("out.package");
        await File.WriteAllTextAsync(output, "keep");

        var run = await CliRunner.RunAsync("blender", "import", scratch.PathOf("in.blend"), package, DanceKey,
            "--output", output);

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: ").And.Contain(output).And.Contain("--force");
        (await File.ReadAllTextAsync(output)).Should().Be("keep");
    }

    [Fact]
    public async Task Import_OutputIsAFolder_IsRefusedBeforeBlender()
    {
        using var scratch = new Scratch();
        var package = await TestPackages.StblPackageAsync(scratch.PathOf("mod.package"), 1);
        var output = scratch.PathOf("out.package");
        Directory.CreateDirectory(output);

        var run = await CliRunner.RunAsync("blender", "import", scratch.PathOf("in.blend"), package, DanceKey,
            "--output", output, "--force", "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: ").And.Contain("is a folder").And.Contain(output);
    }

    [Fact]
    public async Task Import_OutputIsTheBasePackage_IsRefusedAndTheBaseIsUnchanged()
    {
        // The clip comes from the --base package, so the check runs after the search and before Blender.
        using var scratch = new Scratch();
        var blend = scratch.PathOf("in.blend");
        await File.WriteAllTextAsync(blend, "not read");
        var package = await TestPackages.StblPackageAsync(scratch.PathOf("mod.package"), 1);
        var basePackage = await ClipPackageAsync(scratch.PathOf("base.package"), "a_test", withRig: true);
        var before = await FileStateAsync(basePackage);

        var run = await CliRunner.RunAsync("blender", "import", blend, package, "a_test", "--base", basePackage,
            "--output", basePackage, "--force", "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().Contain("the output is the same file as the input").And.Contain(basePackage);
        (await FileStateAsync(basePackage)).Should().Be(before);
    }

    [Fact]
    public async Task Import_OutputIsTheBlend_IsRefused()
    {
        using var scratch = new Scratch();
        var blend = scratch.PathOf("in.blend");
        await File.WriteAllTextAsync(blend, "keep");
        var package = await TestPackages.StblPackageAsync(scratch.PathOf("mod.package"), 1);

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", blend,
            "--force", "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().Contain("the output is the same file as the input").And.Contain(blend);
        (await File.ReadAllTextAsync(blend)).Should().Be("keep");
    }

    [Fact]
    public async Task Export_OutputIsThePackage_IsRefused()
    {
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true);
        var before = await FileStateAsync(package);

        var run = await CliRunner.RunAsync("blender", "export", package, "a_test", package, "--force",
            "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().Contain("the output is the same file as the input").And.Contain(package);
        (await FileStateAsync(package)).Should().Be(before);
    }

    [Fact]
    public async Task Export_OutputIsARigsPackage_IsRefused()
    {
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: false);
        Directory.CreateDirectory(scratch.PathOf("rigs"));
        var rigs = await ClipPackageAsync(scratch.PathOf("rigs", "rig.package"), "a_other", withRig: true);
        var other = await TestPackages.StblPackageAsync(scratch.PathOf("rigs", "other.package"), 1);
        var before = await FileStateAsync(other);

        // The rig is found in rig.package; other.package is a --rigs package file too.
        var run = await CliRunner.RunAsync("blender", "export", package, "a_test", other, "--force",
            "--rigs", scratch.PathOf("rigs"), "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().Contain("the output is the same file as the input").And.Contain(other);
        (await FileStateAsync(other)).Should().Be(before);
        File.Exists(rigs).Should().BeTrue();
    }

    [Fact]
    public async Task ExportRig_OutputIsTheRigPackage_IsRefused()
    {
        using var scratch = new Scratch();
        var rigs = await ClipPackageAsync(scratch.PathOf("rig.package"), "a_test", withRig: true);
        var before = await FileStateAsync(rigs);

        var run = await CliRunner.RunAsync("blender", "export-rig", "auRig", rigs, "--force", "--rigs", rigs,
            "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().Contain("the output is the same file as the input").And.Contain(rigs);
        (await FileStateAsync(rigs)).Should().Be(before);
    }

    [Fact]
    public async Task Import_BadTimeout_IsUsageError()
    {
        using var scratch = new Scratch();
        var package = await TestPackages.StblPackageAsync(scratch.PathOf("mod.package"), 1);
        var output = scratch.PathOf("out.package");
        await File.WriteAllTextAsync(output, "keep");

        var run = await CliRunner.RunAsync("blender", "import", scratch.PathOf("in.blend"), package, DanceKey,
            "--output", output, "--timeout", "0");

        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().Contain("--timeout");
    }

    [Fact]
    public async Task Import_RigWithoutAction_AsksForTheAction()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var package = await DancePackageAsync(game, scratch.PathOf("dance.package"));
        var blend = scratch.PathOf("rig.blend");
        (await CliRunner.RunAsync("blender", "export-rig", "auRig", blend, "--rigs", package, "--blender", blender))
            .ExitCode.Should().Be(ExitCodes.Success);

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output",
            scratch.PathOf("out.package"), "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Contain("error: the armature 'rig' has no action; use --action");
        File.Exists(scratch.PathOf("out.package")).Should().BeFalse();
    }

    [Fact]
    public async Task Import_TwoArmatures_ListsThem()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "second-armature");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output",
            scratch.PathOf("out.package"), "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: ").And.Contain("rig, rig_child").And.Contain("--armature");
    }

    [Fact]
    public async Task Import_ArmatureAndActionOptions_SelectOne()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "second-armature");
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--armature", "rig_child", "--action", "second", "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Out.Should().Contain(", 166 ticks");
    }

    [Fact]
    public async Task Import_UnknownArmature_NamesTheArmatures()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var package = await DancePackageAsync(game, scratch.PathOf("dance.package"));
        var blend = await ExportDanceAsync(blender, package, scratch.PathOf("dance.blend"));

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output",
            scratch.PathOf("out.package"), "--armature", "no_such_rig", "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: ").And.Contain("no armature object 'no_such_rig'")
            .And.Contain("armature objects: rig");
    }

    [Fact]
    public async Task Import_UnknownAction_NamesTheActions()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var package = await DancePackageAsync(game, scratch.PathOf("dance.package"));
        var blend = await ExportDanceAsync(blender, package, scratch.PathOf("dance.blend"));

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output",
            scratch.PathOf("out.package"), "--action", "no_such_action", "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: ").And.Contain("no action 'no_such_action'")
            .And.Contain($"actions: {DanceName}");
    }

    [Fact]
    public async Task Import_SceneNotAt30Fps_IsRefused()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "fps24");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output",
            scratch.PathOf("out.package"), "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: ").And.Contain("24 frames per second").And.Contain("30");
        File.Exists(scratch.PathOf("out.package")).Should().BeFalse();
    }

    [Fact]
    public async Task Import_MovedArmature_WarnsOnStderr()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "move-object");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output",
            scratch.PathOf("out.package"), "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Contain("warning: the armature object 'rig' is moved, rotated or scaled in the scene");
        run.Out.Should().NotContain("warning");
    }

    [Fact]
    public async Task Import_ActionThatStartsAtFrame10_StartsAtTickZero()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, shifted) = await DanceTestBlendAsync(blender, game, scratch, "shift10");
        var plain = scratch.PathOf("dance.blend");
        var plainOutput = scratch.PathOf("plain.package");
        var shiftedOutput = scratch.PathOf("shifted.package");

        var first = await CliRunner.RunAsync("blender", "import", plain, package, DanceKey, "--output", plainOutput,
            "--blender", blender);
        var second = await CliRunner.RunAsync("blender", "import", shifted, package, DanceKey, "--output",
            shiftedOutput, "--blender", blender);

        first.ExitCode.Should().Be(ExitCodes.Success, first.Err);
        second.ExitCode.Should().Be(ExitCodes.Success, second.Err);
        var rig = await ReadRigAsync(package);
        var expected = ClipAnimation.FromClip(await ReadClipAsync(plainOutput, DanceInstance), rig);
        var actual = ClipAnimation.FromClip(await ReadClipAsync(shiftedOutput, DanceInstance), rig);
        actual.TickCount.Should().Be(166);
        BlendComparison.AssertClipValuesEqual(expected, actual, 1e-6f, []);
    }

    /// <summary>The length, write time and bytes of a file, to show that a command did not change it.</summary>
    private static async Task<(long Length, DateTime Written, string Bytes)> FileStateAsync(string path)
    {
        var info = new FileInfo(path);
        return (info.Length, info.LastWriteTimeUtc, Convert.ToHexString(await File.ReadAllBytesAsync(path)));
    }

    private static bool IsIk(ClipSubTargetType subTarget) =>
        subTarget.ToString().StartsWith("IK", StringComparison.Ordinal);

    private static string ChannelText(ClipChannel channel) =>
        $"{channel.Target:X8} {channel.SubTarget} {channel.ChannelType} {channel.Offset} {channel.Scale} {channel.Frames.Count}";

    /// <summary>
    /// A package in a temporary folder with the dance clip, its header and auRig, copied from the game package. The game
    /// package is opened read-only.
    /// </summary>
    private static async Task<string> DancePackageAsync(string game, string path)
    {
        List<TestResource> resources = [];
        await using (var source = await DbpfPackage.OpenAsync(game, readWrite: false))
        {
            ResourceKey[] keys =
            [
                new(ClipResource.TypeId, 0, DanceInstance),
                new(ClipHeaderResource.TypeId, 0, DanceInstance),
                new(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig")),
            ];
            foreach (var key in keys)
            {
                if (source.Find(key) is { } entry)
                    resources.Add(new(key, (await source.GetResourceDataAsync(entry)).ToArray()));
            }
        }
        resources.Should().Contain(r => r.Key.ResourceType == ClipResource.TypeId);
        return await TestPackages.CreateAsync(path, resources);
    }

    /// <summary>Exports the dance clip of <paramref name="package"/> to <paramref name="blend"/>.</summary>
    private static async Task<string> ExportDanceAsync(string blender, string package, string blend)
    {
        var run = await CliRunner.RunAsync("blender", "export", package, DanceKey, blend, "--blender", blender);
        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        return blend;
    }

    /// <summary>The dance package, its export (dance.blend) and a copy of the export with <paramref name="change"/>
    /// of make_test_blend.py (test.blend).</summary>
    private static async Task<(string Package, string Blend)> DanceTestBlendAsync(string blender, string game,
        Scratch scratch, string change)
    {
        var package = await DancePackageAsync(game, scratch.PathOf("dance.package"));
        var plain = await ExportDanceAsync(blender, package, scratch.PathOf("dance.blend"));
        var blend = scratch.PathOf("test.blend");
        await TestBlendMaker.MakeAsync(blender, plain, blend, change);
        return (package, blend);
    }

    private static async Task<ClipResource> ReadClipAsync(string path, ulong instance)
    {
        await using var package = await DbpfPackage.OpenAsync(path);
        var entry = package.Find(new ResourceKey(ClipResource.TypeId, 0, instance));
        entry.Should().NotBeNull($"clip {instance:X16} is in {path}");
        return new ClipResource(entry!.Key, (await package.GetResourceDataAsync(entry)).ToArray());
    }

    private static async Task<ClipHeaderResource?> ReadHeaderAsync(string path, ulong instance)
    {
        await using var package = await DbpfPackage.OpenAsync(path);
        var entry = package.Find(new ResourceKey(ClipHeaderResource.TypeId, 0, instance));
        return entry is null
            ? null
            : new ClipHeaderResource(entry.Key, (await package.GetResourceDataAsync(entry)).ToArray());
    }

    private static async Task<RigResource> ReadRigAsync(string path)
    {
        await using var package = await DbpfPackage.OpenAsync(path);
        return await BlendComparison.LoadRig(package, BlendComparison.AdultRig);
    }

    private static (string Blender, string Game) RequireBlenderAndGame()
    {
        var blender = BlenderPath;
        Assert.SkipWhen(blender is null, $"{BlenderLocator.EnvironmentVariable} is not set");
        var gameDir = Environment.GetEnvironmentVariable(GameInstallLocator.EnvironmentVariable);
        var game = string.IsNullOrWhiteSpace(gameDir) ? null : Path.Combine(gameDir, GameRelative);
        Assert.SkipWhen(game is null || !File.Exists(game), $"{GameRelative} is not found (TS4TOOLS_GAME_DIR)");
        return (blender!, game!);
    }

    private static async Task<BlendContent> ReadBlendAsync(string blender, string blend)
    {
        var runner = new BlenderRunner(await BlenderLocator.FindAsync(blender, CancellationToken.None));
        return await BlenderClipExchange.ReadAsync(runner, blend, null, null, BlenderRunner.DefaultTimeout,
            CancellationToken.None);
    }

    /// <summary>Runs the command with <paramref name="findGame"/> in place of the search for the game install.</summary>
    private static async Task<int> RunWithGameAsync(Func<GameInstall?> findGame, params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var context = CliApp.CreateContext(stdout, stderr, PathRedactor.None, CancellationToken.None);
        return await BlenderCommand.RunAsync(ParsedArgs.Parse(BlenderCommand.Spec, args), context, findGame);
    }

    /// <summary>As <see cref="RunWithGameAsync"/>, and gives the output.</summary>
    private static async Task<CliRun> RunWithGameCapturedAsync(Func<GameInstall?> findGame, params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var context = CliApp.CreateContext(stdout, stderr, PathRedactor.None, CancellationToken.None);
        int code = await BlenderCommand.RunAsync(ParsedArgs.Parse(BlenderCommand.Spec, args), context, findGame);
        return new CliRun(code, stdout.ToString(), stderr.ToString());
    }

    /// <summary>
    /// A package with a clip named <paramref name="clipName"/> (instance from its name) that has one rotation channel
    /// of <paramref name="rotationType"/> on the second bone of a two-bone rig, and, with <paramref name="withRig"/>,
    /// that rig as auRig.
    /// </summary>
    private static async Task<string> ClipPackageAsync(string path, string clipName, bool withRig,
        ClipChannelType rotationType = ClipChannelType.F4SuperHighPrecisionQuaternion)
    {
        TestBone[] bones =
        [
            new("b__ROOT__", -1, (0, 1, 0), (0, 0, 0, 1)),
            new("b__Child__", 0, (0, 0.5f, 0), (0, 0, 0, 1)),
        ];
        ushort[] indices = rotationType == ClipChannelType.F4SuperHighPrecisionQuaternion ? [0, 0, 0, 4095] : [0, 0, 0];
        var clip = ClipTestData.BuildClipBytes(clipName, 4,
        [
            new TestChannel(FnvHash.Fnv32Lower("b__Child__"), ClipSubTargetType.Orientation, rotationType, 0, 1,
                [new TestFrame(0, 0, indices)]),
        ]);
        List<TestResource> resources = [new(new ResourceKey(ClipResource.TypeId, 0, FNV64CLIP.GetHash(clipName)), clip)];
        if (withRig)
            resources.Add(new(new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig")), ClipTestData.BuildRigBytes(bones)));
        return await TestPackages.CreateAsync(path, resources);
    }
}
