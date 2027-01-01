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
using TS4Tools.Wrappers.Tests.RealData;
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

    private static string? BlenderPath => BlenderTestEnv.BlenderPath;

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
        run.Err.Should().BeEmpty();
        run.Out.Should().MatchRegex(@"^Blender \d+\.\d+\.\d+ at ").And.Contain(Path.GetFullPath(blender!));
    }

    [Fact]
    public async Task Check_BlenderInAFolderWithASpace_Works()
    {
        var blender = BlenderPath;
        Assert.SkipWhen(blender is null, $"{BlenderLocator.EnvironmentVariable} is not set");
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the test makes a symbolic link");
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("my blender"));
        var link = scratch.PathOf("my blender", "blender");
        File.CreateSymbolicLink(link, blender!);

        var run = await CliRunner.RunAsync("blender", "check", "--blender", link);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Out.Should().MatchRegex(@"^Blender \d+\.\d+\.\d+ at ").And.Contain("my blender");
    }

    [Fact]
    public void NoGameFolder_NamesTheVariableWhenItNamesAnotherFolder()
    {
        using var scratch = new Scratch();

        PackageSearch.NoGameFolder(null).Should().Be("no game folder was found");
        PackageSearch.NoGameFolder(scratch.Root).Should().Be(
            $"no game folder was found: TS4TOOLS_GAME_DIR names {scratch.Root}, which has no Data/Client/ClientFullBuild0.package");
    }

    [Fact]
    public async Task Export_WithoutBlender_IsAClearError()
    {
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true);

        var run = await CliRunner.RunAsync("blender", "export", package, "a_test", scratch.PathOf("out.blend"),
            "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Out.Should().BeEmpty();
        run.Err.Should().Contain("error: no usable Blender was found").And.Contain("/no/such/blender");
        File.Exists(scratch.PathOf("out.blend")).Should().BeFalse();
    }

    [Fact]
    public async Task Import_WithoutBlender_IsAClearError()
    {
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true);
        var blend = scratch.PathOf("in.blend");
        await File.WriteAllTextAsync(blend, "not read");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, "a_test", "--output",
            scratch.PathOf("out.package"), "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Out.Should().BeEmpty();
        run.Err.Should().Contain("error: no usable Blender was found").And.Contain("/no/such/blender");
        File.Exists(scratch.PathOf("out.package")).Should().BeFalse();
    }

    [Theory]
    [InlineData("a2c_test_y", "cuRig", "c")]
    [InlineData("c2a_test_y", "auRig", "a")]
    [InlineData("c2t_test_y", "auRig", "t")]
    [InlineData("a2o_test_x", "auRig", "a")]
    [InlineData("a2c_test_x", "auRig", "a")]
    [InlineData("c_test_y", "cuRig", "c")]
    public async Task Export_RigOfTheActor_IsNamedInANote(string clipName, string rig, string actor)
    {
        // The note comes before Blender is looked for, so no Blender is needed.
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), clipName, withRig: true);

        var run = await CliRunner.RunAsync("blender", "export", package, clipName, scratch.PathOf("out.blend"),
            "--blender", "/no/such/blender");

        run.Err.Should().Contain($"note: rig {rig} (the actor '{actor}' of the clip name)")
            .And.Contain("no usable Blender was found");
    }

    [Fact]
    public async Task Export_RigOption_IsNamedInANote()
    {
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "zz_test", withRig: true);

        var run = await CliRunner.RunAsync("blender", "export", package, "zz_test", scratch.PathOf("out.blend"),
            "--rig", "cuRig", "--blender", "/no/such/blender");

        run.Err.Should().Contain("note: rig cuRig (--rig)").And.Contain("no usable Blender was found");
    }

    [Fact]
    public async Task Export_ClipThatDoesNotParse_SaysSo()
    {
        using var scratch = new Scratch();
        var package = await TestPackages.CreateAsync(scratch.PathOf("clip.package"),
            [new(new ResourceKey(ClipResource.TypeId, 0, FnvHash.Fnv64Lower("a_test")), [1, 2, 3, 4])]);

        var run = await CliRunner.RunAsync("blender", "export", package, "a_test", scratch.PathOf("out.blend"));

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: ").And.Contain("does not parse").And.NotContain("--rig");
    }

    [Fact]
    public async Task Export_ClipWithAnotherTickLength_IsRefused()
    {
        using var scratch = new Scratch();
        var key = new ResourceKey(ClipResource.TypeId, 0, FnvHash.Fnv64Lower("a_test"));
        var clip = new ClipResource(key, ClipTestData.BuildClipBytes("a_test", 4, []));
        clip.CodecData.TickLength = 0.05f;
        var package = await TestPackages.CreateAsync(scratch.PathOf("clip.package"), [new(key, clip.Data.ToArray())]);

        var run = await CliRunner.RunAsync("blender", "export", package, "a_test", scratch.PathOf("out.blend"),
            "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: ").And.Contain("its tick is 0.05 seconds").And.Contain("1/30");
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
        run.Err.Should().MatchRegex($@"note: clip {DanceKey} from {Regex.Escape(Path.Combine(install!.Path, "Data", "Client", "ClientDeltaBuild"))}\d\.package");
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
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Export_OutputFolderThatTakesNoNewFile_FailsBeforeBlender()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the test takes the write permission of a folder away");
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "a privileged process writes to every folder");
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true);
        var folder = scratch.PathOf("readonly");
        Directory.CreateDirectory(folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var run = await CliRunner.RunAsync("blender", "export", package, "a_test", Path.Combine(folder, "out.blend"),
                "--blender", "/no/such/blender");

            run.ExitCode.Should().Be(ExitCodes.Failure);
            run.Err.Should().StartWith("error: the folder of the output cannot be written: ").And.Contain(folder)
                .And.NotContain("Blender");
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task Export_CheckOfTheOutput_LeavesNoFileBehind()
    {
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true);
        Directory.CreateDirectory(scratch.PathOf("out"));

        var run = await CliRunner.RunAsync("blender", "export", package, "a_test", scratch.PathOf("out", "a.blend"),
            "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Contain("/no/such/blender", "the output is fine, so the run goes on to the search for Blender");
        Directory.GetFileSystemEntries(scratch.PathOf("out")).Should().BeEmpty();
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task ExportRig_RigsFolderWithAFolderThatCannotBeRead_WarnsAndGoesOn()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the test takes the permissions of a folder away");
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "a privileged process reads every folder");
        using var scratch = new Scratch();
        // The folder that cannot be read comes before the folder of the rig in the walk.
        var locked = scratch.PathOf("rigs", "a-locked");
        Directory.CreateDirectory(locked);
        Directory.CreateDirectory(scratch.PathOf("rigs", "b-pack"));
        await ClipPackageAsync(scratch.PathOf("rigs", "b-pack", "rig.package"), "a_other", withRig: true);
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            var run = await CliRunner.RunAsync("blender", "export-rig", "auRig", scratch.PathOf("out.blend"),
                "--rigs", scratch.PathOf("rigs"), "--blender", "/no/such/blender");

            run.Err.Should().Contain($"warning: the folder {locked} cannot be read, so its packages are not searched");
            run.Err.Should().NotContain("rig auRig").And.Contain("/no/such/blender",
                "the rig is found in the other folder, so the run goes on to the search for Blender");
            run.Err.Split('\n').Count(l => l.Contains("cannot be read", StringComparison.Ordinal)).Should().Be(1,
                "the folder is walked one time in a run");
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task ExportRig_DamagedRig_NamesTheRigBeforeBlender()
    {
        // A trailing byte after a clear RIG is refused by the RIG reader with ResourceFormatException. The error keeps
        // the "rig <name>:" prefix, and it comes before the search for Blender.
        using var scratch = new Scratch();
        TestBone[] bones =
        [
            new("b__ROOT__", -1, (0, 1, 0), (0, 0, 0, 1)),
            new("b__Child__", 0, (0, 0.5f, 0), (0, 0, 0, 1)),
        ];
        byte[] damaged = [.. ClipTestData.BuildRigBytes(bones), 0];
        var package = await TestPackages.CreateAsync(scratch.PathOf("rig.package"),
        [
            new(new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig")), damaged),
        ]);

        var run = await CliRunner.RunAsync("blender", "export-rig", "auRig", scratch.PathOf("out.blend"),
            "--rigs", package, "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: rig auRig").And.Contain("RIG").And.NotContain("/no/such/blender");
    }

    [Fact]
    public async Task Export_ClipWithKeysAfterItsEnd_WarnsWithTheCount()
    {
        using var scratch = new Scratch();
        TestBone[] bones =
        [
            new("b__ROOT__", -1, (0, 1, 0), (0, 0, 0, 1)),
            new("b__Child__", 0, (0, 0.5f, 0), (0, 0, 0, 1)),
        ];
        // 4 ticks, and frames at ticks 0, 4 and 7: the last two are at or after the end.
        var clip = ClipTestData.BuildClipBytes("a_late", 4,
        [
            new TestChannel(FnvHash.Fnv32Lower("b__Child__"), ClipSubTargetType.Orientation,
                ClipChannelType.F4SuperHighPrecisionQuaternion, 0, 1,
                [new TestFrame(0, 0, [0, 0, 0, 4095]), new TestFrame(4, 0, [0, 0, 0, 4095]), new TestFrame(7, 0, [0, 0, 0, 4095])]),
        ]);
        var package = await TestPackages.CreateAsync(scratch.PathOf("late.package"),
        [
            new(new ResourceKey(ClipResource.TypeId, 0, FnvHash.Fnv64Lower("a_late")), clip),
            new(new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig")), ClipTestData.BuildRigBytes(bones)),
        ]);

        var run = await CliRunner.RunAsync("blender", "export", package, "a_late", scratch.PathOf("out.blend"),
            "--blender", "/no/such/blender");

        run.Err.Should().Contain(
            $"warning: clip {TestClipKey("a_late")}: 2 keys lie at or after the end of the clip (4 ticks); the .blend does not have them (a channel whose keys all lie there keeps the value of its first key)");
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Export_BlenderThatDoesNotFinish_NamesTheTimeoutOption()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the fake Blender is a shell script");
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true);
        // Answers --version as Blender does, and never finishes a script run.
        var fake = scratch.PathOf("blender");
        await File.WriteAllTextAsync(fake,
            "#!/bin/sh\nif [ \"$1\" = \"--version\" ]; then echo 'Blender 5.3.1'; exit 0; fi\necho 'working on it'\nexec sleep 600\n");
        File.SetUnixFileMode(fake, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var output = scratch.PathOf("out.blend");

        // 3 seconds: the limit starts before the process does, and the script must print its line first, also on a
        // busy machine. The fake file is in the scratch folder below the test output, not in the temporary folder of
        // the system, which can refuse to start a file.
        var run = await CliRunner.RunAsync("blender", "export", package, "a_test", output, "--timeout", "3",
            "--blender", fake);

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Contain("error: Blender failed: Blender did not finish within 3 seconds (mode 'build') and was stopped.")
            .And.Contain("  working on it", "the last lines of Blender show where it was")
            .And.Contain("  use --timeout <seconds> for a longer limit (1 to 86400)");
        File.Exists(output).Should().BeFalse();
        Directory.GetFiles(scratch.Root, "*.tmp-*").Should().BeEmpty();
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task ExportRig_PackageFileThatCannotBeRead_WarnsAndGoesOn()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the test takes the permissions of a file away");
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "a privileged process reads every file");
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("rigs"));
        // The file that cannot be read comes before the package of the rig in the order of the search.
        var locked = await TestPackages.StblPackageAsync(scratch.PathOf("rigs", "a-locked.package"), 1);
        await ClipPackageAsync(scratch.PathOf("rigs", "b-rig.package"), "a_other", withRig: true);
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            var run = await CliRunner.RunAsync("blender", "export-rig", "auRig", scratch.PathOf("out.blend"),
                "--rigs", scratch.PathOf("rigs"), "--blender", "/no/such/blender");

            run.Err.Should().Contain($"warning: {locked}: cannot be read, skipped: ");
            run.Err.Should().NotContain("rig auRig").And.Contain("/no/such/blender",
                "the rig is found in the next package, so the run goes on to the search for Blender");
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(16)]
    [InlineData(64)]
    [InlineData(-16)]
    public async Task ExportRig_DataThatIsNoRigWithBones_IsRefused_AndTheMessageNamesThePackage(int length)
    {
        // The RIG reader keeps junk as raw Granny data, and 16 zero bytes (the row -16) read as a rig of the Clear
        // form with no bone. Before, the first gave an error that named no package, and the second a .blend with no
        // bone.
        using var scratch = new Scratch();
        var data = new byte[Math.Abs(length)];
        for (int i = 0; length > 0 && i < length; i++)
            data[i] = (byte)(0xA5 + (i * 7));
        var key = new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig"));
        var package = await TestPackages.CreateAsync(scratch.PathOf("rig.package"), [new(key, data)]);

        var run = await CliRunner.RunAsync("blender", "export-rig", "auRig", scratch.PathOf("out.blend"),
            "--rigs", package, "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Be(string.Create(CultureInfo.InvariantCulture,
            $"error: rig auRig ({KeyFormat.Compact(key)}): {package} holds {data.Length} bytes under that key that are no rig with bones (the search stops at the first package that holds the key: repair or replace the file, or give a package that holds a good copy before it with --rigs)") + Environment.NewLine);
        File.Exists(scratch.PathOf("out.blend")).Should().BeFalse();
    }

    [Fact]
    public async Task Export_ADamagedRig_NamesTheRigAndItsPackage_NotTheClip()
    {
        using var scratch = new Scratch();
        TestBone[] bones = [new("b__ROOT__", -1, (0, 1, 0), (0, 0, 0, 1))];
        byte[] damaged = ClipTestData.BuildRigBytes(bones)[..^1];
        var key = new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig"));
        var rigs = await TestPackages.CreateAsync(scratch.PathOf("rigs.package"), [new(key, damaged)]);
        var package = await TestPackages.CreateAsync(scratch.PathOf("clip.package"),
            [new(new ResourceKey(ClipResource.TypeId, 0, FnvHash.Fnv64Lower("a_test")), ClipTestData.BuildClipBytes("a_test", 4, []))]);

        var run = await CliRunner.RunAsync("blender", "export", package, "a_test", scratch.PathOf("out.blend"),
            "--rigs", rigs, "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Contain(string.Create(CultureInfo.InvariantCulture,
                $"error: rig auRig ({KeyFormat.Compact(key)}): {rigs} holds {damaged.Length} bytes under that key that are no rig with bones: RIG"))
            .And.Contain("repair or replace the file, or give a package that holds a good copy before it with --rigs)")
            .And.NotContain("/no/such/blender");
    }

    [Fact]
    public async Task Export_JunkRigDataInThePackageOfTheClip_DoesNotAdviseRigs()
    {
        // The package of the clip is read first for the rig, so a good --rigs package is not reached.
        using var scratch = new Scratch();
        var key = new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig"));
        var package = await TestPackages.CreateAsync(scratch.PathOf("clip.package"),
        [
            new(new ResourceKey(ClipResource.TypeId, 0, FnvHash.Fnv64Lower("a_test")), ClipTestData.BuildClipBytes("a_test", 4, [])),
            new(key, [1, 2, 3]),
        ]);
        var rigs = await ClipPackageAsync(scratch.PathOf("rigs.package"), "a_other", withRig: true);

        var run = await CliRunner.RunAsync("blender", "export", package, "a_test", scratch.PathOf("out.blend"),
            "--rigs", rigs, "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().EndWith(
            $"error: rig auRig ({KeyFormat.Compact(key)}): {package} holds 3 bytes under that key that are no rig with bones (the package of the clip is read first for the rig, before each --rigs path: repair or remove that entry, or export the clip from a package that does not hold the rig)" + Environment.NewLine);
    }

    [Fact]
    public async Task ExportRig_JunkRigDataInAGamePackage_AdvisesRigs_AndSaysThatTheGameIsThenNotSearched()
    {
        using var scratch = new Scratch();
        string gameDir = scratch.PathOf("game");
        Directory.CreateDirectory(Path.Combine(gameDir, "Data", "Client"));
        var key = new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig"));
        var package = await TestPackages.CreateAsync(Path.Combine(gameDir, "Data", "Client", "ClientFullBuild0.package"), [new(key, [1, 2, 3])]);
        var install = new GameInstall(gameDir, [gameDir], "test");

        var run = () => RunWithGameAsync(() => install, "export-rig", "auRig", scratch.PathOf("out.blend"),
            "--blender", "/no/such/blender");

        (await run.Should().ThrowAsync<CliException>()).WithMessage(
            $"rig auRig ({KeyFormat.Compact(key)}): {package} holds 3 bytes under that key that are no rig with bones (the search stops at the first package that holds the key, because a later package of the game holds an older copy: repair the files of the game, or give a package that holds a good copy with --rigs (the game folder is then not searched))");
    }

    [Fact]
    public async Task ExportRig_JunkRigDataInTheFirstRigsFile_AdvisesAGoodCopyBeforeIt_AndThatStepWorks()
    {
        using var scratch = new Scratch();
        var key = new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig"));
        var junk = await TestPackages.CreateAsync(scratch.PathOf("junk.package"), [new(key, [1, 2, 3])]);
        var good = await ClipPackageAsync(scratch.PathOf("good.package"), "a_other", withRig: true);

        var run = await CliRunner.RunAsync("blender", "export-rig", "auRig", scratch.PathOf("out.blend"),
            "--rigs", junk + "," + good, "--blender", "/no/such/blender");
        run.Err.Should().Be(
            $"error: rig auRig ({KeyFormat.Compact(key)}): {junk} holds 3 bytes under that key that are no rig with bones (the search stops at the first package that holds the key: repair or replace the file, or give a package that holds a good copy before it with --rigs)" + Environment.NewLine);

        var advised = await CliRunner.RunAsync("blender", "export-rig", "auRig", scratch.PathOf("out.blend"),
            "--rigs", good + "," + junk, "--blender", "/no/such/blender");
        advised.Err.Should().NotContain("no rig with bones").And.Contain("/no/such/blender");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExportRig_ADeltaPackageNamedAsAFileAndFoundInItsFolder_StillRemovesTheRigInTheFolder(bool fileFirst)
    {
        // The rule of a place in the list decides, not the file: the order of the two --rigs paths changes nothing.
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("rigs"));
        var key = new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig"));
        var delta = await TestPackages.CreateAsync(scratch.PathOf("rigs", "SimulationDeltaBuild0.package"), [new(key, [])]);
        await ClipPackageAsync(scratch.PathOf("rigs", "SimulationFullBuild0.package"), "a_other", withRig: true);
        string folder = scratch.PathOf("rigs");

        var run = await CliRunner.RunAsync("blender", "export-rig", "auRig", scratch.PathOf("out.blend"),
            "--rigs", fileFirst ? delta + "," + folder : folder + "," + delta, "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Contain($"note: {delta} removes {KeyFormat.Compact(key)}")
            .And.Contain($"error: rig auRig ({KeyFormat.Compact(key)}) not found in ")
            .And.NotContain("/no/such/blender");
    }

    [Fact]
    public async Task Export_ThePackageOfTheClipBelowTheRigsFolder_IsReadThereAsAPackageOfTheFolder()
    {
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("rigs"));
        var key = new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig"));
        var package = await TestPackages.CreateAsync(scratch.PathOf("rigs", "ClientDeltaBuild0.package"),
        [
            new(new ResourceKey(ClipResource.TypeId, 0, FnvHash.Fnv64Lower("a_test")), ClipTestData.BuildClipBytes("a_test", 4, [])),
            new(key, []),
        ]);
        await ClipPackageAsync(scratch.PathOf("rigs", "ClientFullBuild0.package"), "a_other", withRig: true);

        var run = await CliRunner.RunAsync("blender", "export", package, "a_test", scratch.PathOf("out.blend"),
            "--rigs", scratch.PathOf("rigs"), "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Contain($"note: {package} removes {KeyFormat.Compact(key)}")
            .And.Contain("not found in ").And.NotContain("/no/such/blender");
    }

    [Fact]
    public async Task Import_AClipHeaderPackageNamedAsThePackage_IsInTheHeaderListUnderBothRules()
    {
        // <package> is a ClipHeader.package of the --base folder with an empty header entry. As the named package the
        // entry counts as no entry. As a package of the folder it removes the header, so the header of the package
        // of the clip, which the game does not use, is not taken.
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("base"));
        await ClipPackageAsync(scratch.PathOf("base", "ClientFullBuild0.package"), "a_test", withRig: true, headerName: "a_test");
        var headerKey = new ResourceKey(ClipHeaderResource.TypeId, 0, FnvHash.Fnv64Lower("a_test"));
        var package = await TestPackages.CreateAsync(scratch.PathOf("base", "ClipHeader.package"), [new(headerKey, [])]);
        var blend = scratch.PathOf("in.blend");
        await File.WriteAllBytesAsync(blend, [0], TestContext.Current.CancellationToken);

        var run = await CliRunner.RunAsync("blender", "import", blend, package, "a_test", "--output", scratch.PathOf("out.package"),
            "--base", scratch.PathOf("base"), "--blender", "/no/such/blender");

        run.Err.Should().Contain($"note: {package} removes {KeyFormat.Compact(headerKey)}").And.Contain("no clip header");
    }

    [Fact]
    public async Task Import_ThePackageBelowTheBaseFolder_IsReadThereAsAPackageOfTheFolder()
    {
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("base"));
        var clipKey = new ResourceKey(ClipResource.TypeId, 0, FnvHash.Fnv64Lower("a_test"));
        var package = await TestPackages.CreateAsync(scratch.PathOf("base", "ClientDeltaBuild0.package"), [new(clipKey, [])]);
        await ClipPackageAsync(scratch.PathOf("base", "ClientFullBuild0.package"), "a_test", withRig: true);
        var blend = scratch.PathOf("in.blend");
        await File.WriteAllBytesAsync(blend, [0], TestContext.Current.CancellationToken);

        var run = await CliRunner.RunAsync("blender", "import", blend, package, "a_test", "--output", scratch.PathOf("out.package"),
            "--base", scratch.PathOf("base"), "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Contain($"note: {package} removes {KeyFormat.Compact(clipKey)}")
            .And.Contain($"clip {KeyFormat.Compact(clipKey)} not found in ");
    }

    [Fact]
    public async Task ExportRig_AnEmptyEntryOfADeltaBuild_RemovesTheRig_AndTheOlderCopyIsNotTaken()
    {
        // The game removes a resource with an empty entry in a delta build, and the game data has such entries for
        // rigs. The search read the empty entry as the rig before, and wrote a .blend with no bone.
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("rigs"));
        await ClipPackageAsync(scratch.PathOf("rigs", "ClientFullBuild0.package"), "a_other", withRig: true);
        var key = new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig"));
        var delta = await TestPackages.CreateAsync(scratch.PathOf("rigs", "ClientDeltaBuild0.package"), [new(key, [])]);

        var run = await CliRunner.RunAsync("blender", "export-rig", "auRig", scratch.PathOf("out.blend"),
            "--rigs", scratch.PathOf("rigs"), "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Contain($"note: {delta} removes {KeyFormat.Compact(key)} (its entry is empty), so the search of its folder stops there: a later package of the folder can only hold the copy that was removed")
            .And.Contain($"error: rig auRig ({KeyFormat.Compact(key)}) not found in {scratch.PathOf("rigs")}");
        run.Err.Should().NotContain("/no/such/blender", "the run stops before the search for Blender");

        // The rig that the delta build does not touch still comes from the full build.
        var other = await CliRunner.RunAsync("blender", "export-rig", "cuRig", scratch.PathOf("out.blend"),
            "--rigs", scratch.PathOf("rigs"), "--blender", "/no/such/blender");
        other.Err.Should().NotContain("removes").And.Contain("/no/such/blender");
    }

    [Fact]
    public async Task Export_AnEmptyRigEntryInThePackageOfTheClip_IsNoRig_AndTheSearchGoesOn()
    {
        using var scratch = new Scratch();
        var clip = ClipTestData.BuildClipBytes("a_test", 4, []);
        var rigKey = new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig"));
        var package = await TestPackages.CreateAsync(scratch.PathOf("clip.package"),
        [
            new(new ResourceKey(ClipResource.TypeId, 0, FnvHash.Fnv64Lower("a_test")), clip),
            new(rigKey, []),
        ]);
        var rigs = await ClipPackageAsync(scratch.PathOf("rigs.package"), "a_other", withRig: true);
        Directory.CreateDirectory(scratch.PathOf("none"));

        // With no other place that holds the rig, the rig is not found: the empty entry is not taken as a rig.
        var alone = await CliRunner.RunAsync("blender", "export", package, "a_test", scratch.PathOf("out.blend"),
            "--rigs", scratch.PathOf("none"), "--blender", "/no/such/blender");
        alone.ExitCode.Should().Be(ExitCodes.Failure);
        alone.Err.Should().Contain($"error: rig auRig ({KeyFormat.Compact(rigKey)}) not found in {package}, {scratch.PathOf("none")}")
            .And.NotContain("removes", "a package that the command line names is read as it is");

        var run = await CliRunner.RunAsync("blender", "export", package, "a_test", scratch.PathOf("out.blend"),
            "--rigs", rigs, "--blender", "/no/such/blender");

        run.Err.Should().NotContain("not found").And.Contain("/no/such/blender",
            "the rig comes from the --rigs package, so the run goes on to the search for Blender");
    }

    [Fact]
    public async Task ExportRig_AnEmptyEntryInARigsPackageFile_IsNoRig_AndTheNextPathGivesTheRig()
    {
        using var scratch = new Scratch();
        var key = new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig"));
        var empty = await TestPackages.CreateAsync(scratch.PathOf("a.package"), [new(key, [])]);
        var good = await ClipPackageAsync(scratch.PathOf("b.package"), "a_other", withRig: true);

        var run = await CliRunner.RunAsync("blender", "export-rig", "auRig", scratch.PathOf("out.blend"),
            "--rigs", empty + "," + good, "--blender", "/no/such/blender");

        run.Err.Should().NotContain("removes").And.NotContain("not found").And.Contain("/no/such/blender");

        var alone = await CliRunner.RunAsync("blender", "export-rig", "auRig", scratch.PathOf("out.blend"),
            "--rigs", empty, "--blender", "/no/such/blender");
        alone.Err.Should().Be($"error: rig auRig ({KeyFormat.Compact(key)}) not found in {empty}; give a --rigs path that holds the rig" + Environment.NewLine);
    }

    [Fact]
    public async Task Import_AnEmptyClipHeaderEntryInThePackage_IsNoHeader_AndTheSearchGoesOn()
    {
        // The package of the mod is a file that the command line names. An empty entry there is no clip header, and
        // the header of the folder of the clip is the one to update.
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("base"));
        await ClipPackageAsync(scratch.PathOf("base", "ClientFullBuild0.package"), "a_test", withRig: true, headerName: "a_test");
        var headerKey = new ResourceKey(ClipHeaderResource.TypeId, 0, FnvHash.Fnv64Lower("a_test"));
        var mod = await TestPackages.CreateAsync(scratch.PathOf("mod.package"), [new(headerKey, [])]);
        var blend = scratch.PathOf("in.blend");
        await File.WriteAllBytesAsync(blend, [0], TestContext.Current.CancellationToken);

        var run = await CliRunner.RunAsync("blender", "import", blend, mod, "a_test", "--output", scratch.PathOf("out.package"),
            "--base", scratch.PathOf("base"), "--blender", "/no/such/blender");

        run.Err.Should().NotContain("removes").And.NotContain("no clip header");

        // An empty header entry in a package of the folder is the record of a delta build: the search stops there.
        // (The header search reads the ClipHeader.package files of the folder and the package of the clip.)
        var record = await TestPackages.CreateAsync(scratch.PathOf("base", "ClipHeader.package"), [new(headerKey, [])]);
        var removed = await CliRunner.RunAsync("blender", "import", blend, mod, "a_test", "--output", scratch.PathOf("out2.package"),
            "--base", scratch.PathOf("base"), "--blender", "/no/such/blender");
        removed.Err.Should().Contain($"note: {record} removes {KeyFormat.Compact(headerKey)} (its entry is empty), so the search of its folder stops there")
            .And.Contain("no clip header");
    }

    [Theory]
    [InlineData("--rigs")]
    [InlineData("--base")]
    public async Task ListPathThatDoesNotExist_IsRefusedBeforeAnySearch(string option)
    {
        // The rig and the clip are in the package, so no search reaches the path. A wrong path is still an error.
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true);
        var missing = scratch.PathOf("no-such-folder");
        string[] args = option == "--rigs"
            ? ["blender", "export", package, "a_test", scratch.PathOf("out.blend"), "--rigs", missing]
            : ["blender", "import", scratch.PathOf("in.blend"), package, "a_test", "--output", scratch.PathOf("out.package"), "--base", missing];

        var run = await CliRunner.RunAsync([.. args, "--blender", "/no/such/blender"]);

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Be($"error: {option} path not found: {missing}" + Environment.NewLine);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Export_NewOutput_DoesNotWalkTheRigsFoldersThatTheSearchDidNotNeed()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the test takes the permissions of a folder away");
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "a privileged process reads every folder");
        using var scratch = new Scratch();
        // The rig is in the package of the clip. The --rigs folder holds a folder that cannot be read: a walk of it
        // gives a warning, so no warning shows that it was not walked.
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true);
        var locked = scratch.PathOf("rigs", "locked");
        Directory.CreateDirectory(locked);
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            var run = await CliRunner.RunAsync("blender", "export", package, "a_test", scratch.PathOf("out.blend"),
                "--rigs", scratch.PathOf("rigs"), "--blender", "/no/such/blender");

            run.Err.Should().NotContain("cannot be read").And.Contain("/no/such/blender");
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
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
        run.Err.Should().Contain("note: rig auRig (the actor 'a' of the clip name)").And.Contain("error: ").And.Contain(package)
            .And.Contain(scratch.PathOf("rigs")).And.Contain("give a --rigs path that holds the rig").And.NotContain("TS4TOOLS_GAME_DIR");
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
        run.Err.Should().Contain("error: ").And.Contain("F4HighPrecisionNormalizedQuaternion");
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

    // The instances are the ones of these clips in the game (ClipNames_HaveTheInstanceOfTheGame reads them there). The
    // legacy routine FNV64CLIP.GetHash gives another value for the second name (an actor that is not 'a') and for the
    // third and fourth (a hash with the top bit set).
    [Theory]
    [InlineData(DanceName, DanceInstance)]
    [InlineData("c_motive_bladder_idle_dance_x", 0x777E318A4D1876B2)]
    [InlineData("a_react_dislike_handsOnFace_seated_x", 0xD2C0CED507689BE1)]
    [InlineData("a2o_bathtub_mermaid_takeBath_getIn_jets_bathtub", 0x8D4314F46096231F)]
    public void ClipInstanceOf_IsTheHashOfTheLowerCaseName(string name, ulong instance)
    {
        BlenderCommand.ClipInstanceOf(name).Should().Be(instance);
        BlenderCommand.ClipInstanceOf(name.ToUpperInvariant()).Should().Be(instance);
    }

    /// <summary>
    /// The rule that turns a clip name into an instance, against the game: each clip of the base game full build that
    /// has a name is stored under <see cref="BlenderCommand.ClipInstanceOf"/> of that name. The eight
    /// <c>_secondaryMotion_additiveClip_*</c> clips are the only ones of a game install that are not.
    /// </summary>
    [Fact]
    [Trait("Category", "RealData")]
    public async Task ClipNames_HaveTheInstanceOfTheGame()
    {
        var gameDir = Environment.GetEnvironmentVariable(GameInstallLocator.EnvironmentVariable);
        var game = string.IsNullOrWhiteSpace(gameDir) ? null : Path.Combine(gameDir, GameRelative);
        Assert.SkipWhen(game is null || !File.Exists(game), $"{GameRelative} is not found (TS4TOOLS_GAME_DIR)");

        int named = 0, child = 0, topBit = 0;
        List<string> wrong = [];
        await using var package = await DbpfPackage.OpenAsync(game!);
        foreach (var entry in package.Resources.Where(e => e.Key.ResourceType == ClipResource.TypeId))
        {
            var clip = new ClipResource(entry.Key, (await package.GetResourceDataAsync(entry)).ToArray());
            if (clip.ClipName.Length == 0 || clip.ClipName.StartsWith("_secondaryMotion_", StringComparison.Ordinal))
                continue;
            named++;
            if (clip.ClipName.StartsWith("c_", StringComparison.Ordinal))
                child++;
            if (entry.Key.Instance >> 63 != 0)
                topBit++;
            if (BlenderCommand.ClipInstanceOf(clip.ClipName) != entry.Key.Instance)
                wrong.Add($"{clip.ClipName} {entry.Key.Instance:X16}");
        }

        wrong.Should().BeEmpty();
        named.Should().BeGreaterThan(9000);
        child.Should().BeGreaterThan(100, "the rule must hold for an actor that is not 'a'");
        topBit.Should().BeGreaterThan(1000, "the rule must hold for a hash with the top bit set");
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
        run.Err.Should().Contain("note: removed 21 IK channels (use --keep-ik to keep them)")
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
        ik.Should().HaveCount(21);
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
        ulong instance = FnvHash.Fnv64Lower(name);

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
    public async Task Import_NameOfAnotherClipOfThePackage_WarnsThatItIsReplaced()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var dance = await DancePackageAsync(game, scratch.PathOf("dance.package"));
        var blend = await ExportDanceAsync(blender, dance, scratch.PathOf("dance.blend"));
        // A second package: the dance clip, and another clip under the name that --name gives.
        const string name = "c_test_blender_taken_x";
        ulong taken = FnvHash.Fnv64Lower(name);
        List<TestResource> resources = [];
        await using (var source = await DbpfPackage.OpenAsync(dance))
        {
            foreach (var entry in source.Resources)
                resources.Add(new(entry.Key, (await source.GetResourceDataAsync(entry)).ToArray()));
        }
        resources.Add(new(new ResourceKey(ClipResource.TypeId, 0, taken), ClipTestData.BuildClipBytes(name, 4, [])));
        var package = await TestPackages.CreateAsync(scratch.PathOf("two.package"), resources);
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--name", name, "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Contain($"warning: {package} holds a clip {ClipResource.TypeId:X8}:00000000:{taken:X16} already, the instance of the name '{name}'; the output holds the new clip in its place");
        (await ReadClipAsync(output, taken)).CodecData.NumTicks.Should().Be(166, "the new clip is in the place of the old one");
    }

    [Theory]
    [InlineData("export")]
    [InlineData("export-rig")]
    [InlineData("import")]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task OutputNameOf255Bytes_PassesTheCheckOfTheOutput(string action)
    {
        // The temporary name is cut to fit, so the longest name of a file is a valid output. The run then stops at the
        // missing Blender, which comes after the check of the output.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the limit of a file name is the one of Linux and macOS");
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true);
        string output = FileSystemTestSetups.LongNameOrSkip(scratch.Root, new string('n', 249) + ".blend");
        File.WriteAllBytes(scratch.PathOf("in.blend"), [1]);

        var run = action switch
        {
            "export" => await CliRunner.RunAsync("blender", "export", package, "a_test", output, "--blender", "/no/such/blender"),
            "export-rig" => await CliRunner.RunAsync("blender", "export-rig", "auRig", output, "--rigs", package, "--blender", "/no/such/blender"),
            _ => await CliRunner.RunAsync("blender", "import", scratch.PathOf("in.blend"), package, "a_test", "--output", output,
                "--blender", "/no/such/blender"),
        };

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().NotContain("too long").And.NotContain("cannot be written").And.Contain("/no/such/blender");
        Directory.GetFiles(scratch.Root, "*.tmp-*").Should().BeEmpty();
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Export_OutputNameLongerThanAFileName_SaysSoBeforeBlender()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the limit of a file name is the one of Linux and macOS");
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true);
        string name = new string('n', 250) + ".blend";

        var run = await CliRunner.RunAsync("blender", "export", package, "a_test", scratch.PathOf(name),
            "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: the name of the output is too long: ").And.NotContain("cannot be written")
            .And.NotContain("Blender");
        Directory.GetFiles(scratch.Root, "*.tmp-*").Should().BeEmpty();
    }

    [Fact]
    public async Task Import_HeaderInThePackage_IsTheHeaderOfAClipThatComesFromABaseFolder()
    {
        // <package> holds a clip header for the clip and not the clip. The clip comes from --base, which has no
        // header for it. The header of <package> is the one that the output keeps, so it is the one to update:
        // without that, the output held a header of the old movement beside the new clip.
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("base"));
        await ClipPackageAsync(scratch.PathOf("base", "clips.package"), "a_test", withRig: true);
        var headerKey = new ResourceKey(ClipHeaderResource.TypeId, 0, FnvHash.Fnv64Lower("a_test"));
        var package = await TestPackages.CreateAsync(scratch.PathOf("mod.package"),
            [new(headerKey, ClipTestData.BuildClipBytes("a_test", 4, []))]);
        var blend = scratch.PathOf("in.blend");
        await File.WriteAllTextAsync(blend, "not read: the run stops at the search for Blender");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, "a_test", "--output",
            scratch.PathOf("out.package"), "--base", scratch.PathOf("base"), "--blender", "/no/such/blender");

        run.Err.Should().NotContain("no clip header").And.Contain("/no/such/blender");
    }

    [Fact]
    public async Task Import_NameThatIsTaken_WarnsBeforeBlenderStarts()
    {
        // The warnings about a name that is taken need no Blender, so they come before the search for it.
        using var scratch = new Scratch();
        ulong other = FnvHash.Fnv64Lower("c_other");
        var package = await TestPackages.CreateAsync(scratch.PathOf("two.package"),
        [
            new(new ResourceKey(ClipResource.TypeId, 0, FnvHash.Fnv64Lower("a_test")), ClipTestData.BuildClipBytes("a_test", 4, [])),
            new(new ResourceKey(ClipResource.TypeId, 0, other), ClipTestData.BuildClipBytes("c_other", 4, [])),
            new(new ResourceKey(ClipHeaderResource.TypeId, 0, other), ClipTestData.BuildClipBytes("c_other", 4, [])),
        ]);
        var blend = scratch.PathOf("in.blend");
        await File.WriteAllTextAsync(blend, "not read: the run stops at the search for Blender");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, "a_test", "--output",
            scratch.PathOf("out.package"), "--name", "c_other", "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Contain("holds a clip " + KeyFormat.Compact(new ResourceKey(ClipResource.TypeId, 0, other)) + " already")
            .And.Contain("the output does not hold that header").And.Contain("/no/such/blender");
        run.Err.IndexOf("the output does not hold that header", StringComparison.Ordinal).Should()
            .BeLessThan(run.Err.IndexOf("/no/such/blender", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Export_PackageThatIsNotValid_WarnsOneTimeForTwoSearches()
    {
        // Without a package argument, the clip and the rig both come from the game folder: two searches read the
        // same list. The package that is not valid comes first in both, and gets one warning.
        using var scratch = new Scratch();
        var gameDir = scratch.PathOf("game");
        var client = Path.Combine(gameDir, "Data", "Client");
        Directory.CreateDirectory(client);
        await ClipPackageAsync(Path.Combine(client, "ClientFullBuild0.package"), "a_test", withRig: true);
        var bad = Path.Combine(client, "ClientDeltaBuild0.package");
        await File.WriteAllTextAsync(bad, "this is not a package");
        var install = new GameInstall(gameDir, [gameDir], "test");

        var run = await RunWithGameCapturedAsync(() => install, "export", "a_test", scratch.PathOf("out.blend"),
            "--blender", "/no/such/blender");

        run.Err.Should().Contain("/no/such/blender", "the clip and the rig are found, so the run goes on to Blender");
        run.Err.Split('\n').Count(l => l.Contains("not a valid package", StringComparison.Ordinal)).Should().Be(1);
    }

    [Fact]
    public async Task Import_NameOfAClipWithAHeader_TakesThatHeaderOutWhenTheNewClipHasNone()
    {
        // <package> holds the clip a_test with no header, and a clip c_other with a header. The clip a_test goes under
        // the name c_other: the header that stays would belong to the clip that is replaced.
        var blender = BlenderPath;
        Assert.SkipWhen(blender is null, $"{BlenderLocator.EnvironmentVariable} is not set");
        using var scratch = new Scratch();
        var source = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true);
        var blend = scratch.PathOf("a.blend");
        (await CliRunner.RunAsync("blender", "export", source, "a_test", blend, "--blender", blender!))
            .ExitCode.Should().Be(ExitCodes.Success);
        ulong other = FnvHash.Fnv64Lower("c_other");
        List<TestResource> resources = [];
        await using (var opened = await DbpfPackage.OpenAsync(source))
        {
            foreach (var entry in opened.Resources)
                resources.Add(new(entry.Key, (await opened.GetResourceDataAsync(entry)).ToArray()));
        }
        resources.Add(new(new ResourceKey(ClipResource.TypeId, 0, other), ClipTestData.BuildClipBytes("c_other", 4, [])));
        resources.Add(new(new ResourceKey(ClipHeaderResource.TypeId, 0, other), ClipTestData.BuildClipBytes("c_other", 4, [])));
        var package = await TestPackages.CreateAsync(scratch.PathOf("two.package"), resources);
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, "a_test", "--output", output,
            "--name", "c_other", "--blender", blender!);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        string headerKey = KeyFormat.Compact(new ResourceKey(ClipHeaderResource.TypeId, 0, other));
        run.Err.Should().Contain("holds a clip " + KeyFormat.Compact(new ResourceKey(ClipResource.TypeId, 0, other)) + " already")
            .And.Contain($"holds a clip header {headerKey} for the name 'c_other', and the new clip has none; the output does not hold that header");
        (await ReadHeaderAsync(output, other)).Should().BeNull();
        (await ReadClipAsync(output, other)).ClipName.Should().Be("c_other");
        (await ReadClipAsync(output, FnvHash.Fnv64Lower("a_test"))).ClipName.Should().Be("a_test", "the old clip stays");
    }

    [Fact]
    [Trait("Category", "RealData")]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task TerminateSignal_ToACommandThatStartsNoProcess_EndsItByTheSignal()
    {
        // Only 'blender' turns a terminate signal into a cancelled run. Every other command ends by the signal, as
        // the released versions do: a script that reads the exit status still sees the signal, and for 'compare'
        // and 'scan' exit code 1 keeps its one meaning.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the test sends a POSIX signal");
        var gameDir = Environment.GetEnvironmentVariable(GameInstallLocator.EnvironmentVariable);
        var client = string.IsNullOrWhiteSpace(gameDir) ? null : Path.Combine(gameDir, "Data", "Client");
        Assert.SkipWhen(client is null || !Directory.Exists(client), "the game folder is not found (TS4TOOLS_GAME_DIR)");
        var tool = Path.Combine(AppContext.BaseDirectory, "ts4tools.dll");
        var host = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "dotnet"));
        Assert.SkipUnless(File.Exists(host), $"the dotnet host is not at {host}");

        // A scan of the client packages with a round trip takes minutes; it reads the game and writes nothing.
        var start = new ProcessStartInfo(host)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in (string[])[tool, "scan", client!, "--roundtrip", "--quiet"])
            start.ArgumentList.Add(argument);
        using var run = Process.Start(start)!;
        var stderr = run.StandardError.ReadToEndAsync();
        var stdout = run.StandardOutput.ReadToEndAsync();
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
            run.HasExited.Should().BeFalse("the scan is still at work after 2 seconds");
            using (var kill = Process.Start("kill", ["-TERM", run.Id.ToString(CultureInfo.InvariantCulture)]))
                await kill.WaitForExitAsync();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await run.WaitForExitAsync(limit.Token);

            run.ExitCode.Should().Be(128 + 15, "the process ends by SIGTERM");
            (await stderr).Should().NotContain("error: cancelled");
            await stdout;
        }
        finally
        {
            if (!run.HasExited)
                run.Kill(entireProcessTree: true);
        }
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task TerminateSignal_StopsBlenderToo()
    {
        // A run that is stopped by a signal other than Ctrl+C (the 'timeout' command, a service manager) must stop the
        // Blender that it started. The test runs the real program, because the signal goes to a process.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the test sends a POSIX signal and the fake Blender is a shell script");
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true);
        var pidFile = scratch.PathOf("blender.pid");
        // Answers --version as Blender does. For a script run it writes its process id and then stays quiet: a
        // process that prints would end on its own when the pipe to the stopped tool closes.
        var fake = scratch.PathOf("blender");
        await File.WriteAllTextAsync(fake,
            "#!/bin/sh\nif [ \"$1\" = \"--version\" ]; then echo 'Blender 5.3.1'; exit 0; fi\n"
            + $"echo $$ > '{pidFile}'\nexec sleep 600\n");
        File.SetUnixFileMode(fake, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var tool = Path.Combine(AppContext.BaseDirectory, "ts4tools.dll");
        File.Exists(tool).Should().BeTrue("the test project copies the tool beside the tests");
        // The host that runs the tool: 'dotnet' of the runtime that runs this test (the folder of the runtime is
        // <dotnet>/shared/Microsoft.NETCore.App/<version>). The test program itself is not that host.
        var host = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "dotnet"));
        Assert.SkipUnless(File.Exists(host), $"the dotnet host is not at {host}");

        var start = new ProcessStartInfo(host)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in (string[])[tool, "blender", "export", package, "a_test", scratch.PathOf("out.blend"), "--blender", fake])
            start.ArgumentList.Add(argument);
        using var run = Process.Start(start)!;
        var stderr = run.StandardError.ReadToEndAsync();
        var stdout = run.StandardOutput.ReadToEndAsync();
        int blenderId = 0;
        try
        {
            for (int i = 0; i < 300 && blenderId == 0; i++)
            {
                if (File.Exists(pidFile) && int.TryParse((await File.ReadAllTextAsync(pidFile)).Trim(), out int id))
                    blenderId = id;
                else
                    await Task.Delay(100);
            }
            blenderId.Should().NotBe(0, "the fake Blender started");

            using (var kill = Process.Start("kill", ["-TERM", run.Id.ToString(CultureInfo.InvariantCulture)]))
                await kill.WaitForExitAsync();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await run.WaitForExitAsync(limit.Token);

            run.ExitCode.Should().Be(ExitCodes.Failure);
            (await stderr).Should().Contain("error: cancelled");
            await stdout;
            bool alive = true;
            for (int i = 0; i < 100 && alive; i++)
            {
                alive = IsRunning(blenderId);
                if (alive)
                    await Task.Delay(100);
            }
            alive.Should().BeFalse("a cancelled run stops the Blender that it started");
        }
        finally
        {
            if (!run.HasExited)
                run.Kill(entireProcessTree: true);
            if (blenderId != 0 && IsRunning(blenderId))
            {
                using var leftover = Process.GetProcessById(blenderId);
                leftover.Kill();
            }
        }
    }

    private static bool IsRunning(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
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
        ulong instance = FnvHash.Fnv64Lower(name);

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
        run.Err.Should().MatchRegex($@"note: clip {DanceKey} from {Regex.Escape(Path.Combine(gameDir, "Data", "Client", "ClientDeltaBuild"))}\d\.package")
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
            [], withScale: false);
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

    [Fact]
    public async Task Import_KeysAddedAfterTheEnd_GiveTheLongerClip()
    {
        // A user adds a key 40 frames after the last one in a file that export wrote: the keys give the length.
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "extend40");
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Out.Should().Contain(", 206 ticks");
        (await ReadClipAsync(output, DanceInstance)).CodecData.NumTicks.Should().Be(206);
    }

    [Fact]
    public async Task Import_KeysOutsideAManualFrameRange_WarnsAndKeepsTheKeys()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "manual-range");
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Out.Should().Contain(", 166 ticks");
        run.Err.Should().Contain("warning: the action 'a_motive_bladder_idle_dance_x' has the manual frame range 0 to 99, "
            + "but its keys lie from frame 0 to 165; the keys give the length of the clip");
        var rig = await ReadRigAsync(package);
        BlendComparison.AssertClipValuesEqual(
            ClipAnimation.FromClip(await ReadClipAsync(package, DanceInstance), rig),
            ClipAnimation.FromClip(await ReadClipAsync(output, DanceInstance), rig), 1e-3f, []);
    }

    [Fact]
    public async Task Import_ArmatureDisabledInViewports_IsMadeVisibleAndReadRight()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "disable-viewport");
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        var rig = await ReadRigAsync(package);
        BlendComparison.AssertClipValuesEqual(
            ClipAnimation.FromClip(await ReadClipAsync(package, DanceInstance), rig),
            ClipAnimation.FromClip(await ReadClipAsync(output, DanceInstance), rig), 1e-3f, []);
    }

    [Fact]
    public async Task Import_ArmatureInRestPosition_IsReadInPosePositionWithAWarning()
    {
        // Blender shows the rest pose at every frame of an armature in rest position. Without the switch to pose
        // position, import wrote a clip with no movement and exit code 0.
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "rest-position");
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Contain("warning: the armature 'rig' is in rest position; the read uses pose position");
        var rig = await ReadRigAsync(package);
        BlendComparison.AssertClipValuesEqual(
            ClipAnimation.FromClip(await ReadClipAsync(package, DanceInstance), rig),
            ClipAnimation.FromClip(await ReadClipAsync(output, DanceInstance), rig), 1e-3f, []);
    }

    [Fact]
    public async Task Import_ActionWithHalfInfluenceAndNoStrip_GivesTheFullMovementAndNoWarning()
    {
        // Blender uses the influence of the action only when it blends NLA strips. With no strip the action plays in
        // full, so the result is the full movement, and a warning about the influence would be false.
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "half-influence");
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().NotContain("warning:");
        var rig = await ReadRigAsync(package);
        BlendComparison.AssertClipValuesEqual(
            ClipAnimation.FromClip(await ReadClipAsync(package, DanceInstance), rig),
            ClipAnimation.FromClip(await ReadClipAsync(output, DanceInstance), rig), 1e-3f, []);
    }

    [Fact]
    public async Task Import_NlaStripThatIsBlendedIn_WarnsThatThePoseDiffersFromTheKeys()
    {
        // The strip plays an action with half the values, and the action of the armature has the influence 0.5: Blender
        // shows a blend of the two. The script compares the pose with the keys of the action, so it sees the blend.
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var package = await DancePackageAsync(game, scratch.PathOf("dance.package"));
        var plain = await ExportDanceAsync(blender, package, scratch.PathOf("dance.blend"));
        var blend = scratch.PathOf("test.blend");
        await TestBlendMaker.MakeAsync(blender, plain, blend, "nla-strip", "half-influence");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output",
            scratch.PathOf("out.package"), "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().MatchRegex(
            @"warning: the pose of the armature 'rig' differs from the keys of the action 'a_motive_bladder_idle_dance_x' in \d+ of \d+ curves \(for example pose\.bones\[""[^""]+""\]\.\w+\[\d\] at frame \d+: \S+ in the pose, \S+ in the keys\); the armature has 1 NLA strip\(s\), which Blender blends with the action \(the action has the influence 0\.5\); the result holds the pose as Blender shows it");
    }

    [Fact]
    public async Task Import_NlaStripBelowAnActionInFull_GivesTheActionAndNoWarning()
    {
        // The action of the armature plays over the strip in full, so the pose is the action: nothing to warn about.
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "nla-strip");
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().NotContain("warning:");
        var rig = await ReadRigAsync(package);
        BlendComparison.AssertClipValuesEqual(
            ClipAnimation.FromClip(await ReadClipAsync(package, DanceInstance), rig),
            ClipAnimation.FromClip(await ReadClipAsync(output, DanceInstance), rig), 1e-3f, []);
    }

    [Fact]
    public async Task Import_NlaStripThatMovesABoneWithNoCurveInTheAction_WarnsAboutThoseValues()
    {
        // The action plays over the strip in full, but it has no curve for one bone: that bone gets the movement of
        // the strip. The comparison of the pose with the keys cannot see it, because the action has no key for it.
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var package = await DancePackageAsync(game, scratch.PathOf("dance.package"));
        var plain = await ExportDanceAsync(blender, package, scratch.PathOf("dance.blend"));
        var blend = scratch.PathOf("test.blend");
        await TestBlendMaker.MakeAsync(blender, plain, blend, "nla-strip", "drop-hand-curves");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output",
            scratch.PathOf("out.package"), "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().MatchRegex(
            @"warning: NLA strips of the armature 'rig' move \d+ value\(s\) that the action 'a_motive_bladder_idle_dance_x' has no curve for \(for example pose\.bones\[""b__R_Hand__""\]\.\w+\[\d\], strip 'strip'\); the result holds that movement");
        run.Err.Should().NotContain("differs from the keys", "the values that the action keys are the keys");
    }

    [Fact]
    public async Task Import_ActionOptionInNlaTweakMode_IsRefusedWithOneLine()
    {
        // In tweak mode Blender does not let a script change the action of the armature. Without the check, the run
        // ended with the last lines of a Python traceback.
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var package = await DancePackageAsync(game, scratch.PathOf("dance.package"));
        var plain = await ExportDanceAsync(blender, package, scratch.PathOf("dance.blend"));
        var blend = scratch.PathOf("test.blend");
        await TestBlendMaker.MakeAsync(blender, plain, blend, "nla-strip", "tweak-mode");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output",
            scratch.PathOf("out.package"), "--action", DanceName, "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Contain("error: Blender failed: the armature 'rig' is in NLA tweak mode, so its action cannot be set to '" + DanceName + "'; leave tweak mode in Blender")
            .And.NotContain("Traceback");
        File.Exists(scratch.PathOf("out.package")).Should().BeFalse();
    }

    [Fact]
    public async Task Import_SceneWithTimeStretching_IsReadWithoutItAndWithAWarning()
    {
        // With time stretching 100 to 200, frame 80 shows the keys of frame 40. Without the fix, import wrote the
        // first half of the movement at half speed, with exit code 0 and no warning.
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "time-stretch");
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Contain("warning: the scene has time stretching (100 to 200), so a frame does not show the keys of that frame; the read turns time stretching off");
        run.Err.Should().NotContain("differs from the keys");
        var rig = await ReadRigAsync(package);
        BlendComparison.AssertClipValuesEqual(
            ClipAnimation.FromClip(await ReadClipAsync(package, DanceInstance), rig),
            ClipAnimation.FromClip(await ReadClipAsync(output, DanceInstance), rig), 1e-3f, []);
    }

    [Fact]
    public async Task Import_SoloStateWithNoSoloTrack_IsReadWithTheAction()
    {
        // A script removed a solo track: the armature keeps its solo state, no track is solo, and Blender plays no
        // action. Without the fix, import wrote a clip with no movement, with exit code 0 and no warning.
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "stray-solo");
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().NotContain("differs from the keys");
        var rig = await ReadRigAsync(package);
        BlendComparison.AssertClipValuesEqual(
            ClipAnimation.FromClip(await ReadClipAsync(package, DanceInstance), rig),
            ClipAnimation.FromClip(await ReadClipAsync(output, DanceInstance), rig), 1e-3f, []);
    }

    [Fact]
    public async Task Import_ArmatureWithASoloNlaTrack_IsReadWithSoloOffAndAWarning()
    {
        // With a solo track, Blender plays that track alone and not the action: every frame of this file is the rest
        // pose. Without the fix, import wrote a clip with no movement and exit code 0.
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "solo-track");
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Contain("warning: the armature 'rig' has the solo NLA track 'alone', so Blender plays that track alone and not the action; the read turns solo off");
        run.Err.Should().NotContain("differs from the keys", "with solo off, the pose is the action");
        var rig = await ReadRigAsync(package);
        BlendComparison.AssertClipValuesEqual(
            ClipAnimation.FromClip(await ReadClipAsync(package, DanceInstance), rig),
            ClipAnimation.FromClip(await ReadClipAsync(output, DanceInstance), rig), 1e-3f, []);
    }

    [Fact]
    public async Task Import_ArmatureWithAMutedNlaStrip_GivesNoWarning()
    {
        // Blender does not play a muted strip, so the result is the action alone and there is nothing to warn about.
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var package = await DancePackageAsync(game, scratch.PathOf("dance.package"));
        var plain = await ExportDanceAsync(blender, package, scratch.PathOf("dance.blend"));
        var blend = scratch.PathOf("test.blend");
        await TestBlendMaker.MakeAsync(blender, plain, blend, "nla-strip", "mute-strips");
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().NotContain("warning:");
        var rig = await ReadRigAsync(package);
        BlendComparison.AssertClipValuesEqual(
            ClipAnimation.FromClip(await ReadClipAsync(package, DanceInstance), rig),
            ClipAnimation.FromClip(await ReadClipAsync(output, DanceInstance), rig), 1e-3f, []);
    }

    [Fact]
    public async Task Import_ArmatureInAnExcludedCollection_IsRefused()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "exclude-collection");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output",
            scratch.PathOf("out.package"), "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: ").And.Contain("the armature 'rig' is not visible in the view layer")
            .And.Contain("include its collection in the view layer");
        File.Exists(scratch.PathOf("out.package")).Should().BeFalse();
    }

    [Fact]
    public async Task Import_PythonDriverThatDidNotRun_Warns()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "python-driver");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output",
            scratch.PathOf("out.package"), "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Contain("warning: the file has scripts or drivers that did not run");
    }

    [Fact]
    public async Task Import_ArmatureWithAConstraintAndNoAction_UsesTheActionAndTheConstraint()
    {
        // rig_follow has no action of its own. With --action, import assigns the action to it for the read, and the
        // Copy Rotation constraint of b__L_Hand__ applies on top: only that bone differs from the clip.
        const string hand = "b__L_Hand__";
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "follower");
        var output = scratch.PathOf("out.package");

        var noAction = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--armature", "rig_follow", "--blender", blender);
        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--armature", "rig_follow", "--action", DanceName, "--blender", blender);

        noAction.Err.Should().Contain("error: the armature 'rig_follow' has no action; use --action");
        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        var rig = await ReadRigAsync(package);
        var expected = ClipAnimation.FromClip(await ReadClipAsync(package, DanceInstance), rig);
        var actual = ClipAnimation.FromClip(await ReadClipAsync(output, DanceInstance), rig);
        BlendComparison.AssertClipValuesEqual(expected, actual, 1e-3f, [hand]);
        int bone = BlendComparison.BoneIndex(expected)[hand];
        Enumerable.Range(0, expected.TickCount).Should().Contain(tick =>
            Math.Abs(Dot(expected.RotationAt(bone, tick), actual.RotationAt(bone, tick))) < 0.99f,
            "the constraint turns the hand");
    }

    private static float Dot((float X, float Y, float Z, float W) a, (float X, float Y, float Z, float W) b) =>
        a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W;

    [Fact]
    public async Task Import_ShorterAction_DropsFramesAfterTheEndAndSaysSo()
    {
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        var (package, blend) = await DanceTestBlendAsync(blender, game, scratch, "cut100");
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, DanceKey, "--output", output,
            "--keep-ik", "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Out.Should().Contain(", 100 ticks");
        run.Err.Should().MatchRegex(@"note: the clip now has 100 ticks; the base clip had 166; \d+ frames after the new end were removed from the channels that import keeps");
        var result = await ReadClipAsync(output, DanceInstance);
        result.CodecData.Channels.Should().OnlyContain(c => c.Frames.Skip(1).All(f => f.StartTick < 100));
        int late = (await ReadClipAsync(package, DanceInstance)).ClipEvents.Count(e => e.Timecode > 99.5f / 30f);
        result.ClipEvents.Count(e => e.Timecode > 99.5f / 30f).Should().Be(late, "events are kept");
        if (late > 0)
            run.Err.Should().Contain($"warning: {late} events of the clip lie after its new end; they are kept");
        else
            run.Err.Should().NotContain("events of the clip");
    }

    [Fact]
    public async Task Import_ClipWithoutHeader_Warns()
    {
        var blender = BlenderPath;
        Assert.SkipWhen(blender is null, $"{BlenderLocator.EnvironmentVariable} is not set");
        using var scratch = new Scratch();
        var package = await ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true);
        var blend = scratch.PathOf("test.blend");
        (await CliRunner.RunAsync("blender", "export", package, "a_test", blend, "--blender", blender!))
            .ExitCode.Should().Be(ExitCodes.Success);

        var run = await CliRunner.RunAsync("blender", "import", blend, package, "a_test", "--output",
            scratch.PathOf("out.package"), "--blender", blender!);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().Contain($"warning: no clip header {KeyFormat.Compact(new ResourceKey(ClipHeaderResource.TypeId, 0, FnvHash.Fnv64Lower("a_test")))} was found for the clip, so the output has none");
    }

    [Fact]
    public async Task Import_WalkClip_NamesTheRootMotionChannels()
    {
        // The walk clip has channels of a target that is no bone of auRig: its root motion. They keep the values of
        // the base clip.
        var (blender, game) = RequireBlenderAndGame();
        using var scratch = new Scratch();
        const ulong walk = 0x09FD43436D5E0B95;
        List<TestResource> resources = [];
        foreach (var key in new ResourceKey[]
        {
            new(ClipResource.TypeId, 0, walk),
            new(ClipHeaderResource.TypeId, 0, walk),
            new(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig")),
        })
        {
            if (await GameCopies.ReadAsync(BlendComparison.GameDirOf(game), key) is { } data)
                resources.Add(new(key, data));
        }
        var package = await TestPackages.CreateAsync(scratch.PathOf("walk.package"), resources);
        var walkKey = KeyFormat.Compact(new ResourceKey(ClipResource.TypeId, 0, walk));
        var blend = scratch.PathOf("walk.blend");
        (await CliRunner.RunAsync("blender", "export", package, walkKey, blend, "--blender", blender))
            .ExitCode.Should().Be(ExitCodes.Success);

        var run = await CliRunner.RunAsync("blender", "import", blend, package, walkKey, "--output",
            scratch.PathOf("out.package"), "--blender", blender);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        run.Err.Should().MatchRegex(@"warning: kept \d+ channels whose target is no bone of the armature \(for example the root motion channels of a walk clip\); they keep the movement of the base clip");
    }

    [Fact]
    public async Task Export_GameSearch_TakesTheCopyOfTheDeltaBuild()
    {
        // The game reads ClientDeltaBuild*.package before ClientFullBuild*.package (Data/Client/Resource.cfg). The copy
        // in the full build cannot be decoded, so taking it would stop with an error about its channel type.
        using var scratch = new Scratch();
        var gameDir = scratch.PathOf("game");
        var client = Path.Combine(gameDir, "Data", "Client");
        Directory.CreateDirectory(client);
        await ClipPackageAsync(Path.Combine(client, "ClientFullBuild0.package"), "a_test", withRig: true,
            ClipChannelType.F4HighPrecisionNormalizedQuaternion);
        var delta = await ClipPackageAsync(Path.Combine(client, "ClientDeltaBuild0.package"), "a_test", withRig: true);
        var install = new GameInstall(gameDir, [gameDir], "test");

        var run = await RunWithGameCapturedAsync(() => install, "export", "a_test", scratch.PathOf("out.blend"),
            "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Contain($"note: clip {TestClipKey("a_test")} from {delta}").And.Contain("/no/such/blender")
            .And.NotContain("F4HighPrecisionNormalizedQuaternion");
    }

    [Fact]
    public async Task Import_BaseFolder_TakesTheCopyOfTheDeltaBuild()
    {
        // In ordinal order full/ClientFullBuild0.package comes first; its copy is not a valid clip.
        using var scratch = new Scratch();
        var blend = scratch.PathOf("in.blend");
        await File.WriteAllTextAsync(blend, "Blender does not start");
        var package = await TestPackages.StblPackageAsync(scratch.PathOf("mod.package"), 1);
        Directory.CreateDirectory(scratch.PathOf("base", "full"));
        Directory.CreateDirectory(scratch.PathOf("base", "later"));
        await TestPackages.CreateAsync(scratch.PathOf("base", "full", "ClientFullBuild0.package"),
            [new(new ResourceKey(ClipResource.TypeId, 0, FnvHash.Fnv64Lower("a_test")), [1, 2, 3, 4])]);
        await ClipPackageAsync(scratch.PathOf("base", "later", "ClientDeltaBuild0.package"), "a_test", withRig: true);

        var run = await CliRunner.RunAsync("blender", "import", blend, package, "a_test", "--output",
            scratch.PathOf("out.package"), "--base", scratch.PathOf("base"), "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().Contain("/no/such/blender").And.NotContain("not a valid clip");
    }

    [Fact]
    public async Task Import_BaseFolder_ReadsTheHeaderOfClipHeaderPackageFirst()
    {
        // The game reads ClipHeader.package (priority -15) before the delta build that holds the clip (-20). The header
        // in ClipHeader.package is not valid, so the error shows that it was read; the one next to the clip is valid.
        using var scratch = new Scratch();
        var blend = scratch.PathOf("in.blend");
        await File.WriteAllTextAsync(blend, "Blender does not start");
        var package = await TestPackages.StblPackageAsync(scratch.PathOf("mod.package"), 1);
        Directory.CreateDirectory(scratch.PathOf("base"));
        var headerKey = new ResourceKey(ClipHeaderResource.TypeId, 0, FnvHash.Fnv64Lower("a_test"));
        await ClipPackageAsync(scratch.PathOf("base", "ClientDeltaBuild0.package"), "a_test", withRig: true,
            headerName: "a_test");
        var headers = await TestPackages.CreateAsync(scratch.PathOf("base", "ClipHeader.package"),
            [new(headerKey, [1, 2, 3, 4])]);

        var run = await CliRunner.RunAsync("blender", "import", blend, package, "a_test", "--output",
            scratch.PathOf("out.package"), "--base", scratch.PathOf("base"), "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Failure);
        run.Err.Should().StartWith("error: ").And.Contain($"clip header {KeyFormat.Compact(headerKey)} in {headers}");
    }

    [Fact]
    public async Task Import_BaseFolder_StoresTheHeaderOfClipHeaderPackage()
    {
        // The clip package has an older header too; the output holds the one of ClipHeader.package, with the new
        // tick count.
        var blender = BlenderPath;
        Assert.SkipWhen(blender is null, $"{BlenderLocator.EnvironmentVariable} is not set");
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("base"));
        var clipPackage = await ClipPackageAsync(scratch.PathOf("base", "ClientDeltaBuild0.package"), "a_test",
            withRig: true, headerName: "a_test_old_header");
        var headerKey = new ResourceKey(ClipHeaderResource.TypeId, 0, FnvHash.Fnv64Lower("a_test"));
        await TestPackages.CreateAsync(scratch.PathOf("base", "ClipHeader.package"),
            [new(headerKey, ClipTestData.BuildClipBytes("a_test", 9, []))]);
        var blend = scratch.PathOf("test.blend");
        var export = await CliRunner.RunAsync("blender", "export", clipPackage, "a_test", blend, "--blender", blender!);
        export.ExitCode.Should().Be(ExitCodes.Success, export.Err);
        var package = await TestPackages.StblPackageAsync(scratch.PathOf("mod.package"), 1);
        var output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("blender", "import", blend, package, "a_test", "--output", output,
            "--base", scratch.PathOf("base"), "--blender", blender!);

        run.ExitCode.Should().Be(ExitCodes.Success, run.Err);
        var header = await ReadHeaderAsync(output, headerKey.Instance);
        header.Should().NotBeNull();
        header!.ClipName.Should().Be("a_test");
        header.CodecData.NumTicks.Should().Be(4);
    }

    [Fact]
    public async Task Export_GameSearch_DanceClipIsTheCopyThatTheGameUses()
    {
        // All clips of ClientFullBuild0 have a newer copy in ClientDeltaBuild0-8. The game uses the delta copy of the
        // dance clip: 152 channels, 21 of them IK (the full build copy has 176 and 45).
        var install = GameInstallLocator.Find();
        Assert.SkipWhen(install is null, "no game install is found (TS4TOOLS_GAME_DIR)");
        using var scratch = new Scratch();

        var run = await CliRunner.RunAsync("blender", "export", DanceName, scratch.PathOf("dance.blend"),
            "--blender", "/no/such/blender");

        var note = Regex.Match(run.Err, $"note: clip {DanceKey} from (.+)\\r?\\n");
        note.Success.Should().BeTrue(run.Err);
        var from = note.Groups[1].Value;
        Path.GetFileName(from).Should().StartWith("ClientDeltaBuild");
        var clip = await ReadClipAsync(from, DanceInstance);
        clip.CodecData.Channels.Should().HaveCount(152);
        clip.CodecData.Channels.Count(c => IsIk(c.SubTarget)).Should().Be(21);
    }

    /// <summary>The compact key of the test clip with the name.</summary>
    private static string TestClipKey(string clipName) =>
        KeyFormat.Compact(new ResourceKey(ClipResource.TypeId, 0, FnvHash.Fnv64Lower(clipName)));

    /// <summary>The length, write time and bytes of a file, to show that a command did not change it.</summary>
    private static async Task<(long Length, DateTime Written, string Bytes)> FileStateAsync(string path)
    {
        var info = new FileInfo(path);
        return (info.Length, info.LastWriteTimeUtc, Convert.ToHexString(await File.ReadAllBytesAsync(path)));
    }

    // The IK sub-targets are one range of the enum, the range that ClipAnimation.ApplyTo removes.
    private static bool IsIk(ClipSubTargetType subTarget) =>
        subTarget is >= ClipSubTargetType.IKTargetWeightWorld and <= ClipSubTargetType.IKTargetOffsetOrientation10;

    private static string ChannelText(ClipChannel channel) =>
        $"{channel.Target:X8} {channel.SubTarget} {channel.ChannelType} {channel.Offset} {channel.Scale} {channel.Frames.Count}";

    /// <summary>
    /// A package in a temporary folder with the dance clip, its header and auRig: the copies that the game uses
    /// (<see cref="GameCopies"/>, the delta build before the full build), which Sims 4 Studio exports too. The game
    /// packages are opened read-only. <paramref name="game"/> is the path of Data/Client/ClientFullBuild0.package.
    /// </summary>
    private static async Task<string> DancePackageAsync(string game, string path)
    {
        List<TestResource> resources = [];
        ResourceKey[] keys =
        [
            new(ClipResource.TypeId, 0, DanceInstance),
            new(ClipHeaderResource.TypeId, 0, DanceInstance),
            new(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig")),
        ];
        foreach (var key in keys)
        {
            if (await GameCopies.ReadAsync(BlendComparison.GameDirOf(game), key) is { } data)
                resources.Add(new(key, data));
        }
        resources.Should().HaveCount(3);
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
    private static async Task<int> RunWithGameAsync(Func<GameInstall?> findGame, params string[] args) =>
        (await RunWithGameCapturedAsync(findGame, args)).ExitCode;

    /// <summary>As <see cref="RunWithGameAsync"/>, and gives the output.</summary>
    private static async Task<CliRun> RunWithGameCapturedAsync(Func<GameInstall?> findGame, params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var context = CliApp.CreateContext(stdout, stderr, PathRedactor.None, CancellationToken.None) with { FindGame = findGame };
        int code = await BlenderCommand.RunAsync(ParsedArgs.Parse(BlenderCommand.Spec, args), context);
        return new CliRun(code, stdout.ToString(), stderr.ToString());
    }

    /// <summary>
    /// A package with a clip named <paramref name="clipName"/> (instance from its name) that has one rotation channel
    /// of <paramref name="rotationType"/> on the second bone of a two-bone rig, and, with <paramref name="withRig"/>,
    /// that rig as auRig and as cuRig, and, with <paramref name="headerName"/>, a clip header with that clip name and no channels.
    /// </summary>
    internal static async Task<string> ClipPackageAsync(string path, string clipName, bool withRig,
        ClipChannelType rotationType = ClipChannelType.F4SuperHighPrecisionQuaternion, string? headerName = null)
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
        List<TestResource> resources = [new(new ResourceKey(ClipResource.TypeId, 0, FnvHash.Fnv64Lower(clipName)), clip)];
        if (withRig)
        {
            resources.Add(new(new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower("auRig")), ClipTestData.BuildRigBytes(bones)));
            resources.Add(new(new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower("cuRig")), ClipTestData.BuildRigBytes(bones)));
        }
        if (headerName is not null)
        {
            resources.Add(new(new ResourceKey(ClipHeaderResource.TypeId, 0, FnvHash.Fnv64Lower(clipName)),
                ClipTestData.BuildClipBytes(headerName, 4, [])));
        }
        return await TestPackages.CreateAsync(path, resources);
    }
}
