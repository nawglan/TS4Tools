using AwesomeAssertions;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Morphs.Tests.Meshes;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// A usage error of 'morph' is found before the run touches the file system: each action parses all of its command
/// line first (<c>MorphCommand.Parse...</c>), and only then checks the output and reads a file. The table puts each
/// usage error of each action that a command line can give (one command line for each usage message of
/// MorphCommandLine.cs and of the helpers that it calls) together with each run failure that can be there at the same
/// time: the output exists without --force, the folder of the output does not exist, the input file does not exist,
/// --package does not exist, and --package or &lt;package&gt; is no package. Each combination must give exit code 2 and
/// the same usage message as the usage error alone. The table leaves out the messages that no command line can give
/// or that no action belongs to: "unknown action" (no action to pair with, see MorphOptionTests), "--rig is empty" and
/// "the rig is empty" (the check of empty values comes first), "needs --name" of RequireName (NameOrKey and MapKeys
/// check it first), a lone surrogate or a NUL in a group name (a command line cannot hold them on Linux and macOS),
/// and more than 256 MS3D groups. No legacy equivalent: TS4 MorphMaker is a WinForms program with no command line.
/// </summary>
public partial class MorphUsageOrderTests
{
    private static readonly ResourceKey Geom = new(GeomBlock.TypeId, 0, 0xA);

    private const string Stbl = "220557DA:00000000:0000000000000001";

