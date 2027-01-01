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

        var lines = CheckUsageErrorLines(result);
        if (form != "unknown-option")
        {
            var usage = spec.Usage.Split('\n');
            lines.Should().HaveCount(usage.Length + 1, "the first line holds the first line of the usage, and each other line of the usage has a line of its own");
            lines[0].Should().EndWith("; usage: " + usage[0]);
            lines[1..^1].Should().Equal(usage[1..]);
        }
    }

    /// <summary>The checks of every usage error: exit code 2, and the lines of stderr. Returns the lines without the
    /// last empty one.</summary>
    private static string[] CheckUsageErrorLines(CliRun result)
    {
        result.ExitCode.Should().Be(ExitCodes.Usage, ControlText.Shown(result.Err.Trim()));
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
        return lines;
    }

    /// <summary>The commands that have actions.</summary>
    private static readonly string[] CommandsWithActions = ["asm", "simdata", "blender", "morph"];

    /// <summary>
    /// The actions of a command, as the command itself lists them in the usage error of an unknown action
    /// (<c>unknown action 'x' for 'asm' (list, check, ...)</c>), so that a new action that the command names is covered
    /// with no change of the test. A test below checks that the command knows each name it lists.
    /// </summary>
    private static async Task<string[]> ActionsOfAsync(string command)
    {
        var result = await CliRunner.RunAsync(command, "no-such-action", "x");
        var match = Regex.Match(result.Err.Split(Environment.NewLine)[0], @"^error: unknown action 'no-such-action' for '" + command + @"' \((.+)\)$");
        match.Success.Should().BeTrue($"the first line of '{command} no-such-action x' lists the actions: {ControlText.Shown(result.Err.Trim())}");
        return match.Groups[1].Value.Split(", ");
    }

    [Fact]
    public async Task TheActionsOfMorph_AreTheTableOfMorph()
    {
        (await ActionsOfAsync("morph")).Should().Equal(TS4Tools.Cli.Commands.MorphCommand.ActionOptions.Keys);
    }

    /// <summary>
    /// Each action of 'asm', 'simdata', 'blender' and 'morph', with no further argument and with one unknown option,
    /// gives the same clean usage error as a command of the table above. An action that the command lists is known to
    /// it (the first line is not "unknown action"). The two actions that take no argument, <c>asm cache</c> and
    /// <c>blender check</c>, are valid with none (the second one starts a search for Blender), so only their form with
    /// an unknown option runs. Each call fails in the parse step, before the tool reads a file.
    /// </summary>
    [Fact]
    public async Task EveryActionOfACommand_GivesACleanUsageError()
    {
        string[] takeNoArgument = ["asm cache", "blender check"];
        List<string> disagreements = [];
        int run = 0;
        foreach (var command in CommandsWithActions)
        {
            var actions = await ActionsOfAsync(command);
            actions.Should().HaveCountGreaterThan(1).And.OnlyHaveUniqueItems();
            foreach (var action in actions)
            {
                foreach (var form in new[] { "no-argument", "unknown-option" })
                {
                    if (form == "no-argument" && takeNoArgument.Contains($"{command} {action}"))
                        continue;
                    string[] args = form == "no-argument" ? [command, action] : [command, action, "--no-such-option"];
                    run++;
                    var result = await CliRunner.RunAsync(args);
                    string where = $"{string.Join(' ', args)}: exit {result.ExitCode}, {ControlText.Shown(result.Err.Trim())}";
                    try
                    {
                        var lines = CheckUsageErrorLines(result);
                        lines[0].Should().NotContain("unknown action", "the command lists the action");
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        disagreements.Add($"{where} ({ex.Message.Split('\n')[0]})");
                    }
                }
            }
        }
        run.Should().BeGreaterThan(60);
        disagreements.Should().BeEmpty($"{disagreements.Count} of {run} calls disagree:{Environment.NewLine}{string.Join(Environment.NewLine, disagreements)}");
    }
}
