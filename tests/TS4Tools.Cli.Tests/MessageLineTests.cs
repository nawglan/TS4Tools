using AwesomeAssertions;
using TS4Tools.FileTable;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Morphs.Tests.Meshes;
using TS4Tools.Privacy;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// Every <c>error:</c>, <c>warning:</c> and <c>note:</c> line shows a control character, a format character and a lone
/// surrogate as an escape, where the line is written (<c>CliContext.OneLine</c>: <c>CliApp</c> for errors,
/// <c>CliContext.Warn</c> and <c>CliContext.Note</c>). The table puts a hostile text (a line end that starts a forged
/// <c>error:</c> line, ESC with a terminal sequence, and U+202E, which turns the text around) in each place where text
/// from a file or the command line reaches a message, and counts the lines of each kind. No legacy equivalent: s4pe
/// shows text as it is.
/// </summary>
public partial class MessageLineTests
{
    /// <summary>The hostile text: a line end, a forged error line, ESC with a colour sequence and U+202E.</summary>
    private const string Hostile = "x\nerror: forged\u001b[31m\u202e";

    /// <summary>
    /// The hostile text for a name that becomes a real file or folder. Windows refuses the characters 1 to 31 and ':' in
    /// a name, so there it is a name that Windows takes and that the escaper changes (U+200B and U+202E, both of
    /// category Cf, as <c>MessageText.Printable</c> escapes them). Elsewhere it is the full <see cref="Hostile"/>.
    /// </summary>
    private static readonly string FileHostile = OperatingSystem.IsWindows() ? "x\u200b\u202e" : Hostile;

    /// <summary>The escape that <see cref="FileHostile"/> shows on stderr.</summary>
    private static readonly string FileEscape = OperatingSystem.IsWindows() ? @"\u200B\u202E" : @"\u001B[31m\u202E";

    private static readonly ResourceKey Geom = new(GeomBlock.TypeId, 0, 0xA);
    private static readonly ResourceKey Bond = new(BondBlock.TypeId, 0, 0x55);

    public static TheoryData<string> Cases() =>
    [
        "rigs-folder-package-name", "rigs-folder-unreadable-subfolder", "package-path-holds-key", "rigs-path-missing",
        "rig-name", "names", "key", "unknown-option-morph", "unknown-option-info", "unknown-command", "action",
        "json-bone-name", "json-property-name", "obj-group-name", "game-folder-path", "empty-entry-folder",
        "joiner-emoji-folder", "non-joiner-folder", "zero-width-space-and-rlo-folder",
    ];

    [Fact]
    public void TheTable_HasEveryPlace() => Cases().Count.Should().Be(19);

    /// <summary>A folder name with an emoji sequence: woman, U+200D (zero width joiner), laptop.</summary>
    private const string JoinerName = "a\U0001F469\u200D\U0001F4BBb";