    /// <summary>
    /// The usage errors: the action, the command line with the arguments separated by '|', and a part of the usage
    /// message. Tokens: P the package (&lt;package&gt; of export-mesh and add-ids, --package of the others), O.ext the
    /// output, B and M the base and morph OBJ, J the bone file, R a package with the rig, G a GEOM key.
    /// </summary>
    internal static readonly (string Action, string Line, string Message)[] UsageCases =
    [
        // export-mesh
        ("export-mesh", "P|O.obj|G|--mirror", "option --mirror is not used by 'morph export-mesh'"),
        ("export-mesh", "P|O.obj|G|--names|", "--names is empty"),
        ("export-mesh", "P|O.obj", "'morph export-mesh' needs <package>"),
        ("export-mesh", "P|O.txt|G", "must end in .obj or .ms3d"),
        ("export-mesh", "P|O.ms3d|G|--rig|auRig|--rigs|R|--no-vertex-ids", "--no-vertex-ids is for an OBJ file"),
        ("export-mesh", "P|O.ms3d|G", "an MS3D file needs --rig"),
        ("export-mesh", "P|O.obj|G|--rig|auRig", "--rig is for an MS3D file"),
        ("export-mesh", "P|O.obj|G|--rigs|R", "--rigs is read only with --rig"),
        ("export-mesh", "P|O.ms3d|G|--rig|" + Stbl, "is not a rig key"),
        ("export-mesh", "P|O.obj|G+", "has an empty key"),
        ("export-mesh", "P|O.obj|nokey", "invalid resource key"),
        ("export-mesh", "P|O.obj|" + Stbl, "is not a GEOM key"),
        ("export-mesh", "P|O.obj|G|G|G|G|G", "5 groups need --names"),
        ("export-mesh", "P|O.obj|G|--names|a,b", "--names gives 2 names for 1 groups"),
        ("export-mesh", "P|O.obj|G|--names|a b", "--names: "),
        ("export-mesh", "P|O.obj|", "argument 3 of 'morph export-mesh' is empty"),
        ("export-mesh", "P|O.obj|G|G|--names|a,", "--names: The name of group 2 is empty"),
        ("export-mesh", "P|O.obj|G|G|--names|a,a", "need different names"),
        ("export-mesh", "P|O.ms3d|G|--rig|auRig|--names|" + new string('n', 33), "--names: "),
        ("export-mesh", "P|O.obj|G|--uv-set|x", "--uv-set must be a whole number"),
        ("export-mesh", "P|O.ms3d|G|--rig|auRig|--rigs|,", "--rigs names no path"),
        // add-ids
        ("add-ids", "P|G|--output|O.package|--mirror", "option --mirror is not used by 'morph add-ids'"),
        ("add-ids", "P|G|--output|O.package|--start|", "--start is empty"),
        ("add-ids", "P|--output|O.package", "'morph add-ids' needs <package> <key>"),
        ("add-ids", "P|nokey|--output|O.package", "invalid resource key"),
        ("add-ids", "P|" + Stbl + "|--output|O.package", "is not a GEOM key"),
        ("add-ids", "P|G|G|--output|O.package", "is given more than once"),
        ("add-ids", "P|G", "'morph add-ids' needs --output"),
        ("add-ids", "P|G|--output|O.package|--start|-1", "--start must be a whole number"),
        ("add-ids", "P||--output|O.package", "argument 2 of 'morph add-ids' is empty"),
        // bgeo
        ("bgeo", "B|M|--name|n|--output|O.package|--package|P|--rig|auRig", "option --rig is not used by 'morph bgeo'"),
        ("bgeo", "B|M|--name||--output|O.package|--package|P", "--name is empty"),
        ("bgeo", "B|--name|n|--output|O.package|--package|P", "'morph bgeo' needs <base mesh>"),
        ("bgeo", "B|M|--name|n|--key|067CAA11:00000000:0000000000000001|--output|O.package|--package|P", "give --name or --key, not both"),
        ("bgeo", "B|M|--output|O.package|--package|P", "'morph bgeo' needs --name <name> or --key <key>"),
        ("bgeo", "B|M|--key|" + Stbl + "|--output|O.package|--package|P", "is not a blend geometry key"),
        ("bgeo", "B|M|--key|nokey|--output|O.package|--package|P", "invalid resource key"),
        ("bgeo", "B|M|--name|\u00e9|--output|O.package|--package|P", "--name: "),
        ("bgeo", "B|M|--name|n|--package|P", "'morph bgeo' needs --output"),
        ("bgeo", "B||--name|n|--output|O.package|--package|P", "argument 2 of 'morph bgeo' is empty"),
        // dmap
        ("dmap", "B|M|--name|n|--output|O.package|--package|P|--mirror", "option --mirror is not used by 'morph dmap'"),
        ("dmap", "B|M|--name|n|--output|O.package|--package|P|--species|", "--species is empty"),
        ("dmap", "B|--name|n|--output|O.package|--package|P", "'morph dmap' needs <base.obj>"),
        ("dmap", "B|M|--name|n|--shape-key|DB43E069:00000000:0000000000000001|--output|O.package|--package|P", "give --name or --shape-key and --normals-key, not both"),
        ("dmap", "B|M|--shape-key|DB43E069:00000000:0000000000000001|--output|O.package|--package|P", "'morph dmap' needs --name <name>, or both"),
        ("dmap", "B|M|--shape-key|" + Stbl + "|--normals-key|DB43E069:00000000:0000000000000002|--output|O.package|--package|P", "is not a deformer map key"),
        ("dmap", "B|M|--shape-key|DB43E069:00000000:0000000000000001|--normals-key|DB43E069:00000000:0000000000000001|--output|O.package|--package|P", "are the same key"),
        ("dmap", "B|M|--name|\u00e9|--output|O.package|--package|P", "--name: "),
        ("dmap", "B|M|--name|n|--package|P", "'morph dmap' needs --output"),
        ("dmap", "B|M|--name|n|--output|O.package|--package|P|--robe-base|B", "give both --robe-base and --robe-morph"),
        ("dmap", "B|M|--name|n|--output|O.package|--package|P|--robe-base|B|--robe-morph|M|--no-robe-copy-of-skin", "--no-robe-copy-of-skin is for maps"),
        ("dmap", "B|M|--name|n|--output|O.package|--package|P|--species|Fish", "--species: 'Fish' is not a name"),
        ("dmap", "B|M|--name|n|--output|O.package|--package|P|--age-gender|Adult,Old", "--age-gender: 'Old' is not a name"),
        ("dmap", "B|M|--name|n|--output|O.package|--package|P|--physique|Round", "--physique: 'Round' is not a name"),
        ("dmap", "B|M|--name|n|--output|O.package|--package|P|--size|huge", "--size must be draft or final"),
        ("dmap", "B||--name|n|--output|O.package|--package|P", "argument 2 of 'morph dmap' is empty"),
        // bonedelta
        ("bonedelta", "J|--name|n|--output|O.package|--package|P|--rig|auRig|--rigs|R|--mirror", "option --mirror is not used by 'morph bonedelta'"),
        ("bonedelta", "J|--name|n|--output|O.package|--package|P|--rig|auRig|--rigs|R|--unit|", "--unit is empty"),
        ("bonedelta", "J|J|--name|n|--output|O.package|--package|P|--rig|auRig|--rigs|R", "'morph bonedelta' needs <edits.json>"),
        ("bonedelta", "J|--name|n|--key|0355E0A6:00000000:0000000000000001|--output|O.package|--package|P|--rig|auRig|--rigs|R", "give --name or --key, not both"),
        ("bonedelta", "J|--output|O.package|--package|P|--rig|auRig|--rigs|R", "'morph bonedelta' needs --name <name> or --key <key>"),
        ("bonedelta", "J|--key|" + Stbl + "|--output|O.package|--package|P|--rig|auRig|--rigs|R", "is not a BOND key"),
        ("bonedelta", "J|--name|\u00e9|--output|O.package|--package|P|--rig|auRig|--rigs|R", "--name: "),
        ("bonedelta", "J|--name|n|--package|P|--rig|auRig|--rigs|R", "'morph bonedelta' needs --output"),
        ("bonedelta", "J|--name|n|--output|O.package|--package|P|--rig|auRig|--rigs|R|--unit|turns", "--unit must be degrees or radians"),
        ("bonedelta", "J|--name|n|--output|O.package|--package|P|--rig|auRig|--rigs|R|--space|world", "--space must be local or global"),
        ("bonedelta", "J|--name|n|--output|O.package|--package|P", "--space global (the default"),
        ("bonedelta", "J|--name|n|--output|O.package|--package|P|--rig|auRig|--rigs|R|--space|local", "--rig is for --space global"),
        ("bonedelta", "J|--name|n|--space|local|--rigs|R|--output|O.package|--package|P", "--rigs is read only with --rig"),
        ("bonedelta", "J|--name|n|--output|O.package|--package|P|--rig|" + Stbl, "is not a rig key"),
        ("bonedelta", "J|--name|n|--output|O.package|--package|P|--rig|auRig|--rigs|,", "--rigs names no path"),
        ("bonedelta", "|--name|n|--output|O.package|--package|P|--rig|auRig|--rigs|R", "argument 1 of 'morph bonedelta' is empty"),
    ];

