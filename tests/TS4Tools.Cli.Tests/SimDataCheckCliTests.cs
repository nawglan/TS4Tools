// No legacy equivalent: s4pe has no CLI and does not compare a tuning with its SimData (GitHub issue 295). The rule
// has its own tests in TS4Tools.Wrappers.Tests (SimDataTuningCheckTests); these test the command around it.

using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Cli.Tests;

public class SimDataCheckCliTests
{
    private const uint TuningType = 0x6017E896; // buff tuning

    /// <summary>A path or value as the command writes it (backslashes doubled, quoted when it holds a space).</summary>
    private static string Q(string text) => Commands.SimDataCommand.Quote(text);

    private static string P(string text) => Commands.SimDataCommand.Printable(text);
    private const uint BuffGroup = 0x0017E8F6;  // FNV-24 of "buff"

    private static byte[] Tuning(string name, ulong instance, string members) =>
        Encoding.UTF8.GetBytes($"""<?xml version="1.0" encoding="utf-8"?><I c="Buff" i="buff" m="buffs.buff" n="{name}" s="{instance}">{members}</I>""");

    private static byte[] SimData(string name, int moodWeight, string icon = "00B2D882-00000000-0000000000000ABC") =>
        SimDataXml.FromXml(Encoding.UTF8.GetBytes($"""
            <SimData version="0x00000101" u="0x00000000">
              <Instances>
                <I name="{name}" schema="Buff" type="Object">
                  <T name="icon">{icon}</T>
                  <T name="mood_weight">{moodWeight}</T>
                  <L name="tags">
                    <T type="Int64">5</T>
                    <T type="Int64">6</T>
                  </L>
                </I>
              </Instances>
              <Schemas>
                <Schema name="Buff" schema_hash="0xDCE584D3">
                  <Columns>
                    <Column name="icon" type="ResourceKey" flags="0x00000000"/>
                    <Column name="mood_weight" type="Int32" flags="0x00000000"/>
                    <Column name="tags" type="Vector" flags="0x00000000"/>
                  </Columns>
                </Schema>
              </Schemas>
            </SimData>
            """));

    private const string Members =
        "<T n=\"icon\">2f7d0004:00000000:0000000000000abc</T><T n=\"mood_weight\">3</T><L n=\"tags\"><E>A</E><E>B</E></L>";

