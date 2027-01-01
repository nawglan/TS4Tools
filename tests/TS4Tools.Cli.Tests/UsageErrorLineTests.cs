using AwesomeAssertions;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// The usage error of each command of the command table shows its usage synopsis as clean lines: a synopsis of two
/// lines (<c>simdata</c>) gives two lines of stderr, with no escape text <c>\n</c> and no raw control character
/// other than the line ends between the lines. The lines of the tool are not escaped as a text of the command line
/// is (<c>UsageException.MoreLines</c>). No legacy equivalent: s4pe has no command line.
/// </summary>
public class UsageErrorLineTests
{
    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();
        foreach (var spec in CliApp.CommandSpecs)
        {
            data.Add(spec.Name, "no-argument");
            data.Add(spec.Name, "unknown-option");
            if (spec.MaxPositionals != int.MaxValue)
                data.Add(spec.Name, "too-many");
        }
        return data;
    }

    [Fact]
    public void TheTable_HasEveryCommand()
    {
        CliApp.CommandSpecs.Should().HaveCount(13);
        Cases().Count.Should().Be(34);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task TheUsageError_HasNoEscapedLineEndAndNoRawControlCharacter(string command, string form)
    {
        var spec = CliApp.CommandSpecs.Single(s => s.Name == command);
        string[] args = form switch
        {
            "no-argument" => [command],
            "unknown-option" => [command, "--no-such-option"],
            _ => [command, .. Enumerable.Repeat("x", spec.MaxPositionals + 1)],
        };

        var result = await CliRunner.RunAsync(args);

        result.ExitCode.Should().Be(ExitCodes.Usage);
        var lines = result.Err.Split(Environment.NewLine);
        lines[^1].Should().BeEmpty("stderr ends with a line end");
        lines = lines[..^1];
        lines[0].Should().StartWith("error: ");
        lines[^1].Should().Be("Run 'ts4tools --help' for usage.");
        foreach (var line in lines)
        {
            line.Should().NotContain(@"\n", "a line end of the usage is a line end, not an escape");
            line.Should().NotContain(@"\r");
            line.Any(char.IsControl).Should().BeFalse($"the line '{ControlText.Shown(line)}' holds no raw control character");
        }
        if (form != "unknown-option")
        {
            var usage = spec.Usage.Split('\n');
            lines.Should().HaveCount(usage.Length + 1, "the first line holds the first line of the usage, and each other line of the usage has a line of its own");
            lines[0].Should().EndWith("; usage: " + usage[0]);
            lines[1..^1].Should().Equal(usage[1..]);
        }
    }
}