    /// <summary>The run failures that the table puts together with each usage error.</summary>
    internal static readonly string[] Failures =
        ["none", "output-exists", "output-folder-missing", "input-missing", "package-missing", "package-invalid"];

    /// <summary>The token of the input file of each action: the file that the action reads first.</summary>
    private static string InputToken(string action) => action switch
    {
        "export-mesh" or "add-ids" => "P",
        "bgeo" or "dmap" => "B",
        _ => "J",
    };

    /// <summary>
    /// The combinations of the table. A failure that the command line cannot have is left out: a line with no
    /// output (the usage error is the missing --output) has no output failure, and export-mesh and add-ids have no
    /// --package (their &lt;package&gt; is the input, so "input-missing" is the case of a missing package).
    /// </summary>
    internal static IEnumerable<(int Case, string Failure)> Combinations()
    {
        for (int c = 0; c < UsageCases.Length; c++)
        {
            var (action, line, _) = UsageCases[c];
            var tokens = line.Split('|');
            foreach (var failure in Failures)
            {
                bool hasOutput = tokens.Any(t => t.StartsWith("O.", StringComparison.Ordinal));
                bool hasPackageOption = tokens.Contains("--package");
                bool possible = failure switch
                {
                    "output-exists" or "output-folder-missing" => hasOutput,
                    "input-missing" => tokens.Contains(InputToken(action)),
                    "package-missing" => hasPackageOption,
                    "package-invalid" => tokens.Contains("P"),
                    _ => true,
                };
                if (possible)
                    yield return (c, failure);
            }
        }
    }

    /// <summary>
    /// A call that uses the file system or reads a file, which the first phase must not make. Decided for each form:
    /// File, Directory, DriveInfo, FileInfo, DirectoryInfo, the streams and readers and <c>Path.Exists</c> touch the
    /// file system. The game locator (<c>GameInstallLocator</c>, <c>FindGame</c>, <c>NoGameFolder...</c>) reads the
    /// environment, the Steam library and folders. <c>Path.GetFullPath</c> and <c>Environment.CurrentDirectory</c> read
    /// no file but use the working directory, a state of the process: the parse phase must give the same result in
    /// any folder, so they are listed too. <c>Path.GetExtension</c> only reads the text, so it is allowed.
    /// </summary>
    [GeneratedRegex(@"\b(File|Directory|DriveInfo|FileStream|FileInfo|DirectoryInfo|StreamReader|StreamWriter|OutputFiles|PackageFiles|DbpfPackage|FileIdentity|LimitedFile|TemporaryFile|GameInstallLocator)\s*\.|\bnew\s+(FileStream|FileInfo|DirectoryInfo|DriveInfo|StreamReader|StreamWriter|BinaryReader|BinaryWriter)\b|\bPath\s*\.\s*(GetFullPath|Exists)\b|\bEnvironment\s*\.\s*(CurrentDirectory|GetFolderPath)\b|\b(CheckListPaths|CheckOutputNotRead|PackageSources|GameInstallLocator|FindGame|NoGameFolder\w*)\b|\bawait\b")]
    private static partial Regex FileSystemUse();

