// No legacy equivalent: s4pe (legacy_references/Sims4Tools/s4pe/) is GUI-only and does not compare a tuning with its
// SimData (GitHub issue 295). The rule and the pairing are in TS4Tools.Wrappers (SimDataTuningCheck,
// SimDataCheckInput, TuningXml); this command reads the paths and writes the result.

using TS4Tools.Package;
using TS4Tools.Wrappers;

namespace TS4Tools.Cli.Commands;

/// <summary><c>ts4tools simdata check &lt;path&gt;...</c>: list the SimData values that differ from the tuning of the same instance.</summary>
internal static class SimDataCommand
{
    public static readonly CommandSpec Spec = new(
        "simdata",
        "ts4tools simdata check <path>... [--json] [--all]",
        "Check that SimData (type 0x545AC67A) holds the values of its tuning XML. It only reads.",
        """
        A <path> is a package, an unpack folder (file names in the _ form or the S4S form), or a
        file whose name is a key. All files that are given on their own form one input. A folder
        with no resources folder in which no file name holds a key is an error: give each package of
        a folder of packages as a path.

        Each SimData pairs with the tuning of the same instance in the same input: a tuning file, or
        the combined tuning (0x62E94D38) of a game package. The group of the SimData is the FNV-24
        hash of the instance type of the tuning: it chooses between tunings of one instance. The
        SimData of module tuning pairs with the class of the name of its table (module.Class).

        The check compares only the tunables that the tuning states. It finds each column by its
        name in the schema of the SimData. A list is compared as a multiset: the same items in
        another order are not a difference, because the game itself ships such lists.

        Output: one line on standard output for each difference:
          differ <source> <tuning name> <column path> tuning=<value> simdata=<value>
        In each part a backslash is written as \\, and a control or format character as \r, \n, \t,
        \uXXXX, or \UXXXXXXXX above U+FFFF. A part with a space, a '"' or a '=' is in double quotes,
        with each '"' written as \".
        A list whose new order only cells that are not judged allow is not judged (type Vector
        order). In a list with other items, each tuning item that matches no SimData item is
        compared with a SimData item that is left over, in order, under path[n] (n: its place in
        the tuning). When an item moved on a guess (an enum key) and other items found no match,
        the list is one difference of type Vector items.
        A path has column names joined by '.', [n] for item n of a list in the tuning, /option for
        the value of a variant, and (name) for the name of the instance.
        Standard error gets an error line for each path or resource that cannot be read (the check
        goes on with the others), a warning line for a pairing that looks wrong or a path given two
        times, and a summary.

        What the check does not judge (it counts each cell, and --all lists it as a note: line):
          default        the tuning does not state the tunable (also a column with no tunable)
          empty-element  the tuning holds <T/>, which means the default
          enum           an enum value (the tuning holds a name, the SimData a number)
          variant-body   the tuning states the option of a variant, not its value
          shape          the tuning has another shape than the column (an older schema)
          optional       an optional value that is not enabled, against a plain column
          key-form       a resource key with the same instance in a type and group form
                         that the game data does not have
          value-format   a value that cannot be read as the type of its column
          column-type    a column type that the check does not compare
          list-too-long  a list with too many items in another place to match them
          no-tuning      a SimData instance whose name is the name of no tuning
        A value that the check cannot read is never a difference. The check does not know the
        defaults of the game scripts or the numbers of enum values, and nothing of it was checked
        in the game.

        Options:
          --json   Write the result as JSON on standard output (findings, then a summary).
          --all    Also list the cells that were not judged, the lists in another order, and the
                   SimData without tuning, as note: lines (with --json, as findings).

        Exit codes: 0 no difference, 1 a difference or a path or resource that cannot be read,
        2 usage error.
        """,
        2, int.MaxValue, ["--json", "--all"], []);

