// No legacy equivalent: s4pe has no CLI and never reads a folder of resource files (GitHub issue 320). These test the
// rule that 'asm' and 'simdata check' share for a folder that is given as a path (UnpackFolder).

using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Cli.Tests;

public class UnpackFolderCliTests
{
    private const string NoUnpackFolder = "the folder is no unpack folder: no file name in it holds a resource key. ";

    /// <summary>A folder that holds one empty package and one more in a subfolder, as a Mods folder does.</summary>
    private static async Task<string> ModsAsync(Scratch scratch)
    {
        string mods = scratch.PathOf("mods");
        Directory.CreateDirectory(Path.Combine(mods, "sub"));
        await TestPackages.CreateAsync(Path.Combine(mods, "a.package"), []);
        File.Copy(Path.Combine(mods, "a.package"), Path.Combine(mods, "sub", "b.package"));
        return mods;
    }

    [Theory]
    [InlineData("list")]
    [InlineData("check")]
    [InlineData("graph")]
    [InlineData("selectors")]
    public async Task AsmRead_OnAFolderOfPackages_IsAnError_AndSaysWhatToGive(string action)
    {
        // Issue 320: "Checked 0 state machine(s)" and exit code 0 read as a check that found nothing.
        using var scratch = new Scratch();
        string mods = await ModsAsync(scratch);

        var run = await CliRunner.RunAsync("asm", action, mods);

        run.ExitCode.Should().Be(1);
        run.Out.Should().BeEmpty();
        run.Err.Should().Contain($"error: {mods}: {NoUnpackFolder}It holds 2 package file(s), its subfolders included: give each package as a path");
    }

    [Fact]
    public async Task AsmListJson_OnAFolderOfPackages_WritesNothingOnStandardOutput()
    {
        using var scratch = new Scratch();
        string mods = await ModsAsync(scratch);

        var run = await CliRunner.RunAsync("asm", "list", "--json", mods);

        run.ExitCode.Should().Be(1);
        run.Out.Should().BeEmpty("a path that cannot be read gives no JSON, as a path that does not exist gives none");
        run.Err.Should().Contain(NoUnpackFolder);
    }

    [Fact]
    public async Task AsmEdit_OnAFolderOfPackages_IsAnError_AndWritesNothing()
    {
        using var scratch = new Scratch();
        string mods = await ModsAsync(scratch);
        var before = Directory.GetFiles(mods, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();

        var run = await CliRunner.RunAsync("asm", "rename-state", mods, "a", "b");

        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain($"error: {mods}: {NoUnpackFolder}It holds 2 package file(s)");
        Directory.GetFiles(mods, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Should().Equal(before);
    }

    [Fact]
    public async Task AsmCheck_OnAnEmptyFolder_IsAnError()
    {
        using var scratch = new Scratch();
        string empty = scratch.PathOf("empty");
        Directory.CreateDirectory(empty);

        var run = await CliRunner.RunAsync("asm", "check", empty);

        run.ExitCode.Should().Be(1);
        run.Err.ReplaceLineEndings("\n").Should()
            .Contain($"error: {empty}: {NoUnpackFolder}Give a package, an unpack folder, or a file whose name is a key\n");
    }

    [Fact]
    public async Task AsmCheck_OnAnUnpackFolderWithNoFile_IsFine()
    {
        // unpack --type with no match writes a resources folder with no file: an input with nothing to check.
        using var scratch = new Scratch();
        string work = scratch.PathOf("work");
        Directory.CreateDirectory(Path.Combine(work, "resources"));
        await TestPackages.CreateAsync(Path.Combine(work, "out.package"), []);

        var check = await CliRunner.RunAsync("asm", "check", work);
        var list = await CliRunner.RunAsync("asm", "list", work);

        check.ExitCode.Should().Be(0);
        check.Out.Should().Contain("Checked 0 state machine(s)");
        check.Err.Should().NotContain("warning:", "a package beside the resources folder is the output of pack and no mistake");
        list.ExitCode.Should().Be(0);
        list.Err.Should().BeEmpty();
    }

    [Fact]
    public async Task AsmCheck_OnAFolderOfStateMachineFilesWithNoKeyNames_StillReadsThem()
    {
        // The content decides for a file without a key name: such a folder was read before the rule and still is.
        using var scratch = new Scratch();
        string folder = scratch.PathOf("loose");
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, "wave.xml"), AsmCommandTests.Bytes(AsmCommandTests.Machine),
            TestContext.Current.CancellationToken);

        var run = await CliRunner.RunAsync("asm", "list", folder);

        run.ExitCode.Should().Be(0);
        run.Out.Should().Contain("Test_Wave");
        run.Err.Should().BeEmpty();
    }

