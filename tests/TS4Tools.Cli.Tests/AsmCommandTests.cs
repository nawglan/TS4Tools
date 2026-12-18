using AwesomeAssertions;
using TS4Tools.IO;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// <c>ts4tools asm</c> on synthetic packages and unpack folders.
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ
///   tuning": legacy shows a state machine as text and has no command or check for it)
/// - The state machine and the tuning below are hand-written in the layout of the game's XML form.
/// </summary>
public class AsmCommandTests
{
    internal const uint AsmType = 0x02D5DF13;
    private const uint ClipType = 0x6B20C4F3;
    private const uint AnimationTuningType = 0xEE17C6AD;

    internal static readonly ResourceKey AsmKey = new(AsmType, 0, 0x0123456789ABCDEF);
    internal static readonly ResourceKey TuningKey = new(AnimationTuningType, 0, 0x11);

    // FNV-64 of "a_wave_x", the hash that the game looks a clip up by.
    internal static readonly ResourceKey ClipKey = new(ClipType, 0, TS4Tools.Wrappers.Hashing.FnvHash.Fnv64Lower("a_wave_x"));

    internal const string Machine = """
        <?xml version="1.0" encoding="utf-8"?>
        <ASM name="Test_Wave" dcc="sage">
          <Actor name="x" type="Sim" master="true" virtual="false" />
          <Parameter name="x:age" type="enum" labels="child,adult" default="adult" />
          <State name="Wave" type="public" />
          <Connection from="entry" to="Wave" />
          <Connection from="Wave" to="exit" />
          <State name="Wave" type="public">
            <Controller target="x" controller="@ClipController(clip=a_wave_x, loop_count=#1)" mask="" />
          </State>
        </ASM>
        """;

    internal const string Tuning = """
        <?xml version="1.0" encoding="utf-8"?>
        <I c="AnimationElement" i="animation" m="animation.animation_element" n="Test:Wave" s="17">
          <T n="actor_name">x</T>
          <T n="asm_key">02D5DF13:00000000:0123456789ABCDEF</T>
          <L n="begin_states"><T>Wave<!--the only state--></T></L>
        </I>
        """;

    internal static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\r\n"));

    private static Task<string> PackageAsync(Scratch scratch, string machine, string tuning = Tuning, string name = "in.package") =>
        TestPackages.CreateAsync(scratch.PathOf(name),
        [
            new(AsmKey, Bytes(machine)),
            new(TuningKey, Bytes(tuning)),
            new(ClipKey, [1, 2, 3]),
        ]);

    /// <summary>An unpack folder (<c>resources/</c> with key-named files) that holds the state machine and its tuning.</summary>
    internal static (string Dir, string MachineFile, string TuningFile) Folder(Scratch scratch, string machine = Machine, string tuning = Tuning)
    {
        string dir = scratch.PathOf("work");
        string resources = Path.Combine(dir, "resources");
        Directory.CreateDirectory(resources);
        string machineFile = Path.Combine(resources, "02D5DF13_00000000_0123456789ABCDEF.jazz");
        string tuningFile = Path.Combine(resources, "EE17C6AD_00000000_0000000000000011.xml");
        File.WriteAllBytes(machineFile, Bytes(machine));
        File.WriteAllBytes(tuningFile, Bytes(tuning));
        return (dir, machineFile, tuningFile);
    }

    [Fact]
    public async Task Check_ValidPackage_ExitsZero_AndCountsReferencesAndClips()
    {
        using var scratch = new Scratch();
        string package = await PackageAsync(scratch, Machine);

        var run = await CliRunner.RunAsync("asm", "check", package);

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("Checked 1 state machine(s) (1 XML, 0 binary): 0 error(s), 0 warning(s), 1 note(s)");
        run.Out.Should().Contain("ASM060", "the test key is not the hash of the name");
        run.Out.Should().Contain("Tuning references: 1, of which 0 name a state machine outside the checked paths");
        run.Out.Should().Contain("Clips: 1 name(s), 1 in the checked paths");
    }

