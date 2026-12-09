using AwesomeAssertions;
using Xunit;

namespace TS4Tools.Blender.Tests;

/// <summary>
/// <see cref="BlenderRunner"/> with a real Blender (<c>TS4TOOLS_BLENDER</c>); each test skips without it. No legacy
/// counterpart: s4pe has no Blender support.
/// </summary>
public class BlenderRunnerTests
{
    private static void SkipWithoutBlender() =>
        Assert.SkipWhen(BlenderTestEnv.BlenderPath is null, $"{BlenderLocator.EnvironmentVariable} is not set");

    [Fact]
    public async Task RunAsync_VersionMode_PrintsThePythonApiVersion()
    {
        SkipWithoutBlender();
        var runner = await BlenderTestEnv.RunnerAsync();
        var install = await BlenderLocator.FindAsync(BlenderTestEnv.BlenderPath, CancellationToken.None);

        var output = await runner.RunAsync("version", null, [], BlenderRunner.DefaultTimeout, CancellationToken.None);

        output.Should().Contain("TS4TOOLS-VERSION: " + install.Version);
    }

    [Fact]
    public async Task RunAsync_UnknownMode_ThrowsWithTheScriptMessage()
    {
        SkipWithoutBlender();
        var runner = await BlenderTestEnv.RunnerAsync();

        var act = () => runner.RunAsync("no-such-mode", null, [], BlenderRunner.DefaultTimeout, CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<BlenderScriptException>()).Which;
        ex.Message.Should().Be("unknown mode 'no-such-mode'");
    }

    [Fact]
    public async Task RunAsync_Timeout_Throws()
    {
        SkipWithoutBlender();
        var runner = await BlenderTestEnv.RunnerAsync();

        var act = () => runner.RunAsync("version", null, [], TimeSpan.FromMilliseconds(1), CancellationToken.None);

        (await act.Should().ThrowAsync<BlenderScriptException>()).Which.Message.Should().Contain("did not finish");
    }

    [Fact]
    public async Task RunAsync_RemovesItsTempFolder()
    {
        SkipWithoutBlender();
        var runner = await BlenderTestEnv.RunnerAsync();

        var output = await runner.RunAsync("echo", null, [], BlenderRunner.DefaultTimeout, CancellationToken.None);

        var scriptLine = output.Split('\n').Select(l => l.TrimEnd('\r'))
            .Single(l => l.StartsWith("TS4TOOLS-SCRIPT: ", StringComparison.Ordinal));
        var script = scriptLine["TS4TOOLS-SCRIPT: ".Length..];
        Path.GetFileName(script).Should().Be("ts4tools_blender.py");
        Directory.Exists(Path.GetDirectoryName(script)).Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_ArgumentWithSpaceAndNonAscii_ArrivesWhole()
    {
        SkipWithoutBlender();
        var runner = await BlenderTestEnv.RunnerAsync();
        string[] args = ["two words", "Ünïcödé ✓ 日本", "--looks-like-an-option", "", "quote\"and'apostrophe"];

        var output = await runner.RunAsync("echo", null, args, BlenderRunner.DefaultTimeout, CancellationToken.None);

        var echoed = output.Split('\n').Select(l => l.TrimEnd('\r'))
            .Where(l => l.StartsWith("TS4TOOLS-ECHO: ", StringComparison.Ordinal))
            .Select(l => l["TS4TOOLS-ECHO: ".Length..]);
        echoed.Should().Equal(args);
    }
}