    [Fact]
    public async Task AsmCheck_OnAFolderWithAKeyNameAndPackages_WarnsAboutThePackages()
    {
        // Issue 320, comment: a Mods folder with one stray file with a key name was checked for that file only.
        using var scratch = new Scratch();
        string mods = await ModsAsync(scratch);
        await File.WriteAllBytesAsync(Path.Combine(mods, KeyFormat.FileName(AsmCommandTests.AsmKey, 0)),
            AsmCommandTests.Bytes(AsmCommandTests.Machine), TestContext.Current.CancellationToken);

        var run = await CliRunner.RunAsync("asm", "check", mods);

        run.ExitCode.Should().Be(0);
        run.Err.Should().Contain($"warning: {mods}: the folder is read as an unpack folder, and its 2 package file(s), its subfolders included, are not read: give each package as a path");
        run.Out.Should().Contain("Checked 1 state machine(s)");
    }

    [Fact]
    public async Task SimDataCheck_OnAFolderWithAKeyNameAndPackages_WarnsAndCountsTheWarning()
    {
        using var scratch = new Scratch();
        string mods = await ModsAsync(scratch);
        await File.WriteAllTextAsync(Path.Combine(mods, "6017E896_00000000_0000000000000001.xml"), "<I/>",
            TestContext.Current.CancellationToken);

        var run = await CliRunner.RunAsync("simdata", "check", mods);
        var json = await CliRunner.RunAsync("simdata", "check", "--json", mods);

        run.ExitCode.Should().Be(0);
        run.Err.Should().Contain($"warning: simdata: {Commands.SimDataCommand.Quote(mods)}: the folder is read as an unpack folder, and its 2 package file(s), its subfolders included, are not read: give each package as a path")
            .And.Contain("errors: 0, warnings: 1");
        json.ExitCode.Should().Be(0);
        using var doc = JsonDocument.Parse(json.Out);
        doc.RootElement.GetProperty("summary").GetProperty("warnings").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task ARootOfASims4StudioExport_GetsAHintToGiveASubfolder()
    {
        // The root folder of a Sims 4 Studio export holds one subfolder for each type and no file.
        using var scratch = new Scratch();
        string export = scratch.PathOf("export");
        Directory.CreateDirectory(Path.Combine(export, "Buff"));
        Directory.CreateDirectory(Path.Combine(export, "Empty"));
        await File.WriteAllTextAsync(Path.Combine(export, "Buff", "6017E896!00000000!0000000000000001.buff_a.BuffTuning.xml"), "<I/>",
            TestContext.Current.CancellationToken);
        const string hint = ". 1 subfolder(s) hold files whose names are keys, as the folders of a Sims 4 Studio export do (for example 'Buff'): give each such subfolder as a path";

        var simdata = await CliRunner.RunAsync("simdata", "check", export);
        var asm = await CliRunner.RunAsync("asm", "check", export);

        simdata.ExitCode.Should().Be(1);
        simdata.Err.Should().Contain(NoUnpackFolder + "Give a package, an unpack folder, or a file whose name is a key" + hint);
        asm.ExitCode.Should().Be(1);
        asm.Err.Should().Contain(NoUnpackFolder + "Give a package, an unpack folder, or a file whose name is a key" + hint);
    }

    [Fact]
    public void CountKeySubfolders_IsBounded_AndStopsAtACancel()
    {
        using var scratch = new Scratch();
        string root = scratch.PathOf("root");
        foreach (var name in new[] { "a", "b", "c" })
        {
            Directory.CreateDirectory(Path.Combine(root, name));
            File.WriteAllText(Path.Combine(root, name, "readme.txt"), "x");
            File.WriteAllText(Path.Combine(root, name, "03B33DDF_00000000_0000000000000001.xml"), "x");
        }
        Directory.CreateDirectory(Path.Combine(root, "none"));
        var none = TestContext.Current.CancellationToken;

        UnpackFolder.CountKeySubfolders(root, none).Should().Be((3, "a", true));
        UnpackFolder.CountKeySubfolders(root, none, maxSubfolders: 2).All.Should().BeFalse();
        UnpackFolder.CountKeySubfolders(root, none, maxEntries: 3).All.Should().BeFalse();
        UnpackFolder.CountKeySubfolders(scratch.PathOf("missing"), none).Should().Be((0, null, false),
            "a folder that cannot be read gives no hint and does not stop the command");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var look = () => UnpackFolder.CountKeySubfolders(root, cancelled.Token);
        look.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public async Task AsmClips_AFolderWithNoClipAndNoPackage_GivesAWarning()
    {
        using var scratch = new Scratch();
        string work = scratch.PathOf("work");
        string empty = scratch.PathOf("empty");
        Directory.CreateDirectory(Path.Combine(work, "resources"));
        Directory.CreateDirectory(empty);

        var run = await CliRunner.RunAsync("asm", "check", work, "--clips", empty);

        run.ExitCode.Should().Be(0);
        run.Err.Should().Contain($"warning: --clips folder {empty} holds no package file and no clip file");
    }

    [Theory]
    [InlineData("list", 0)]
    [InlineData("check", 0)]
    [InlineData("graph", 1)] // it has its own error for a path with no state machine
    [InlineData("selectors", 0)]
    public async Task AsmRead_OnAFolderOfTuningFilesWithNoKeyNames_IsNoFolderErrorForAnyAction(string action, int exitCode)
    {
        // The rule is one rule: a folder that check reads by the content of its tuning is no error for an action
        // that reads no tuning.
        using var scratch = new Scratch();
        string folder = scratch.PathOf("tuning");
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, "my_wave.xml"), AsmCommandTests.Bytes(AsmCommandTests.Tuning),
            TestContext.Current.CancellationToken);

        var run = await CliRunner.RunAsync("asm", action, folder);

        run.ExitCode.Should().Be(exitCode);
        run.Err.Should().NotContain("is no unpack folder");
    }