    [Fact]
    public void TheParsePhase_UsesNoFileSystem()
    {
        string file = Path.Combine(SourceRoot(), "src", "TS4Tools.Cli", "Commands", "MorphCommandLine.cs");
        var lines = File.ReadAllLines(file);
        lines.Should().Contain(l => l.Contains("internal static Request Parse(ParsedArgs args, CliContext context)", StringComparison.Ordinal));
        List<string> violations = [];
        for (int i = 0; i < lines.Length; i++)
        {
            string code = lines[i].Trim();
            if (code.StartsWith("//", StringComparison.Ordinal))
                continue;
            if (FileSystemUse().IsMatch(code))
                violations.Add($"{i + 1}: {code}");
        }
        violations.Should().BeEmpty("the first phase of 'morph' (MorphCommandLine.cs) touches no file, so that a usage error comes first");
    }

    /// <summary>A call of the form <c>Class.Method(</c>, with an optional list of type arguments.</summary>
    [GeneratedRegex(@"\b([A-Z]\w*\.\w+)\s*(?:<[^>()]*>)?\s*\(")]
    private static partial Regex QualifiedCall();

    /// <summary>
    /// The calls of the parse phase to code outside MorphCommandLine.cs. Each one was read and touches no file: it
    /// works on text, numbers or names only. A new call fails the test until a reader checks the called code and adds
    /// it here. Calls on a variable that starts with a lower-case letter (<c>args.Get</c>) are not matched: they go to
    /// <c>ParsedArgs</c>, which holds the text of the command line.
    /// </summary>
    private static readonly string[] AllowedCalls =
    [
        "ActionOptions.TryGetValue", "BoneDeltaBuilder.InstanceOf", "Enum.GetValues", "Flags.Concat",
        "GeomMeshExporter.CheckGroupNames", "KeyFormat.Compact", "KeyFormat.Hex32", "KeyFormat.ParseKey",
        "MessageText.Printable", "MorphNames.Check", "PackageSearch.CheckListNamesPath", "PackageSearch.ParseRig",
        "Path.GetExtension", "Redactor.Redact",
    ];

    [Fact]
    public void TheParsePhase_CallsOnlyHelpersThatTouchNoFile()
    {
        string file = Path.Combine(SourceRoot(), "src", "TS4Tools.Cli", "Commands", "MorphCommandLine.cs");
        List<string> unknown = [];
        foreach (var (line, index) in File.ReadAllLines(file).Select((l, i) => (l.Trim(), i)))
        {
            if (line.StartsWith("//", StringComparison.Ordinal))
                continue;
            foreach (Match call in QualifiedCall().Matches(line))
            {
                if (!AllowedCalls.Contains(call.Groups[1].Value))
                    unknown.Add($"{index + 1}: {call.Groups[1].Value}");
            }
        }
        unknown.Should().BeEmpty("a call of the parse phase to code of another class must be on the list of calls that were read and touch no file");
    }

    [Theory]
    [InlineData("KeyFormat.ParseKey(text)", "KeyFormat.ParseKey")]
    [InlineData("Enum.GetValues<Physiques>()", "Enum.GetValues")]
    [InlineData("var x = Helper.Read (y);", "Helper.Read")]
    public void QualifiedCall_FindsEachForm(string line, string expected) =>
        QualifiedCall().Match(line).Groups[1].Value.Should().Be(expected);

    [Theory]
    [InlineData("if (File.Exists(output))", true)]
    [InlineData("OutputFiles.CheckOutput(output, args, context, 1);", true)]
    [InlineData("PackageSearch.CheckListPaths(args, \"--rigs\");", true)]
    [InlineData("var x = await ReadAsync();", true)]
    [InlineData("if (Path.Exists(output))", true)]
    [InlineData("var game = GameInstallLocator.Find();", true)]
    [InlineData("var game = context.FindGame?.Invoke();", true)]
    [InlineData("throw new CliException(PackageSearch.NoGameFolderHere());", true)]
    [InlineData("var info = new FileInfo(output);", true)]
    [InlineData("var info = new DirectoryInfo(output);", true)]
    [InlineData("using var s = new FileStream(output, FileMode.Open);", true)]
    [InlineData("using var r = new StreamReader(output);", true)]
    [InlineData("string full = Path.GetFullPath(output);", true)]
    [InlineData("string here = Environment.CurrentDirectory;", true)]
    [InlineData("var sources = new PackageSources(find, context);", true)]
    [InlineData("PackageSearch.CheckOutputNotRead(output, inputs, args, sources);", true)]
    [InlineData("PackageSearch.CheckListNamesPath(args, \"--rigs\");", false)]
    [InlineData("bool ms3d = Path.GetExtension(output).ToLowerInvariant() switch", false)]
    public void FileSystemUse_FindsEachForm(string line, bool found) => FileSystemUse().IsMatch(line).Should().Be(found);

