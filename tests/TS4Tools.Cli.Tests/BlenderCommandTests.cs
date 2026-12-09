using AwesomeAssertions;
using TS4Tools.Blender;
using TS4Tools.Cli.Commands;
using TS4Tools.FileTable;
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
        var run = await CliRunner.RunAsync("blender", "export", "a.package", DanceName, "out.blend", "--timeout", timeout);

        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().Contain("--timeout");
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