    [Fact]
    public async Task TheHintForSubfolders_ShowsASubfolderNameWithALineEndOnOneLine()
    {
        if (OperatingSystem.IsWindows())
            Assert.Skip("a folder name of Windows cannot hold a line end");
        using var scratch = new Scratch();
        string export = scratch.PathOf("export");
        string subfolder = Path.Combine(export, "sub\nFAKE error: x");
        Directory.CreateDirectory(subfolder);
        await File.WriteAllTextAsync(Path.Combine(subfolder, "6017E896!00000000!0000000000000001.buff_a.BuffTuning.xml"), "<I/>",
            TestContext.Current.CancellationToken);

        var asm = await CliRunner.RunAsync("asm", "check", export);
        var simdata = await CliRunner.RunAsync("simdata", "check", export);

        asm.ExitCode.Should().Be(1);
        asm.Err.Should().Contain("(for example 'sub\\nFAKE error: x')").And.NotContain("\nFAKE");
        // One escape, not two: the shared text holds the name as it is, and each command escapes its message once.
        simdata.ExitCode.Should().Be(1);
        simdata.Err.Should().Contain("(for example 'sub\\nFAKE error: x')").And.NotContain("\nFAKE");

        // The JSON text holds the name as it is on the disk: JSON has its own escape.
        var json = await CliRunner.RunAsync("simdata", "check", export, "--json");
        using var document = System.Text.Json.JsonDocument.Parse(json.Out);
        document.RootElement.GetProperty("findings")[0].GetProperty("text").GetString()
            .Should().Contain("(for example 'sub\nFAKE error: x')");
    }