    public static async Task<int> RunAsync(ParsedArgs args, CliContext context)
    {
        if (args.Positionals[0] != "check")
            throw new UsageException($"unknown action '{args.Positionals[0]}' for 'simdata' (check)");
        bool all = args.Has("--all");
        bool asJson = args.Has("--json");
        var packages = new List<DbpfPackage>();
        try
        {
            List<InputSpec> inputs;
            int duplicates;
            try
            {
                (inputs, duplicates) = await BuildInputsAsync(args.Positionals.Skip(1).ToList(), packages, context).ConfigureAwait(false);
            }
            catch (Exception) when (asJson)
            {
                // A cancel (or a failure) while the inputs are opened, which can take seconds: standard output still
                // gets a valid JSON document, with no findings and "complete": false.
                using (var json = new JsonOutput(context.Out))
                {
                    json.Writer.WriteStartObject();
                    json.Writer.WriteStartArray("findings");
                    json.Writer.WriteEndArray();
                    WriteJsonSummary(json.Writer, new Totals(), 0, all, complete: false);
                    json.Writer.WriteEndObject();
                }

                throw;
            }

            return await CheckAsync(inputs, duplicates, asJson, all, context).ConfigureAwait(false);
        }
        finally
        {
            foreach (var package in packages)
                await package.DisposeAsync().ConfigureAwait(false);
        }
    }

    // ---- inputs ----

    /// <summary>One input of the check, or a path that cannot be read as one (<see cref="Error"/>).</summary>
    private sealed record InputSpec(string Path, SimDataCheckInput? Input, string? Error);

    /// <summary>
    /// The inputs of the paths, in their order, with the loose files as one input at the end. A path that cannot be
    /// read gives an <see cref="InputSpec"/> with an error, and the other paths are still checked. A path that names
    /// the same folder or file as an earlier one is checked one time, with a warning, as <c>scan</c> does. The packages
    /// that it opens go to <paramref name="packages"/>, which the caller closes.
    /// </summary>
    private static async Task<(List<InputSpec> Inputs, int Duplicates)> BuildInputsAsync(IReadOnlyList<string> paths,
        List<DbpfPackage> packages, CliContext context)
    {
        int duplicates = 0;
        var inputs = new List<InputSpec>();
        SimDataCheckInput? files = null;
        var canonicalizer = new PathCanonicalizer();
        var seen = new Dictionary<string, string>(StringComparer.Ordinal); // identity -> the first path
        foreach (var path in paths)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            bool isFolder = Directory.Exists(path);
            if (!isFolder && !File.Exists(path))
            {
                inputs.Add(new InputSpec(path, null, "path not found"));
                continue;
            }

            string identity = Identity(canonicalizer, path);
            if (seen.TryGetValue(identity, out var first))
            {
                context.Warn($"simdata: path {Quote(context.Redactor.Redact(path))} is the same {(isFolder ? "folder" : "file")} as path {Quote(context.Redactor.Redact(first))} and is checked one time");
                duplicates++;
                continue;
            }

            seen.Add(identity, path);
            try
            {
                if (isFolder)
                {
                    // A folder with no resource file is an error. Without it, a folder of packages (a Mods folder)
                    // gives "Checked 0 SimData" and exit code 0, which reads as a check that found nothing. A folder
                    // with a resources folder is an unpack folder, also with no file (unpack --type with no match).
                    var folder = FolderInput(path);
                    if (folder.Count > 0 || Directory.Exists(Path.Combine(path, PackageManifest.ResourcesDirectory)))
                    {
                        inputs.Add(new InputSpec(path, folder, null));
                    }
                    else
                    {
                        var (packageFiles, all) = CountPackageFiles(path, context.CancellationToken);
                        inputs.Add(new InputSpec(path, null, "the folder is no unpack folder: no file name in it holds a resource key. " + (packageFiles > 0
                            ? $"It holds {packageFiles}{(all ? "" : " or more")} package file(s), its subfolders included: give each package as a path"
                            : "Give a package, an unpack folder, or a file whose name is a key"
                                + (all ? "" : ". The search for package files did not read all of the folder: it stops at a limit, and it leaves out a link to a folder, a folder below the fifth level and a folder that it cannot read"))));
                    }
                }
                else if (IsPackage(path))
                {
                    var package = await DbpfPackage.OpenAsync(path, readWrite: false, context.CancellationToken).ConfigureAwait(false);
                    packages.Add(package);
                    inputs.Add(new InputSpec(path, PackageInput(path, package, context), null));
                }
                else if (KeyOf(Path.GetFileName(path)) is { } key)
                {
                    files ??= new SimDataCheckInput();
                    AddFile(files, key, path);
                }
                else
                {
                    inputs.Add(new InputSpec(path, null,
                        "the file name holds no resource key (TTTTTTTT_GGGGGGGG_IIIIIIIIIIIIIIII or the S4S form), and the file is no package"));
                }
            }
            catch (Exception ex) when (SimDataCheckInput.IsReadFailure(ex))
            {
                inputs.Add(new InputSpec(path, null, "cannot be read: " + context.Redactor.Redact(ex.Message)));
            }
        }

