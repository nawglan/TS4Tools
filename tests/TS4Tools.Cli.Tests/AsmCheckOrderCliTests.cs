using AwesomeAssertions;
using Xunit;
using static TS4Tools.Cli.Tests.AsmCommandTests;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// The order of the ASM071 and ASM072 lines of <c>ts4tools asm check</c>.
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ
///   tuning"). Legacy has no check of tuning against a state machine, so it has no order to keep. The order is the
///   one that <c>asm check</c> had before it grouped the tuning by instance: the tuning files in their order, in
///   one file the state machines in the order of the workspace, then the references of the file in document order.
/// </summary>
public class AsmCheckOrderCliTests
{
    private static string MachineOf(string name) =>
        Machine.Replace("Test_Wave", name, StringComparison.Ordinal);

    /// <summary>A tuning file with one <c>asm_key</c> reference for each (instance, state) pair, in this order.</summary>
    private static string TuningOf(params (string Instance, string State)[] references)
    {
        var items = references.Select(r => $"""
              <U>
                <T n="asm_key">02D5DF13:00000000:{r.Instance}</T>
                <L n="begin_states"><T>{r.State}</T></L>
              </U>
            """);
        return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<I c=\"AnimationElement\" i=\"animation\" m=\"animation.animation_element\" n=\"Test:Order\" s=\"17\">\n"
            + "  <L n=\"items\">\n" + string.Join("\n", items) + "\n  </L>\n</I>\n";
    }

    private const string A = "00000000000000AA";
    private const string B = "00000000000000BB";
    private const string C = "00000000000000CC";

    private static string Fixture(Scratch scratch)
    {
        string resources = scratch.PathOf("work", "resources");
        Directory.CreateDirectory(resources);
        // The state machines A, B and C (C has no tuning) and two tuning files. The second file names B before A:
        // the workspace order of the state machines (A, B) decides, and not the order of the references.
        File.WriteAllBytes(Path.Combine(resources, $"02D5DF13_00000000_{A}.jazz"), Bytes(MachineOf("Test_A")));
        File.WriteAllBytes(Path.Combine(resources, $"02D5DF13_00000000_{B}.jazz"), Bytes(MachineOf("Test_B")));
        File.WriteAllBytes(Path.Combine(resources, $"02D5DF13_00000000_{C}.jazz"), Bytes(MachineOf("Test_C")));
        File.WriteAllBytes(Path.Combine(resources, "EE17C6AD_00000000_0000000000000011.xml"),
            Bytes(TuningOf((A, "Zed1"), (A, "Zed2"))));
        File.WriteAllBytes(Path.Combine(resources, "EE17C6AD_00000000_0000000000000012.xml"),
            Bytes(TuningOf((B, "Zed3"), (A, "Zed4"))));
        return scratch.PathOf("work");
    }

    [Fact]
    public async Task Check_TuningFindings_KeepTheOrderOfTheTuningFilesThenTheStateMachinesThenTheReferences()
    {
        using var scratch = new Scratch();
        string dir = Fixture(scratch);

        var run = await CliRunner.RunAsync("asm", "check", dir);

        run.ExitCode.Should().Be(1, run.Out + run.Err);
        var lines = run.Out.ReplaceLineEndings("\n").Split('\n')
            .Where(l => l.Contains(" ASM07", StringComparison.Ordinal)).ToList();
        lines.Select(Describe).Should().Equal(
            "EE17C6AD_00000000_0000000000000011.xml ASM071 Zed1 Test_A",
            "EE17C6AD_00000000_0000000000000011.xml ASM071 Zed2 Test_A",
            "EE17C6AD_00000000_0000000000000012.xml ASM071 Zed4 Test_A",
            "EE17C6AD_00000000_0000000000000012.xml ASM071 Zed3 Test_B");
        run.Out.Should().Contain("Tuning references: 4, of which 0 name a state machine outside the checked paths");
    }

    [Fact]
    public async Task Check_Json_GivesTheTuningFindingsInTheSameOrder()
    {
        using var scratch = new Scratch();
        string dir = Fixture(scratch);

        var run = await CliRunner.RunAsync("asm", "check", dir, "--json");

        run.ExitCode.Should().Be(1, run.Out + run.Err);
        using var document = JsonDocument.Parse(run.Out);
        var found = document.RootElement.GetProperty("issues").EnumerateArray()
            .Where(i => i.GetProperty("rule").GetString()!.StartsWith("ASM07", StringComparison.Ordinal))
            .Select(i => string.Join(' ', Path.GetFileName(i.GetProperty("source").GetString()!), i.GetProperty("rule").GetString(),
                StateOf(i.GetProperty("message").GetString()!), Path.GetFileName(i.GetProperty("stateMachine").GetString()!)))
            .ToList();
        found.Should().Equal(
            $"EE17C6AD_00000000_0000000000000011.xml ASM071 Zed1 02D5DF13_00000000_{A}.jazz",
            $"EE17C6AD_00000000_0000000000000011.xml ASM071 Zed2 02D5DF13_00000000_{A}.jazz",
            $"EE17C6AD_00000000_0000000000000012.xml ASM071 Zed4 02D5DF13_00000000_{A}.jazz",
            $"EE17C6AD_00000000_0000000000000012.xml ASM071 Zed3 02D5DF13_00000000_{B}.jazz");
    }

    private static string StateOf(string message) => Regex.Match(message, "state '(Zed\\d)'").Groups[1].Value;

    /// <summary>The tuning file name, the rule, the state and the state machine name of a text line.</summary>
    private static string Describe(string line)
    {
        string file = Path.GetFileName(line[..line.IndexOf('(', StringComparison.Ordinal)]);
        string rule = Regex.Match(line, "(ASM07\\d)").Value;
        string machine = line.Contains("Test_A", StringComparison.Ordinal) ? "Test_A" : "Test_B";
        return $"{file} {rule} {StateOf(line)} {machine}";
    }
}