    [Fact]
    public async Task AsmCheck_OnASubfolderOfASims4StudioExport_ReadsABinaryStateMachineByItsName()
    {
        // The hint for an export root says to give a subfolder. A file of such a folder has a name in the Sims 4
        // Studio form, and a binary state machine has no content that says what it is: only the name does. With
        // the key read from the _ form alone, the run ended with "Checked 0" and exit code 0.
        using var scratch = new Scratch();
        string subfolder = scratch.PathOf("AnimationStateMachine");
        Directory.CreateDirectory(subfolder);
        await File.WriteAllBytesAsync(Path.Combine(subfolder, "02D5DF13!00000000!0000000000000003.my_asm.bnry"), [1, 2, 3, 4],
            TestContext.Current.CancellationToken);

        var run = await CliRunner.RunAsync("asm", "check", subfolder);

        run.ExitCode.Should().Be(1);
        run.Out.Should().Contain("02D5DF13!00000000!0000000000000003.my_asm.bnry: error ASM001: not XML and not the binary DATA form");
        run.Out.Should().Contain("1 error(s)");
    }

    [Fact]
    public async Task AsmClips_AFolderWithAClipInTheSims4StudioNameForm_GivesNoWarning()
    {
        using var scratch = new Scratch();
        string unpack = scratch.PathOf("new");
        Directory.CreateDirectory(Path.Combine(unpack, "resources"));
        string clips = scratch.PathOf("clips");
        Directory.CreateDirectory(clips);
        await File.WriteAllBytesAsync(Path.Combine(clips, "6B20C4F3!00000000!0000000000000001.a_wave.clip"), [1],
            TestContext.Current.CancellationToken);

        var run = await CliRunner.RunAsync("asm", "check", unpack, "--clips", clips);

        run.ExitCode.Should().Be(0);
        run.Err.Should().NotContain("--clips folder");
    }

    private const string S4sMachineName = "02D5DF13!00000000!0123456789ABCDEF.Test_Wave.xml";
    private const string S4sTuningName = "EE17C6AD!00000000!0000000000000011.Test_Wave.AnimationElement.xml";