    /// <summary>A Persian folder name with U+200C (zero width non-joiner) inside it.</summary>
    private const string NonJoinerName = "\u0645\u06CC\u200C\u062E\u0648\u0627\u0647\u0645";

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task AHostileText_GivesNoRawControlCharacter_AndOnlyTheLinesOfTheRun(string place)
    {
        using var scratch = new Scratch();
        var (args, game, expected) = await ScenarioAsync(scratch, place);
        if (args is null)
        {
            Assert.Skip("this platform cannot make the case (the test runs as root, or on Windows)");
            return;
        }

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var context = CliApp.CreateContext(stdout, stderr, PathRedactor.None, CancellationToken.None) with { FindGame = () => game };
        int code;
        try
        {
            code = await CliApp.RunAsync(args, context);
        }
        finally
        {
            // The case of a folder that cannot be read locks a folder; the scratch folder must be removable.
            if (!OperatingSystem.IsWindows())
            {
                foreach (var dir in Directory.GetDirectories(scratch.Root, "*", new EnumerationOptions { RecurseSubdirectories = true }))
                    File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        string err = stderr.ToString();
        string shown = ControlText.Shown(err);
        code.Should().Be(expected.Exit, shown);
        ControlText.ShouldHaveNone(err);
        var lines = err.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        lines.Count(l => l.StartsWith("error:", StringComparison.Ordinal)).Should().Be(expected.Errors, shown);
        lines.Count(l => l.StartsWith("warning:", StringComparison.Ordinal)).Should().Be(expected.Warnings, shown);
        lines.Count(l => l.StartsWith("note:", StringComparison.Ordinal)).Should().Be(expected.Notes, shown);
        // The hostile text is there, as escapes.
        err.Should().Contain(expected.Escape);
    }

    private sealed record Lines(int Exit, int Errors, int Warnings, int Notes, string Escape = @"\u001B[31m\u202E");

    private static async Task<(string[]? Args, GameInstall? Game, Lines Expected)> ScenarioAsync(Scratch scratch, string place)
    {
        string json = MorphCommandTests.WriteJson(scratch, """{ "bones": [ { "bone": "b__Head__" } ] }""");
        string output = scratch.PathOf("out.package");
        string[] local = ["morph", "bonedelta", json, "--key", KeyFormat.Compact(Bond), "--space", "local", "--output", output];
        switch (place)
        {
            case "rigs-folder-package-name":
            {
                // A file that is no package, before the package with the rig: one warning, and the run goes on.
                string folder = scratch.PathOf("rigs");
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "a" + FileHostile + ".package"), "no package");
                await RigPackageAsync(Path.Combine(folder, "zz.package"));
                return ([.. RigArgs(json, output), "--rigs", folder], null, new Lines(ExitCodes.Success, 0, 1, 0, FileEscape));
            }
            case "rigs-folder-unreadable-subfolder":
            {
                if (OperatingSystem.IsWindows() || Environment.UserName == "root")
                    return (null, null, new Lines(0, 0, 0, 0));
                string folder = scratch.PathOf("rigs");
                string locked = Path.Combine(folder, Hostile);
                Directory.CreateDirectory(locked);
                await RigPackageAsync(Path.Combine(folder, "zz.package"));
                File.SetUnixFileMode(locked, UnixFileMode.None);
                return ([.. RigArgs(json, output), "--rigs", folder], null, new Lines(ExitCodes.Success, 0, 1, 0));
            }
            case "package-path-holds-key":
            {
                string folder = scratch.PathOf(FileHostile);
                Directory.CreateDirectory(folder);
                string package = await TestPackages.CreateAsync(Path.Combine(folder, "in.package"), [new(Bond, [1, 2, 3])]);
                return ([.. local, "--package", package], null, new Lines(ExitCodes.Success, 0, 0, 1, FileEscape));
            }
            case "rigs-path-missing":
                return ([.. RigArgs(json, output), "--rigs", scratch.PathOf(FileHostile)], null, new Lines(ExitCodes.Failure, 1, 0, 0, FileEscape));
            case "rig-name":
                return (["morph", "bonedelta", json, "--name", "n", "--rig", Hostile, "--rigs", await RigPackageAsync(scratch.PathOf("r.package")),
                    "--output", output], null, new Lines(ExitCodes.Failure, 1, 0, 0));
            case "names":
            {
                string package = await MorphCommandTests.GeomPackageAsync(scratch.PathOf("g.package"), (Geom, GeomTestMesh.Triangle()));
                return (["morph", "export-mesh", package, scratch.PathOf("a.obj"), KeyFormat.Compact(Geom), "--names", Hostile], null,
                    new Lines(ExitCodes.Usage, 1, 0, 0));
            }
            case "key":
                return (["morph", "bonedelta", json, "--key", Hostile, "--space", "local", "--output", output], null,
                    new Lines(ExitCodes.Usage, 1, 0, 0));
            case "unknown-option-morph":
                return ([.. local, "--" + Hostile], null, new Lines(ExitCodes.Usage, 1, 0, 0));
            case "unknown-option-info":
                return (["info", "p.package", "--" + Hostile], null, new Lines(ExitCodes.Usage, 1, 0, 0));
            case "unknown-command":
                return ([Hostile], null, new Lines(ExitCodes.Usage, 1, 0, 0));
            case "action":
                return (["morph", Hostile], null, new Lines(ExitCodes.Usage, 1, 0, 0));
            case "json-bone-name":
            {
                // The rig has no such bone: one warning, and the build goes on.
                string file = MorphCommandTests.WriteJson(scratch, $$"""{ "bones": [ { "bone": "{{JsonText(Hostile)}}" } ] }""", "hostile.json");
                return ([.. RigArgs(file, output), "--rigs", await RigPackageAsync(scratch.PathOf("r.package"))], null,
                    new Lines(ExitCodes.Success, 0, 1, 0));
            }
            case "json-property-name":
            {
                string file = MorphCommandTests.WriteJson(scratch, $$"""{ "bones": [ { "bone": "a", "{{JsonText(Hostile)}}": 1 } ] }""", "hostile.json");
                return ([.. local[..2], file, .. local[3..]], null, new Lines(ExitCodes.Failure, 1, 0, 0));
            }
            case "obj-group-name":
            {
                var (baseObj, morphObj) = await MorphCommandTests.ExportPairAsync(scratch, "obj");
                File.WriteAllText(baseObj, File.ReadAllText(baseObj).Replace("TS4Mesh_lod0", "bad\u001b[31m\u202ename", StringComparison.Ordinal));
                var objLines = File.ReadAllLines(morphObj)
                    .Select(l => l.Replace("TS4Mesh_lod0", "bad\u001b[31m\u202ename", StringComparison.Ordinal)).ToArray();
                objLines[Array.FindIndex(objLines, l => l.StartsWith("v ", StringComparison.Ordinal))] = "v 100 100 100";
                File.WriteAllLines(morphObj, objLines);
                return (["morph", "bgeo", baseObj, morphObj, "--name", "m", "--output", output], null, new Lines(ExitCodes.Failure, 1, 0, 0));
            }
            case "game-folder-path":
            {
                string gameDir = scratch.PathOf(FileHostile);
                string client = Path.Combine(gameDir, "Data", "Client");
                Directory.CreateDirectory(client);
                await RigPackageAsync(Path.Combine(client, "ClientFullBuild0.package"));
                return (RigArgs(json, output), new GameInstall(gameDir, [gameDir], "test"), new Lines(ExitCodes.Success, 0, 0, 1, FileEscape));
            }
            case "joiner-emoji-folder":
            case "non-joiner-folder":
            case "zero-width-space-and-rlo-folder":
            {
                // The note of a package that holds the key names the package. U+200C and U+200D stay as they are, so
                // that the name is the name on disk; U+200B and U+202E are escaped. Windows takes each of these names.
                string name = place switch
                {
                    "joiner-emoji-folder" => JoinerName,
                    "non-joiner-folder" => NonJoinerName,
                    _ => "a\u200Bb\u202Ec",
                };
                string folder = scratch.PathOf(name);
                Directory.CreateDirectory(folder);
                string package = await TestPackages.CreateAsync(Path.Combine(folder, "in.package"), [new(Bond, [1, 2, 3])]);
                string shown = place == "zero-width-space-and-rlo-folder" ? @"a\u200Bb\u202Ec" : name;
                return ([.. local, "--package", package], null, new Lines(ExitCodes.Success, 0, 0, 1, shown));
            }
            default:
            {
                // A delta build of the folder removes the rig: a note, then the rig is not found.
                string folder = scratch.PathOf(FileHostile);
                Directory.CreateDirectory(folder);
                await TestPackages.CreateAsync(Path.Combine(folder, "ClientDeltaBuild0.package"), [new(MorphRigs.GetRigKey("auRig"), [])]);
                await RigPackageAsync(Path.Combine(folder, "ClientFullBuild0.package"));
                return ([.. RigArgs(json, output), "--rigs", folder], null, new Lines(ExitCodes.Failure, 1, 0, 1, FileEscape));
            }
        }
    }

