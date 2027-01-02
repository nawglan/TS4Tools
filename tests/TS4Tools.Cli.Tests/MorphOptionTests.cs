using AwesomeAssertions;
using TS4Tools.Cli.Commands;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Morphs.Tests.Meshes;
using TS4Tools.Privacy;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// Command-line values of 'morph' and 'blender' that name nothing: an empty or white-space value of each option and
/// each argument of each 'morph' action, a list option that names no path, and a rig given as a key. No legacy
/// equivalent: TS4 MorphMaker is a WinForms program with no command line.
/// </summary>
public class MorphOptionTests
{
    private static readonly ResourceKey Geom = new(GeomBlock.TypeId, 0, 0xA);

    // ---- an empty value ----

    /// <summary>
    /// Valid command lines of each action, with an existing file for each path. Together the lines of an action give
    /// each value option that it takes, and each line is one that the action takes as it is (no two options that
    /// exclude each other), so that the value under test is the first thing that the run can refuse. The table below
    /// takes the first line that holds the option (or the first line, for an argument) and replaces one value.
    /// </summary>
    private static async Task<Dictionary<string, List<string[]>>> ValidLinesAsync(Scratch scratch)
    {
        string package = await MorphCommandTests.GeomPackageAsync(scratch.PathOf("g.package"), (Geom, GeomTestMesh.Triangle()));
        var (baseObj, morphObj) = MorphCommandTests.DmapPair(scratch);
        string json = MorphCommandTests.WriteJson(scratch, """{ "bones": [ { "bone": "b__Head__" } ] }""");
        string rigs = await TestPackages.CreateAsync(scratch.PathOf("r.package"), [new(MorphRigs.GetRigKey("auRig"), TestRig.Create().Data.ToArray())]);
        string output = scratch.PathOf("o.package");
        string geom = KeyFormat.Compact(Geom);
        return new Dictionary<string, List<string[]>>(StringComparer.Ordinal)
        {
            ["export-mesh"] =
            [
                [package, scratch.PathOf("o.obj"), geom, "--names", "a", "--uv-set", "0"],
                [package, scratch.PathOf("o.ms3d"), geom, "--rig", "auRig", "--rigs", rigs],
            ],
            ["add-ids"] = [[package, geom, "--output", output, "--start", "0"]],
            ["bgeo"] =
            [
                [baseObj, morphObj, "--name", "n", "--output", output, "--package", package],
                [baseObj, morphObj, "--key", "067CAA11:00000000:0000000000000001", "--output", output],
            ],
            ["dmap"] =
            [
                [baseObj, morphObj, "--name", "n", "--output", output, "--package", package, "--robe-base", baseObj, "--robe-morph", morphObj,
                    "--species", "Human", "--age-gender", "Adult", "--physique", "Ignore", "--size", "final"],
                [baseObj, morphObj, "--shape-key", "DB43E069:00000000:0000000000000001", "--normals-key", "DB43E069:00000000:0000000000000002",
                    "--output", output],
            ],
            ["bonedelta"] =
            [
                [json, "--name", "n", "--output", output, "--package", package, "--unit", "radians", "--space", "global", "--rig", "auRig",
                    "--rigs", rigs],
                [json, "--key", "0355E0A6:00000000:0000000000000001", "--space", "local", "--output", output],
            ],
        };
    }