    /// <summary>A folder with the state machine and its tuning as XML files in the Sims 4 Studio name form.</summary>
    private static async Task<string> S4sFolderAsync(Scratch scratch, string tuning)
    {
        string folder = scratch.PathOf("AnimationStateMachine");
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, S4sMachineName), AsmCommandTests.Bytes(AsmCommandTests.Machine),
            TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(folder, S4sTuningName), AsmCommandTests.Bytes(tuning),
            TestContext.Current.CancellationToken);
        return folder;
    }

    [Fact]
    public async Task AsmCheck_OnXmlFilesInTheSims4StudioNameForm_ChecksTheTuningAgainstTheStateMachine()
    {
        // The key of the name pairs the tuning with the state machine. With no key (the _ form alone), the tuning
        // counted as one that names a state machine outside the checked paths, and the wrong state gave no error.
        using var scratch = new Scratch();
        string folder = await S4sFolderAsync(scratch, AsmCommandTests.Tuning.Replace("<T>Wave<", "<T>NoSuchState<", StringComparison.Ordinal));

        var run = await CliRunner.RunAsync("asm", "check", folder);

        run.ExitCode.Should().Be(1);
        run.Out.Should().Contain("error ASM071").And.Contain("NoSuchState");
    }

    [Fact]
    public async Task AsmRenameState_OnXmlFilesInTheSims4StudioNameForm_ChangesTheTuningFileToo()
    {
        using var scratch = new Scratch();
        string folder = await S4sFolderAsync(scratch, AsmCommandTests.Tuning);

        var run = await CliRunner.RunAsync("asm", "rename-state", folder, "Wave", "Hello");

        run.ExitCode.Should().Be(0);
        string tuning = await File.ReadAllTextAsync(Path.Combine(folder, S4sTuningName), TestContext.Current.CancellationToken);
        tuning.Should().Contain("<T>Hello<").And.NotContain("<T>Wave<");
        string machine = await File.ReadAllTextAsync(Path.Combine(folder, S4sMachineName), TestContext.Current.CancellationToken);
        machine.Should().Contain("<State name=\"Hello\"").And.NotContain("<State name=\"Wave\"");
    }

    [Theory]
    [InlineData("02D5DF13!00000000!0123456789ABCDEF.Test_Wave.xml", "02D5DF13!00000000!0123456789ABCDEF.1.Test_Wave.xml")]
    [InlineData("02D5DF13_00000000_0123456789ABCDEF.jazz", "02D5DF13_00000000_0123456789ABCDEF.1.jazz")]
    public async Task AsmToXmlAndGraph_OnTwoFilesOfOneKey_WriteBoth(string first, string second)
    {
        // The name of the output file keeps the number of the second file. Without it, both files got one name, and
        // the second one was skipped with a warning and exit code 0.
        using var scratch = new Scratch();
        string folder = scratch.PathOf("two");
        Directory.CreateDirectory(folder);
        foreach (string name in new[] { first, second })
        {
            await File.WriteAllBytesAsync(Path.Combine(folder, name), AsmCommandTests.Bytes(AsmCommandTests.Machine),
                TestContext.Current.CancellationToken);
        }
        string xml = scratch.PathOf("xml");
        string diagrams = scratch.PathOf("diagrams");

        var toXml = await CliRunner.RunAsync("asm", "to-xml", folder, "--output", xml);
        var graph = await CliRunner.RunAsync("asm", "graph", folder, "--output", diagrams);

        toXml.ExitCode.Should().Be(0);
        toXml.Err.Should().NotContain("skipped");
        Directory.GetFiles(xml).Select(Path.GetFileName).Should().BeEquivalentTo(
            "02D5DF13_00000000_0123456789ABCDEF.jazz", "02D5DF13_00000000_0123456789ABCDEF.1.jazz");
        graph.ExitCode.Should().Be(0);
        graph.Err.Should().NotContain("skipped");
        Directory.GetFiles(diagrams).Select(Path.GetFileName).Should().BeEquivalentTo(
            "02D5DF13_00000000_0123456789ABCDEF.mmd", "02D5DF13_00000000_0123456789ABCDEF.1.mmd");
    }

    [Fact]
    public async Task AsmToXmlAndGraph_OnTwoFilesOfOneKeyWithNoNumber_WriteBoth()
    {
        // A file and a copy of it with another name in the Sims 4 Studio form: one key, and no number in a name.
        // The second one keeps the name of its file. With the name of the key alone, it was skipped with a warning
        // and exit code 0.
        using var scratch = new Scratch();
        string folder = scratch.PathOf("copies");
        Directory.CreateDirectory(folder);
        foreach (string name in new[] { "02D5DF13!00000000!0123456789ABCDEF.Test_Wave.xml", "02D5DF13!00000000!0123456789ABCDEF.Test_Wave2.xml" })
        {
            await File.WriteAllBytesAsync(Path.Combine(folder, name), AsmCommandTests.Bytes(AsmCommandTests.Machine),
                TestContext.Current.CancellationToken);
        }
        string xml = scratch.PathOf("xml");
        string diagrams = scratch.PathOf("diagrams");

        var toXml = await CliRunner.RunAsync("asm", "to-xml", folder, "--output", xml);
        var graph = await CliRunner.RunAsync("asm", "graph", folder, "--output", diagrams);

        toXml.ExitCode.Should().Be(0);
        toXml.Err.Should().NotContain("skipped");
        Directory.GetFiles(xml).Select(Path.GetFileName).Should().BeEquivalentTo(
            "02D5DF13_00000000_0123456789ABCDEF.jazz", "02D5DF13!00000000!0123456789ABCDEF.Test_Wave2.xml");
        graph.ExitCode.Should().Be(0);
        graph.Err.Should().NotContain("skipped");
        Directory.GetFiles(diagrams).Select(Path.GetFileName).Should().BeEquivalentTo(
            "02D5DF13_00000000_0123456789ABCDEF.mmd", "02D5DF13!00000000!0123456789ABCDEF.Test_Wave2.mmd");
    }
}