    private static string SourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "src", "TS4Tools.Cli", "CliApp.cs")))
                return dir.FullName;
        }
        Assert.Fail($"no folder above {AppContext.BaseDirectory} holds src/TS4Tools.Cli; this test reads the sources and must run from a checkout");
        return string.Empty;
    }

    [Fact]
    public void TheTable_HasEveryCombination()
    {
        UsageCases.Length.Should().Be(72);
        UsageCases.GroupBy(c => c.Action).Select(g => g.Count()).Should().Equal(21, 9, 10, 16, 16);
        Combinations().Count().Should().Be(393);
    }

    [Fact]
    public async Task EveryUsageError_WithEveryRunFailure_GivesExitCode2AndTheUsageMessage()
    {
        using var scratch = new Scratch();
        string package = await MorphCommandTests.GeomPackageAsync(scratch.PathOf("g.package"), (Geom, GeomTestMesh.Triangle()));
        var (baseObj, morphObj) = MorphCommandTests.DmapPair(scratch);
        string json = MorphCommandTests.WriteJson(scratch, """{ "bones": [ { "bone": "b__Head__" } ] }""");
        string rigs = await TestPackages.CreateAsync(scratch.PathOf("r.package"), [new(MorphRigs.GetRigKey("auRig"), TestRig.Create().Data.ToArray())]);
        string notAPackage = scratch.PathOf("not.package");
        File.WriteAllText(notAPackage, "no package");

        List<string> disagreements = [];
        var baseline = new Dictionary<int, string>();
        int run = 0;
        foreach (var (c, failure) in Combinations())
        {
            var (action, line, message) = UsageCases[c];
            run++;
            string outputFolder = failure == "output-folder-missing" ? scratch.PathOf("missing" + run) : scratch.Root;
            string input = InputToken(action);
            string[] args =
            [
                "morph", action, .. line.Split('|').Select(t => t switch
                {
                    "P" when failure == "package-invalid" => notAPackage,
                    "P" when failure == "package-missing" || (failure == "input-missing" && input == "P") => scratch.PathOf("absent.package"),
                    "P" => package,
                    "B" when failure == "input-missing" => scratch.PathOf("absent.obj"),
                    "B" => baseObj,
                    "M" => morphObj,
                    "J" when failure == "input-missing" => scratch.PathOf("absent.json"),
                    "J" => json,
                    "R" => rigs,
                    "G" => KeyFormat.Compact(Geom),
                    "G+" => KeyFormat.Compact(Geom) + "+",
                    _ when t.StartsWith("O.", StringComparison.Ordinal) => Path.Combine(outputFolder, "o" + run + t[1..]),
                    _ => t,
                }),
            ];
            string? output = args.FirstOrDefault(a => a.StartsWith(outputFolder, StringComparison.Ordinal)
                                                      && Path.GetFileName(a).StartsWith("o" + run, StringComparison.Ordinal));
            if (failure == "output-exists")
                File.WriteAllText(output!, "an existing output");

            var result = await CliRunner.RunAsync(args);

            var lines = result.Err.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            // The output path differs in each run (and the extension rule quotes it), so it is compared as a token.
            string first = lines.Length == 0 ? "" : output is null ? lines[0] : lines[0].Replace(output, "<output>", StringComparison.Ordinal);
            string where = $"{action} [{line}] with {failure}: exit {result.ExitCode}, {ControlText.Shown(result.Err.Trim())}";
            if (failure == "none")
            {
                baseline[c] = first;
                if (!first.StartsWith("error: ", StringComparison.Ordinal) || !first.Contains(message, StringComparison.Ordinal))
                    disagreements.Add($"{where} (the message does not hold '{message}')");
            }
            if (result.ExitCode != ExitCodes.Usage)
                disagreements.Add(where);
            else if (first != baseline[c])
                disagreements.Add($"{where} (the usage error alone gives '{baseline[c]}')");
            else if (lines.Length != 2 || lines[1] != "Run 'ts4tools --help' for usage.")
                disagreements.Add($"{where} (not the two lines of a usage error)");
            if (failure != "output-exists" && output is not null && File.Exists(output))
                disagreements.Add($"{where} (the output was written)");
        }

        run.Should().Be(393);
        disagreements.Should().BeEmpty($"{disagreements.Count} of {run} combinations disagree:{Environment.NewLine}{string.Join(Environment.NewLine, disagreements)}");
    }
}