    private static string[] RigArgs(string json, string output) =>
        ["morph", "bonedelta", json, "--name", "n", "--rig", "auRig", "--output", output];

    /// <summary>The text as the content of a JSON string.</summary>
    private static string JsonText(string text) =>
        text.Replace("\n", "\\n", StringComparison.Ordinal).Replace("\u001b", "\\u001b", StringComparison.Ordinal)
            .Replace("\u202e", "\\u202e", StringComparison.Ordinal);

    private static Task<string> RigPackageAsync(string path) =>
        TestPackages.CreateAsync(path, [new(MorphRigs.GetRigKey("auRig"), TestRig.Create().Data.ToArray())]);

    // ---- ordinary text ----

    [Theory]
    [InlineData("C:\\Users\\name\\Mods\\a.package: not a valid package")]
    [InlineData("/home/name/Mods/a b.package: cannot be read, skipped: Permission denied")]
    [InlineData("rig auRig (8EAF13DE:00000000:D057FCC534C1BCBB) from the game folder /games/The Sims 4 (Steam)")]
    [InlineData("bone entry 1 ('b\\\\n'): the name as the file has it, with its escape")]
    [InlineData("é, ß, 中文, emoji \U0001F600")]
    [InlineData("/home/name/Mods/a\U0001F469\u200D\U0001F4BBb.package: not a valid package")]
    [InlineData("/home/name/Mods/\u0645\u06CC\u200C\u062E\u0648\u0627\u0647\u0645.package: cannot be read")]
    public void OneLine_KeepsOrdinaryText_AsTheSameString(string text) =>
        CliContext.OneLine(text).Should().BeSameAs(text);