    /// <summary>A package with two buffs: one whose SimData agrees, one with a SimData that holds an old mood weight.</summary>
    private static Task<string> PackageAsync(Scratch scratch, bool planted = true) =>
        TestPackages.CreateAsync(scratch.PathOf("mod.package"),
        [
            new(new ResourceKey(TuningType, 0, 1), Tuning("buff_a", 1, Members)),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 1), SimData("buff_a", 3)),
            new(new ResourceKey(TuningType, 0, 2), Tuning("buff_b", 2, Members)),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 2), SimData("buff_b", planted ? 20 : 3)),
        ]);

    [Fact]
    public async Task Package_WithAPlantedDifference_ListsItAndExits1()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);

        var run = await CliRunner.RunAsync("simdata", "check", package);

        run.ExitCode.Should().Be(1);
        run.Out.Should().Be($"differ {Q(package + ":545AC67A:0017E8F6:0000000000000002")} buff_b mood_weight tuning=3 simdata=20{Environment.NewLine}");
        run.Err.Should().Contain("Checked 2 SimData resource(s) against their tuning in 1 input(s): 8 cell(s) compared, 1 differ, 0 list(s) in another order only, 4 cell(s) not judged");
        run.Err.Should().Contain("Not judged: enum 4");
        run.Err.Should().Contain("SimData without tuning in the input: 0, empty SimData skipped: 0, errors: 0, warnings: 0");
    }

    [Fact]
    public async Task Package_ThatAgrees_Exits0()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch, planted: false);

        var run = await CliRunner.RunAsync("simdata", "check", package);

        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().BeEmpty();
        run.Err.Should().Contain("0 differ");
    }

    [Fact]
    public async Task All_ListsTheCellsThatWereNotJudged()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch, planted: false);

        var run = await CliRunner.RunAsync("simdata", "check", package, "--all");

        run.ExitCode.Should().Be(0);
        run.Err.Should().Contain($"note: {Q(package + ":545AC67A:0017E8F6:0000000000000001")} buff_a tags[0]: not judged (enum) [Int64] tuning=A simdata=5");
    }

    [Fact]
    public async Task Json_HasFindingsAndASummary()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);

        var run = await CliRunner.RunAsync("simdata", "check", package, "--json");

        run.ExitCode.Should().Be(1);
        run.Err.Should().BeEmpty();
        using var doc = JsonDocument.Parse(run.Out);
        var finding = doc.RootElement.GetProperty("findings").EnumerateArray().Single();
        finding.GetProperty("status").GetString().Should().Be("differ");
        // The JSON has the path that a script opens and the key in two fields. The text line has them in one part.
        finding.GetProperty("source").GetString().Should().Be(package);
        finding.GetProperty("key").GetString().Should().Be("545AC67A:0017E8F6:0000000000000002");
        finding.GetProperty("tuningSource").GetString().Should().Be(package);
        finding.GetProperty("tuningKey").GetString().Should().Be("6017E896:00000000:0000000000000002");
        finding.GetProperty("instance").GetString().Should().Be("buff_b");
        finding.GetProperty("tuning").GetString().Should().Be("buff_b");
        finding.GetProperty("path").GetString().Should().Be("mood_weight");
        finding.GetProperty("type").GetString().Should().Be("Int32");
        finding.GetProperty("tuningValue").GetString().Should().Be("3");
        finding.GetProperty("simDataValue").GetString().Should().Be("20");
        var summary = doc.RootElement.GetProperty("summary");
        summary.GetProperty("inputs").GetInt32().Should().Be(1);
        summary.GetProperty("simData").GetInt32().Should().Be(2);
        summary.GetProperty("pairs").GetInt32().Should().Be(2);
        summary.GetProperty("compared").GetInt32().Should().Be(8);
        summary.GetProperty("agree").GetInt32().Should().Be(7);
        summary.GetProperty("differ").GetInt32().Should().Be(1);
        summary.GetProperty("orderOnly").GetInt32().Should().Be(0);
        summary.GetProperty("notJudged").GetInt32().Should().Be(4);
        summary.GetProperty("notJudgedByReason").GetProperty("enum").GetInt32().Should().Be(4);
        summary.GetProperty("notJudgedByReason").GetProperty("default").GetInt32().Should().Be(0);
        summary.GetProperty("errors").GetInt32().Should().Be(0);
        summary.GetProperty("all").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task UnpackFolder_InTheS4sForm_PairsTheXmlFiles()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string folder = scratch.PathOf("work");
        (await CliRunner.RunAsync("unpack", package, folder, "--use-s4s-filenames")).ExitCode.Should().Be(0);
        Directory.EnumerateFiles(Path.Combine(folder, "resources"), "*.SimData.xml").Should().HaveCount(2);

        var run = await CliRunner.RunAsync("simdata", "check", folder);

        run.ExitCode.Should().Be(1);
        run.Out.Should().Contain("buff_b mood_weight tuning=3 simdata=20");
        run.Err.Should().Contain("Checked 2 SimData resource(s)");
    }

    [Fact]
    public async Task UnpackFolder_InTheUnderscoreForm_PairsTheBinaryFiles()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string folder = scratch.PathOf("work");
        (await CliRunner.RunAsync("unpack", package, folder)).ExitCode.Should().Be(0);

        var run = await CliRunner.RunAsync("simdata", "check", folder);

        run.ExitCode.Should().Be(1);
        run.Out.Should().Contain("buff_b mood_weight tuning=3 simdata=20");
    }

    [Fact]
    public async Task LooseFiles_FormOneInput()
    {
        using var scratch = new Scratch();
        string tuning = scratch.PathOf("6017E896_00000000_0000000000000002.xml");
        string simData = scratch.PathOf("545AC67A_0017E8F6_0000000000000002.SimData.data");
        await File.WriteAllBytesAsync(tuning, Tuning("buff_b", 2, Members), TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(simData, SimData("buff_b", 20), TestContext.Current.CancellationToken);

        var run = await CliRunner.RunAsync("simdata", "check", tuning, simData);

        run.ExitCode.Should().Be(1);
        run.Out.Should().Be($"differ {Q(simData)} buff_b mood_weight tuning=3 simdata=20{Environment.NewLine}");
        run.Err.Should().Contain("in 1 input(s)");
    }

    /// <summary>The tuning of buff_b in another form: an encoding with its byte order mark, or a long comment first.</summary>
    private static byte[] TuningInForm(string form)
    {
        string text = $"""<I c="Buff" i="buff" m="buffs.buff" n="buff_b" s="2">{Members}</I>""";
        Encoding? encoding = form switch
        {
            "utf-16le" => new UnicodeEncoding(bigEndian: false, byteOrderMark: true),
            "utf-16be" => new UnicodeEncoding(bigEndian: true, byteOrderMark: true),
            "utf-32" => new UTF32Encoding(bigEndian: false, byteOrderMark: true),
            _ => null,
        };
        if (encoding is null)
            return Encoding.UTF8.GetBytes($"<!-- {new string('c', 5000)} -->{text}");
        string name = form == "utf-32" ? "utf-32" : "utf-16";
        return [.. encoding.GetPreamble(), .. encoding.GetBytes($"""<?xml version="1.0" encoding="{name}"?>{text}""")];
    }

    [Theory]
    [InlineData("utf-16le")]
    [InlineData("utf-16be")]
    [InlineData("long comment")]
    public async Task TuningInUtf16OrWithALongComment_IsCompared(string form)
    {
        // Up to 0.7.0 such a tuning was left out with no message, and the run gave exit code 0 (GitHub issue 372).
        using var scratch = new Scratch();
        var package = await TestPackages.CreateAsync(scratch.PathOf("mod.package"),
        [
            new(new ResourceKey(TuningType, 0, 2), TuningInForm(form)),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 2), SimData("buff_b", 20)),
        ]);

        var run = await CliRunner.RunAsync("simdata", "check", package);

        run.ExitCode.Should().Be(1);
        run.Out.Should().Be($"differ {Q(package + ":545AC67A:0017E8F6:0000000000000002")} buff_b mood_weight tuning=3 simdata=20{Environment.NewLine}");
        run.Err.Should().Contain("SimData without tuning in the input: 0, empty SimData skipped: 0, errors: 0, warnings: 0");
    }

    [Theory]
    [InlineData("check")]
    [InlineData("update")]
    public async Task TuningInUtf16_WithTheDeclarationOfAUtf8File_IsAnErrorThatNamesTheCause(string command)
    {
        // An editor that saves a tuning as UTF-16 keeps encoding="utf-8". The game does not read such a file.
        using var scratch = new Scratch();
        var unicode = new UnicodeEncoding(bigEndian: false, byteOrderMark: true);
        var package = await TestPackages.CreateAsync(scratch.PathOf("mod.package"),
        [
            new(new ResourceKey(TuningType, 0, 2), [.. unicode.GetPreamble(), .. unicode.GetBytes(Encoding.UTF8.GetString(Tuning("buff_b", 2, Members)))]),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 2), SimData("buff_b", 20)),
        ]);
        string[] args = command == "check" ? ["simdata", "check", package] : ["simdata", "update", package, "--output", scratch.PathOf("out.package")];

        var run = await CliRunner.RunAsync(args);

        run.ExitCode.Should().Be(1);
        run.Out.Should().BeEmpty();
        run.Err.Should().Contain($"error: {Q(package + ":545AC67A:0017E8F6:0000000000000002")}: the tuning {Q(package + ":6017E896:00000000:0000000000000002")} cannot be read: "
            + "The tuning is in UTF-16, and its XML declaration names the encoding utf-8. The game does not read such a file. Change the declaration to encoding=\"utf-16\", or save the file as UTF-8.");
        File.Exists(scratch.PathOf("out.package")).Should().BeFalse("an error writes nothing");
    }

    [Fact]
    public async Task TuningInUtf32_IsLeftOut_AndTheSimDataHasNoTuning()
    {
        // The parser of the game does not read UTF-32, so the check does not take such data as tuning.
        using var scratch = new Scratch();
        var package = await TestPackages.CreateAsync(scratch.PathOf("mod.package"),
        [
            new(new ResourceKey(TuningType, 0, 2), TuningInForm("utf-32")),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 2), SimData("buff_b", 20)),
        ]);

        var run = await CliRunner.RunAsync("simdata", "check", package, "--all");

        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().BeEmpty();
        run.Err.Should().Contain($"note: {Q(package + ":545AC67A:0017E8F6:0000000000000002")}: no tuning in the input");
        run.Err.Should().Contain("SimData without tuning in the input: 1");
    }

    [Fact]
    public async Task SimDataWithoutTuning_IsANoteAndNoFailure()
    {
        using var scratch = new Scratch();
        var package = await TestPackages.CreateAsync(scratch.PathOf("p.package"),
            [new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 9), SimData("buff_x", 1))]);

        var run = await CliRunner.RunAsync("simdata", "check", package, "--all");

        run.ExitCode.Should().Be(0);
        run.Err.Should().Contain($"note: {Q(package + ":545AC67A:0017E8F6:0000000000000009")}: no tuning in the input");
        run.Err.Should().Contain("SimData without tuning in the input: 1");
    }

    [Fact]
    public async Task MalformedTuningAndDamagedSimData_GiveAnErrorLineEachAndTheCheckGoesOn()
    {
        using var scratch = new Scratch();
        var package = await TestPackages.CreateAsync(scratch.PathOf("p.package"),
        [
            new(new ResourceKey(TuningType, 0, 1), "<I c=\"Buff\" i=\"buff\" n=\"buff_a\" s=\"1\"><T n=\"x\">1</I>"u8.ToArray()),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 1), SimData("buff_a", 3)),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 3), "DATA\x01\x01"u8.ToArray()),
            new(new ResourceKey(TuningType, 0, 2), Tuning("buff_b", 2, Members)),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 2), SimData("buff_b", 20)),
        ]);

        var run = await CliRunner.RunAsync("simdata", "check", package);

        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain($"error: {Q(package + ":545AC67A:0017E8F6:0000000000000001")}: {P($"the tuning {package}:6017E896:00000000:0000000000000001 cannot be read")}");
        run.Err.Should().Contain($"error: {Q(package + ":545AC67A:0017E8F6:0000000000000003")}: the SimData cannot be read");
        run.Out.Should().Contain("buff_b mood_weight tuning=3 simdata=20");
        run.Err.Should().Contain("errors: 2");
    }

    private const string BrokenModule = "<M n=\"ui.ui_tuning\" s=\"1\"><C n=\"UiTuning\"><T n=\"c\">4</T></C>";

    /// <summary>
    /// An unpack folder with one module tuning file that cannot be read (the root is not closed), <paramref name="count"/>
    /// module SimData whose class can be in it, and one SimData that cannot be read.
    /// </summary>
    private static string BrokenModuleFolder(Scratch scratch, int count, out string moduleFile, string? below = null)
    {
        string folder = below is null ? scratch.PathOf("work") : Path.Combine(below, "work");
        string resources = Path.Combine(folder, "resources");
        Directory.CreateDirectory(resources);
        moduleFile = Path.Combine(resources, "03B33DDF_00000000_0000000000000001.xml");
        File.WriteAllText(moduleFile, BrokenModule);
        for (int i = 0; i < count; i++)
            File.WriteAllBytes(ModuleSimDataFile(folder, i), SimData($"ui.ui_tuning.Class{i}", 3));
        File.WriteAllBytes(Path.Combine(resources, "545AC67A_0017E8F6_0000000000000003.data"), "DATA\x01\x01"u8.ToArray());
        return folder;
    }

    private static string ModuleSimDataFile(string folder, int i) =>
        Path.Combine(folder, "resources", string.Create(CultureInfo.InvariantCulture, $"545AC67A_{SimDataTuningCheck.ModuleGroup:X8}_{0x100 + i:X16}.data"));

    private static int CountOf(string text, string part) => text.Split(part).Length - 1;

    [Fact]
    public async Task ModuleTuningThatCannotBeRead_GivesItsReasonOneTime_AndAShortLineForEachSimData()
    {
        // GitHub issue 365: one broken module tuning file gave the same long error line to each module SimData.
        using var scratch = new Scratch();
        const int count = 12;
        string folder = BrokenModuleFolder(scratch, count, out string moduleFile);

        var run = await CliRunner.RunAsync("simdata", "check", folder);

        run.ExitCode.Should().Be(1);
        var lines = run.Err.Split(Environment.NewLine);
        string fileLine = $"error: {Q(moduleFile)}: the module tuning cannot be read, so its classes are not known: The tuning is not valid XML. ";
        lines.Should().ContainSingle(l => l.StartsWith(fileLine, StringComparison.Ordinal));
        CountOf(run.Err, "The tuning is not valid XML.").Should().Be(1, "the reason is written one time");
        for (int i = 0; i < count; i++)
            lines.Should().Contain($"error: {Q(ModuleSimDataFile(folder, i))}: {P($"the module tuning {moduleFile} cannot be read")}");
        Array.FindIndex(lines, l => l.StartsWith(fileLine, StringComparison.Ordinal)).Should()
            .BeLessThan(Array.IndexOf(lines, $"error: {Q(ModuleSimDataFile(folder, 0))}: {P($"the module tuning {moduleFile} cannot be read")}"),
                "the line of the file comes before the first SimData that has its error");
        run.Err.Should().Contain($"error: {Q(Path.Combine(folder, "resources", "545AC67A_0017E8F6_0000000000000003.data"))}: the SimData cannot be read",
            "another error keeps its own line");
        run.Err.Should().Contain($"errors: {count + 1}, warnings: 0", "the summary counts the SimData, not the line of the file");
    }

    [Fact]
    public async Task ModuleTuningThatCannotBeRead_InTwoInputs_GivesTheReasonOfEachFile()
    {
        using var scratch = new Scratch();
        var packages = new List<string>();
        foreach (string name in new[] { "a.package", "b.package" })
        {
            packages.Add(await TestPackages.CreateAsync(scratch.PathOf(name),
            [
                new(new ResourceKey(SimDataCheckInput.ModuleTuningTypeId, 0, 1), Encoding.UTF8.GetBytes(BrokenModule)),
                new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, SimDataTuningCheck.ModuleGroup, 5), SimData("ui.ui_tuning.A", 3)),
                new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, SimDataTuningCheck.ModuleGroup, 6), SimData("ui.ui_tuning.B", 3)),
            ]));
        }

        var run = await CliRunner.RunAsync("simdata", "check", packages[0], packages[1]);

        run.ExitCode.Should().Be(1);
        CountOf(run.Err, "The tuning is not valid XML.").Should().Be(2, "each file has its own line");
        foreach (string package in packages)
        {
            string module = package + ":03B33DDF:00000000:0000000000000001";
            run.Err.Should().Contain($"error: {Q(module)}: the module tuning cannot be read, so its classes are not known: The tuning is not valid XML. ");
            CountOf(run.Err, $": {P($"the module tuning {module} cannot be read")}{Environment.NewLine}").Should().Be(2);
        }

        run.Err.Should().Contain("errors: 4");
    }

    [Fact]
    public async Task TwoModuleTuningFilesThatCannotBeRead_GetALineEach_AndEachSimDataGivesTheirNumber()
    {
        // The class of a SimData can be in each of the two files, so the user must learn about both in one run.
        using var scratch = new Scratch();
        string folder = BrokenModuleFolder(scratch, 3, out string first);
        string second = Path.Combine(folder, "resources", "03B33DDF_00000000_0000000000000002.xml");
        File.WriteAllText(second, "<I c=\"X\" i=\"x\" n=\"x\" s=\"2\">");

        var run = await CliRunner.RunAsync("simdata", "check", folder);
        var json = await CliRunner.RunAsync("simdata", "check", folder, "--json");

        run.ExitCode.Should().Be(1);
        var lines = run.Err.Split(Environment.NewLine);
        foreach (string file in new[] { first, second })
            lines.Should().ContainSingle(l => l.StartsWith($"error: {Q(file)}: the module tuning cannot be read, so its classes are not known: The tuning is not valid XML. ", StringComparison.Ordinal));
        CountOf(run.Err, "The tuning is not valid XML.").Should().Be(2, "the reason of each file is written one time");
        for (int i = 0; i < 3; i++)
            lines.Should().Contain($"error: {Q(ModuleSimDataFile(folder, i))}: {P($"2 module tuning files cannot be read (the first is {first})")}");
        run.Err.Should().Contain("errors: 4, warnings: 0");

        using var doc = JsonDocument.Parse(json.Out);
        var findings = doc.RootElement.GetProperty("findings").EnumerateArray().ToList();
        var files = findings.Where(f => f.GetProperty("status").GetString() == "unread-module-tuning").ToList();
        files.Select(f => f.GetProperty("source").GetString()).Should().Equal([first, second], "each file is one finding, one time");
        var ofModule = findings.Where(f => f.TryGetProperty("unreadModuleTuning", out _)).ToList();
        findings.IndexOf(files[1]).Should().BeLessThan(findings.IndexOf(ofModule[0]), "the files come before the first SimData that has their error");
        ofModule.Should().HaveCount(3).And.OnlyContain(f => f.GetProperty("status").GetString() == "error"
            && f.GetProperty("unreadModuleTuning").GetInt32() == 2
            && f.GetProperty("text").GetString()!.StartsWith($"2 module tuning files cannot be read, so their classes are not known. The first is {first}: ", StringComparison.Ordinal));
        doc.RootElement.GetProperty("summary").GetProperty("errors").GetInt32().Should().Be(4, "the findings of the files are not counted");
    }

    [Fact]
    public async Task TwoModuleTuningResourcesWithOneKey_ThatCannotBeRead_GetALineEach_AsTheCountSays()
    {
        // A package can hold two resources with one key. Both have the same name and the same reason here, and they
        // are still two files: the count of each SimData and the number of lines (or findings) must agree.
        using var scratch = new Scratch();
        var moduleKey = new ResourceKey(SimDataCheckInput.ModuleTuningTypeId, 0, 1);
        var package = await TestPackages.CreateAsync(scratch.PathOf("twins.package"),
        [
            new(moduleKey, Encoding.UTF8.GetBytes(BrokenModule)),
            new(moduleKey, Encoding.UTF8.GetBytes(BrokenModule)),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, SimDataTuningCheck.ModuleGroup, 5), SimData("ui.ui_tuning.A", 3)),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, SimDataTuningCheck.ModuleGroup, 6), SimData("ui.ui_tuning.B", 3)),
        ]);
        string module = package + ":03B33DDF:00000000:0000000000000001";

        var run = await CliRunner.RunAsync("simdata", "check", package);
        var json = await CliRunner.RunAsync("simdata", "check", package, "--json");

        run.ExitCode.Should().Be(1);
        CountOf(run.Err, $"error: {Q(module)}: the module tuning cannot be read, so its classes are not known: ").Should().Be(2);
        CountOf(run.Err, $": {P($"2 module tuning files cannot be read (the first is {module})")}{Environment.NewLine}").Should().Be(2);
        run.Err.Should().Contain("errors: 2, warnings: 0");

        using var doc = JsonDocument.Parse(json.Out);
        var findings = doc.RootElement.GetProperty("findings").EnumerateArray().ToList();
        findings.Count(f => f.GetProperty("status").GetString() == "unread-module-tuning").Should().Be(2);
        findings.Where(f => f.GetProperty("status").GetString() == "error").Should().HaveCount(2)
            .And.OnlyContain(f => f.GetProperty("unreadModuleTuning").GetInt32() == 2);
    }

    [Fact]
    public async Task Json_ModuleTuningThatCannotBeRead_NamesTheFileInEachFinding_AndKeepsTheFullText()
    {
        using var scratch = new Scratch();
        string folder = BrokenModuleFolder(scratch, 3, out string moduleFile);

        var run = await CliRunner.RunAsync("simdata", "check", folder, "--json");

        run.ExitCode.Should().Be(1);
        using var doc = JsonDocument.Parse(run.Out);
        var findings = doc.RootElement.GetProperty("findings").EnumerateArray().ToList();
        findings.Should().HaveCount(5);
        var file = findings.Should().ContainSingle(f => f.GetProperty("status").GetString() == "unread-module-tuning").Subject;
        file.GetProperty("source").GetString().Should().Be(moduleFile);
        file.GetProperty("key").GetString().Should().Be("03B33DDF:00000000:0000000000000001");
        file.GetProperty("text").GetString().Should().StartWith("The tuning is not valid XML. ");
        findings.Where(f => !f.Equals(file)).Should().OnlyContain(f => f.GetProperty("status").GetString() == "error");
        var ofModule = findings.Where(f => f.TryGetProperty("unreadModuleTuning", out _)).ToList();
        ofModule.Should().HaveCount(3);
        findings.IndexOf(file).Should().BeLessThan(findings.IndexOf(ofModule[0]), "the file comes before the first SimData that has its error");
        foreach (var finding in ofModule)
        {
            finding.GetProperty("unreadModuleTuning").GetInt32().Should().Be(1);
            finding.GetProperty("text").GetString().Should()
                .StartWith($"the module tuning {moduleFile} cannot be read, so its classes are not known: The tuning is not valid XML. ");
            finding.TryGetProperty("tuningSource", out _).Should().BeFalse("no tuning paired with the SimData");
        }

        var other = findings.Single(f => f.GetProperty("status").GetString() == "error" && !f.TryGetProperty("unreadModuleTuning", out _));
        other.GetProperty("text").GetString().Should().StartWith("the SimData cannot be read", "the SimData itself cannot be read");
        doc.RootElement.GetProperty("summary").GetProperty("errors").GetInt32().Should().Be(4);
        run.Err.Should().NotContain("the module tuning cannot be read", "with --json there is no line of the file");
    }

    [Fact]
    public async Task Update_ModuleTuningThatCannotBeRead_GivesItsReasonOneTime_AndTheJsonNamesTheFile()
    {
        using var scratch = new Scratch();
        const int count = 5;
        string folder = BrokenModuleFolder(scratch, count, out string moduleFile);

        var text = await CliRunner.RunAsync("simdata", "update", folder, "--dry-run");
        var json = await CliRunner.RunAsync("simdata", "update", folder, "--dry-run", "--json");

        text.ExitCode.Should().Be(1);
        CountOf(text.Err, "The tuning is not valid XML.").Should().Be(1, "the reason is written one time");
        text.Err.Should().Contain($"error: {Q(moduleFile)}: the module tuning cannot be read, so its classes are not known: The tuning is not valid XML. ");
        CountOf(text.Err, $": {P($"the module tuning {moduleFile} cannot be read")}{Environment.NewLine}").Should().Be(count);
        text.Err.Should().Contain($"errors: {count + 1}");

        json.ExitCode.Should().Be(1);
        using var doc = JsonDocument.Parse(json.Out);
        var findings = doc.RootElement.GetProperty("findings").EnumerateArray().ToList();
        var file = findings.Should().ContainSingle(f => f.GetProperty("status").GetString() == "unread-module-tuning").Subject;
        file.GetProperty("source").GetString().Should().Be(moduleFile);
        file.GetProperty("key").GetString().Should().Be("03B33DDF:00000000:0000000000000001");
        file.GetProperty("text").GetString().Should().StartWith("The tuning is not valid XML. ");
        var ofModule = findings.Where(f => f.TryGetProperty("unreadModuleTuning", out _)).ToList();
        findings.IndexOf(file).Should().BeLessThan(findings.IndexOf(ofModule[0]));
        ofModule.Should().HaveCount(count).And.OnlyContain(f => f.GetProperty("status").GetString() == "error"
            && f.GetProperty("unreadModuleTuning").GetInt32() == 1
            && f.GetProperty("text").GetString()!.Contains("so its classes are not known: The tuning is not valid XML.", StringComparison.Ordinal));
        doc.RootElement.GetProperty("summary").GetProperty("errors").GetInt32().Should().Be(count + 1);
    }

    [Fact]
    public async Task GroupThatIsNotTheInstanceType_IsAWarning()
    {
        using var scratch = new Scratch();
        var package = await TestPackages.CreateAsync(scratch.PathOf("p.package"),
        [
            new(new ResourceKey(TuningType, 0, 1), Tuning("buff_a", 1, Members)),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, 0, 1), SimData("buff_a", 3)),
        ]);

        var run = await CliRunner.RunAsync("simdata", "check", package);

        run.ExitCode.Should().Be(0);
        run.Err.Should().Contain("warning: ").And.Contain("is not the FNV-24 hash of the instance type 'buff' (0x0017E8F6)");
    }

    [Theory]
    [InlineData("simdata")]
    [InlineData("simdata", "check")]
    [InlineData("simdata", "frob", "x.package")]
    [InlineData("simdata", "check", "x.package", "--game")]
    public async Task Usage_Exits2(params string[] args)
    {
        var run = await CliRunner.RunAsync(args);

        run.ExitCode.Should().Be(2);
        run.Err.Should().StartWith("error: ");
    }

    [Fact]
    public async Task PathsThatCannotBeRead_GiveAnErrorEachAndTheOtherInputsAreChecked()
    {
        using var scratch = new Scratch();
        string missing = scratch.PathOf("none.package");
        string noKey = scratch.PathOf("notes.txt");
        string truncated = scratch.PathOf("truncated.package");
        await File.WriteAllTextAsync(noKey, "x", TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(truncated, "DBPF\u0002\u0000"u8.ToArray(), TestContext.Current.CancellationToken);
        var package = await PackageAsync(scratch);

        var run = await CliRunner.RunAsync("simdata", "check", missing, noKey, truncated, package);

        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain($"error: {Q(missing)}: path not found");
        run.Err.Should().Contain($"error: {Q(noKey)}: the file name holds no resource key");
        run.Err.Should().Contain($"error: {Q(truncated)}: cannot be read: ");
        run.Out.Should().Contain("buff_b mood_weight tuning=3 simdata=20");
        run.Err.Should().Contain("errors: 3");
    }

    [Fact]
    public async Task Json_PathThatCannotBeRead_IsAnErrorFinding()
    {
        using var scratch = new Scratch();
        string missing = scratch.PathOf("none.package");
        var package = await PackageAsync(scratch, planted: false);

        var run = await CliRunner.RunAsync("simdata", "check", missing, package, "--json");

        run.ExitCode.Should().Be(1);
        using var doc = JsonDocument.Parse(run.Out);
        var finding = doc.RootElement.GetProperty("findings").EnumerateArray().Single();
        finding.GetProperty("status").GetString().Should().Be("error");
        finding.GetProperty("source").GetString().Should().Be(missing);
        finding.GetProperty("text").GetString().Should().Be("path not found");
        doc.RootElement.GetProperty("summary").GetProperty("errors").GetInt32().Should().Be(1);
        doc.RootElement.GetProperty("summary").GetProperty("complete").GetBoolean().Should().BeTrue();
    }

    /// <summary>A standard output that cancels the run when the first text arrives.</summary>
    private sealed class CancellingWriter(CancellationTokenSource cancel) : StringWriter
    {
        public override void Write(string? value)
        {
            base.Write(value);
            if (!string.IsNullOrEmpty(value))
                cancel.Cancel();
        }
    }

    [Fact]
    public async Task Json_CancelledRun_StillEndsAsValidJson()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch, planted: false);
        using var cancel = new CancellationTokenSource();
        using var stdout = new CancellingWriter(cancel);
        using var stderr = new StringWriter();

        int code = await CliApp.RunAsync(["simdata", "check", package, "--json", "--all"], stdout, stderr, TS4Tools.Privacy.PathRedactor.None,
            AsmTuningCache.None, null, null, cancel.Token);

        code.Should().Be(1);
        stderr.ToString().Should().Contain("cancelled");
        using var doc = JsonDocument.Parse(stdout.ToString());
        doc.RootElement.GetProperty("findings").GetArrayLength().Should().BeGreaterThan(0);
        var summary = doc.RootElement.GetProperty("summary");
        summary.GetProperty("complete").GetBoolean().Should().BeFalse();
        summary.GetProperty("simData").GetInt32().Should().Be(1, "the run stopped after the first SimData");
    }

    [Fact]
    public async Task SamePackageTwice_IsCheckedOneTimeWithAWarning()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string other = Path.Combine(Path.GetDirectoryName(package)!, ".", Path.GetFileName(package));

        var run = await CliRunner.RunAsync("simdata", "check", package, other);

        run.ExitCode.Should().Be(1);
        run.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries).Should().ContainSingle();
        run.Err.Should().Contain($"warning: simdata: path {Q(other)} is the same file as path {Q(package)} and is checked one time");
        run.Err.Should().Contain("Checked 2 SimData resource(s) against their tuning in 1 input(s)");
        run.Err.Should().Contain("warnings: 1");
    }

    [Fact]
    public async Task Json_CancelledBeforeTheInputsAreOpened_StillWritesValidJson()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch, planted: false);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int code = await CliApp.RunAsync(["simdata", "check", package, "--json"], stdout, stderr, TS4Tools.Privacy.PathRedactor.None,
            AsmTuningCache.None, null, null, cancel.Token);

        code.Should().Be(1);
        stderr.ToString().Should().Contain("error: cancelled");
        using var doc = JsonDocument.Parse(stdout.ToString());
        doc.RootElement.GetProperty("findings").GetArrayLength().Should().Be(0);
        doc.RootElement.GetProperty("summary").GetProperty("complete").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task WindowsProfileFolder_IsHiddenOnStandardErrorAfterTheEscape()
    {
        // Review round 3: the escape doubled each backslash before the redactor saw the line, so it no longer found
        // the profile folder. The check runs on this machine with Windows rules, on lines that hold Windows paths.
        var redactor = new TS4Tools.Privacy.PathRedactor(@"C:\Users\al", null, TS4Tools.Privacy.PathRules.Windows);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        string missing = @"C:\Users\al\Documents\Mods\x.package";

        int code = await CliApp.RunAsync(["simdata", "check", missing], stdout, stderr, redactor, AsmTuningCache.None, null, null,
            TestContext.Current.CancellationToken);

        code.Should().Be(1);
        string err = stderr.ToString();
        err.Should().Contain("error: %USERPROFILE%\\\\Documents\\\\Mods\\\\x.package: path not found");
        err.Should().NotContain("al");
    }

    /// <summary>
    /// The name of a fake profile folder whose path holds a backslash on every system. On Windows each path has
    /// one. On Linux and macOS a backslash is a plain character of a name, so the folder gets one. The command
    /// doubles each backslash on its lines, and the profile folder must be hidden before that: afterwards the text of
    /// the line no longer holds the folder as the redactor knows it.
    /// </summary>
    private static string MarkerFolder => OperatingSystem.IsWindows() ? "MARKER_ACCOUNT" : @"MARKER\ACCOUNT";

    [Fact]
    public async Task ProfileFolder_IsHiddenOnNoteAndWarningLines_AndStandardOutputKeepsThePath()
    {
        // Every line on standard error hides the profile folder, not only the error line of the test above, and it
        // is hidden before the escape (see MarkerFolder). Standard output keeps the path as it is, because scripts
        // read it.
        const string marker = "MARKER";
        using var scratch = new Scratch();
        string profile = scratch.PathOf(MarkerFolder);
        Directory.CreateDirectory(profile);
        var redactor = new TS4Tools.Privacy.PathRedactor(profile, null, TS4Tools.Privacy.PathRules.Current);
        // The instance type of the first tuning holds a line break, which gives a warning about the group.
        var odd = Encoding.UTF8.GetBytes("""<I c="Buff" i="buff&#10;x" m="buffs.buff" n="buff_a" s="1"><T n="mood_weight">3</T></I>""");
        var package = await TestPackages.CreateAsync(Path.Combine(profile, "mod.package"),
        [
            new(new ResourceKey(TuningType, 0, 1), odd),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 1), SimData("buff_a", 3)),
            new(new ResourceKey(TuningType, 0, 2), Tuning("buff_b", 2, Members)),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 2), SimData("buff_b", 20)),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 3), SimData("buff_c", 3)),
        ]);

        var run = await CliRunner.RunAsync(redactor, "simdata", "check", package, package, "--all");

        run.ExitCode.Should().Be(1);
        string token = TS4Tools.Privacy.PathRules.Current.ProfileToken;
        string[] lines = run.Err.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        lines.Should().Contain(l => l.StartsWith("warning: simdata: path ", StringComparison.Ordinal) && l.Contains("checked one time"),
            "the same path two times");
        lines.Should().Contain(l => l.StartsWith("warning: ", StringComparison.Ordinal) && l.Contains(":545AC67A:"), "a warning of a pair");
        lines.Should().Contain(l => l.StartsWith("note: ", StringComparison.Ordinal) && l.Contains("no tuning in the input"));
        lines.Should().Contain(l => l.StartsWith("note: ", StringComparison.Ordinal) && l.Contains("not judged"));
        lines.Where(l => l.StartsWith("warning: ", StringComparison.Ordinal) || l.StartsWith("note: ", StringComparison.Ordinal))
            .Should().AllSatisfy(l => l.Should().Contain(token));
        run.Err.Should().NotContain(marker);
        run.Out.Should().StartWith("differ ").And.Contain(marker, "standard output keeps the path as it is");
    }

    [Fact]
    public async Task Json_SourceKeepsThePath_AndTheTextOfAnErrorHidesTheProfileFolder()
    {
        const string marker = "MARKER";
        using var scratch = new Scratch();
        string profile = scratch.PathOf(MarkerFolder);
        Directory.CreateDirectory(profile);
        var redactor = new TS4Tools.Privacy.PathRedactor(profile, null, TS4Tools.Privacy.PathRules.Current);
        // The test holds the package open with FileShare.None, so the open of the command fails with a message that
        // holds the full path (on Linux and macOS too, in one process).
        string broken = await TestPackages.CreateAsync(Path.Combine(profile, "locked.package"),
            [new(new ResourceKey(TuningType, 0, 1), Tuning("buff_a", 1, Members))]);
        CliRun run;
        await using (new FileStream(broken, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            run = await CliRunner.RunAsync(redactor, "simdata", "check", broken, "--json");

        run.ExitCode.Should().Be(1);
        using var doc = JsonDocument.Parse(run.Out);
        var finding = doc.RootElement.GetProperty("findings")[0];
        finding.GetProperty("status").GetString().Should().Be("error");
        finding.GetProperty("source").GetString().Should().Be(broken, "a script opens this path");
        string text = finding.GetProperty("text").GetString()!;
        text.Should().Contain("locked.package", "the message of the failure names the file");
        text.Should().NotContain(marker).And.Contain(TS4Tools.Privacy.PathRules.Current.ProfileToken);
    }

    [Theory]
    [InlineData("check", false)]
    [InlineData("update", false)]
    [InlineData("check", true)]
    [InlineData("update", true)]
    public async Task ModuleTuningThatCannotBeRead_BelowTheProfileFolder_HidesItInTheLineOfTheFileAndOfEachSimData(string command, bool locked)
    {
        // The name of the file in its line, its reason in that line, the short line of a SimData and the text of
        // the JSON finding of the file each have their own call that hides the profile folder (GitHub issue 365).
        // The marker folder has a backslash on Linux and macOS, so a line that escapes before it hides would keep
        // the name (see MarkerFolder). The reason of a file that is not valid XML holds no path, so the locked case
        // holds the file open with FileShare.None: the open of the command then fails with a message that holds
        // the full path (on Linux and macOS too, in one process).
        const string marker = "MARKER";
        using var scratch = new Scratch();
        string profile = scratch.PathOf(MarkerFolder);
        Directory.CreateDirectory(profile);
        var redactor = new TS4Tools.Privacy.PathRedactor(profile, null, TS4Tools.Privacy.PathRules.Current);
        string token = TS4Tools.Privacy.PathRules.Current.ProfileToken;
        string folder = BrokenModuleFolder(scratch, 2, out string moduleFile, below: profile);
        string[] args = command == "update" ? ["simdata", "update", folder, "--dry-run"] : ["simdata", "check", folder];

        CliRun text, json;
        await using (locked ? new FileStream(moduleFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None) : null)
        {
            text = await CliRunner.RunAsync(redactor, args);
            json = await CliRunner.RunAsync(redactor, [.. args, "--json"]);
        }

        const string fileName = "03B33DDF_00000000_0000000000000001.xml";
        text.ExitCode.Should().Be(1);
        text.Err.Should().NotContain(marker);
        var lines = text.Err.Split(Environment.NewLine);
        const string fileLineText = fileName + ": the module tuning cannot be read, so its classes are not known: ";
        string fileLine = lines.Should().ContainSingle(l => l.StartsWith($"error: {token}", StringComparison.Ordinal)
            && l.Contains(fileLineText, StringComparison.Ordinal)).Subject;
        string reasonOfLine = fileLine[(fileLine.IndexOf(fileLineText, StringComparison.Ordinal) + fileLineText.Length)..];
        if (locked)
            reasonOfLine.Should().Contain(token, "the reason holds the path of the file").And.Contain(fileName);
        else
            reasonOfLine.Should().StartWith("The tuning is not valid XML.");
        lines.Count(l => l.StartsWith($"error: {token}", StringComparison.Ordinal)
            && l.Contains($": the module tuning {token}", StringComparison.Ordinal)
            && l.EndsWith("03B33DDF_00000000_0000000000000001.xml cannot be read", StringComparison.Ordinal)).Should().Be(2);

        json.ExitCode.Should().Be(1);
        json.Err.Should().NotContain(marker);
        using var doc = JsonDocument.Parse(json.Out);
        var findings = doc.RootElement.GetProperty("findings").EnumerateArray().ToList();
        var file = findings.Should().ContainSingle(f => f.GetProperty("status").GetString() == "unread-module-tuning").Subject;
        file.GetProperty("source").GetString().Should().Be(moduleFile, "a script opens this path");
        string reason = file.GetProperty("text").GetString()!;
        reason.Should().NotContain(marker);
        if (locked)
            reason.Should().Contain(token, "the reason holds the path of the file").And.Contain(fileName);
        else
            reason.Should().StartWith("The tuning is not valid XML.");
        var errors = findings.Where(f => f.TryGetProperty("unreadModuleTuning", out _)).ToList();
        errors.Should().HaveCount(2);
        errors.Should().OnlyContain(f => !f.GetProperty("text").GetString()!.Contains(marker)
            && f.GetProperty("text").GetString()!.Contains($"the module tuning {token}"));
    }

    [Fact]
    public async Task FolderWithNoResourceFile_IsAnError_AndNamesThePackageFilesInIt()
    {
        // A Mods folder holds packages, not resource files. "Checked 0 SimData" with exit code 0 would read as a
        // check that found nothing.
        using var scratch = new Scratch();
        string mods = scratch.PathOf("mods");
        string empty = scratch.PathOf("empty");
        Directory.CreateDirectory(mods);
        Directory.CreateDirectory(empty);
        await TestPackages.CreateAsync(Path.Combine(mods, "a.package"),
            [new(new ResourceKey(TuningType, 0, 1), Tuning("buff_a", 1, Members))]);
        // A Mods folder keeps most packages in subfolders, and the count includes them.
        Directory.CreateDirectory(Path.Combine(mods, "sub", "deeper"));
        File.Copy(Path.Combine(mods, "a.package"), Path.Combine(mods, "sub", "deeper", "B.PACKAGE"));
        await File.WriteAllTextAsync(Path.Combine(mods, "readme.txt"), "x", TestContext.Current.CancellationToken);
        // A link back to the folder is not followed, so the count ends and counts each file one time. The count
        // then says "or more", because a link can lead to other package files.
        string orMore = "";
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(Path.Combine(mods, "sub", "loop"), mods);
            orMore = " or more";
        }

        var run = await CliRunner.RunAsync("simdata", "check", mods, empty);

        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain($"error: {Q(mods)}: the folder is no unpack folder: no file name in it holds a resource key. It holds 2{orMore} package file(s), its subfolders included: give each package as a path");
        // The line of the empty folder says what to give (the line end is \r\n on Windows).
        run.Err.ReplaceLineEndings("\n").Should()
            .Contain($"error: {Q(empty)}: the folder is no unpack folder: no file name in it holds a resource key. Give a package, an unpack folder, or a file whose name is a key\n");
        run.Err.Should().Contain("errors: 2");

        // An unpack folder with no file (unpack --type with no match) is an input with nothing to check.
        Directory.CreateDirectory(Path.Combine(empty, "resources"));
        var unpacked = await CliRunner.RunAsync("simdata", "check", empty);
        unpacked.ExitCode.Should().Be(0);
        unpacked.Err.Should().Contain("Checked 0 SimData").And.Contain("errors: 0");
    }

    [Fact]
    public void CountPackageFiles_StopsAtACancel_AlsoInAFolderWithNoPackage()
    {
        // Review round 8: the cancel test ran only for a package file, so Ctrl+C had no effect during the walk of a
        // large tree with no package (4 s for /proc).
        using var scratch = new Scratch();
        string folder = scratch.PathOf("plain");
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        File.WriteAllText(Path.Combine(folder, "readme.txt"), "x");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        var count = () => UnpackFolder.CountPackageFiles(folder, cancelled.Token);

        count.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void CountPackageFiles_SaysWhenTheCountCanBeTooLow()
    {
        using var scratch = new Scratch();
        string folder = scratch.PathOf("deep");
        string level5 = Path.Combine(folder, "1", "2", "3", "4", "5");
        Directory.CreateDirectory(level5);
        File.WriteAllText(Path.Combine(folder, "a.package"), "x");
        File.WriteAllText(Path.Combine(level5, "b.package"), "x");
        var none = TestContext.Current.CancellationToken;

        // The files of the folder and of 5 levels of subfolders count, and nothing is left out.
        UnpackFolder.CountPackageFiles(folder, none).Should().Be((2, true));

        // A sixth level is left out, so the count can be too low.
        Directory.CreateDirectory(Path.Combine(level5, "6"));
        File.WriteAllText(Path.Combine(level5, "6", "c.package"), "x");
        UnpackFolder.CountPackageFiles(folder, none).Should().Be((2, false));

        // The walk looks at a limited number of files and folders.
        var (count, all) = UnpackFolder.CountPackageFiles(folder, none, maxEntries: 1);
        count.Should().BeLessThan(2);
        all.Should().BeFalse();

        // The count stops at a limited number of package files.
        Directory.Delete(Path.Combine(level5, "6"), recursive: true);
        UnpackFolder.CountPackageFiles(folder, none, maxPackageFiles: 2).Should().Be((2, false));
        UnpackFolder.CountPackageFiles(folder, none, maxPackageFiles: 1).Should().Be((1, false));
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task CountPackageFiles_SaysOrMore_ForAFolderThatCannotBeReadAndForALinkToAFolder()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the test takes the permissions of a folder away and makes a link");
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "a privileged process reads every folder");
        using var scratch = new Scratch();
        string folder = scratch.PathOf("mods");
        string locked = Path.Combine(folder, "locked");
        string elsewhere = scratch.PathOf("elsewhere");
        Directory.CreateDirectory(locked);
        Directory.CreateDirectory(elsewhere);
        File.WriteAllText(Path.Combine(folder, "a.package"), "x");
        File.WriteAllText(Path.Combine(locked, "b.package"), "x");
        File.WriteAllText(Path.Combine(elsewhere, "c.package"), "x");
        var none = TestContext.Current.CancellationToken;
        UnpackFolder.CountPackageFiles(folder, none).Should().Be((2, true));

        // The walk does not go into a link to a folder, and the packages behind it are not in the count.
        string link = Path.Combine(folder, "link");
        Directory.CreateSymbolicLink(link, elsewhere);
        UnpackFolder.CountPackageFiles(folder, none).Should().Be((2, false));
        Directory.Delete(link);

        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            UnpackFolder.CountPackageFiles(folder, none).Should().Be((1, false));

            // With no package found, the message says that the search was not complete.
            File.Delete(Path.Combine(folder, "a.package"));
            var run = await CliRunner.RunAsync("simdata", "check", folder);
            run.ExitCode.Should().Be(1);
            run.Err.Should().Contain("Give a package, an unpack folder, or a file whose name is a key. The search for package files did not read all of the folder");
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task SourceWithASpace_IsQuoted()
    {
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("my mods"));
        var package = await TestPackages.CreateAsync(scratch.PathOf("my mods", "mod.package"),
        [
            new(new ResourceKey(TuningType, 0, 2), Tuning("buff_b", 2, Members)),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 2), SimData("buff_b", 20)),
        ]);

        var run = await CliRunner.RunAsync("simdata", "check", package);

        run.Out.Should().Be($"differ {Q(package + ":545AC67A:0017E8F6:0000000000000002")} buff_b mood_weight tuning=3 simdata=20{Environment.NewLine}");
    }

    [Fact]
    public async Task TextFromAFile_CannotStartANewLine()
    {
        using var scratch = new Scratch();
        // The instance type of the tuning holds a line break (&#10;), and the warning about the group names it.
        var tuning = Encoding.UTF8.GetBytes("""<I c="Buff" i="buff&#10;error: fake" m="buffs.buff" n="buff_a" s="1"><T n="mood_weight">3</T></I>""");
        var package = await TestPackages.CreateAsync(scratch.PathOf("p.package"),
        [
            new(new ResourceKey(TuningType, 0, 1), tuning),
            new(new ResourceKey(SimDataTuningCheck.SimDataTypeId, BuffGroup, 1), SimData("buff_a", 3)),
        ]);

        var run = await CliRunner.RunAsync("simdata", "check", package);

        run.Err.Should().Contain("'buff\\nerror: fake'");
        run.Err.Split('\n').Should().NotContain(line => line.StartsWith("error: fake", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Help_ListsTheCommandAndItsLimits()
    {
        var general = await CliRunner.RunAsync("--help");
        var help = await CliRunner.RunAsync("simdata", "--help");

        general.Out.Should().Contain("  simdata ");
        help.ExitCode.Should().Be(0);
        help.Out.Should().StartWith("Usage: ts4tools simdata check <path>... [--json] [--all]");
        help.Out.Should().Contain("enum").And.Contain("nothing of it was checked").And.Contain("Exit codes: 0 no difference")
            .And.Contain("is in double quotes,");
    }

    [Theory]
    [InlineData("3", "3")]
    [InlineData("", "\"\"")]
    [InlineData("a b", "\"a b\"")]
    [InlineData("say \"hi\"", "\"say \\\"hi\\\"\"")]
    [InlineData("x=y", "\"x=y\"")]
    [InlineData("line\nbreak", "line\\nbreak")]
    [InlineData("line\\nbreak", "line\\\\nbreak")]
    [InlineData("a b\\c", "\"a b\\\\c\"")]
    public void Quote_KeepsAValueOnOneWord(string value, string expected) =>
        Commands.SimDataCommand.Quote(value).Should().Be(expected);
}