    /// <summary>Each value option and each argument of each action, with an empty and with a white-space value.</summary>
    public static TheoryData<string, string, string> EmptyValueCases()
    {
        var data = new TheoryData<string, string, string>();
        var arguments = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["export-mesh"] = 3,
            ["add-ids"] = 2,
            ["bgeo"] = 2,
            ["dmap"] = 2,
            ["bonedelta"] = 1,
        };
        foreach (var value in new[] { "", "  " })
        {
            data.Add("(action)", "0", value);
            foreach (var (action, allowed) in MorphCommand.ActionOptions)
            {
                foreach (var option in allowed.Where(MorphCommand.Spec.ValueOptions.Contains))
                    data.Add(action, option, value);
                for (int i = 1; i <= arguments[action]; i++)
                    data.Add(action, i.ToString(CultureInfo.InvariantCulture), value);
            }
        }
        return data;
    }

    [Fact]
    public void TheEmptyValueTable_CoversEveryValueOptionOfEveryAction()
    {
        int options = MorphCommand.ActionOptions.Values.Sum(a => a.Count(MorphCommand.Spec.ValueOptions.Contains));
        options.Should().Be(29);
        // (29 options + 10 arguments + the action) for an empty and for a white-space value.
        EmptyValueCases().Count.Should().Be(2 * (options + 10 + 1));
    }

    [Fact]
    public async Task TheValidLines_HoldEveryValueOption_AndEachOneGetsPastTheChecksOfTheCommandLine()
    {
        using var scratch = new Scratch();
        var lines = await ValidLinesAsync(scratch);
        foreach (var (action, allowed) in MorphCommand.ActionOptions)
        {
            foreach (var option in allowed.Where(MorphCommand.Spec.ValueOptions.Contains))
                lines[action].Should().Contain(l => l.Contains(option), $"{action} {option}");
            foreach (var line in lines[action])
            {
                // Each line reaches the work: a usage error (exit 2) would mean that the line itself is refused.
                var run = await CliRunner.RunAsync(["morph", action, .. line, "--force"]);
                run.ExitCode.Should().NotBe(ExitCodes.Usage, $"{action}: {run.Err}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(EmptyValueCases))]
    public async Task AnEmptyValue_IsAUsageError_ThatNamesTheOptionOrTheArgument(string action, string where, string value)
    {
        using var scratch = new Scratch();
        string[] args;
        string expected;
        if (action == "(action)")
        {
            // The action is the first positional: it is no value of the table of options, so the action check refuses it.
            args = ["morph", value];
            expected = $"error: unknown action '{value}' for 'morph' ({string.Join(", ", MorphCommand.ActionOptions.Keys)})";
        }
        else
        {
            var lines = (await ValidLinesAsync(scratch))[action];
            bool argument = int.TryParse(where, CultureInfo.InvariantCulture, out int index);
            string[] line = [.. argument ? lines[0] : lines.First(l => l.Contains(where))];
            line[argument ? index - 1 : Array.IndexOf(line, where) + 1] = value;
            args = ["morph", action, .. line];
            expected = argument ? $"error: argument {index} of 'morph {action}' is empty" : $"error: {where} is empty";
        }

        var run = await CliRunner.RunAsync(args);

        run.ExitCode.Should().Be(ExitCodes.Usage, run.Err);
        run.Err.Should().StartWith(expected + Environment.NewLine);
        run.Err.Split(Environment.NewLine).Count(l => l.StartsWith("error:", StringComparison.Ordinal)).Should().Be(1, run.Err);
        run.Err.Should().NotContain("Exception");
        File.Exists(scratch.PathOf("o.package")).Should().BeFalse();
    }

    [Theory]
    [InlineData("--output")]
    [InlineData("--package")]
    [InlineData("--rigs")]
    public async Task AnEmptyPathOption_NamesTheOption(string option)
    {
        using var scratch = new Scratch();
        string json = MorphCommandTests.WriteJson(scratch, """{ "bones": [ { "bone": "b__Head__" } ] }""");
        string[] args = ["morph", "bonedelta", json, "--name", "n", "--rig", "auRig", "--output", scratch.PathOf("o.package")];
        int at = Array.IndexOf(args, option);
        args = at >= 0 ? [.. args[..(at + 1)], "", .. args[(at + 2)..]] : [.. args, option, ""];

        var run = await CliRunner.RunAsync(args);

        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().StartWith($"error: {option} is empty" + Environment.NewLine);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task Blender_AnEmptyOutput_IsAUsageError(string output)
    {
        using var scratch = new Scratch();
        var package = await BlenderCommandTests.ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: true);
        string blend = scratch.PathOf("in.blend");
        File.WriteAllText(blend, "not read");

        var import = await CliRunner.RunAsync("blender", "import", blend, package, "a_test", "--output", output, "--blender", "/no/such/blender");
        var exportRig = await CliRunner.RunAsync("blender", "export-rig", "auRig", output, "--rigs", package, "--blender", "/no/such/blender");

        foreach (var run in new[] { import, exportRig })
        {
            run.ExitCode.Should().Be(ExitCodes.Usage, run.Err);
            run.Err.Should().StartWith("error: the output path is empty" + Environment.NewLine);
        }
    }

    // ---- a list option that names no path ----

    /// <summary>Command lines with the arguments separated by '|'.</summary>
    public static TheoryData<string> NoPathCases() =>
    [
        "morph|export-mesh|P|o.ms3d|015A1849:00000000:000000000000000A|--rig|auRig|--rigs|,",
        "morph|bonedelta|J|--name|n|--rig|auRig|--output|o.package|--rigs| , ,",
        "blender|export-rig|auRig|o.blend|--rigs|,",
        "blender|export-rig|auRig|o.blend|--rigs|",
        "blender|export|P|a_test|o.blend|--rigs|,",
        "blender|import|B|P|a_test|--output|o.package|--base|,",
        "blender|import|B|P|a_test|--output|o.package|--base|",
    ];

    [Theory]
    [MemberData(nameof(NoPathCases))]
    public async Task AListOptionThatNamesNoPath_IsAUsageError(string line)
    {
        string[] template = line.Split('|');
        using var scratch = new Scratch();
        string package = await BlenderCommandTests.ClipPackageAsync(scratch.PathOf("clip.package"), "a_test", withRig: false);
        string json = MorphCommandTests.WriteJson(scratch, """{ "bones": [ { "bone": "b__Head__" } ] }""");
        string blend = scratch.PathOf("in.blend");
        File.WriteAllText(blend, "not read");
        string[] args = [.. template.Select(a => a switch
        {
            "P" => package,
            "J" => json,
            "B" => blend,
            "o.ms3d" or "o.blend" or "o.package" => scratch.PathOf(a),
            _ => a,
        })];

        var run = await CliRunner.RunAsync(args);

        run.ExitCode.Should().Be(ExitCodes.Usage, run.Err);
        string option = template[^2];
        run.Err.Should().StartWith($"error: {option} names no path" + Environment.NewLine);
    }

    // ---- --rig as a key ----

    [Fact]
    public async Task Rig_AsAKey_FindsTheRig_InBonedeltaAndExportMesh()
    {
        using var scratch = new Scratch();
        var key = MorphRigs.GetRigKey("auRig");
        string rigs = await TestPackages.CreateAsync(scratch.PathOf("r.package"), [new(key, TestRig.Create().Data.ToArray())]);
        string json = MorphCommandTests.WriteJson(scratch, """{ "bones": [ { "bone": "b__Head__", "offset": [0, 1, 0] } ] }""");
        string package = await MorphCommandTests.GeomPackageAsync(scratch.PathOf("g.package"), (Geom, GeomTestMesh.Triangle()));

        var byKey = await CliRunner.RunAsync("morph", "bonedelta", json, "--name", "n", "--rig", KeyFormat.Compact(key), "--rigs", rigs,
            "--output", scratch.PathOf("key.package"));
        var byName = await CliRunner.RunAsync("morph", "bonedelta", json, "--name", "n", "--rig", "auRig", "--rigs", rigs,
            "--output", scratch.PathOf("name.package"));
        var mesh = await CliRunner.RunAsync("morph", "export-mesh", package, scratch.PathOf("o.ms3d"), KeyFormat.Compact(Geom),
            "--rig", KeyFormat.Compact(key), "--rigs", rigs);

        byKey.ExitCode.Should().Be(ExitCodes.Success, byKey.Err);
        byName.ExitCode.Should().Be(ExitCodes.Success, byName.Err);
        mesh.ExitCode.Should().Be(ExitCodes.Success, mesh.Err);
        File.ReadAllBytes(scratch.PathOf("key.package")).Should().Equal(File.ReadAllBytes(scratch.PathOf("name.package")));
    }

    [Theory]
    [InlineData("bonedelta")]
    [InlineData("export-mesh")]
    public async Task Rig_AKeyOfAnotherType_IsAUsageError(string action)
    {
        using var scratch = new Scratch();
        string json = MorphCommandTests.WriteJson(scratch, """{ "bones": [ { "bone": "b__Head__" } ] }""");
        string package = await MorphCommandTests.GeomPackageAsync(scratch.PathOf("g.package"), (Geom, GeomTestMesh.Triangle()));
        const string stbl = "220557DA:00000000:0000000000000001";
        string[] args = action == "bonedelta"
            ? ["morph", "bonedelta", json, "--name", "n", "--rig", stbl, "--output", scratch.PathOf("o.package")]
            : ["morph", "export-mesh", package, scratch.PathOf("o.ms3d"), KeyFormat.Compact(Geom), "--rig", stbl];

        var run = await CliRunner.RunAsync(args);

        run.ExitCode.Should().Be(ExitCodes.Usage);
        run.Err.Should().StartWith($"error: '{stbl}' is not a rig key (type 0x8EAF13DE)" + Environment.NewLine);
    }

    /// <summary>
    /// The label of a rig name is the name as it is: a backslash stays one backslash (as in a path), and a control
    /// character is escaped by the line that writes the message (CliContext.OneLine), in 'morph' and in 'blender'.
    /// </summary>
    [Theory]
    [InlineData(@"my\rig", @"my\rig")]
    [InlineData("a\tb", @"a\tb")]
    [InlineData("a\u001b[31mb\u202e", @"a\u001B[31mb\u202E")]
    public async Task Rig_NameInAMessage_IsTheNameAsItIs_WithTheEscapesOfTheLine(string name, string shown)
    {
        using var scratch = new Scratch();
        string rigs = await TestPackages.CreateAsync(scratch.PathOf("r.package"), [new(MorphRigs.GetRigKey("auRig"), TestRig.Create().Data.ToArray())]);
        string json = MorphCommandTests.WriteJson(scratch, """{ "bones": [ { "bone": "b__Head__" } ] }""");
        string expected = $"error: rig {shown} ({KeyFormat.Compact(MorphRigs.GetRigKey(name))}) not found in {rigs}; give a --rigs path that holds the rig"
                          + Environment.NewLine;

        var morph = await CliRunner.RunAsync("morph", "bonedelta", json, "--name", "n", "--rig", name, "--rigs", rigs,
            "--output", scratch.PathOf("o.package"));
        var blender = await CliRunner.RunAsync("blender", "export-rig", name, scratch.PathOf("o.blend"), "--rigs", rigs,
            "--blender", "/no/such/blender");

        foreach (var run in new[] { morph, blender })
        {
            run.ExitCode.Should().Be(ExitCodes.Failure, ControlText.Shown(run.Err));
            ControlText.ShouldHaveNone(run.Err);
            // The text as it is, and not its shown form: on Windows the line end holds a CR, which the shown form
            // marks as a hidden character. ShouldHaveNone above leaves the line end out.
            run.Err.Should().Be(expected);
        }
    }

    [Theory]
    [InlineData("220557DA:00000000:0000000000000001", "error: '220557DA:00000000:0000000000000001' is not a rig key (type 0x8EAF13DE)")]
    [InlineData(" ", "error: the rig is empty")]
    public async Task Blender_ExportWithABadRig_IsAUsageError_BeforeTheOutputAndTheClip(string rig, string message)
    {
        using var scratch = new Scratch();
        string output = scratch.PathOf("o.blend");
        File.WriteAllText(output, "an existing output");

        // The output exists (no --force) and the package of the clip does not exist: the usage error comes first.
        var run = await CliRunner.RunAsync("blender", "export", scratch.PathOf("absent.package"), "a_test", output, "--rig", rig,
            "--blender", "/no/such/blender");

        run.ExitCode.Should().Be(ExitCodes.Usage, run.Err);
        run.Err.Should().StartWith(message + Environment.NewLine);
    }

    // ---- a mesh or bone path that is a folder or a pipe ----

    [Fact]
    public async Task AFolderAsAMeshOrBoneFile_SaysThatItIsAFolder()
    {
        using var scratch = new Scratch();
        string folder = scratch.PathOf("folder");
        Directory.CreateDirectory(folder);
        var (_, morphObj) = MorphCommandTests.DmapPair(scratch);

        var bond = await CliRunner.RunAsync("morph", "bonedelta", folder, "--name", "n", "--space", "local", "--output", scratch.PathOf("o.package"));
        var bgeo = await CliRunner.RunAsync("morph", "bgeo", folder, morphObj, "--name", "n", "--output", scratch.PathOf("o.package"));

        bond.Err.Should().Be($"error: {folder} is a folder, not a bone file" + Environment.NewLine);
        bgeo.Err.Should().Be($"error: {folder} is a folder, not a mesh file that the tool reads" + Environment.NewLine);
        bond.ExitCode.Should().Be(ExitCodes.Failure);
        bgeo.ExitCode.Should().Be(ExitCodes.Failure);
    }

    [Fact]
    public async Task AFifoWithNoWriter_StopsAtACancel()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("a named pipe of the file system is a Unix feature");
            return;
        }
        using var scratch = new Scratch();
        string fifo = scratch.PathOf("edits.json");
        using (var mkfifo = Process.Start("mkfifo", [fifo]))
        {
            await mkfifo.WaitForExitAsync(TestContext.Current.CancellationToken);
            mkfifo.ExitCode.Should().Be(0);
        }
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var context = CliApp.CreateContext(stdout, stderr, PathRedactor.None, cancel.Token);

        var run = CliApp.RunAsync(["morph", "bonedelta", fifo, "--name", "n", "--space", "local", "--output", scratch.PathOf("o.package")], context);
        var finished = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
        try
        {
            finished.Should().BeSameAs(run, "a cancel stops the wait for a writer");
            (await run).Should().Be(ExitCodes.Failure);
            stderr.ToString().Should().Be("error: cancelled" + Environment.NewLine);
        }
        finally
        {
            // The open of the tool still waits on the thread pool: a writer ends that wait, and the tool closes the
            // stream that it then gets.
            await using var writer = new FileStream(fifo, FileMode.Open, FileAccess.Write);
        }
    }
}
