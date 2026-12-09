using AwesomeAssertions;
using TS4Tools.Blender;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// <c>ts4tools blender</c>. No legacy counterpart: s4pe has no Blender support. The tests that need Blender read
/// <c>TS4TOOLS_BLENDER</c> and skip without it; no test changes the environment, because tests run in parallel.
/// </summary>
public class BlenderCommandTests
{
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
}