        if (files is not null)
            inputs.Add(new InputSpec("(files)", files, null));
        return (inputs, duplicates);
    }

    /// <summary>The identity of a path, as <c>scan</c> decides it (<see cref="Scan.ScanPaths.Identity"/>), or its full path when the file system does not tell.</summary>
    private static string Identity(PathCanonicalizer canonicalizer, string path)
    {
        string full = Path.GetFullPath(path);
        try
        {
            return Scan.ScanPaths.Identity(canonicalizer, full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return full;
        }
    }

    /// <summary>
    /// Text from a file or a path with a backslash written as <c>\\</c> and each control character as an escape, so
    /// that it cannot start a new line. For a line on standard error, redact the raw text first (the redactor
    /// compares the path as it is) and escape the result.
    /// </summary>
    internal static string Printable(string text) => MessageText.Printable(text);

    private static SimDataCheckInput PackageInput(string path, DbpfPackage package, CliContext context)
    {
        var input = new SimDataCheckInput();
        foreach (var entry in package.Resources)
        {
            if (entry.IsDeleted)
                continue;
            var e = entry;
            input.Add(e.Key, path + ":" + KeyFormat.Compact(e.Key), e.MemorySize, async ct =>
            {
                try
                {
                    return await package.GetResourceDataAsync(e, ct).ConfigureAwait(false);
                }
                catch (PackageFormatException ex)
                {
                    // Stored data that cannot be read: the library reports it for this pair and goes on.
                    throw new InvalidDataException(context.Redactor.Redact(ex.Message), ex);
                }
            });
        }

        return input;
    }

    /// <summary>The count of package files stops at this number: the message needs no exact count of a large tree.</summary>
    internal const int MaxCountedPackageFiles = 1000;

    /// <summary>The count of package files looks at this many files and folders at most (a home folder given by mistake).</summary>
    internal const int MaxCountedEntries = 100_000;

    private enum CountedEntry
    {
        Other,
        Package,
        Folder,
        FolderLink,
    }

    /// <summary>
    /// The number of package files in a folder and its subfolders, for the message about a folder with no resource
    /// file. A Mods folder keeps most packages in subfolders, and the game reads them 5 levels deep. The count goes by
    /// the name only and opens no file. <c>All</c> is false when the count can be too low: it stopped at
    /// <paramref name="maxPackageFiles"/> or after <paramref name="maxEntries"/> entries, it left out a folder
    /// below the fifth level or a link to a folder, or it could not read a folder or a link. The message then says
    /// "or more".
    /// The count does not go into a link to a folder, so a link back to a parent counts no file two times. The test
    /// is the target of the link and not the reparse point attribute, because a folder that a cloud service keeps
    /// (OneDrive) has that attribute too and is no link. (Not tested on such a folder.)
    /// The cancel test runs for each entry: the walk of a large tree with no package must end at Ctrl+C.
    /// The walk reads each folder with a <c>FileSystemEnumerable</c>: on Unix, a <c>FileSystemInfo</c> for each
    /// entry costs one more system call and an object for each file.
    /// </summary>
    internal static (int Count, bool All) CountPackageFiles(string path, CancellationToken cancellationToken,
        int maxEntries = MaxCountedEntries, int maxPackageFiles = MaxCountedPackageFiles)
    {
        const int MaxDepth = 5;
        // No option to skip what cannot be read: such a folder throws, and the count then says "or more".
        var options = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 };
        int count = 0;
        int entries = 0;
        bool all = true;
        var folders = new Stack<(string Path, int Depth)>();
        folders.Push((path, 0));
        while (folders.TryPop(out var folder))
        {
            try
            {
                var content = new System.IO.Enumeration.FileSystemEnumerable<(CountedEntry Kind, string? Path)>(
                    folder.Path, ClassifyCountedEntry, options);
                foreach (var (kind, entryPath) in content)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (++entries > maxEntries)
                        return (count, false);
                    switch (kind)
                    {
                        case CountedEntry.Package:
                            if (++count >= maxPackageFiles)
                                return (count, false);
                            break;
                        case CountedEntry.FolderLink:
                            all = false; // not entered, and it can lead to package files
                            break;
                        case CountedEntry.Folder when folder.Depth == MaxDepth:
                            all = false;
                            break;
                        case CountedEntry.Folder:
                            folders.Push((entryPath!, folder.Depth + 1));
                            break;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The count is only a hint in an error message: it goes on with the other folders.
                all = false;
            }
        }

        return (count, all);
    }

    private static (CountedEntry Kind, string? Path) ClassifyCountedEntry(ref System.IO.Enumeration.FileSystemEntry entry)
    {
        if (!entry.IsDirectory)
            return (entry.FileName.EndsWith(".package", StringComparison.OrdinalIgnoreCase) ? CountedEntry.Package : CountedEntry.Other, null);
        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0 && entry.ToFileSystemInfo().LinkTarget is not null)
            return (CountedEntry.FolderLink, null);
        return (CountedEntry.Folder, entry.ToFullPath());
    }

    /// <summary>The resource files of an unpack folder.</summary>
    private static SimDataCheckInput FolderInput(string path)
    {
        string resources = Path.Combine(path, PackageManifest.ResourcesDirectory);
        string folder = Directory.Exists(resources) ? resources : path;
        var input = new SimDataCheckInput();
        foreach (var file in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
        {
            // Files whose names are not keys (manifest.json, the lists of unpack) are not resources.
            if (KeyOf(Path.GetFileName(file)) is { } key)
                AddFile(input, key, file);
        }

        return input;
    }

    private static void AddFile(SimDataCheckInput input, ResourceKey key, string file) =>
        input.Add(key, file, new FileInfo(file).Length, async ct => await ReadSharedAsync(file, ct).ConfigureAwait(false));

    private static ResourceKey? KeyOf(string fileName) =>
        KeyFormat.TryParseFileName(fileName, out var key, out _) || S4sName.TryParse(fileName, out key, out _) ? key : null;

    private static bool IsPackage(string path)
    {
        var magic = new byte[4];
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        int read = fs.ReadAtLeast(magic, 4, throwOnEndOfStream: false);
        return read == 4 && magic.AsSpan().SequenceEqual("DBPF"u8);
    }

    /// <summary>The bytes of a file, opened with FileShare.ReadWrite as a package is (see AsmCommand.OpenShared).</summary>
    private static async Task<byte[]> ReadSharedAsync(string path, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096, useAsync: true);
        using var bytes = new MemoryStream();
        await fs.CopyToAsync(bytes, ct).ConfigureAwait(false);
        return bytes.ToArray();
    }

    // ---- check ----

    private sealed class Totals
    {
        public SimDataCellCounts Cells { get; } = new();

        public int SimData { get; set; }

        public int Pairs { get; set; }

        public int NoTuning { get; set; }

        public int Empty { get; set; }

        public int Errors { get; set; }

        public int Warnings { get; set; }
    }

    private static async Task<int> CheckAsync(List<InputSpec> inputs, int duplicates, bool asJson, bool all, CliContext context)
    {
        var options = new SimDataCheckOptions { KeepAll = all };
        var totals = new Totals { Warnings = duplicates };
        JsonOutput? json = asJson ? new JsonOutput(context.Out) : null;
        bool complete = false;
        try
        {
            json?.Writer.WriteStartObject();
            json?.Writer.WriteStartArray("findings");
            foreach (var spec in inputs)
            {
                if (spec.Input is null)
                {
                    totals.Errors++;
                    if (json is not null)
                    {
                        json.Writer.WriteStartObject();
                        json.Writer.WriteString("status", "error");
                        json.Writer.WriteString("source", spec.Path);
                        json.Writer.WriteString("text", spec.Error);
                        json.Writer.WriteEndObject();
                        json.Drain();
                    }
                    else
                    {
                        context.Err.WriteLine($"error: {Quote(context.Redactor.Redact(spec.Path))}: {Printable(context.Redactor.Redact(spec.Error))}");
                    }

                    continue;
                }

                await foreach (var result in spec.Input.CheckAsync(options, context.CancellationToken).ConfigureAwait(false))
                {
                    Count(result, totals);
                    if (json is not null)
                    {
                        WriteJson(json.Writer, result, all, context);
                        json.Drain();
                    }
                    else
                    {
                        WriteText(result, all, context);
                    }
                }
            }

            complete = true;
            if (json is not null)
            {
                json.Writer.WriteEndArray();
                WriteJsonSummary(json.Writer, totals, inputs.Count, all, complete: true);
                json.Writer.WriteEndObject();
            }
            else
            {
                WriteSummary(totals, inputs.Count, context);
            }
        }
        finally
        {
            // On an exception or a cancel, the JSON document still ends as valid JSON: the open finding and the list
            // are closed, and the summary says that the check did not complete.
            if (json is not null && !complete)
            {
                var w = json.Writer;
                while (w.CurrentDepth > 2)
                    w.WriteEndObject();
                if (w.CurrentDepth == 2)
                    w.WriteEndArray();
                if (w.CurrentDepth == 1)
                {
                    WriteJsonSummary(w, totals, inputs.Count, all, complete: false);
                    w.WriteEndObject();
                }
            }

            json?.Dispose();
        }

        return totals.Cells.Differ > 0 || totals.Errors > 0 ? ExitCodes.Failure : ExitCodes.Success;
    }

    private static void Count(SimDataPairResult result, Totals totals)
    {
        totals.SimData++;
        totals.Warnings += result.Warnings.Count;
        switch (result.Outcome)
        {
            case SimDataPairOutcome.Compared:
                totals.Pairs++;
                totals.Cells.Add(result.Counts);
                break;
            case SimDataPairOutcome.NoTuning:
                totals.NoTuning++;
                break;
            case SimDataPairOutcome.Empty:
                totals.Empty++;
                break;
            default:
                totals.Errors++;
                break;
        }
    }

    private static void WriteText(SimDataPairResult result, bool all, CliContext context)
    {
        // Standard output keeps the path as it is. Standard error hides the profile folder: the raw text is redacted
        // first, because the escape doubles each backslash of a Windows path, and then escaped.
        string source = Quote(result.SimDataSource);
        string errSource = Quote(context.Redactor.Redact(result.SimDataSource));
        if (result.Outcome == SimDataPairOutcome.Error)
            context.Err.WriteLine($"error: {errSource}: {Printable(context.Redactor.Redact(result.Error))}");
        foreach (var warning in result.Warnings)
            context.Warn($"{errSource}: {Printable(context.Redactor.Redact(warning))}");
        if (all && result.Outcome == SimDataPairOutcome.NoTuning)
            context.Err.WriteLine($"note: {errSource}: no tuning in the input");
        foreach (var finding in result.Findings)
        {
            string name = finding.TuningName ?? finding.InstanceName;
            string path = finding.Path.Length == 0 ? "(instance)" : finding.Path;
            switch (finding.Status)
            {
                case SimDataCellStatus.Differ:
                    context.Out.WriteLine($"differ {source} {Quote(name)} {Quote(path)} tuning={Quote(finding.TuningValue)} simdata={Quote(finding.SimDataValue)}");
                    break;
                case SimDataCellStatus.OrderOnly:
                    context.Err.WriteLine($"note: {errSource} {Quote(name)} {Quote(path)}: order only ({finding.SimDataValue})");
                    break;
                default:
                    context.Err.WriteLine($"note: {errSource} {Quote(name)} {Quote(path)}: not judged ({ReasonName(finding.Reason)}) [{finding.Type}] tuning={Quote(finding.TuningValue)} simdata={Quote(finding.SimDataValue)}");
                    break;
            }
        }
    }

    private static void WriteSummary(Totals totals, int inputs, CliContext context)
    {
        var cells = totals.Cells;
        context.Err.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Checked {totals.Pairs} SimData resource(s) against their tuning in {inputs} input(s): {cells.Compared} cell(s) compared, {cells.Differ} differ, {cells.OrderOnly} list(s) in another order only, {cells.NotJudged} cell(s) not judged"));
        if (cells.NotJudged > 0)
        {
            var parts = Reasons().Where(r => cells.NotJudgedFor(r) > 0)
                .Select(r => string.Create(CultureInfo.InvariantCulture, $"{ReasonName(r)} {cells.NotJudgedFor(r)}"));
            context.Err.WriteLine("Not judged: " + string.Join(", ", parts));
        }

        context.Err.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"SimData without tuning in the input: {totals.NoTuning}, empty SimData skipped: {totals.Empty}, errors: {totals.Errors}, warnings: {totals.Warnings}"));
    }

    private static void WriteJson(Utf8JsonWriter w, SimDataPairResult result, bool all, CliContext context)
    {
        void Start(string status)
        {
            w.WriteStartObject();
            w.WriteString("status", status);
            w.WriteString("source", result.SimDataSource);
            if (result.SimDataKey is { } key)
                w.WriteString("key", KeyFormat.Compact(key));
        }

        if (result.Outcome == SimDataPairOutcome.Error)
        {
            Start("error");
            w.WriteString("text", context.Redactor.Redact(result.Error ?? string.Empty));
            w.WriteEndObject();
        }

        foreach (var warning in result.Warnings)
        {
            Start("warning");
            w.WriteString("text", context.Redactor.Redact(warning));
            w.WriteEndObject();
        }

        if (all && result.Outcome == SimDataPairOutcome.NoTuning)
        {
            Start("no-tuning");
            w.WriteEndObject();
        }

        foreach (var finding in result.Findings)
        {
            Start(finding.Status switch
            {
                SimDataCellStatus.Differ => "differ",
                SimDataCellStatus.OrderOnly => "order-only",
                _ => "not-judged",
            });
            if (result.TuningSource is not null)
                w.WriteString("tuningSource", result.TuningSource);
            w.WriteString("instance", finding.InstanceName);
            if (finding.TuningName is not null)
                w.WriteString("tuning", finding.TuningName);
            w.WriteString("path", finding.Path);
            w.WriteString("type", finding.Type);
            if (finding.Status == SimDataCellStatus.NotJudged)
                w.WriteString("reason", ReasonName(finding.Reason));
            if (finding.TuningValue is not null)
                w.WriteString("tuningValue", finding.TuningValue);
            if (finding.SimDataValue is not null)
                w.WriteString("simDataValue", finding.SimDataValue);
            w.WriteEndObject();
        }
    }

    private static void WriteJsonSummary(Utf8JsonWriter w, Totals totals, int inputs, bool all, bool complete)
    {
        var cells = totals.Cells;
        w.WriteStartObject("summary");
        w.WriteBoolean("complete", complete);
        w.WriteNumber("inputs", inputs);
        w.WriteNumber("simData", totals.SimData);
        w.WriteNumber("pairs", totals.Pairs);
        w.WriteNumber("noTuning", totals.NoTuning);
        w.WriteNumber("empty", totals.Empty);
        w.WriteNumber("errors", totals.Errors);
        w.WriteNumber("warnings", totals.Warnings);
        w.WriteNumber("compared", cells.Compared);
        w.WriteNumber("agree", cells.Agree);
        w.WriteNumber("differ", cells.Differ);
        w.WriteNumber("orderOnly", cells.OrderOnly);
        w.WriteNumber("notJudged", cells.NotJudged);
        w.WriteStartObject("notJudgedByReason");
        foreach (var reason in Reasons())
            w.WriteNumber(ReasonName(reason), cells.NotJudgedFor(reason));
        w.WriteEndObject();
        w.WriteBoolean("all", all);
        w.WriteEndObject();
    }

    private static IEnumerable<SimDataNotJudgedReason> Reasons() =>
        Enum.GetValues<SimDataNotJudgedReason>().Where(r => r != SimDataNotJudgedReason.None);

    internal static string ReasonName(SimDataNotJudgedReason reason) => reason switch
    {
        SimDataNotJudgedReason.Default => "default",
        SimDataNotJudgedReason.EmptyElement => "empty-element",
        SimDataNotJudgedReason.Enum => "enum",
        SimDataNotJudgedReason.VariantBody => "variant-body",
        SimDataNotJudgedReason.Shape => "shape",
        SimDataNotJudgedReason.Optional => "optional",
        SimDataNotJudgedReason.KeyForm => "key-form",
        SimDataNotJudgedReason.ValueFormat => "value-format",
        SimDataNotJudgedReason.ColumnType => "column-type",
        SimDataNotJudgedReason.ListTooLong => "list-too-long",
        SimDataNotJudgedReason.NoTuning => "no-tuning",
        _ => "none",
    };

    /// <summary>
    /// A value as one word of a line. A backslash is written as <c>\\</c> and a control character as an escape
    /// (<see cref="MessageText.Printable"/>), so that a value cannot start a new line and each escape reads back one
    /// way. The result is in double quotes, with each <c>"</c> written as <c>\"</c>, when it holds white space, a
    /// <c>"</c> or a <c>=</c>.
    /// </summary>
    internal static string Quote(string? value)
    {
        if (value is null)
            return "(none)";
        string printable = MessageText.Printable(value);
        bool plain = printable.Length > 0 && printable.All(c => !char.IsWhiteSpace(c) && c is not ('"' or '='));
        return plain ? printable : "\"" + printable.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    }
}
