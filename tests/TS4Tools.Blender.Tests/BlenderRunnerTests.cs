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

        var ex = (await act.Should().ThrowAsync<BlenderScriptException>()).Which;
        ex.Message.Should().Contain("did not finish");
        ex.TimedOut.Should().BeTrue("a caller with a time limit option names it then");
    }

    [Fact]
    public void TimeoutMessage_SaysTheLimitAndGivesTheLastLines()
    {
        var lines = Enumerable.Range(1, 30).Select(i => $"line {i}").ToList();

        var text = BlenderRunner.TimeoutMessage("read", TimeSpan.FromSeconds(600), lines).Split('\n');

        text[0].Should().Be("Blender did not finish within 600 seconds (mode 'read') and was stopped.");
        text.Should().HaveCount(21, "the last 20 lines show where Blender was");
        text[1].Should().Be("line 11");
        text[^1].Should().Be("line 30");
        BlenderRunner.TimeoutMessage("read", TimeSpan.FromSeconds(1.5), []).Should()
            .Be("Blender did not finish within 1.5 seconds (mode 'read') and was stopped.");
    }

    [Fact]
    public async Task RunAsync_ScriptError_IsNotATimeout()
    {
        SkipWithoutBlender();
        var runner = await BlenderTestEnv.RunnerAsync();

        var act = () => runner.RunAsync("no-such-mode", null, [], BlenderRunner.DefaultTimeout, CancellationToken.None);

        (await act.Should().ThrowAsync<BlenderScriptException>()).Which.TimedOut.Should().BeFalse();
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