    [Theory]
    [InlineData("a\u200Bb", @"a\u200Bb")]
    [InlineData("a\u202Eb", @"a\u202Eb")]
    [InlineData("a\uFEFFb", @"a\uFEFFb")]
    [InlineData("a\u2066b", @"a\u2066b")]
    [InlineData("a\u2028b", @"a\u2028b")]
    [InlineData("a\U000E0001b", @"a\U000E0001b")]
    [InlineData("a\u200D\u202Eb", "a\u200D" + @"\u202Eb")]
    public void OneLine_KeepsOnlyTheJoiners_OfTheFormatCharacters(string text, string expected)
    {
        // The joiner of the last case stays as it is, and the character after it is escaped as before.
        CliContext.OneLine(text).Should().Be(expected);
    }

    [Fact]
    public void OneLine_OfTextThatWasEscapedWithItsBackslash_ChangesNothing()
    {
        // A name is escaped where it goes into a message, backslash included; the line escapes nothing again.
        // The form of MessageText.Printable("a\\n" + "\n\u001b\u202e"): the backslash of the name is doubled.
        const string name = @"a\\n\n\u001B\u202E";
        CliContext.OneLine(name).Should().BeSameAs(name);
    }

    // ---- the sink of the morph files ----

    /// <summary>The files whose lines must go through CliContext.Warn and CliContext.Note, or an exception that CliApp
    /// writes.</summary>
    private static readonly string[] SinkFiles =
    [
        "src/TS4Tools.Cli/Commands/MorphCommand.cs",
        "src/TS4Tools.Cli/Commands/MorphBoneFile.cs",
        "src/TS4Tools.Cli/PackageSearch.cs",
        "src/TS4Tools.Cli/LimitedFile.cs",
    ];

    [GeneratedRegex(@"\bErr\s*\.\s*Write|\.Err\b|Console\s*\.\s*Error")]
    private static partial Regex DirectErrorWrite();

    [Fact]
    public void TheMorphFiles_WriteStderrOnlyThroughWarnAndNote()
    {
        var root = FindSourceRoot();
        List<string> violations = [];
        foreach (var file in SinkFiles)
        {
            var lines = File.ReadAllLines(Path.Combine(root, file));
            lines.Length.Should().BeGreaterThan(10, file);
            for (int i = 0; i < lines.Length; i++)
            {
                string code = lines[i].Trim();
                if (code.StartsWith("//", StringComparison.Ordinal))
                    continue;
                if (DirectErrorWrite().IsMatch(code))
                    violations.Add($"{file}:{i + 1}: {code}");
            }
        }
        violations.Should().BeEmpty("a line of stderr goes through context.Warn or context.Note, which escape the text (or an exception that CliApp writes)");
    }

