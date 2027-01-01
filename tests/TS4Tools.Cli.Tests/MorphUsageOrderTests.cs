using AwesomeAssertions;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Morphs.Tests.Meshes;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// A usage error of 'morph' is found before the run touches the file system: each action parses all of its command
/// line first (<c>MorphCommandLine.Parse...</c>), and only then checks the output and reads a file. The table puts each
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
        ("dmap", "B|M|--name|n|--output|O.package|--package|P|--species|Dog|--age-gender|Infant", "Infant and Toddler are for a Human map, not for --species Dog"),
        ("dmap", "B|M|--name|n|--output|O.package|--package|P|--species|cat|--age-gender|Adult,Toddler", "Infant and Toddler are for a Human map, not for --species Cat"),
        ("dmap", "B|M|--name|n|--output|O.package|--package|P|--species|Horse|--age-gender|Infant,Toddler,Male", "Infant and Toddler are for a Human map, not for --species Horse"),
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
    /// A use of the file system or of the state of the process, which the first phase must not make. Decided for each
    /// form: File, Directory, DriveInfo, FileInfo, DirectoryInfo, the streams and readers and <c>Path.Exists</c> touch
    /// the file system. The game locator (<c>GameInstallLocator</c>, <c>FindGame</c>, <c>NoGameFolder...</c>) reads the
    /// environment, the Steam library and folders. <c>Path.GetFullPath</c> and <c>Environment.CurrentDirectory</c> read
    /// no file but use the working directory, a state of the process: the parse phase must give the same result in
    /// any folder, so they are listed too. <c>Path.GetTempFileName</c> creates a file, so it is refused.
    /// <c>Path.GetTempPath</c> reads the environment (TMPDIR or TEMP), a state of the process, as
    /// <c>Environment.GetFolderPath</c> does, so it is refused. <c>Path.GetRandomFileName</c> reads no file, but a
    /// parse phase gives the same result for the same command line, and the only use of a random name is to make a file,
    /// so it is refused. <c>Path.GetExtension</c> only reads the text, so it is allowed. The pattern runs over the
    /// whole text of <see cref="CodeOnly"/>, and white space (also a line end) is allowed before and after each
    /// '.', so a call that is split over two lines is found.
    /// </summary>
    [GeneratedRegex(@"\b(File|Directory|DriveInfo|FileStream|FileInfo|DirectoryInfo|StreamReader|StreamWriter|OutputFiles|PackageFiles|DbpfPackage|FileIdentity|LimitedFile|TemporaryFile|GameInstallLocator)\s*\.|\bnew\s+(FileStream|FileInfo|DirectoryInfo|DriveInfo|StreamReader|StreamWriter|BinaryReader|BinaryWriter)\b|\bPath\s*\.\s*(GetFullPath|Exists|GetTempFileName|GetTempPath|GetRandomFileName)\b|\bEnvironment\s*\.\s*(CurrentDirectory|GetFolderPath)\b|\b(CheckListPaths|CheckOutputNotRead|PackageSources|GameInstallLocator|FindGame|NoGameFolder\w*)\b|\bawait\b")]
    private static partial Regex FileSystemUse();

    /// <summary>The source of the parse phase, MorphCommandLine.cs.</summary>
    private static string ParsePhaseFile() => Path.Combine(SourceRoot(), "src", "TS4Tools.Cli", "Commands", "MorphCommandLine.cs");

    /// <summary>
    /// The text check of the parse phase: the tests <see cref="TheParsePhase_UsesNoFileSystem"/>,
    /// <see cref="TheParsePhase_IsAClassOfItsOwn_WithNoUsingStatic"/> and
    /// <see cref="TheParsePhase_CallsOnlyHelpersThatTouchNoFile"/> read the text of MorphCommandLine.cs. They catch an
    /// accidental call to the file system in the parse phase. They are not a proof that the phase touches no file.
    /// The check of the behavior is the table test <see cref="EveryUsageError_WithEveryRunFailure_GivesExitCode2AndTheUsageMessage"/>:
    /// it runs each usage error together with each failure of the file system and needs exit code 2 and the message of
    /// the usage error alone.
    /// <para>The text check runs over the whole text of the file after <see cref="CodeOnly"/> blanked each comment and
    /// each string and char literal, so a call that is split over two lines (<c>File</c>, a line end, <c>.ReadAllText(</c>)
    /// is found. <see cref="CodeOnly"/> fails on a raw string literal and on a preprocessor directive, because it does not
    /// read them (rows: <see cref="CodeOnly_RefusesWhatItDoesNotRead"/>, <see cref="FileSystemUse_FindsEachForm"/>,
    /// <see cref="WholeText_FindsACallThatIsSplitOverLines"/>).</para>
    /// <para>The text check does not see these, and a row of <see cref="TheTextCheck_DoesNotSeeTheseForms"/> shows
    /// each one: what a call on the list of calls does inside (the list was read once by a person, and the test does not
    /// read the called code); a call on a local value, which it judges by the name of the method only; a method that is
    /// passed as a value and not called; a member access that is no call (a property getter). It reads only MorphCommandLine.cs, so code that another file runs for the
    /// parse phase is out of its reach.</para>
    /// </summary>
    [Fact]
    public void TheParsePhase_UsesNoFileSystem()
    {
        string source = File.ReadAllText(ParsePhaseFile());
        source.Should().Contain("internal static Request Parse(ParsedArgs args, CliContext context)");
        string code = CodeOnly(source);
        FileSystemViolations(code).Should().BeEmpty("the first phase of 'morph' (MorphCommandLine.cs) touches no file, so that a usage error comes first");
    }

    /// <summary>The uses of <see cref="FileSystemUse"/> in <paramref name="code"/> (the result of
    /// <see cref="CodeOnly"/>), each with its line number and the text of the match.</summary>
    internal static List<string> FileSystemViolations(string code) =>
        [.. FileSystemUse().Matches(code).Select(m => $"{LineOf(code, m.Index)}: {Regex.Replace(m.Value, @"\s+", " ")}")];

    /// <summary>The number of the line (counted from 1) of the character at <paramref name="index"/>.</summary>
    private static int LineOf(string text, int index) => 1 + text.AsSpan(0, index).Count('\n');

    /// <summary>
    /// The parse phase is a class of its own: the file declares nothing <c>partial</c>, so it cannot add code to
    /// <c>MorphCommand</c> and it is not nested in it. A member of <c>MorphCommand</c> (<c>CheckRunOutput</c>,
    /// <c>ReadMeshFileAsync</c>) then cannot be called by its simple name: such a call does not compile, and a call
    /// with the class name is a qualified call, which <see cref="TheParsePhase_CallsOnlyHelpersThatTouchNoFile"/>
    /// checks. A <c>using static</c> would bring back simple names of another class, so the file has none.
    /// </summary>
    [Fact]
    public void TheParsePhase_IsAClassOfItsOwn_WithNoUsingStatic()
    {
        string code = CodeOnly(File.ReadAllText(ParsePhaseFile()));
        code.Should().Contain("internal static class MorphCommandLine");
        PartialOrUsingStatic().Matches(code).Select(m => m.Value).Should().BeEmpty(
            "MorphCommandLine.cs is not a part of another class and imports no members of another class");
    }

    /// <summary>The word <c>partial</c>, or a <c>using static</c> directive.</summary>
    [GeneratedRegex(@"\bpartial\b|\busing\s+static\b")]
    private static partial Regex PartialOrUsingStatic();

    /// <summary>
    /// A call whose name follows a chain of names and dots: <c>Class.Method(</c>, <c>MorphCommand.Spec.Flags.Concat(</c>,
    /// <c>args.Get(</c>, <c>string.Join(</c>, with an optional list of type arguments. The chain starts after a
    /// character that is not a letter, a digit, '_' or '.', so the whole chain is captured.
    /// </summary>
    [GeneratedRegex(@"(?<![\w.])(?<!\.\s*)((?:\w+\s*\.\s*)+\w+)\s*(?:<[^<>()]*(?:<[^<>()]*>[^<>()]*)*>)?\s*\(")]
    private static partial Regex QualifiedCall();

    /// <summary>A call of a member of the value of an expression: <c>(a ?? b).ToLowerInvariant(</c>,
    /// <c>p.Skip(3).Select(</c>, <c>x!.Trim(</c>.</summary>
    [GeneratedRegex(@"[)\]!]\s*\??\s*\.\s*(\w+)\s*(?:<[^<>()]*(?:<[^<>()]*>[^<>()]*)*>)?\s*\(")]
    private static partial Regex MemberCallOnValue();

    /// <summary>A call by a simple name, <c>Method(</c> or <c>Method&lt;T&gt;(</c>: a name that no '.' comes
    /// before.</summary>
    [GeneratedRegex(@"(?<![\w.])(?<!\.\s*)([A-Za-z_]\w*)\s*(?:<[^<>()]*(?:<[^<>()]*>[^<>()]*)*>)?\s*\(")]
    private static partial Regex SimpleCall();

    /// <summary>An object creation with a type name: <c>new UsageException(</c>, <c>new List&lt;string&gt;()</c>,
    /// <c>new T {</c>. A target-typed <c>new(</c> has no type name and makes the type of its target.</summary>
    [GeneratedRegex(@"\bnew\s+([A-Za-z_]\w*(?:\s*\.\s*\w+)*)\s*(?:<[^<>()]*(?:<[^<>()]*>[^<>()]*)*>)?\s*[({\[]")]
    private static partial Regex Creation();

    /// <summary>A method or record declaration of the file: the name before the list of parameters.</summary>
    [GeneratedRegex(@"\b(?:static|record|abstract|sealed)\s+(?:[\w<>\[\]?,.() ]+?\s+)?([A-Za-z_]\w*)\s*(?:<[^<>()]*>)?\s*\(")]
    private static partial Regex Declaration();

    /// <summary>
    /// The calls of the parse phase to code outside MorphCommandLine.cs, as the whole chain of <see cref="QualifiedCall"/>.
    /// Each one was read and touches no file: it works on text, numbers or names only. A new call fails the test until
    /// a reader checks the called code and adds it here. <c>MorphCommand.ActionOptions</c> and
    /// <c>MorphCommand.Spec</c> are fields (a dictionary and the command spec), read with the class name; no method
    /// of <c>MorphCommand</c> is on the list. Of <c>args</c> (<c>ParsedArgs</c>, the text of the command line) the
    /// list holds <c>Get</c> and <c>Has</c>. Of <c>context</c> (<c>CliContext</c>) it holds
    /// <c>context.Redactor.Redact</c> only: the other members of a context write to stderr or find the game
    /// (<c>FindGame</c>, which <see cref="FileSystemUse"/> refuses too).
    /// </summary>
    private static readonly string[] AllowedCalls =
    [
        "args.Get", "args.Has", "BoneDeltaBuilder.InstanceOf", "context.Redactor.Redact", "Enum.GetValues",
        "GeomMeshExporter.CheckGroupNames", "int.TryParse", "KeyFormat.Compact", "KeyFormat.Hex32", "KeyFormat.ParseKey",
        "MessageText.Printable", "MorphCommand.ActionOptions.TryGetValue", "MorphCommand.Spec.Flags.Concat",
        "MorphNames.Check", "PackageSearch.CheckListNamesPath", "PackageSearch.ParseRig", "Path.GetExtension",
        "string.Create", "string.Equals", "string.IsNullOrWhiteSpace", "string.Join",
    ];

    /// <summary>
    /// The methods of text, lists, keys and enum values that the parse phase calls on a local value (a variable or a
    /// parameter that is not <c>args</c> or <c>context</c>) or on the value of an expression. They work on the value
    /// in memory only. The locals of the parse phase hold text, numbers, keys, lists and enum values: a local of
    /// another type needs a call or a <c>new</c> that makes it, and each of those is checked.
    /// </summary>
    private static readonly string[] AllowedValueMethods =
    [
        "Any", "Concat", "Contains", "Count", "EndsWith", "FirstOrDefault", "GroupBy", "Select", "Skip", "Split",
        "ToArray", "ToList", "ToLowerInvariant", "ToString", "Where",
    ];

    /// <summary>The types that the parse phase makes with <c>new</c>, besides the records of the file: the
    /// exception of a usage error. A target-typed <c>new(...)</c> has no type name: its type is the declared type of
    /// the target (a <c>ResourceKey</c>, the return type of MapKey).</summary>
    private static readonly string[] AllowedCreations = ["UsageException"];

    /// <summary>The keywords that a '(' can follow, which a simple call pattern matches but which are no call
    /// (<c>var (a, b) = ...</c> is a deconstruction, <c>static (string, int) Name(</c> a tuple type).</summary>
    private static readonly string[] Keywords =
    [
        "if", "switch", "nameof", "typeof", "when", "catch", "using", "lock", "foreach", "while", "for", "return",
        "throw", "new", "default", "sizeof", "is", "and", "or", "not", "in", "out", "await", "var", "static",
    ];

    /// <summary>
    /// A text check, as <see cref="TheParsePhase_UsesNoFileSystem"/> says: it catches an accidental call, and it is not
    /// a proof. Every call of the parse phase is on a list of calls that were read and touch no file. The file (with no
    /// comment and no text of a string or char literal, <see cref="CodeOnly"/>) has four kinds of call, and each kind
    /// is checked:
    /// <list type="bullet">
    /// <item>A call after a chain of names (<see cref="QualifiedCall"/>): the whole chain is on <see cref="AllowedCalls"/>,
    /// unless its first name starts with a lower-case letter and is not <c>args</c>, <c>context</c> or a keyword type
    /// (<c>string</c>, <c>int</c>): that is a local value, and the last name (the method) is on
    /// <see cref="AllowedValueMethods"/>.</item>
    /// <item>A call of a member of the value of an expression (<see cref="MemberCallOnValue"/>): the method is on
    /// <see cref="AllowedValueMethods"/>.</item>
    /// <item>A call by a simple name (<see cref="SimpleCall"/>): the file declares a method or a record of that name,
    /// or the name is a keyword. A name that the file does not declare fails, also when it is the name of a method of
    /// MorphCommand: such a call does not compile anyway, because the file is not a part of MorphCommand
    /// (<see cref="TheParsePhase_IsAClassOfItsOwn_WithNoUsingStatic"/>).</item>
    /// <item>An object creation with a type name (<see cref="Creation"/>): the type is a record of the file or on
    /// <see cref="AllowedCreations"/>.</item>
    /// </list>
    /// Not checked: a member access with no call (a field or a property, for example <c>MorphCommand.Spec.ValueOptions</c>
    /// and <c>args.Positionals</c>; MorphCommand has fields and no property with code), an operator, a conversion, and
    /// a delegate that is passed as a value (<c>Select(ParseGroup)</c>: the name is a method of the file). A lambda
    /// body is code of the file and is checked as such.
    /// </summary>
    [Fact]
    public void TheParsePhase_CallsOnlyHelpersThatTouchNoFile()
    {
        string code = CodeOnly(File.ReadAllText(ParsePhaseFile()));
        var declared = Declaration().Matches(code).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        declared.Should().Contain(["Parse", "ParseDeformerMap", "LibraryText", "ExportMeshRequest"]);
        var records = RecordNames().Matches(code).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        records.Should().Contain("DeformerMapRequest");
        UnknownCalls(code, declared, records).Should().BeEmpty(
            "a call of the parse phase must be a method of the file, or on the list of calls that were read and touch no file");
    }

    /// <summary>The names of the records that the file declares.</summary>
    [GeneratedRegex(@"\brecord\s+([A-Za-z_]\w*)")]
    private static partial Regex RecordNames();

    /// <summary>The calls of <paramref name="code"/> that the rules of
    /// <see cref="TheParsePhase_CallsOnlyHelpersThatTouchNoFile"/> do not allow, each with its line.</summary>
    internal static List<string> UnknownCalls(string code, IReadOnlySet<string> declared, IReadOnlySet<string> records)
    {
        // Each pattern runs over the whole text, so that a call that is split before or after its dot is found. The
        // line of a match is counted from its offset.
        List<string> unknown = [];
        foreach (Match call in QualifiedCall().Matches(code))
        {
            string chain = Regex.Replace(call.Groups[1].Value, @"\s+", "");
            string first = chain[..chain.IndexOf('.', StringComparison.Ordinal)];
            bool local = char.IsLower(first[0]) && first is not ("args" or "context" or "string" or "int");
            bool allowed = local
                ? AllowedValueMethods.Contains(chain[(chain.LastIndexOf('.') + 1)..])
                : AllowedCalls.Contains(chain);
            if (!allowed)
                unknown.Add($"{LineOf(code, call.Groups[1].Index)}: {chain}");
        }
        foreach (Match call in MemberCallOnValue().Matches(code))
        {
            if (!AllowedValueMethods.Contains(call.Groups[1].Value))
                unknown.Add($"{LineOf(code, call.Groups[1].Index)}: .{call.Groups[1].Value} (on a value)");
        }
        foreach (Match creation in Creation().Matches(code))
        {
            string type = Regex.Replace(creation.Groups[1].Value, @"\s+", "");
            if (!records.Contains(type) && !AllowedCreations.Contains(type))
                unknown.Add($"{LineOf(code, creation.Index)}: new {type}");
        }
        foreach (Match call in SimpleCall().Matches(code))
        {
            string name = call.Groups[1].Value;
            // The type of a creation is checked above.
            bool created = Regex.IsMatch(code[Math.Max(0, call.Index - 16)..call.Index], @"\bnew\s+$");
            if (!created && !Keywords.Contains(name) && !declared.Contains(name) && !records.Contains(name))
                unknown.Add($"{LineOf(code, call.Index)}: {name} (simple name)");
        }
        return unknown;
    }

    /// <summary>
    /// <paramref name="source"/> with the text of each comment, string literal and char literal written as spaces
    /// (line ends stay, so each line keeps its number). The code in a hole of an interpolated string stays, so that
    /// its calls are checked. A text of a message that looks like a call (<c>"TS4 MorphMaker (Average)"</c>) then
    /// is not taken for one. A raw string literal (<c>"""</c>) is not read: the test fails on one, so that a reader
    /// adds the case.
    /// </summary>
    internal static string CodeOnly(string source)
    {
        var sb = new StringBuilder(source.Length);
        int i = 0;
        CodePart(source, ref i, sb, hole: false);
        return sb.ToString();
    }

    /// <summary>True when only white space stands before <paramref name="i"/> on its line.</summary>
    private static bool OnlySpaceBeforeOnLine(string s, int i)
    {
        for (int k = i - 1; k >= 0 && s[k] != '\n'; k--)
        {
            if (!char.IsWhiteSpace(s[k]))
                return false;
        }
        return true;
    }

    private static char At(string s, int i) => i < s.Length ? s[i] : '\0';

    private static void Blank(string s, ref int i, StringBuilder sb, int count)
    {
        for (int end = i + count; i < end && i < s.Length; i++)
            sb.Append(s[i] == '\n' ? '\n' : ' ');
    }

    /// <summary>Code, up to the end of the text, or (in a hole of an interpolated string) up to the '}' that closes
    /// the hole, which stays for the caller.</summary>
    private static void CodePart(string s, ref int i, StringBuilder sb, bool hole)
    {
        int depth = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '#' && !hole && OnlySpaceBeforeOnLine(s, i))
            {
                // A directive (#region, #if, #nullable) can hold a quote that is no literal ("the parse's helpers"),
                // and the quote would blank the code up to the next one. The file has none, so one fails the test.
                int end = s.IndexOf('\n', i);
                throw new InvalidOperationException(
                    $"a preprocessor directive at line {1 + s.AsSpan(0, i).Count('\n')}: CodeOnly does not read one: {s[i..(end < 0 ? s.Length : end)].TrimEnd()}");
            }
            if (c == '/' && At(s, i + 1) == '/')
            {
                while (i < s.Length && s[i] != '\n')
                    Blank(s, ref i, sb, 1);
            }
            else if (c == '/' && At(s, i + 1) == '*')
            {
                int end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                Blank(s, ref i, sb, (end < 0 ? s.Length : end + 2) - i);
            }
            else if (c == '\'')
            {
                sb.Append(c);
                i++;
                while (i < s.Length && s[i] != '\'')
                    Blank(s, ref i, sb, s[i] == '\\' ? 2 : 1);
                if (i < s.Length)
                {
                    sb.Append('\'');
                    i++;
                }
            }
            else if (c == '"' || (c is '$' or '@' && (At(s, i + 1) == '"' || (At(s, i + 1) is '$' or '@' && At(s, i + 2) == '"'))))
            {
                StringLiteral(s, ref i, sb);
            }
            else
            {
                if (hole && c == '{')
                    depth++;
                else if (hole && c == '}' && depth-- == 0)
                    return;
                sb.Append(c);
                i++;
            }
        }
    }

    private static void StringLiteral(string s, ref int i, StringBuilder sb)
    {
        bool interpolated = false, verbatim = false;
        while (s[i] != '"')
        {
            interpolated |= s[i] == '$';
            verbatim |= s[i] == '@';
            sb.Append(s[i++]);
        }
        if (s.AsSpan(i).StartsWith("\"\"\""))
            throw new InvalidOperationException($"a raw string literal at offset {i}: CodeOnly does not read one");
        sb.Append('"');
        i++;
        while (i < s.Length)
        {
            char c = s[i];
            if (!verbatim && c == '\\')
                Blank(s, ref i, sb, 2);
            else if (verbatim && c == '"' && At(s, i + 1) == '"')
                Blank(s, ref i, sb, 2);
            else if (c == '"')
            {
                sb.Append('"');
                i++;
                return;
            }
            else if (interpolated && c is '{' or '}' && At(s, i + 1) == c)
                Blank(s, ref i, sb, 2);
            else if (interpolated && c == '{')
            {
                sb.Append('{');
                i++;
                CodePart(s, ref i, sb, hole: true);
                if (i < s.Length)
                {
                    sb.Append('}');
                    i++;
                }
            }
            else
                Blank(s, ref i, sb, 1);
        }
    }

    [Theory]
    [InlineData("KeyFormat.ParseKey(text)", "KeyFormat.ParseKey")]
    [InlineData("Enum.GetValues<Physiques>()", "Enum.GetValues")]
    [InlineData("var x = Helper.Read (y);", "Helper.Read")]
    [InlineData("MorphCommand.CheckRunOutput(output, inputs, 1, args, context, sources);", "MorphCommand.CheckRunOutput")]
    [InlineData("foreach (var o in MorphCommand.Spec.Flags.Concat(x))", "MorphCommand.Spec.Flags.Concat")]
    [InlineData("if (args.Get(option) is { } value)", "args.Get")]
    [InlineData("context.Err.WriteLine(text);", "context.Err.WriteLine")]
    [InlineData("string x = string.Join(\", \", names);", "string.Join")]
    [InlineData("var m = global::TS4Tools.Cli.OutputFiles.CheckOutput(o);", "TS4Tools.Cli.OutputFiles.CheckOutput")]
    public void QualifiedCall_FindsEachForm(string line, string expected) =>
        QualifiedCall().Match(line).Groups[1].Value.Should().Be(expected);

    [Theory]
    [InlineData("(args.Get(\"--size\") ?? \"final\").ToLowerInvariant() switch", "ToLowerInvariant")]
    [InlineData("var keys = p.Skip(2).Select(ParseGeomKey).ToList();", "Select")]
    [InlineData("var e = list[0].Trim();", "Trim")]
    [InlineData("var e = x!.Open();", "Open")]
    [InlineData("var e = (ex as ArgumentException)?.GetBaseException();", "GetBaseException")]
    public void MemberCallOnValue_FindsEachForm(string line, string expected) =>
        MemberCallOnValue().Match(line).Groups[1].Value.Should().Be(expected);

    [Theory]
    [InlineData("CheckRunOutput(output, inputs, 1, args, context, sources);", "CheckRunOutput")]
    [InlineData("var f = await ReadMeshFileAsync(path, context);", "ReadMeshFileAsync")]
    [InlineData("var x = ParseName<Physiques>(text, o, a, f);", "ParseName")]
    [InlineData("CheckOutput (o);", "CheckOutput")]
    public void SimpleCall_FindsEachForm(string line, string expected) =>
        SimpleCall().Matches(line).Select(m => m.Groups[1].Value).Should().Contain(expected);

    [Theory]
    [InlineData("args.Get(option)")]
    [InlineData("KeyFormat.ParseKey(text)")]
    [InlineData("p.Skip(3)")]
    public void SimpleCall_SkipsACallAfterADot(string line) =>
        SimpleCall().Matches(line).Select(m => m.Groups[1].Value).Should().NotContain(["Get", "ParseKey", "Skip"]);

    [Theory]
    [InlineData("throw new UsageException(\"x\");", "UsageException")]
    [InlineData("var s = new FileStream(o, FileMode.Open);", "FileStream")]
    [InlineData("var l = new List<string> { \"a\" };", "List")]
    [InlineData("var p = new TS4Tools.Package.DbpfPackage();", "TS4Tools.Package.DbpfPackage")]
    public void Creation_FindsEachForm(string line, string expected) =>
        Creation().Match(line).Groups[1].Value.Should().Be(expected);

    [Theory]
    [InlineData("private static AgeGenderFlags ParseAgeGender(string? text, Species species)", "ParseAgeGender")]
    [InlineData("private static T ParseName<T>(string? text, string option, IReadOnlyList<T> allowed, T fallback)", "ParseName")]
    [InlineData("internal sealed record AddIdsRequest(string Package, List<ResourceKey> Keys, string Output, int Start) : Request;", "AddIdsRequest")]
    [InlineData("private static (ResourceKey Shape, ResourceKey Normals) MapKeys(ParsedArgs args, CliContext context)", "MapKeys")]
    [InlineData("private static IEnumerable<AgeGenderFlags> AgeGenderNames() =>", "AgeGenderNames")]
    public void Declaration_FindsEachForm(string line, string expected) =>
        Declaration().Match(line).Groups[1].Value.Should().Be(expected);

    [Theory]
    [InlineData("partial class MorphCommand", true)]
    [InlineData("internal static partial class MorphCommandLine", true)]
    [InlineData("using static TS4Tools.Cli.OutputFiles;", true)]
    [InlineData("using  static System.IO.File;", true)]
    [InlineData("internal static class MorphCommandLine", false)]
    [InlineData("using TS4Tools.Wrappers;", false)]
    public void PartialOrUsingStatic_FindsEachForm(string line, bool found) =>
        PartialOrUsingStatic().IsMatch(line).Should().Be(found);

    /// <summary>Code that each rule of <see cref="UnknownCalls"/> refuses, and code that it allows.</summary>
    [Theory]
    [InlineData("MorphCommand.CheckRunOutput(output, inputs, 1, args, context, sources);", "MorphCommand.CheckRunOutput")]
    [InlineData("CheckOutput(output, args, context, 1);", "CheckOutput (simple name)")]
    [InlineData("var f = ReadMeshFileAsync(path, context);", "ReadMeshFileAsync (simple name)")]
    [InlineData("context.Err.WriteLine(text);", "context.Err.WriteLine")]
    [InlineData("context.Warn(text);", "context.Warn")]
    [InlineData("var g = context.FindGame!.Invoke();", ".Invoke (on a value)")]
    [InlineData("args.Positionals.Clear();", "args.Positionals.Clear")]
    [InlineData("var e = text.Trim().Open();", ".Open (on a value)")]
    [InlineData("var w = writer.WriteLine(text);", "writer.WriteLine")]
    [InlineData("var s = new StreamReader(o);", "new StreamReader")]
    [InlineData("string f = System.IO.File.ReadAllText(o);", "System.IO.File.ReadAllText")]
    [InlineData("if (PackageSearch.CheckOutputNotRead(o, i, args, s)) {}", "PackageSearch.CheckOutputNotRead")]
    public void UnknownCalls_RefusesEachForm(string line, string expected) =>
        UnknownCalls(CodeOnly(line), new HashSet<string>(["Parse"]), new HashSet<string>(["AddIdsRequest"])).Should().Contain(l => l.EndsWith(": " + expected, StringComparison.Ordinal));

    [Theory]
    [InlineData("var key = KeyFormat.ParseKey(text);")]
    [InlineData("if (args.Get(option) is { } value && string.IsNullOrWhiteSpace(value))")]
    [InlineData("var parts = text.Split('+');")]
    [InlineData("return new AddIdsRequest(p[1], keys, output, start);")]
    [InlineData("throw new UsageException($\"unknown action '{Parse(action)}' (TS4 MorphMaker (Average))\");")]
    [InlineData("string x = context.Redactor.Redact(ex.Message);")]
    [InlineData("var s = (args.Get(\"--size\") ?? \"final\").ToLowerInvariant();")]
    [InlineData("// MorphCommand.CheckRunOutput(output) in a comment")]
    public void UnknownCalls_AllowsEachForm(string line) =>
        UnknownCalls(CodeOnly(line), new HashSet<string>(["Parse"]), new HashSet<string>(["AddIdsRequest"])).Should().BeEmpty();

    [Fact]
    public void CodeOnly_BlanksTextAndKeepsHoles()
    {
        CodeOnly("a(\"b(c)\"); // d(e)\nf($\"g{h(\"i\")}j{{k(}}\", '(', @\"l\"\"m(\");")
            .Should().Be("a(\"    \");        \nf($\" {h(\" \")}       \", ' ', @\"     \");");
    }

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

    [Theory]
    [InlineData("var t = Path.GetTempFileName();", true)]
    [InlineData("var t = Path.GetTempPath();", true)]
    [InlineData("var t = Path.GetRandomFileName();", true)]
    [InlineData("var t = Path\n    .GetTempFileName();", true)]
    [InlineData("string text = File\n    .ReadAllText(p);", true)]
    [InlineData("string text = File.\n    ReadAllText(p);", true)]
    [InlineData("string text = System.IO.File\n\t.ReadAllText(p);", true)]
    [InlineData("var l = paths.Select(File.ReadAllText);", true)]
    [InlineData("var d = Environment\n.CurrentDirectory;", true)]
    [InlineData("var e = Path.GetExtension(output);", false)]
    [InlineData("var e = Path.GetFileName(output);", false)]
    public void FileSystemUse_FindsTheFormsThatAreSplitOrNew(string code, bool found) =>
        (FileSystemViolations(code).Count > 0).Should().Be(found);

    /// <summary>A call that is split before or after its dot is found by each kind of call check, with the number of
    /// the line where the name of the call is.</summary>
    [Theory]
    [InlineData("var a = 1;\nstring text = File\n    .ReadAllText(p);", "2: File.ReadAllText")]
    [InlineData("var a = 1;\nstring text = File.\n    ReadAllText(p);", "2: File.ReadAllText")]
    [InlineData("var a = 1;\nvar f = MorphCommand\n    .CheckRunOutput(o, i);", "2: MorphCommand.CheckRunOutput")]
    [InlineData("var a = 1;\nvar e = text.Trim()\n    .Open();", "3: .Open (on a value)")]
    [InlineData("var a = 1;\nvar e = text.Trim()?\n    .Open();", "3: .Open (on a value)")]
    [InlineData("var a = 1;\nvar s = new System\n    .IO.FileStream(o, m);", "2: new System.IO.FileStream")]
    public void WholeText_FindsACallThatIsSplitOverLines(string line, string expected) =>
        UnknownCalls(CodeOnly(line), new HashSet<string>(["Parse"]), new HashSet<string>(["AddIdsRequest"])).Should().Contain(expected);

    /// <summary>What <see cref="CodeOnly"/> does not read fails, so that a reader adds the case. A quote in a
    /// directive (<c>#region the parse's helpers</c>) would otherwise start a char literal that blanks the code up to
    /// the next quote.</summary>
    [Theory]
    [InlineData("#region the parse's helpers\nvar a = File.ReadAllText(p);\nvar b = 'x';\n#endregion", "line 1")]
    [InlineData("var a = 1;\n    #if DEBUG\nvar b = 2;\n#endif", "line 2")]
    [InlineData("#nullable enable\nvar a = 1;", "line 1")]
    [InlineData("var a = \"\"\"x\"\"\";", "raw string literal")]
    public void CodeOnly_RefusesWhatItDoesNotRead(string source, string expected)
    {
        Action read = () => CodeOnly(source);
        read.Should().Throw<InvalidOperationException>().WithMessage($"*{expected}*");
    }

    /// <summary>A '#' that is not the first character of its line is no directive: it stays in a literal or a comment
    /// that <see cref="CodeOnly"/> blanks.</summary>
    [Fact]
    public void CodeOnly_ReadsAHashThatIsNoDirective() =>
        CodeOnly("var a = '#'; var b = \"#x\"; // #region it's\nvar c = 1;").Should().Be("var a = ' '; var b = \"  \"; " + new string(' ', 15) + "\nvar c = 1;");

    /// <summary>Forms that the text check lets through, as <see cref="TheParsePhase_UsesNoFileSystem"/> says. Each row
    /// is code that the three checks accept although it could touch a file, if the called code did.</summary>
    [Theory]
    [InlineData("var x = reader.Select(y);")]
    [InlineData("var g = MorphCommand.ReadAllBytes;")]
    [InlineData("Func<string, byte[]> r = MorphCommand.ReadAllBytes;")]
    [InlineData("var n = info.Length;")]
    [InlineData("var c = MorphCommand.Spec.ValueOptions;")]
    public void TheTextCheck_DoesNotSeeTheseForms(string line)
    {
        UnknownCalls(CodeOnly(line), new HashSet<string>(["Parse"]), new HashSet<string>(["AddIdsRequest"])).Should().BeEmpty();
        FileSystemViolations(CodeOnly(line)).Should().BeEmpty();
    }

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
        UsageCases.Length.Should().Be(75);
        UsageCases.GroupBy(c => c.Action).Select(g => g.Count()).Should().Equal(21, 9, 10, 19, 16);
        Combinations().Count().Should().Be(411);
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

        run.Should().Be(411);
        disagreements.Should().BeEmpty($"{disagreements.Count} of {run} combinations disagree:{Environment.NewLine}{string.Join(Environment.NewLine, disagreements)}");
    }
}
