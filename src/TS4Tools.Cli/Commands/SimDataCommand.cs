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
        file whose name is a key. All files that are given on their own form one input. Each SimData
        pairs with the tuning of the same instance in the same input: a tuning file, or the combined
        tuning (0x62E94D38) of a game package. The group of the SimData is the FNV-24 hash of the
        instance type of the tuning: it chooses between tunings of one instance. The SimData of
        module tuning pairs with the class of the name of its table (module.Class).

        The check compares only the tunables that the tuning states. It finds each column by its
        name in the schema of the SimData. A list is compared as a multiset: the same items in
        another order are not a difference, because the game itself ships such lists.

        Output: one line on standard output for each difference:
          differ <source> <tuning name> <column path> tuning=<value> simdata=<value>
        A path has column names joined by '.', [n] for item n of a list in the tuning, /option for
        the value of a variant, and (name) for the name of the instance.
        Standard error gets an error line for each resource that cannot be read (the check goes on
        with the others), a warning line for a pairing that looks wrong, and a summary.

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

        Exit codes: 0 no difference, 1 a difference or a resource that cannot be read, 2 usage error.
        """,
        2, int.MaxValue, ["--json", "--all"], []);

    public static async Task<int> RunAsync(ParsedArgs args, CliContext context)
    {
        if (args.Positionals[0] != "check")
            throw new UsageException($"unknown action '{args.Positionals[0]}' for 'simdata' (check)");
        bool all = args.Has("--all");
        var packages = new List<DbpfPackage>();
        try
        {
            var inputs = await BuildInputsAsync(args.Positionals.Skip(1).ToList(), packages, context).ConfigureAwait(false);
            return await CheckAsync(inputs, args.Has("--json"), all, context).ConfigureAwait(false);
        }
        finally
        {
            foreach (var package in packages)
                await package.DisposeAsync().ConfigureAwait(false);
        }
    }

    // ---- inputs ----

    /// <summary>The inputs of the paths. The packages that it opens go to <paramref name="packages"/>, which the caller closes.</summary>
    private static async Task<List<SimDataCheckInput>> BuildInputsAsync(IReadOnlyList<string> paths, List<DbpfPackage> packages,
        CliContext context)
    {
        var inputs = new List<SimDataCheckInput>();
        SimDataCheckInput? files = null;
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                inputs.Add(FolderInput(path));
            }
            else if (!File.Exists(path))
            {
                throw new CliException($"path not found: {path}");
            }
            else if (IsPackage(path))
            {
                var package = await PackageFiles.OpenReadAsync(path, context.CancellationToken).ConfigureAwait(false);
                packages.Add(package);
                inputs.Add(PackageInput(path, package, context));
            }
            else
            {
                if (KeyOf(Path.GetFileName(path)) is not { } key)
                    throw new CliException($"{path}: the file name holds no resource key (TTTTTTTT_GGGGGGGG_IIIIIIIIIIIIIIII or the S4S form)");
                files ??= new SimDataCheckInput();
                AddFile(files, key, path);
            }
        }

        if (files is not null)
            inputs.Add(files);
        return inputs;
    }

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

    private static async Task<int> CheckAsync(List<SimDataCheckInput> inputs, bool asJson, bool all, CliContext context)
    {
        var options = new SimDataCheckOptions { KeepAll = all };
        var totals = new Totals();
        JsonOutput? json = asJson ? new JsonOutput(context.Out) : null;
        try
        {
            json?.Writer.WriteStartObject();
            json?.Writer.WriteStartArray("findings");
            foreach (var input in inputs)
            {
                await foreach (var result in input.CheckAsync(options, context.CancellationToken).ConfigureAwait(false))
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

            if (json is not null)
            {
                json.Writer.WriteEndArray();
                WriteJsonSummary(json.Writer, totals, inputs.Count, all);
                json.Writer.WriteEndObject();
            }
            else
            {
                WriteSummary(totals, inputs.Count, context);
            }
        }
        finally
        {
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
        string source = result.SimDataSource;
        if (result.Outcome == SimDataPairOutcome.Error)
            context.Err.WriteLine($"error: {source}: {result.Error}");
        foreach (var warning in result.Warnings)
            context.Warn($"{source}: {warning}");
        if (all && result.Outcome == SimDataPairOutcome.NoTuning)
            context.Err.WriteLine($"note: {source}: no tuning in the input");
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
                    context.Err.WriteLine($"note: {source} {Quote(name)} {Quote(path)}: order only ({finding.SimDataValue})");
                    break;
                default:
                    context.Err.WriteLine($"note: {source} {Quote(name)} {Quote(path)}: not judged ({ReasonName(finding.Reason)}) [{finding.Type}] tuning={Quote(finding.TuningValue)} simdata={Quote(finding.SimDataValue)}");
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

    private static void WriteJsonSummary(Utf8JsonWriter w, Totals totals, int inputs, bool all)
    {
        var cells = totals.Cells;
        w.WriteStartObject("summary");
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
    /// A value as one word of a line: as it is when it has no white space, quote or '=', else in double quotes with
    /// '\' and '"' escaped. Control characters are escaped in both forms, so that a value cannot start a new line.
    /// </summary>
    internal static string Quote(string? value)
    {
        if (value is null)
            return "(none)";
        string printable = MessageText.Printable(value, escapeBackslash: false);
        bool plain = printable.Length > 0 && printable.All(c => !char.IsWhiteSpace(c) && c is not ('"' or '='));
        return plain ? printable : "\"" + printable.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    }
}