    [Fact]
    public async Task Check_APackageThatAnotherProgramHoldsOpenForWriting_IsStillRead()
    {
        // The application keeps an open package open for writing (DbpfPackage.OpenAsync with readWrite, which shares
        // read and write). 'asm' first reads four bytes of the path to tell a package from a file. On Windows that
        // read was refused when it did not share write access, so a check of a package that is open in the
        // application stopped with an error. Linux and macOS do not refuse a read for this share mode, so there this
        // test also passed before the fix.
        using var scratch = new Scratch();
        string package = await PackageAsync(scratch, Machine);
        await using var held = new FileStream(package, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        var check = await CliRunner.RunAsync("asm", "check", package);
        check.ExitCode.Should().Be(0, check.Out + check.Err);
        check.Err.Should().NotContain("error:");
        check.Out.Should().Contain("Checked 1 state machine(s)");

        var list = await CliRunner.RunAsync("asm", "list", package);
        list.ExitCode.Should().Be(0, list.Out + list.Err);
        list.Out.Should().Contain("Test_Wave");
    }

    [Fact]
    public async Task Check_AFolderWithFilesThatAnotherProgramHoldsOpenForWriting_IsStillRead_WithAndWithoutTheCache()
    {
        // The same rule for the loose files of a folder: the state machine, the tuning, and a file that is no
        // resource at all (here a package that lies in the folder, as in a mod folder that is checked as a folder).
        // On Windows a read that does not share write access is refused for each of them. With the tuning cache, a
        // second run does not open the files that the cache knows, so without the rule a cold run failed where a
        // warm run passed: the result depended on the cache. Linux and macOS do not refuse a read for this share
        // mode, so there this test also passed before the fix.
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        string inner = Path.Combine(Path.GetDirectoryName(machineFile)!, "inner.package");
        File.Copy(await PackageAsync(scratch, Machine), inner);
        foreach (string file in Directory.GetFiles(Path.GetDirectoryName(machineFile)!))
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(-1));
        var held = new[] { machineFile, tuningFile, inner }
            .Select(f => new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)).ToList();
        try
        {
            var none = await CliRunner.RunAsync("asm", "check", dir);
            none.ExitCode.Should().Be(0, none.Out + none.Err);
            none.Err.Should().NotContain("error:");
            none.Out.Should().Contain("Checked 1 state machine(s)").And.Contain("Tuning references: 1");

            var cache = new AsmTuningCache(scratch.PathOf("cache"));
            var cold = await CliRunner.RunAsync(cache, "asm", "check", dir);
            var warm = await CliRunner.RunAsync(cache, "asm", "check", dir);
            foreach (var run in new[] { cold, warm })
            {
                run.ExitCode.Should().Be(none.ExitCode, run.Out + run.Err);
                run.Out.Should().Be(none.Out);
                run.Err.Should().Be(none.Err);
            }
        }
        finally
        {
            foreach (var stream in held)
                await stream.DisposeAsync();
        }
    }

    [Fact]
    public async Task Graph_OneStateMachine_WritesMermaidToStandardOutput()
    {
        using var scratch = new Scratch();
        string package = await PackageAsync(scratch, Machine);

        var run = await CliRunner.RunAsync("asm", "graph", package);

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("title: \"Test_Wave\"").And.Contain("flowchart LR");
        run.Out.Should().Contain("s0[\"Wave<br/>a_wave_x\"]").And.Contain("s_entry --> s0").And.Contain("s0 --> s_exit");
    }

    [Fact]
    public async Task Graph_NoClips_LeavesTheClipNamesOut()
    {
        using var scratch = new Scratch();
        var (dir, _, _) = Folder(scratch);

        var run = await CliRunner.RunAsync("asm", "graph", dir, "--asm", "Test_Wave", "--no-clips");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("s0[\"Wave\"]").And.NotContain("a_wave_x");
    }

    [Fact]
    public async Task Graph_Output_WritesOneFileForEachStateMachine_AndKeepsAnExistingFile()
    {
        using var scratch = new Scratch();
        string package = await PackageAsync(scratch, Machine);
        string output = scratch.PathOf("diagrams");
        string file = Path.Combine(output, "02D5DF13_00000000_0123456789ABCDEF.mmd");

        var first = await CliRunner.RunAsync("asm", "graph", package, "--output", output);
        var second = await CliRunner.RunAsync("asm", "graph", package, "--output", output);
        var forced = await CliRunner.RunAsync("asm", "graph", package, "--output", output, "--force");

        first.ExitCode.Should().Be(0, first.Out + first.Err);
        first.Out.Should().Contain("Wrote 1 diagram(s)");
        (await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken)).Should().StartWith("---\ntitle: \"Test_Wave\"\n---\nflowchart LR\n");
        second.ExitCode.Should().NotBe(0, "the file exists and --force was not given");
        forced.ExitCode.Should().Be(0, forced.Out + forced.Err);
    }

    [Fact]
    public async Task Graph_RejectsAnOptionOfAnotherAction_AndAFilterWithoutAMatch()
    {
        using var scratch = new Scratch();
        string package = await PackageAsync(scratch, Machine);

        var option = await CliRunner.RunAsync("asm", "graph", package, "--dry-run");
        var filter = await CliRunner.RunAsync("asm", "graph", package, "--asm", "Other");
        var listOption = await CliRunner.RunAsync("asm", "list", package, "--no-clips");

        option.ExitCode.Should().Be(2);
        option.Err.Should().Contain("option --dry-run is not used by 'asm graph'");
        filter.ExitCode.Should().NotBe(0);
        filter.Err.Should().Contain("no state machine matches --asm 'Other'");
        listOption.ExitCode.Should().Be(2);
    }

    [Fact]
    public async Task ChoiceEdits_WithAPostureValueThatStartsWithADash_WorkAfterTheOptionEnd()
    {
        using var scratch = new Scratch();
        string machine = SelectorMachine
            .Replace("<ParameterSelector parameter=\"x:age\" unique_id=\"3\">", "<PostureSelector parameter=\"x:posture\" unique_id=\"3\">", StringComparison.Ordinal)
            .Replace("</ParameterSelector>", "</PostureSelector>", StringComparison.Ordinal)
            .Replace("<Choice value=\"adult\">", "<Choice value=\"-stand-FullBody\">", StringComparison.Ordinal)
            .Replace("<Choice value=\"child\">", "<Choice value=\"-sit-FullBody\">", StringComparison.Ordinal);
        var (dir, machineFile, _) = Folder(scratch, machine);

        var asOption = await CliRunner.RunAsync("asm", "set-choice-clip", dir, "Wave", "-sit-FullBody", "--clip", "a_sit_x");
        var set = await CliRunner.RunAsync("asm", "set-choice-clip", "--clip", "a_sit_x", "--", dir, "Wave", "-sit-FullBody");
        var add = await CliRunner.RunAsync("asm", "add-choice", "--like", "-sit-FullBody", "--", dir, "Wave", "-kneel-FullBody");
        var remove = await CliRunner.RunAsync("asm", "remove-choice", "--", dir, "Wave", "-kneel-FullBody");

        asOption.ExitCode.Should().Be(2, "a word that starts with a dash is an option before '--'");
        set.ExitCode.Should().Be(0, set.Out + set.Err);
        set.Out.Should().Contain("choice '-sit-FullBody' plays 'a_sit_x' in 1 controller(s)");
        add.ExitCode.Should().Be(0, add.Out + add.Err);
        remove.ExitCode.Should().Be(0, remove.Out + remove.Err);
        string text = await File.ReadAllTextAsync(machineFile, TestContext.Current.CancellationToken);
        text.Should().Contain("clip=a_sit_x").And.Contain("clip=a_wave_x").And.NotContain("-kneel-FullBody");
    }

    [Fact]
    public async Task Selectors_AsJson_GivesTheNumbersThatTheEditsTake()
    {
        using var scratch = new Scratch();
        var (dir, _, _) = Folder(scratch, SelectorMachine);

        var run = await CliRunner.RunAsync("asm", "selectors", dir, "--json");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        using var json = System.Text.Json.JsonDocument.Parse(run.Out);
        var machine = json.RootElement.EnumerateArray().Single();
        machine.GetProperty("name").GetString().Should().Be("Test_Wave");
        var selector = machine.GetProperty("states").EnumerateArray().Single().GetProperty("selectors").EnumerateArray().Single();
        selector.GetProperty("index").GetInt32().Should().Be(1);
        selector.GetProperty("kind").GetString().Should().Be("ParameterSelector");
        selector.GetProperty("parameter").GetString().Should().Be("x:age");
        selector.GetProperty("uniqueId").GetString().Should().Be("3");
        var choices = selector.GetProperty("choices").EnumerateArray().ToList();
        choices.Select(c => c.GetProperty("value").GetString()).Should().Equal("adult", "child");
        choices[0].GetProperty("clips").EnumerateArray().Select(c => c.GetString()).Should().Equal("a_wave_x");
        choices[1].GetProperty("references").EnumerateArray().Select(c => c.GetString()).Should().Equal("1");
        choices[0].GetProperty("nestedSelectors").GetArrayLength().Should().Be(0);
        choices[0].TryGetProperty("selectors", out _).Should().BeFalse("'selectors' is the key of a state only");
    }

    [Fact]
    public async Task UnshareChoice_ReplacesTheReference_AndSetChoiceClipReportsItsCopies()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, _) = Folder(scratch, SelectorMachine);

        // 'child' points at the controller of 'adult': the edit of 'adult' gives 'child' a copy.
        var set = await CliRunner.RunAsync("asm", "set-choice-clip", dir, "Wave", "adult", "--clip", "big_x", "--dry-run");
        var same = await CliRunner.RunAsync("asm", "set-choice-clip", dir, "Wave", "adult", "--clip", "a_wave_x");
        var unshare = await CliRunner.RunAsync("asm", "unshare-choice", dir, "Wave", "child");
        var again = await CliRunner.RunAsync("asm", "unshare-choice", dir, "Wave", "child");

        set.Out.Should().Contain("plays 'big_x' in 1 controller(s), 1 Reference(s) replaced by a copy of the shared content");
        same.ExitCode.Should().Be(0, same.Out + same.Err);
        same.Out.Should().Contain("no change");
        unshare.ExitCode.Should().Be(0, unshare.Out + unshare.Err);
        unshare.Out.Should().Contain("choice 'child' has its own content, 1 Reference(s) replaced");
        again.Out.Should().Contain("no change");
        string text = await File.ReadAllTextAsync(machineFile, TestContext.Current.CancellationToken);
        text.Should().NotContain("Reference").And.NotContain("big_x");
    }

    [Fact]
    public async Task SelectorEdits_RejectAnOptionThatDoesNothing()
    {
        using var scratch = new Scratch();
        var (dir, _, _) = Folder(scratch, SelectorMachine);

        var oldClip = await CliRunner.RunAsync("asm", "add-choice", dir, "Wave", "teen", "--old-clip", "a_wave_x");
        var noValue = await CliRunner.RunAsync("asm", "add-selector", dir, "Wave", "x:age", "--values", ",");
        var gap = await CliRunner.RunAsync("asm", "add-selector", dir, "Wave", "x:age", "--values", "child,,adult");

        oldClip.ExitCode.Should().Be(2);
        oldClip.Err.Should().Contain("--old-clip of 'asm add-choice' needs --clip");
        noValue.ExitCode.Should().Be(2);
        gap.ExitCode.Should().Be(2);
        gap.Err.Should().Contain("--values of 'asm add-selector' has an empty value");
    }

    private const string SelectorMachine = """
        <?xml version="1.0" encoding="utf-8"?>
        <ASM name="Test_Wave" dcc="sage">
          <Actor name="x" type="Sim" master="true" virtual="false" />
          <Parameter name="x:age" type="enum" labels="child,teen,adult" default="adult" />
          <State name="Wave" type="public" />
          <Connection from="entry" to="Wave" />
          <Connection from="Wave" to="exit" />
          <State name="Wave" type="public">
            <ParameterSelector parameter="x:age" unique_id="3">
              <Choice value="adult">
                <Controller target="x" controller="@ClipController(clip=a_wave_x, loop_count=#1)" mask="" unique_id="1" />
              </Choice>
              <Choice value="child">
                <Reference target="1" />
              </Choice>
            </ParameterSelector>
          </State>
        </ASM>
        """;

    [Fact]
    public async Task Selectors_ListsEachSelectorWithItsChoices()
    {
        using var scratch = new Scratch();
        var (dir, _, _) = Folder(scratch, SelectorMachine);

        var run = await CliRunner.RunAsync("asm", "selectors", dir);
        var none = await CliRunner.RunAsync("asm", "selectors", dir, "--state", "Gone");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("  state Wave");
        run.Out.Should().Contain("    #1 ParameterSelector x:age (unique_id 3)");
        run.Out.Should().Contain("      #1 adult: clip a_wave_x");
        run.Out.Should().Contain("      #2 child: reference to 1");
        none.ExitCode.Should().NotBe(0);
        none.Err.Should().Contain("no state 'Gone'");
    }

    [Fact]
    public async Task SetChoiceClip_OnASharedChoice_ChangesOnlyThatChoice()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, _) = Folder(scratch, SelectorMachine);

        var run = await CliRunner.RunAsync("asm", "set-choice-clip", dir, "Wave", "child", "--clip", "c_wave_x");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("state 'Wave': choice 'child' plays 'c_wave_x' in 1 controller(s)");
        string text = await File.ReadAllTextAsync(machineFile, TestContext.Current.CancellationToken);
        text.Should().Contain("clip=a_wave_x").And.Contain("clip=c_wave_x").And.NotContain("Reference");
    }

    [Fact]
    public async Task AddChoice_WithClip_AddsTheChoice_AndChecksTheClipAgainstClips()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, _) = Folder(scratch, SelectorMachine);
        string clips = await PackageAsync(scratch, Machine, name: "clips.package");

        var missing = await CliRunner.RunAsync("asm", "add-choice", dir, "Wave", "teen", "--like", "adult", "--clip", "t_wave_x", "--clips", clips);
        var dry = await CliRunner.RunAsync("asm", "add-choice", dir, "Wave", "teen", "--like", "adult", "--clip", "t_wave_x", "--dry-run");
        string untouched = await File.ReadAllTextAsync(machineFile, TestContext.Current.CancellationToken);
        var run = await CliRunner.RunAsync("asm", "add-choice", dir, "Wave", "teen", "--selector", "x:age", "--like", "adult", "--clip", "t_wave_x");

        missing.ExitCode.Should().NotBe(0);
        missing.Err.Should().Contain("clip 't_wave_x' was not found");
        dry.ExitCode.Should().Be(0, dry.Out + dry.Err);
        untouched.Should().NotContain("teen\"");
        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("state 'Wave': added choice 'teen' (#3), clip 't_wave_x' in 1 controller(s)");
        var list = await CliRunner.RunAsync("asm", "selectors", dir);
        list.Out.Should().Contain("      #3 teen: clip t_wave_x");
    }

    [Fact]
    public async Task RemoveChoice_RefusesAChoiceThatIsShared_AndRemovesAnotherOne()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, _) = Folder(scratch, SelectorMachine);

        var refused = await CliRunner.RunAsync("asm", "remove-choice", dir, "Wave", "adult");
        var run = await CliRunner.RunAsync("asm", "remove-choice", dir, "Wave", "#2");

        refused.ExitCode.Should().NotBe(0);
        refused.Err.Should().Contain("a Reference in choice 'child' of selector '3' in state 'Wave' points at unique_id '1', inside the choice to remove; give the choice with the Reference its own copy first (unshare-choice with state 'Wave', choice 'child', selector '3')");
        run.ExitCode.Should().Be(0, run.Out + run.Err);
        (await File.ReadAllTextAsync(machineFile, TestContext.Current.CancellationToken)).Should().NotContain("value=\"child\"");
    }

    [Fact]
    public async Task AddSelector_WrapsAState_AndTheChoicesCanThenDiffer()
    {
        using var scratch = new Scratch();
        var (dir, _, _) = Folder(scratch);

        var wrap = await CliRunner.RunAsync("asm", "add-selector", dir, "Wave", "x:age");
        var clip = await CliRunner.RunAsync("asm", "set-choice-clip", dir, "Wave", "child", "--clip", "c_wave_x");
        var list = await CliRunner.RunAsync("asm", "selectors", dir);
        var check = await CliRunner.RunAsync("asm", "check", dir);

        wrap.ExitCode.Should().Be(0, wrap.Out + wrap.Err);
        wrap.Out.Should().Contain("state 'Wave': added a ParameterSelector on 'x:age' with 2 choice(s)");
        clip.ExitCode.Should().Be(0, clip.Out + clip.Err);
        list.Out.Should().Contain("      #1 child: clip c_wave_x").And.Contain("      #2 adult: clip a_wave_x");
        check.ExitCode.Should().Be(0, check.Out + check.Err);
    }

    [Fact]
    public async Task SelectorEdits_RejectWrongUsage()
    {
        using var scratch = new Scratch();
        var (dir, _, _) = Folder(scratch, SelectorMachine);

        var noClip = await CliRunner.RunAsync("asm", "set-choice-clip", dir, "Wave", "child");
        var wrongOption = await CliRunner.RunAsync("asm", "remove-choice", dir, "Wave", "child", "--like", "adult");
        var listOption = await CliRunner.RunAsync("asm", "list", dir, "--selector", "x:age");

        noClip.ExitCode.Should().Be(2);
        noClip.Err.Should().Contain("needs --clip <clip>");
        wrongOption.ExitCode.Should().Be(2);
        wrongOption.Err.Should().Contain("option --like is not used by 'asm remove-choice'");
        listOption.ExitCode.Should().Be(2);
    }

    [Fact]
    public async Task SetControllerClip_ChangesTheFile_AndDryRunWritesNothing()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, _) = Folder(scratch, SelectorMachine);

        var dry = await CliRunner.RunAsync("asm", "set-controller-clip", dir, "Wave", "1", "--clip", "new_x", "--dry-run");
        string untouched = await File.ReadAllTextAsync(machineFile, TestContext.Current.CancellationToken);
        var run = await CliRunner.RunAsync("asm", "set-controller-clip", dir, "Wave", "#1", "--clip", "new_x");

        dry.ExitCode.Should().Be(0, dry.Out + dry.Err);
        dry.Out.Should().Contain("would change: state 'Wave': controller '1' plays 'new_x' in 1 controller(s), 1 Reference(s) replaced by a copy of the shared content");
        untouched.Should().NotContain("new_x");
        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("state 'Wave': controller '#1' plays 'new_x' in 1 controller(s), 1 Reference(s) replaced");
        string text = await File.ReadAllTextAsync(machineFile, TestContext.Current.CancellationToken);
        text.Should().Contain("clip=new_x").And.Contain("clip=a_wave_x", "the choice that pointed at the controller keeps the old clip").And.NotContain("Reference");
    }

    private const string ReferencingMachine = """
        <?xml version="1.0" encoding="utf-8"?>
        <ASM name="Test_Wave" dcc="sage">
          <Actor name="x" type="Sim" master="true" virtual="false" />
          <State name="Wave" type="public" />
          <State name="Bow" type="public" />
          <Connection from="entry" to="Wave" />
          <Connection from="Wave" to="Bow" />
          <Connection from="Bow" to="exit" />
          <State name="Wave" type="public">
            <Controller target="x" controller="@ClipController(clip=a_wave_x, loop_count=#1)" mask="" unique_id="1" />
          </State>
          <State name="Bow" type="public">
            <Reference target="1" />
          </State>
        </ASM>
        """;

    [Fact]
    public async Task RemoveState_ChangesTheFile_AndDryRunWritesNothing()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, _) = Folder(scratch);
        byte[] original = await File.ReadAllBytesAsync(machineFile, TestContext.Current.CancellationToken);
        (await CliRunner.RunAsync("asm", "clone-state", dir, "Wave", "Tmp")).ExitCode.Should().Be(0);

        var dry = await CliRunner.RunAsync("asm", "remove-state", dir, "Tmp", "--dry-run");
        var run = await CliRunner.RunAsync("asm", "remove-state", dir, "Tmp");

        dry.ExitCode.Should().Be(0, dry.Out + dry.Err);
        dry.Out.Should().Contain("would change: removed state 'Tmp' with 2 connection(s)");
        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("removed state 'Tmp' with 2 connection(s)");
        (await File.ReadAllBytesAsync(machineFile, TestContext.Current.CancellationToken)).Should().Equal(original);
    }

    [Fact]
    public async Task RemoveState_RefusesAReferencedState_AndRejectsWrongUsage()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, _) = Folder(scratch, ReferencingMachine);
        byte[] original = await File.ReadAllBytesAsync(machineFile, TestContext.Current.CancellationToken);

        var refused = await CliRunner.RunAsync("asm", "remove-state", dir, "Wave");
        var builtIn = await CliRunner.RunAsync("asm", "remove-state", dir, "entry");
        var third = await CliRunner.RunAsync("asm", "remove-state", dir, "Wave", "Bow");
        var option = await CliRunner.RunAsync("asm", "remove-state", dir, "Wave", "--clip", "a_x");

        refused.ExitCode.Should().Be(1);
        refused.Err.Should().Contain("state 'Wave' holds content that a Reference in state 'Bow' points at (unique_id '1'); remove that Reference first");
        builtIn.ExitCode.Should().Be(1);
        builtIn.Err.Should().Contain("'entry' is a built-in state");
        third.ExitCode.Should().Be(2);
        option.ExitCode.Should().Be(2);
        option.Err.Should().Contain("option --clip is not used by 'asm remove-state'");
        (await File.ReadAllBytesAsync(machineFile, TestContext.Current.CancellationToken)).Should().Equal(original);
    }

    [Fact]
    public async Task AddAndRemoveActorAndParameter_ChangeTheFile_AndKeepTheBytes()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, _) = Folder(scratch);
        byte[] original = await File.ReadAllBytesAsync(machineFile, TestContext.Current.CancellationToken);

        var actor = await CliRunner.RunAsync("asm", "add-actor", dir, "y", "Sim");
        var mood = await CliRunner.RunAsync("asm", "add-parameter", dir, "y:mood", "enum", "--values", "happy,sad");
        var flag = await CliRunner.RunAsync("asm", "add-parameter", dir, "y:flag", "bool", "--default", "true");
        var text = await CliRunner.RunAsync("asm", "add-parameter", dir, "y:text", "string");

        actor.Out.Should().Contain("added actor 'y' (Sim)");
        mood.Out.Should().Contain("added parameter 'y:mood' (enum: happy, sad; default happy)");
        flag.Out.Should().Contain("added parameter 'y:flag' (bool; default true)");
        text.Out.Should().Contain("added parameter 'y:text' (string)");
        (await File.ReadAllTextAsync(machineFile, TestContext.Current.CancellationToken)).Should().Contain("<Parameter name=\"y:mood\" type=\"enum\" labels=\"happy,sad\" default=\"happy\" />");

        (await CliRunner.RunAsync("asm", "remove-parameter", dir, "y:text")).Out.Should().Contain("removed parameter 'y:text'");
        (await CliRunner.RunAsync("asm", "remove-parameter", dir, "y:flag")).ExitCode.Should().Be(0);
        (await CliRunner.RunAsync("asm", "remove-parameter", dir, "y:mood")).ExitCode.Should().Be(0);
        var removed = await CliRunner.RunAsync("asm", "remove-actor", dir, "y");
        removed.Out.Should().Contain("removed actor 'y'");
        (await File.ReadAllBytesAsync(machineFile, TestContext.Current.CancellationToken)).Should().Equal(original);
    }

    [Fact]
    public async Task ActorAndParameterEdits_RefuseUsedOnes_AndWrongUsage()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, _) = Folder(scratch);
        byte[] original = await File.ReadAllBytesAsync(machineFile, TestContext.Current.CancellationToken);

        var used = await CliRunner.RunAsync("asm", "remove-actor", dir, "x");
        var badType = await CliRunner.RunAsync("asm", "add-actor", dir, "y", "Dog");
        var defaultOnActor = await CliRunner.RunAsync("asm", "add-actor", dir, "y", "Sim", "--default", "a");
        var defaultOnState = await CliRunner.RunAsync("asm", "remove-state", dir, "Wave", "--default", "a");
        var emptyValue = await CliRunner.RunAsync("asm", "add-parameter", dir, "y:a", "enum", "--values", "a,,b");
        var missing = await CliRunner.RunAsync("asm", "remove-parameter", dir, "y:none");
        var third = await CliRunner.RunAsync("asm", "remove-actor", dir, "x", "y");

        used.ExitCode.Should().Be(1);
        used.Err.Should().Contain("actor 'x' is used in");
        badType.ExitCode.Should().Be(1);
        badType.Err.Should().Contain("not an actor type");
        defaultOnActor.ExitCode.Should().Be(2);
        defaultOnActor.Err.Should().Contain("option --default is not used by 'asm add-actor'");
        defaultOnState.ExitCode.Should().Be(2);
        emptyValue.ExitCode.Should().Be(2);
        emptyValue.Err.Should().Contain("--values of 'asm add-parameter' has an empty value");
        missing.ExitCode.Should().Be(1);
        third.ExitCode.Should().Be(2);
        (await File.ReadAllBytesAsync(machineFile, TestContext.Current.CancellationToken)).Should().Equal(original);
    }

    [Fact]
    public async Task SetControllerClip_RejectsWrongUsage_AndAMissingController()
    {
        using var scratch = new Scratch();
        var (dir, _, _) = Folder(scratch);

        var noClip = await CliRunner.RunAsync("asm", "set-controller-clip", dir, "Wave", "#1");
        var wrongOption = await CliRunner.RunAsync("asm", "set-controller-clip", dir, "Wave", "#1", "--clip", "new_x", "--selector", "x:age");
        var missing = await CliRunner.RunAsync("asm", "set-controller-clip", dir, "Wave", "#2", "--clip", "new_x");

        noClip.ExitCode.Should().Be(2);
        noClip.Err.Should().Contain("'asm set-controller-clip' needs --clip <clip>");
        wrongOption.ExitCode.Should().Be(2);
        wrongOption.Err.Should().Contain("option --selector is not used by 'asm set-controller-clip'");
        missing.ExitCode.Should().NotBe(0);
        missing.Err.Should().Contain("state 'Wave' has no controller '#2'; it has: #1");
    }

    [Fact]
    public async Task Selectors_ListsTheControllersOfAStateThatAreNotInASelector()
    {
        using var scratch = new Scratch();
        var (dir, _, _) = Folder(scratch, Machine.Replace("mask=\"\"", "mask=\"\" unique_id=\"5\"", StringComparison.Ordinal));

        var run = await CliRunner.RunAsync("asm", "selectors", dir);
        var json = await CliRunner.RunAsync("asm", "selectors", dir, "--json");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("  state Wave").And.Contain("    controller #1 (unique_id 5): clip a_wave_x");
        json.ExitCode.Should().Be(0, json.Out + json.Err);
        using var document = System.Text.Json.JsonDocument.Parse(json.Out);
        var state = document.RootElement.EnumerateArray().Single().GetProperty("states").EnumerateArray().Single();
        state.GetProperty("selectors").GetArrayLength().Should().Be(0);
        var controller = state.GetProperty("controllers").EnumerateArray().Single();
        controller.GetProperty("index").GetInt32().Should().Be(1);
        controller.GetProperty("uniqueId").GetString().Should().Be("5");
        controller.GetProperty("clip").GetString().Should().Be("a_wave_x");
        controller.GetProperty("expression").GetString().Should().Be("@ClipController(clip=a_wave_x, loop_count=#1)");
    }

    [Fact]
    public async Task Selectors_LeavesOutTheControllersInASelector_AndTheClipOfAParameter()
    {
        using var scratch = new Scratch();
        var (dir, _, _) = Folder(scratch, SelectorMachine.Replace("<ParameterSelector", "<Controller target=\"x\" controller=\"@ClipController(clip={x:clip})\" /><ParameterSelector", StringComparison.Ordinal));

        var run = await CliRunner.RunAsync("asm", "selectors", dir);
        var json = await CliRunner.RunAsync("asm", "selectors", dir, "--json");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("    controller #1: @ClipController(clip={x:clip})").And.NotContain("controller #2");
        using var document = System.Text.Json.JsonDocument.Parse(json.Out);
        var controller = document.RootElement.EnumerateArray().Single().GetProperty("states").EnumerateArray().Single()
            .GetProperty("controllers").EnumerateArray().Single();
        controller.GetProperty("index").GetInt32().Should().Be(1);
        controller.TryGetProperty("uniqueId", out _).Should().BeFalse();
        controller.TryGetProperty("clip", out _).Should().BeFalse("the clip comes from a parameter");
    }

    [Fact]
    public async Task Check_BrokenConnection_ExitsOne_AndNamesTheKeyAndTheLine()
    {
        using var scratch = new Scratch();
        string package = await PackageAsync(scratch, Machine.Replace("to=\"exit\"", "to=\"Wavee\"", StringComparison.Ordinal));

        var run = await CliRunner.RunAsync("asm", "check", package);

        run.ExitCode.Should().Be(1);
        run.Out.Should().Contain("02D5DF13:00000000:0123456789ABCDEF(7,4): error ASM010: connection ends at 'Wavee', which is not a state");
    }

    [Fact]
    public async Task Check_TuningThatNamesAMissingState_IsAnError()
    {
        using var scratch = new Scratch();
        string package = await PackageAsync(scratch, Machine, Tuning.Replace(">Wave<", ">Dance<", StringComparison.Ordinal));

        var run = await CliRunner.RunAsync("asm", "check", package);

        run.ExitCode.Should().Be(1);
        run.Out.Should().Contain("EE17C6AD:00000000:0000000000000011").And.Contain("error ASM071: state 'Dance' is not a state of state machine 'Test_Wave'");
    }

    [Fact]
    public async Task Check_TwoStateMachineFilesWithOneInstance_ReportsTheTuningOfEachFile()
    {
        // GitHub issue 273. An unpack folder can hold a copy beside the original (the same key, with ".1" in the
        // name). Tuning names a state machine by its instance, so it names both files. An edit of the copy checks
        // the copy against the tuning, and 'asm check' must judge the same file by the same rule: it reports the
        // findings of each file, and names the file.
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        string copy = Path.Combine(Path.GetDirectoryName(machineFile)!, "02D5DF13_00000000_0123456789ABCDEF.1.jazz");
        File.WriteAllBytes(copy, Bytes(Machine.Replace("\"Wave\"", "\"Greet\"")));

        var run = await CliRunner.RunAsync("asm", "check", dir);

        run.ExitCode.Should().Be(1, run.Out + run.Err);
        string line = run.Out.Split('\n').Single(l => l.Contains("ASM071")).TrimEnd();
        line.Should().StartWith(tuningFile + "(")
            .And.EndWith($"error ASM071: state 'Wave' is not a state of state machine 'Test_Wave' (state machine {copy})");
        run.Out.Should().Contain("Checked 2 state machine(s) (2 XML, 0 binary): 1 error(s)");
        run.Out.Should().Contain("Tuning references: 1, of which 0 name a state machine outside the checked paths");

        var json = await CliRunner.RunAsync("asm", "check", dir, "--json");
        using var doc = JsonDocument.Parse(json.Out);
        var issue = doc.RootElement.GetProperty("issues").EnumerateArray().Single(i => i.GetProperty("rule").GetString() == "ASM071");
        issue.GetProperty("source").GetString().Should().Be(tuningFile);
        issue.GetProperty("message").GetString().Should().Be("state 'Wave' is not a state of state machine 'Test_Wave'");
        issue.GetProperty("stateMachine").GetString().Should().Be(copy);

        // The edit of the copy and the check agree: with the state back, neither reports the tuning.
        var edit = await CliRunner.RunAsync("asm", "rename-state", dir, "Greet", "Wave", "--asm", Path.GetFileName(copy), "--no-tuning");
        edit.ExitCode.Should().Be(0, edit.Out + edit.Err);
        (await CliRunner.RunAsync("asm", "check", dir)).Out.Should().NotContain("ASM071");
    }

    [Fact]
    public async Task Check_Json_OfOneStateMachine_NamesItForATuningFinding_AndTheTextLineDoesNot()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, _) = Folder(scratch, tuning: Tuning.Replace("Wave<!--the only state-->", "Dance"));

        var text = await CliRunner.RunAsync("asm", "check", dir);
        text.Out.Split('\n').Single(l => l.Contains("ASM071")).TrimEnd()
            .Should().EndWith("error ASM071: state 'Dance' is not a state of state machine 'Test_Wave'");

        var json = await CliRunner.RunAsync("asm", "check", dir, "--json");
        using var doc = JsonDocument.Parse(json.Out);
        var issues = doc.RootElement.GetProperty("issues").EnumerateArray().ToList();
        issues.Single(i => i.GetProperty("rule").GetString() == "ASM071").GetProperty("stateMachine").GetString().Should().Be(machineFile);
        issues.Where(i => i.GetProperty("rule").GetString() != "ASM071").Select(i => i.TryGetProperty("stateMachine", out _))
            .Should().NotBeEmpty().And.OnlyContain(has => !has);
    }

    [Fact]
    public async Task Check_Json_HasTheSummaryAndTheIssues()
    {
        using var scratch = new Scratch();
        string package = await PackageAsync(scratch, Machine.Replace("target=\"x\"", "target=\"y\"", StringComparison.Ordinal));

        var run = await CliRunner.RunAsync("asm", "check", package, "--json");

        run.ExitCode.Should().Be(1);
        using var json = JsonDocument.Parse(run.Out);
        var summary = json.RootElement.GetProperty("summary");
        summary.GetProperty("xml").GetInt32().Should().Be(1);
        summary.GetProperty("errors").GetInt32().Should().Be(1);
        summary.GetProperty("clipsChecked").GetBoolean().Should().BeFalse();
        var issue = json.RootElement.GetProperty("issues").EnumerateArray().Single(i => i.GetProperty("severity").GetString() == "error");
        issue.GetProperty("rule").GetString().Should().Be("ASM021");
        issue.GetProperty("line").GetInt32().Should().Be(9);
    }

    [Fact]
    public async Task Check_Json_GivesTheStatesOfAProblem_AndNoneForAConnection()
    {
        using var scratch = new Scratch();
        string machine = Machine
            .Replace("<Connection from=\"Wave\" to=\"exit\" />", "<Connection from=\"Wave\" to=\"Gone\" />", StringComparison.Ordinal)
            .Replace("<Controller", "<ParameterSelector parameter=\"x:nope\"><Choice value=\"adult\" /></ParameterSelector><Controller", StringComparison.Ordinal);
        string package = await PackageAsync(scratch, machine);

        var run = await CliRunner.RunAsync("asm", "check", package, "--json");

        using var json = JsonDocument.Parse(run.Out);
        var issues = json.RootElement.GetProperty("issues").EnumerateArray().ToList();
        issues.Single(i => i.GetProperty("rule").GetString() == "ASM031").GetProperty("states")
            .EnumerateArray().Select(s => s.GetString()).Should().Equal("Wave");
        issues.First(i => i.GetProperty("rule").GetString() == "ASM010").TryGetProperty("states", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Check_ReadsTheBinaryForm_SkipsEmptyResources_AndReportsDataThatIsNeither()
    {
        using var scratch = new Scratch();
        string package = await TestPackages.CreateAsync(scratch.PathOf("in.package"),
        [
            new(new ResourceKey(AsmType, 0, 1), PackedXmlFixture.Encode(Machine.Replace("to=\"exit\"", "to=\"Nowhere\"", StringComparison.Ordinal))),
            new(new ResourceKey(AsmType, 0, 2), Bytes("<ASM name=\"broken\"><State></ASM>")),
            new(new ResourceKey(AsmType, 0, 3), [0, 1, 2, 3]),
            new(new ResourceKey(AsmType, 0, 4), [(byte)'D', (byte)'A', (byte)'T', (byte)'A', 1, 1, 0, 0]),
            new(new ResourceKey(AsmType, 0, 5), [], Compression: 0x0000),
        ]);

        var run = await CliRunner.RunAsync("asm", "check", package);
        var list = await CliRunner.RunAsync("asm", "list", package);

        run.ExitCode.Should().Be(1);
        run.Out.Should().Contain("0000000000000001(7,4): error ASM010: connection ends at 'Nowhere'");
        run.Out.Should().Contain("0000000000000002: error ASM001: not well-formed XML");
        run.Out.Should().Contain("0000000000000003: error ASM001: not XML and not the binary DATA form");
        run.Out.Should().Contain("0000000000000004: error ASM001:");
        run.Out.Should().Contain("Checked 1 state machine(s) (0 XML, 1 binary)");
        run.Out.Should().Contain("Skipped 1 state machine resource(s) without data");
        list.Out.Should().Contain("0000000000000001 binary Test_Wave actors=1");
    }

    [Fact]
    public async Task ToXml_WritesEachStateMachineAsXml_NamedByItsKey()
    {
        using var scratch = new Scratch();
        string package = await TestPackages.CreateAsync(scratch.PathOf("in.package"),
        [
            new(new ResourceKey(AsmType, 0, 1), PackedXmlFixture.Encode(Machine)),
            new(AsmKey, Bytes(Machine)),
        ]);
        string output = scratch.PathOf("xml");

        var run = await CliRunner.RunAsync("asm", "to-xml", package, "--output", output);
        var again = await CliRunner.RunAsync("asm", "to-xml", package, "--output", output);
        var noOutput = await CliRunner.RunAsync("asm", "to-xml", package);

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("Wrote 2 state machine(s) as XML");
        File.ReadAllBytes(Path.Combine(output, "02D5DF13_00000000_0123456789ABCDEF.jazz")).Should().Equal(Bytes(Machine), "an XML state machine is copied as it is");
        string decoded = Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(output, "02D5DF13_00000000_0000000000000001.jazz")));
        decoded.Should().StartWith("<?xml version=\"1.0\"?>\r\n<ASM name=\"Test_Wave\" dcc=\"sage\">\r\n  <Actor name=\"x\"");
        (await CliRunner.RunAsync("asm", "check", output)).Out.Should().Contain("Checked 2 state machine(s) (2 XML, 0 binary): 0 error(s)");
        again.ExitCode.Should().Be(1, "an existing file is not overwritten without --force");
        noOutput.ExitCode.Should().Be(2);
    }

    [Fact]
    public async Task Edit_OfABinaryStateMachine_WritesItAsXml()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);
        File.WriteAllBytes(machineFile, PackedXmlFixture.Encode(Machine));

        var run = await CliRunner.RunAsync("asm", "rename-state", dir, "Wave", "Greet");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("(binary form, written as XML)");
        Encoding.UTF8.GetString(File.ReadAllBytes(machineFile)).Should().StartWith("<?xml").And.Contain("<State name=\"Greet\"");
        File.ReadAllBytes(tuningFile).Should().Equal(Bytes(Tuning.Replace(">Wave<!--", ">Greet<!--", StringComparison.Ordinal)));
        (await CliRunner.RunAsync("asm", "check", dir)).ExitCode.Should().Be(0);
    }

    [Fact]
    public async Task Check_WithClips_ReportsOnlyAClipThatIsInNoPath()
    {
        using var scratch = new Scratch();
        var (dir, _, _) = Folder(scratch);
        Directory.CreateDirectory(scratch.PathOf("game", "pack"));
        string clips = await TestPackages.CreateAsync(scratch.PathOf("game", "pack", "clips.package"), [new(ClipKey, [1])]);
        string other = await TestPackages.StblPackageAsync(scratch.PathOf("other", "x.package"), 1);

        var missing = await CliRunner.RunAsync("asm", "check", dir, "--clips", other);
        var found = await CliRunner.RunAsync("asm", "check", dir, "--clips", scratch.PathOf("game"));

        File.Exists(clips).Should().BeTrue();
        missing.ExitCode.Should().Be(0, "a clip that is not found is a warning");
        missing.Out.Should().Contain("warning ASM041: clip 'a_wave_x' was not found").And.Contain("Clips: 1 name(s), 0 found");
        found.Out.Should().NotContain("ASM041").And.Contain("Clips: 1 name(s), 1 found");
    }

    [Fact]
    public async Task List_ShowsOneLinePerStateMachine_AndJson()
    {
        using var scratch = new Scratch();
        string package = await PackageAsync(scratch, Machine);

        var text = await CliRunner.RunAsync("asm", "list", package);
        var json = await CliRunner.RunAsync("asm", "list", package, "--json");

        text.ExitCode.Should().Be(0);
        text.Out.Trim().Should().EndWith("02D5DF13:00000000:0123456789ABCDEF xml Test_Wave actors=1 parameters=1 states=1 connections=2 clips=1");
        using var doc = JsonDocument.Parse(json.Out);
        var machine = doc.RootElement.EnumerateArray().Single();
        machine.GetProperty("name").GetString().Should().Be("Test_Wave");
        machine.GetProperty("states").EnumerateArray().Select(s => s.GetString()).Should().Equal("Wave");
        machine.GetProperty("clips").EnumerateArray().Select(s => s.GetString()).Should().Equal("a_wave_x");
    }

    [Fact]
    public async Task RenameState_InAnUnpackFolder_ChangesTheStateMachineAndTheTuning_AndNothingElse()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);

        var run = await CliRunner.RunAsync("asm", "rename-state", dir, "Wave", "Greet");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("state 'Wave' -> 'Greet' in 4 attribute(s)").And.Contain("1 tuning value(s)").And.Contain("Wrote 2 file(s)");
        File.ReadAllBytes(machineFile).Should().Equal(Bytes(Machine
            .Replace("name=\"Wave\"", "name=\"Greet\"", StringComparison.Ordinal)
            .Replace("to=\"Wave\"", "to=\"Greet\"", StringComparison.Ordinal)
            .Replace("from=\"Wave\"", "from=\"Greet\"", StringComparison.Ordinal)));
        File.ReadAllBytes(tuningFile).Should().Equal(Bytes(Tuning.Replace(">Wave<!--", ">Greet<!--", StringComparison.Ordinal)));
        (await CliRunner.RunAsync("asm", "check", dir)).ExitCode.Should().Be(0);
        Directory.GetFiles(Path.GetDirectoryName(machineFile)!).Should().HaveCount(2, "no temporary file stays");
    }

    [Fact]
    public async Task RenameState_NoTuning_LeavesTheTuning_AndCheckThenReportsIt()
    {
        using var scratch = new Scratch();
        var (dir, _, tuningFile) = Folder(scratch);

        var run = await CliRunner.RunAsync("asm", "rename-state", dir, "Wave", "Greet", "--no-tuning");

        run.ExitCode.Should().Be(0);
        File.ReadAllBytes(tuningFile).Should().Equal(Bytes(Tuning));
        var check = await CliRunner.RunAsync("asm", "check", dir);
        check.ExitCode.Should().Be(1);
        check.Out.Should().Contain("ASM071");
    }

    [Fact]
    public async Task AnEditThatLeavesTuningBehind_IsRefused_UnlessForceOrNoTuning()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);

        // The tuning names the state Wave in begin_states: the edit adds ASM071, as in the state machine editor.
        var refused = await CliRunner.RunAsync("asm", "remove-state", dir, "Wave");
        refused.ExitCode.Should().Be(1, refused.Out + refused.Err);
        refused.Err.Should().Contain("the edit adds: ASM071").And.Contain("not written (give --force to write it)");
        File.ReadAllBytes(machineFile).Should().Equal(Bytes(Machine));

        // A dry run of the refused edit is refused too, and writes nothing.
        var refusedDry = await CliRunner.RunAsync("asm", "remove-state", dir, "Wave", "--dry-run");
        refusedDry.ExitCode.Should().Be(1, refusedDry.Out + refusedDry.Err);
        refusedDry.Err.Should().Contain("the edit adds: ASM071");
        File.ReadAllBytes(machineFile).Should().Equal(Bytes(Machine));

        // --no-tuning reads no tuning, so the tuning errors do not count.
        var dry = await CliRunner.RunAsync("asm", "remove-state", dir, "Wave", "--no-tuning", "--dry-run");
        dry.ExitCode.Should().Be(0, dry.Out + dry.Err);
        dry.Out.Should().Contain("would change:");

        // --force writes it, with a warning.
        var forced = await CliRunner.RunAsync("asm", "remove-state", dir, "Wave", "--force");
        forced.ExitCode.Should().Be(0, forced.Out + forced.Err);
        forced.Err.Should().Contain("warning:").And.Contain("the edit adds: ASM071");
        File.ReadAllBytes(machineFile).Should().NotEqual(Bytes(Machine));
        File.ReadAllBytes(tuningFile).Should().Equal(Bytes(Tuning));
    }

    [Fact]
    public async Task ARefusalForTuningErrorsOnly_NamesTheTuningAndNoTuning()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);

        var refused = await CliRunner.RunAsync("asm", "remove-state", dir, "Wave");

        refused.ExitCode.Should().Be(1, refused.Out + refused.Err);
        string[] lines = refused.Err.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        int notWritten = Array.FindIndex(lines, l => l.EndsWith("not written (give --force to write it)", StringComparison.Ordinal));
        notWritten.Should().BeGreaterThanOrEqualTo(0);
        lines[notWritten + 1].Should().EndWith(
            ": these errors come from the tuning files of the folder. Change the tuning, or give --no-tuning to skip the check.");
        File.ReadAllBytes(machineFile).Should().Equal(Bytes(Machine));
        File.ReadAllBytes(tuningFile).Should().Equal(Bytes(Tuning));

        var forced = await CliRunner.RunAsync("asm", "remove-state", dir, "Wave", "--force");
        forced.Err.Should().NotContain("--no-tuning");
    }

    [Fact]
    public void TuningRefusalLine_IsMadeForTuningErrorsOnly_AndForMixedErrors()
    {
        // No single edit of the tool adds a state machine error and a tuning error at once with these fixtures
        // (a rename changes the tuning with the state machine), so the text is built from the added errors.
        string[] machineOnly = ["ASM030: parameter 'y:age' is defined more than once"];
        string[] tuningOnly = ["ASM071: t.xml: state 'Wave' is not a state of state machine 'Test_Wave'", "ASM072: t.xml: x"];
        string[] mixed = [.. machineOnly, .. tuningOnly];

        TS4Tools.Cli.Commands.AsmCommand.TuningRefusalLine("s", machineOnly).Should().BeNull();
        TS4Tools.Cli.Commands.AsmCommand.TuningRefusalLine("s", tuningOnly).Should().Be(
            "error: s: these errors come from the tuning files of the folder. Change the tuning, or give --no-tuning to skip the check.");
        TS4Tools.Cli.Commands.AsmCommand.TuningRefusalLine("s", mixed).Should().Be(
            "error: s: the ASM071 and ASM072 errors come from the tuning files of the folder. Change the tuning, or give --no-tuning to skip the check of the tuning.");
    }

    [Fact]
    public async Task ATuningErrorThatWasThereBeforeTheEdit_DoesNotRefuseTheEdit()
    {
        using var scratch = new Scratch();
        // The tuning names a state that the state machine never had: ASM071 before each edit.
        var (dir, machineFile, _) = Folder(scratch, tuning: Tuning.Replace(">Wave<!--", ">Dance<!--", StringComparison.Ordinal));
        (await CliRunner.RunAsync("asm", "check", dir)).Out.Should().Contain("ASM071");

        var run = await CliRunner.RunAsync("asm", "add-actor", dir, "y", "Sim");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Err.Should().NotContain("the edit adds");
        File.ReadAllBytes(machineFile).Should().NotEqual(Bytes(Machine));
    }

    [Fact]
    public async Task DryRun_ReportsTheChange_AndWritesNothing()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);

        var run = await CliRunner.RunAsync("asm", "rename-actor", dir, "x", "y", "--dry-run");

        run.ExitCode.Should().Be(0);
        run.Out.Should().Contain("would change: actor 'x' -> 'y'").And.Contain("Would write 2 file(s)");
        File.ReadAllBytes(machineFile).Should().Equal(Bytes(Machine));
        File.ReadAllBytes(tuningFile).Should().Equal(Bytes(Tuning));
    }

    [Fact]
    public async Task EditThatAddsAnError_IsNotWritten_UnlessForced()
    {
        using var scratch = new Scratch();
        // Renaming actor 'x' to 'y' turns 'x:age' into 'y:age', which exists already: two parameters with one name.
        string machine = Machine.Replace("<State name=\"Wave\" type=\"public\" />",
            "<Actor name=\"z\" type=\"Sim\" />\n  <Parameter name=\"y:age\" type=\"bool\" />\n  <State name=\"Wave\" type=\"public\" />", StringComparison.Ordinal);
        var (dir, machineFile, tuningFile) = Folder(scratch, machine);

        var refused = await CliRunner.RunAsync("asm", "rename-actor", dir, "x", "y");

        refused.ExitCode.Should().Be(1);
        refused.Err.Should().Contain("the edit adds: ASM030").And.Contain("not written");
        refused.Err.Should().NotContain("--no-tuning", "a refusal with state machine errors only has no tuning line");
        refused.Err.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries).Should().HaveCount(2);
        File.ReadAllBytes(machineFile).Should().Equal(Bytes(machine));
        File.ReadAllBytes(tuningFile).Should().Equal(Bytes(Tuning), "the tuning names actor x: a refused rename writes neither file");

        var forced = await CliRunner.RunAsync("asm", "rename-actor", dir, "x", "y", "--force");

        forced.ExitCode.Should().Be(0);
        forced.Err.Should().Contain("warning:").And.Contain("ASM030");
        File.ReadAllBytes(machineFile).Should().NotEqual(Bytes(machine));
    }

    [Fact]
    public async Task ReplaceClip_WithClips_RefusesAClipThatIsNotFound()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, _) = Folder(scratch);
        string clips = await TestPackages.CreateAsync(scratch.PathOf("clips.package"), [new(ClipKey, [1])]);

        var refused = await CliRunner.RunAsync("asm", "replace-clip", dir, "a_wave_x", "a_typo_x", "--clips", clips);
        var same = await CliRunner.RunAsync("asm", "replace-clip", dir, "A_WAVE_X", "a_wave_x", "--clips", clips);
        var changed = await CliRunner.RunAsync("asm", "replace-clip", dir, "a_wave_x", "a_other_x");

        refused.ExitCode.Should().Be(1);
        refused.Err.Should().Contain("clip 'a_typo_x' was not found");
        same.ExitCode.Should().Be(0);
        same.Out.Should().Contain("no change");
        changed.ExitCode.Should().Be(0);
        Encoding.UTF8.GetString(File.ReadAllBytes(machineFile)).Should().Contain("@ClipController(clip=a_other_x, loop_count=#1)");
    }

    [Fact]
    public async Task ConnectAndDisconnect_OnOneFile_GiveTheSourceBytesAgain()
    {
        using var scratch = new Scratch();
        string file = scratch.PathOf("wave.jazz");
        string two = Machine.Replace("<State name=\"Wave\" type=\"public\" />", "<State name=\"Wave\" type=\"public\" />\n  <State name=\"Bow\" type=\"public\" />", StringComparison.Ordinal)
            .Replace("</ASM>", "  <State name=\"Bow\" type=\"public\">\n    <Controller target=\"x\" controller=\"@ClipController(clip=a_bow_x, loop_count=#1)\" mask=\"\" />\n  </State>\n</ASM>", StringComparison.Ordinal);
        File.WriteAllBytes(file, Bytes(two));

        var connect = await CliRunner.RunAsync("asm", "connect", file, "Wave", "Bow");
        string connected = Encoding.UTF8.GetString(File.ReadAllBytes(file));
        var disconnect = await CliRunner.RunAsync("asm", "disconnect", file, "Wave", "Bow");

        connect.ExitCode.Should().Be(0, connect.Out + connect.Err);
        connected.Should().Contain("  <Connection from=\"Wave\" to=\"exit\" />\r\n  <Connection from=\"Wave\" to=\"Bow\" />\r\n");
        disconnect.ExitCode.Should().Be(0);
        File.ReadAllBytes(file).Should().Equal(Bytes(two));
    }

    [Fact]
    public async Task Edit_WithTwoStateMachines_NeedsAsm()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, _) = Folder(scratch);
        string second = Path.Combine(Path.GetDirectoryName(machineFile)!, "02D5DF13_00000000_0000000000000002.jazz");
        File.WriteAllBytes(second, Bytes(Machine.Replace("Test_Wave", "Test_Other", StringComparison.Ordinal)));

        var ambiguous = await CliRunner.RunAsync("asm", "rename-state", dir, "Wave", "Greet");
        var byName = await CliRunner.RunAsync("asm", "rename-state", dir, "Wave", "Greet", "--asm", "test_other");
        var byInstance = await CliRunner.RunAsync("asm", "connect", dir, "entry", "exit", "--asm", "0x0123456789ABCDEF");
        var noMatch = await CliRunner.RunAsync("asm", "connect", dir, "entry", "exit", "--asm", "nothing");

        ambiguous.ExitCode.Should().Be(2);
        ambiguous.Err.Should().Contain("give --asm");
        byName.ExitCode.Should().Be(0);
        Encoding.UTF8.GetString(File.ReadAllBytes(second)).Should().Contain("<State name=\"Greet\"");
        File.ReadAllBytes(machineFile).Should().NotEqual(Bytes(Machine), "the second edit changed it");
        byInstance.ExitCode.Should().Be(0);
        noMatch.ExitCode.Should().Be(1);
    }

    [Fact]
    public async Task Edit_OfAPackage_AndBadUsage_ExitTwo()
    {
        using var scratch = new Scratch();
        string package = await PackageAsync(scratch, Machine);

        (await CliRunner.RunAsync("asm", "rename-state", package, "Wave", "Greet")).ExitCode.Should().Be(2);
        (await CliRunner.RunAsync("asm", "frobnicate", package)).ExitCode.Should().Be(2);
        (await CliRunner.RunAsync("asm", "rename-state", package, "Wave")).ExitCode.Should().Be(2);
        (await CliRunner.RunAsync("asm", "list", package, "--dry-run")).ExitCode.Should().Be(2);
        (await CliRunner.RunAsync("asm", "check")).ExitCode.Should().Be(2);
        (await CliRunner.RunAsync("asm", "check", scratch.PathOf("missing"))).ExitCode.Should().Be(1);
    }

    [Fact]
    public async Task Edit_ErrorOfTheLibrary_IsReportedWithExitOne()
    {
        using var scratch = new Scratch();
        var (dir, _, _) = Folder(scratch);

        var run = await CliRunner.RunAsync("asm", "rename-state", dir, "Nope", "Greet");

        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("state 'Nope' does not exist");
    }

    [Fact]
    public async Task CloneState_CopiesTheState_AndChangesOnlyTheCopy()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, tuningFile) = Folder(scratch);

        var run = await CliRunner.RunAsync("asm", "clone-state", dir, "Wave", "WaveFast",
            "--swap-clip", "a_wave_x=a_wave_fast_x", "--set", "type=private,skippable=true");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("cloned state 'Wave' as 'WaveFast' with 2 connection(s), 1 clip(s) swapped, 4 attribute(s) set");
        string text = Encoding.UTF8.GetString(File.ReadAllBytes(machineFile));
        text.Should().Contain("<State name=\"Wave\" type=\"public\">\r\n    <Controller target=\"x\" controller=\"@ClipController(clip=a_wave_x, loop_count=#1)\"");
        text.Should().Contain("<State name=\"WaveFast\" type=\"private\" skippable=\"true\">\r\n    <Controller target=\"x\" controller=\"@ClipController(clip=a_wave_fast_x, loop_count=#1)\"");
        text.Should().Contain("<Connection from=\"entry\" to=\"WaveFast\" />").And.Contain("<Connection from=\"WaveFast\" to=\"exit\" />");
        File.ReadAllBytes(tuningFile).Should().Equal(Bytes(Tuning), "a clone changes no tuning");
        (await CliRunner.RunAsync("asm", "check", dir)).ExitCode.Should().Be(0);
    }

    [Fact]
    public async Task CloneState_NoConnections_AndBadPairs()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, _) = Folder(scratch);

        var badPair = await CliRunner.RunAsync("asm", "clone-state", dir, "Wave", "W2", "--swap-clip", "a_wave_x");
        var notPlayed = await CliRunner.RunAsync("asm", "clone-state", dir, "Wave", "W2", "--swap-clip", "a_other_x=a_new_x");
        File.ReadAllBytes(machineFile).Should().Equal(Bytes(Machine), "a refused edit writes nothing");
        var run = await CliRunner.RunAsync("asm", "clone-state", dir, "Wave", "W2", "--no-connections");

        badPair.ExitCode.Should().Be(2);
        notPlayed.ExitCode.Should().Be(1);
        notPlayed.Err.Should().Contain("no controller of state 'W2' plays clip 'a_other_x'");
        run.ExitCode.Should().Be(0);
        run.Out.Should().Contain("with 0 connection(s)");
        (await CliRunner.RunAsync("asm", "check", dir)).Out.Should().Contain("warning ASM013: state 'W2' cannot be reached");
    }

    [Fact]
    public async Task AddState_AddsTheStateWithItsConnections_AndChecksTheClip()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, _) = Folder(scratch);
        string clips = await TestPackages.CreateAsync(scratch.PathOf("clips.package"), [new(ClipKey, [1])]);

        var noOptions = await CliRunner.RunAsync("asm", "add-state", dir, "Bow");
        var unknownClip = await CliRunner.RunAsync("asm", "add-state", dir, "Bow", "--actor", "x", "--clip", "a_typo_x", "--clips", clips);
        var run = await CliRunner.RunAsync("asm", "add-state", dir, "Bow", "--actor", "x", "--clip", "a_wave_x", "--clips", clips,
            "--from", "entry,Wave", "--to", "exit");

        noOptions.ExitCode.Should().Be(2);
        unknownClip.ExitCode.Should().Be(1);
        unknownClip.Err.Should().Contain("clip 'a_typo_x' was not found");
        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("added state 'Bow' (actor 'x', clip 'a_wave_x') with 3 connection(s)");
        string text = Encoding.UTF8.GetString(File.ReadAllBytes(machineFile));
        text.Should().Contain("  <State name=\"Bow\" type=\"public\">\r\n    <Controller target=\"x\" controller=\"@ClipController(clip=a_wave_x, loop_count=#1)\" mask=\"\" />\r\n  </State>\r\n</ASM>");
        text.Should().Contain("<Connection from=\"Wave\" to=\"Bow\" />");
        var check = await CliRunner.RunAsync("asm", "check", dir);
        check.ExitCode.Should().Be(0);
        check.Out.Should().Contain("0 error(s), 0 warning(s)");
    }

    [Fact]
    public async Task ReplaceClip_WithState_ChangesOnlyThatState()
    {
        using var scratch = new Scratch();
        var (dir, machineFile, _) = Folder(scratch);
        await CliRunner.RunAsync("asm", "clone-state", dir, "Wave", "W2");

        var run = await CliRunner.RunAsync("asm", "replace-clip", dir, "a_wave_x", "a_new_x", "--state", "W2");
        var wrongOption = await CliRunner.RunAsync("asm", "connect", dir, "Wave", "W2", "--state", "W2");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Out.Should().Contain("in 1 controller(s)");
        string text = Encoding.UTF8.GetString(File.ReadAllBytes(machineFile));
        text.Should().Contain("clip=a_wave_x,").And.Contain("clip=a_new_x,");
        wrongOption.ExitCode.Should().Be(2);
        wrongOption.Err.Should().Contain("option --state is not used by 'asm connect'");
    }

    [Fact]
    public async Task Edit_OfAFileWithANameOf255Bytes_Works()
    {
        // 0.5.0 wrote the edit under "<file>.tmp-" and 32 digits, 37 bytes longer, which failed from 219 bytes.
        using var scratch = new Scratch();
        string file = scratch.PathOf(new string('m', 250) + ".jazz");
        File.WriteAllBytes(file, Bytes(Machine));

        var run = await CliRunner.RunAsync("asm", "rename-state", file, "Wave", "Greet", "--no-tuning");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        Encoding.UTF8.GetString(File.ReadAllBytes(file)).Should().Contain("<State name=\"Greet\"");
        Directory.GetFiles(scratch.Root, TemporaryFile.SearchPattern).Should().BeEmpty();
    }
}