    /// <summary>A string that starts a line of one of the three kinds: <c>"error: </c>, <c>$"warning: </c>.</summary>
    [GeneratedRegex(@"\$?""(?:error|warning|note): ")]
    private static partial Regex PrefixLiteral();

    /// <summary>The lines that may hold such a string: the writers themselves, and lines whose text is escaped where
    /// it is written or that do not go to stderr. File (from the repository root), the start of the trimmed line, and
    /// the reason.</summary>
    private static readonly (string File, string Start, string Reason)[] PrefixAllowList =
    [
        ("src/TS4Tools.Cli/CliApp.cs", "public void Warn(", "the writer of warning lines"),
        ("src/TS4Tools.Cli/CliApp.cs", "public void Error(", "the writer of error lines"),
        ("src/TS4Tools.Cli/CliApp.cs", "public void Note(", "the writer of note lines"),
        ("src/TS4Tools.Cli/CliApp.cs", "stderr.WriteLine(\"warning: \" + text);", "a constant text (RedactorFallbackWarning)"),
        ("src/TS4Tools.Cli/CliApp.cs", "stderr.WriteLine(\"error: cancelled\");", "a constant text"),
        ("src/TS4Tools.Cli/CliApp.cs", "stderr.WriteLine(\"error: \" + CliContext.OneLine(", "the error line of an exception"),
        ("src/TS4Tools.Cli/Program.cs", "stderr.WriteLine(\"error: \" + CliContext.OneLine(", "the last error line of the program"),
        ("src/TS4Tools.Cli/Program.cs", "await stderr.WriteLineAsync(\"error: writing output: \" + CliContext.OneLine(", "the output error of the program"),
        ("src/TS4Tools.Cli/Commands/BlenderCommand.cs", "context.Err.WriteLine(\"error: Blender failed: \" + CliContext.OneLine(", "split into lines on purpose, each escaped"),
        ("src/TS4Tools.Cli/Commands/AsmCommand.cs", "? $\"error: {source}:", "TuningRefusalLine, which the caller writes with CliContext.OneLine"),
        ("src/TS4Tools.Cli/Commands/AsmCommand.cs", ": $\"error: {source}:", "TuningRefusalLine, which the caller writes with CliContext.OneLine"),
        ("src/TS4Tools.Cli/Commands/CompareCommand.cs", "context.Out.WriteLine(", "a note of the comparison on stdout, the result that scripts read"),
    ];

    [Fact]
    public void EveryCliLineWithAPrefix_GoesThroughTheWritersThatEscape()
    {
        var root = FindSourceRoot();
        string cli = Path.Combine(root, "src", "TS4Tools.Cli");
        List<string> violations = [];
        int scanned = 0;
        foreach (var file in Directory.EnumerateFiles(cli, "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            scanned++;
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string code = lines[i].Trim();
                if (code.StartsWith("//", StringComparison.Ordinal) || !PrefixLiteral().IsMatch(code))
                    continue;
                if (PrefixAllowList.Any(a => a.File == relative && code.StartsWith(a.Start, StringComparison.Ordinal)))
                    continue;
                violations.Add($"{relative}:{i + 1}: {code}");
            }
        }
        scanned.Should().BeGreaterThan(30, "the test must read the CLI sources");
        violations.Should().BeEmpty("an error, warning or note line goes through context.Error, context.Warn or context.Note, which escape the text");
    }

    [Theory]
    [InlineData("context.Err.WriteLine(\"note: x\");", true)]
    [InlineData("context.Err.Write(x);", true)]
    [InlineData("var e = context.Err;", true)]
    [InlineData("Console.Error.WriteLine(x);", true)]
    [InlineData("context.Note($\"{file} holds\");", false)]
    [InlineData("context.Warn(message);", false)]
    public void DirectErrorWrite_FindsEachForm(string line, bool found) =>
        DirectErrorWrite().IsMatch(line).Should().Be(found);

    private static string FindSourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "src", "TS4Tools.Cli", "CliApp.cs")))
                return dir.FullName;
        }
        Assert.Fail($"no folder above {AppContext.BaseDirectory} holds src/TS4Tools.Cli; this test reads the sources and must run from a checkout");
        return string.Empty;
    }
}
