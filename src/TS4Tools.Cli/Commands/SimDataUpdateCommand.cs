// No legacy equivalent: s4pe (legacy_references/Sims4Tools/s4pe/) is GUI-only and does not write a SimData value from its
// tuning (GitHub issue 295, step 3). The rule is in TS4Tools.Wrappers (SimDataTuningUpdate, SimDataCheckInput); this
// command reads the paths as 'simdata check' does, writes the new data, and reports the result. The package write is
// the write of 'replace --output' (ResourceCommands, PackageFiles.WriteEditedCopyAsync), whose legacy source is
// legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1634-1690 (ResourceReplace).

using TS4Tools.Package;
using TS4Tools.Wrappers;

namespace TS4Tools.Cli.Commands;

/// <summary><c>ts4tools simdata update &lt;path&gt;...</c>: write the values of the tuning into its SimData.</summary>
internal static partial class SimDataCommand
{
    private static readonly string[] UpdateOnlyFlags = ["--dry-run", "--partial", "--force"];

    private static readonly string[] UpdateOnlyValues = ["--output", "--key"];

    /// <summary>The result of one SimData, and what the run writes for it.</summary>
    private sealed class UpdateItem(SimDataUpdateResult result)
    {
        public SimDataUpdateResult Result { get; } = result;

        /// <summary>For a SimData of a package: the place of its entry among the entries with its key (0 for the first).</summary>
        public int Occurrence { get; init; }

        /// <summary>For a SimData file: the bytes to write (binary, or XML for a file in the XML form).</summary>
        public byte[]? FileBytes { get; set; }

        /// <summary>For a SimData file: the bytes of the file as the run read it.</summary>
        public byte[]? OldFileBytes { get; init; }

        /// <summary>An error of the run for this SimData (for example XML that does not give back the new data), or null.</summary>
        public string? Error { get; set; }

        /// <summary>True when the run wrote the new data.</summary>
        public bool Written { get; set; }

        /// <summary>True when the run writes the new data, if it writes at all.</summary>
        public bool HasNewData => Result.NewData is not null && Error is null;
    }

    private sealed class UpdateTotals
    {
        public SimDataCellCounts Cells { get; } = new();

        public int SimData { get; set; }

        public int Pairs { get; set; }

        public int WithDifferences { get; set; }

        public int NoTuning { get; set; }

        public int Empty { get; set; }

        public int Errors { get; set; }

        public int Warnings { get; set; }

        public int Refused { get; set; }

        public int ToUpdate { get; set; }

        public int CellsToWrite { get; set; }
    }

    private static async Task<int> UpdateAsync(ParsedArgs args, CliContext context)
    {
        if (args.Has("--all"))
            throw new UsageException("option --all is for 'simdata check', not 'simdata update'");
        bool asJson = args.Has("--json");
        bool dryRun = args.Has("--dry-run");
        bool partial = args.Has("--partial");
        string? output = args.Get("--output");
        var paths = args.Positionals.Skip(1).ToList();
        HashSet<ResourceKey>? keys = null;
        if (args.Get("--key") is { } keyList)
        {
            keys = [];
            foreach (var part in keyList.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                keys.Add(KeyFormat.ParseKey(part));
            if (keys.Count == 0)
                throw new UsageException("option --key needs at least one key");
        }

        string? package = CheckPackagePaths(paths, output, args.Has("--force"));
        var filter = new InputFilter(keys);
        var packages = new List<DbpfPackage>();
        try
        {
            List<InputSpec> inputs;
            int warnings;
            try
            {
                (inputs, warnings) = await BuildInputsAsync(paths, packages, context, filter).ConfigureAwait(false);
                if (keys is not null && keys.Where(k => !filter.Matched.Contains(k)).ToList() is { Count: > 0 } unmatched)
                {
                    throw new CliException(unmatched.Count == 1
                        ? $"--key {KeyFormat.Compact(unmatched[0])} matches no SimData of the input"
                        : $"--key {string.Join(",", unmatched.Select(KeyFormat.Compact))} match no SimData of the input");
                }
            }
            catch (Exception) when (asJson)
            {
                using (var json = new JsonOutput(context.Out))
                {
                    json.Writer.WriteStartObject();
                    json.Writer.WriteStartArray("findings");
                    json.Writer.WriteEndArray();
                    WriteUpdateJsonSummary(json.Writer, new UpdateTotals(), 0, dryRun, partial, written: null, complete: false);
                    json.Writer.WriteEndObject();
                }

                throw;
            }

            return await RunUpdateAsync(inputs, warnings, filter, package, output, dryRun, partial, asJson, context)
                .ConfigureAwait(false);
        }
        finally
        {
            foreach (var p in packages)
                await p.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The rules of a package path: it is the only path, and <c>--output</c> names a new file that is not the package.
    /// Returns the package path, or null when no path is a package.
    /// </summary>
    private static string? CheckPackagePaths(List<string> paths, string? output, bool force)
    {
        var package = paths.FirstOrDefault(p => File.Exists(p) && !Directory.Exists(p) && IsPackageFile(p));
        if (package is null)
        {
            if (output is not null)
                throw new UsageException("--output is for a package: give one package as the only <path>, or leave out --output to update an unpack folder or files in place");
            return null;
        }

        if (paths.Count > 1)
            throw new UsageException("a package must be the only <path> of 'simdata update'");
        if (output is null)
            throw new UsageException("a package needs --output <new.package>: 'simdata update' never writes to the input package");
        var match = FileIdentity.Compare(output, package);
        if (match == FileMatch.Unknown)
            throw new UsageException("cannot tell whether --output is the same file as the package; choose another output file");
        if (match == FileMatch.Same)
            throw new UsageException("--output is the same file as the package; choose another output file");
        if (File.Exists(output) && !force)
            throw new CliException($"output package exists: {output} (use --force to overwrite)");
        return package;
    }

    private static bool IsPackageFile(string path)
    {
        try
        {
            return IsPackage(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static async Task<int> RunUpdateAsync(List<InputSpec> inputs, int warnings, InputFilter filter, string? package,
        string? output, bool dryRun, bool partial, bool asJson, CliContext context)
    {
        var ct = context.CancellationToken;
        var options = new SimDataUpdateOptions { AllowPartial = partial };
        var totals = new UpdateTotals { Warnings = warnings };
        var items = new List<UpdateItem>();
        var inputErrors = new List<InputSpec>();
        var notes = new List<string>();

        // 1. Every result first. Nothing is written before all SimData are read and updated in memory.
        foreach (var spec in inputs)
        {
            if (spec.Input is null)
            {
                totals.Errors++;
                inputErrors.Add(spec);
                continue;
            }

            var occurrences = new Dictionary<ResourceKey, int>();
            await foreach (var result in spec.Input.UpdateAsync(options, ct).ConfigureAwait(false))
            {
                int occurrence = 0;
                if (spec.IsPackage && result.SimDataKey is { ResourceType: SimDataTuningCheck.SimDataTypeId } key)
                {
                    occurrence = occurrences.GetValueOrDefault(key);
                    occurrences[key] = occurrence + 1;
                }

                var item = new UpdateItem(result)
                {
                    Occurrence = occurrence,
                    OldFileBytes = spec.IsPackage ? null : filter.FileData.GetValueOrDefault(result.SimDataSource),
                };
                if (!spec.IsPackage && item.HasNewData)
                    PrepareFile(item, notes, context);
                items.Add(item);
                CountUpdate(item, totals);
            }
        }

        // 2. Write, when the rules allow it. Ctrl+C before this point changes nothing.
        ct.ThrowIfCancellationRequested();
        bool blocked = totals.Errors > 0 || totals.Refused > 0;
        bool write = !dryRun && (partial || !blocked);
        var toWrite = write ? items.Where(i => i.HasNewData).ToList() : [];
        string? writeError = null;
        var writeNotes = new List<string>();
        if (toWrite.Count > 0)
        {
            try
            {
                if (package is not null)
                    await WritePackageAsync(package, output!, toWrite, ct).ConfigureAwait(false);
                else
                    await WriteFilesAsync(toWrite, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CliException or PackageFormatException
                                           or OperationCanceledException)
            {
                writeError = ex is OperationCanceledException ? "cancelled" : context.Redactor.RedactMessage(ex);
                if (package is null)
                {
                    foreach (var item in toWrite)
                        writeNotes.Add($"{(item.Written ? "changed" : "not changed")}: {Quote(context.Redactor.Redact(item.Result.SimDataSource))}");
                }
            }
        }

        // 3. Report.
        string written = WrittenText(toWrite, package, output, dryRun, write, blocked, partial, writeError, totals);
        if (asJson)
        {
            using var json = new JsonOutput(context.Out);
            var w = json.Writer;
            w.WriteStartObject();
            w.WriteStartArray("findings");
            foreach (var spec in inputErrors)
            {
                w.WriteStartObject();
                w.WriteString("status", "error");
                w.WriteString("source", spec.Path);
                w.WriteString("text", context.Redactor.Redact(spec.Error ?? string.Empty));
                w.WriteEndObject();
            }

            foreach (var item in items)
                WriteUpdateJson(w, item, context);
            w.WriteEndArray();
            WriteUpdateJsonSummary(w, totals, inputs.Count, dryRun, partial, written, complete: writeError is null);
            w.WriteEndObject();
        }
        else
        {
            foreach (var spec in inputErrors)
                context.Err.WriteLine($"error: {Quote(context.Redactor.Redact(spec.Path))}: {Printable(context.Redactor.Redact(spec.Error))}");
            foreach (var item in items)
                WriteUpdateText(item, context);
            foreach (var note in notes)
                context.Err.WriteLine("note: " + note);
            WriteUpdateSummary(totals, inputs.Count, written, context);
        }

        if (writeError is not null)
        {
            context.Err.WriteLine($"error: the write failed: {Printable(writeError)}");
            foreach (var note in writeNotes)
                context.Err.WriteLine("note: " + note);
        }

        return blocked || writeError is not null ? ExitCodes.Failure : ExitCodes.Success;
    }

    /// <summary>
    /// The bytes of a SimData file in the form that it was read in: binary stays binary, and SimData XML gets the XML of
    /// <see cref="SimDataXml.ToXml"/>, which must give back the new data exactly.
    /// </summary>
    private static void PrepareFile(UpdateItem item, List<string> notes, CliContext context)
    {
        var data = item.Result.NewData!;
        var key = item.Result.SimDataKey!.Value;
        if (item.OldFileBytes is not { } old)
        {
            item.Error = "the run did not keep the bytes of the file";
            return;
        }

        if (!S4sName.IsSimDataXml(key, old))
        {
            item.FileBytes = data;
            return;
        }

        try
        {
            byte[] xml = SimDataXml.ToXml(data);
            if (!SimDataXml.FromXml(xml).AsSpan().SequenceEqual(data))
            {
                item.Error = "the XML of the new data does not give back the same bytes, so the file cannot stay XML";
                return;
            }

            item.FileBytes = xml;
            int changed = OtherTextForms(old, SimDataXml.ToXml(SimDataXml.FromXml(old)));
            if (changed > 0)
            {
                notes.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{Quote(context.Redactor.Redact(item.Result.SimDataSource))}: the file writes {changed} value(s) in another text form than this tool (for example a decimal with more or fewer digits). The new file has the text form of this tool, with the same values."));
            }
        }
        catch (ResourceFormatException ex)
        {
            item.Error = "the new data cannot be written as XML: " + context.Redactor.RedactMessage(ex);
        }
    }

    /// <summary>The number of <c>&lt;T&gt;</c> texts that differ between two SimData XML texts of the same data.</summary>
    private static int OtherTextForms(byte[] fileXml, byte[] toolXml)
    {
        if (fileXml.AsSpan().SequenceEqual(toolXml))
            return 0;
        var a = Texts(fileXml);
        var b = Texts(toolXml);
        int changed = Math.Abs(a.Count - b.Count);
        for (int i = 0; i < Math.Min(a.Count, b.Count); i++)
        {
            if (a[i] != b[i])
                changed++;
        }

        return changed;
    }

    private static List<string> Texts(byte[] xml)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var stream = new MemoryStream(xml, writable: false);
        using var reader = XmlReader.Create(stream, settings);
        var document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        return document.Descendants("T").Select(t => t.Value).ToList();
    }

    private static void CountUpdate(UpdateItem item, UpdateTotals totals)
    {
        var result = item.Result;
        totals.SimData++;
        totals.Warnings += result.Warnings.Count;
        if (result.Check is { Outcome: SimDataPairOutcome.Compared } check)
        {
            totals.Pairs++;
            totals.Cells.Add(check.Counts);
            if (check.Counts.Differ > 0)
                totals.WithDifferences++;
        }

        switch (result.Outcome)
        {
            case SimDataUpdateOutcome.NoTuning:
                totals.NoTuning++;
                break;
            case SimDataUpdateOutcome.Empty:
                totals.Empty++;
                break;
            case SimDataUpdateOutcome.Error:
                totals.Errors++;
                break;
        }

        if (item.Error is not null)
            totals.Errors++;
        totals.Refused += result.Refused.Count;
        if (result.Outcome != SimDataUpdateOutcome.Error && item.Error is null && result.Updated.Count > 0)
        {
            totals.ToUpdate++;
            totals.CellsToWrite += result.Updated.Count;
        }
    }

    /// <summary>Writes the output package: a copy of the input in which each updated SimData entry has its new data.</summary>
    private static Task WritePackageAsync(string package, string output, List<UpdateItem> items, CancellationToken ct) =>
        PackageFiles.WriteEditedCopyAsync(package, output, async (temp, token) =>
        {
            var copy = await DbpfPackage.OpenAsync(temp, readWrite: true, token).ConfigureAwait(false);
            await using (copy.ConfigureAwait(false))
            {
                foreach (var item in items)
                {
                    var key = item.Result.SimDataKey!.Value;
                    var entry = copy.Resources.Where(e => !e.IsDeleted && e.Key == key).ElementAtOrDefault(item.Occurrence)
                        ?? throw new CliException($"resource {KeyFormat.Compact(key)} not found in the copy of the package");
                    // As 'replace': the entry keeps its place in the index and its compression label.
                    copy.ReplaceResource(entry, item.Result.NewData!);
                }

                await copy.SaveAsync(token).ConfigureAwait(false);
            }

            foreach (var item in items)
                item.Written = true;
        }, ct);

    /// <summary>
    /// Writes each SimData file in place, through a temporary file beside it and a rename. A file that changed after the
    /// run read it stops the write.
    /// </summary>
    private static async Task WriteFilesAsync(List<UpdateItem> items, CancellationToken ct)
    {
        foreach (var item in items)
        {
            ct.ThrowIfCancellationRequested();
            string path = item.Result.SimDataSource;
            byte[] now = await ReadSharedAsync(path, ct).ConfigureAwait(false);
            if (!now.AsSpan().SequenceEqual(item.OldFileBytes))
                throw new CliException($"{path} changed after 'simdata update' read it, so it is not written");
            await AsmCommand.WriteFileAsync(path, item.FileBytes!, ct).ConfigureAwait(false);
            item.Written = true;
        }
    }

    private static string WrittenText(List<UpdateItem> toWrite, string? package, string? output, bool dryRun, bool write,
        bool blocked, bool partial, string? writeError, UpdateTotals totals)
    {
        if (writeError is not null)
        {
            int changed = toWrite.Count(i => i.Written);
            return package is not null || changed == 0
                ? "Wrote nothing: the write failed"
                : string.Create(CultureInfo.InvariantCulture, $"Wrote {changed} of {toWrite.Count} file(s): the write failed");
        }

        if (dryRun)
            return "Wrote nothing: --dry-run";
        if (!write)
        {
            var why = new List<string>();
            if (totals.Refused > 0)
                why.Add(string.Create(CultureInfo.InvariantCulture, $"{totals.Refused} difference(s) refused"));
            if (totals.Errors > 0)
                why.Add(string.Create(CultureInfo.InvariantCulture, $"{totals.Errors} error(s)"));
            return $"Wrote nothing: {string.Join(" and ", why)}{(partial ? "" : " (--partial writes the SimData that can be updated)")}";
        }

        if (toWrite.Count == 0)
            return package is not null ? $"Wrote nothing: no SimData to update, so no {output} was made" : "Wrote nothing: no SimData to update";
        return package is not null
            ? string.Create(CultureInfo.InvariantCulture, $"Wrote {output} with {toWrite.Count} updated SimData resource(s)")
            : string.Create(CultureInfo.InvariantCulture, $"Wrote {toWrite.Count} SimData file(s) in place");
    }

    private static void WriteUpdateText(UpdateItem item, CliContext context)
    {
        var result = item.Result;
        string source = Quote(result.SimDataSource);
        string errSource = Quote(context.Redactor.Redact(result.SimDataSource));
        if (result.Outcome == SimDataUpdateOutcome.Error)
            context.Err.WriteLine($"error: {errSource}: {Printable(context.Redactor.Redact(result.Error))}");
        if (item.Error is not null)
            context.Err.WriteLine($"error: {errSource}: {Printable(context.Redactor.Redact(item.Error))}");
        foreach (var warning in result.Warnings)
            context.Warn($"{errSource}: {Printable(context.Redactor.Redact(warning))}");
        string verb = item.Written ? "updated" : "would-update";
        if (item.Error is null)
        {
            foreach (var cell in result.Updated)
            {
                var f = cell.Finding;
                context.Out.WriteLine($"{verb} {source} {Quote(f.TuningName ?? f.InstanceName)} {Quote(PathText(f))} old={Quote(cell.OldValue)} new={Quote(cell.NewValue)}");
            }
        }

        foreach (var cell in result.Refused)
        {
            var f = cell.Finding;
            context.Out.WriteLine($"refused {source} {Quote(f.TuningName ?? f.InstanceName)} {Quote(PathText(f))} tuning={Quote(f.TuningValue)} simdata={Quote(f.SimDataValue)} reason={Quote(cell.Reason)}");
        }
    }

    private static string PathText(SimDataCellFinding finding) => finding.Path.Length == 0 ? "(instance)" : finding.Path;

    private static void WriteUpdateSummary(UpdateTotals totals, int inputs, string written, CliContext context)
    {
        var cells = totals.Cells;
        context.Err.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Read {totals.Pairs} SimData resource(s) with tuning in {inputs} input(s): {totals.WithDifferences} with differences, {totals.ToUpdate} to update ({totals.CellsToWrite} cell(s)), {totals.Refused} cell(s) refused, errors: {totals.Errors}, warnings: {totals.Warnings}"));
        context.Err.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"SimData without tuning in the input: {totals.NoTuning}, empty SimData skipped: {totals.Empty}"));
        if (cells.NotJudged > 0)
        {
            var parts = Reasons().Where(r => cells.NotJudgedFor(r) > 0)
                .Select(r => string.Create(CultureInfo.InvariantCulture, $"{ReasonName(r)} {cells.NotJudgedFor(r)}"));
            context.Err.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Not compared: {cells.NotJudged} cell(s) ({string.Join(", ", parts)}). The update does not write them, and they can still differ from the tuning."));
        }

        context.Err.WriteLine(Printable(context.Redactor.Redact(written)));
    }

    private static void WriteUpdateJson(Utf8JsonWriter w, UpdateItem item, CliContext context)
    {
        var result = item.Result;
        void Start(string status)
        {
            w.WriteStartObject();
            w.WriteString("status", status);
            w.WriteString("source", result.SimDataSource);
            if (result.SimDataKey is { } key)
                w.WriteString("key", KeyFormat.Compact(key));
        }

        void Cell(SimDataCellFinding f)
        {
            if (result.TuningSource is not null)
                w.WriteString("tuningSource", result.TuningSource);
            w.WriteString("instance", f.InstanceName);
            if (f.TuningName is not null)
                w.WriteString("tuning", f.TuningName);
            w.WriteString("path", f.Path);
            w.WriteString("type", f.Type);
        }

        foreach (var error in new[] { result.Outcome == SimDataUpdateOutcome.Error ? result.Error : null, item.Error })
        {
            if (error is null)
                continue;
            Start("error");
            w.WriteString("text", context.Redactor.Redact(error));
            w.WriteEndObject();
        }

        foreach (var warning in result.Warnings)
        {
            Start("warning");
            w.WriteString("text", context.Redactor.Redact(warning));
            w.WriteEndObject();
        }

        if (item.Error is null)
        {
            foreach (var cell in result.Updated)
            {
                Start(item.Written ? "updated" : "would-update");
                Cell(cell.Finding);
                w.WriteString("oldValue", cell.OldValue);
                w.WriteString("newValue", cell.NewValue);
                w.WriteEndObject();
            }
        }

        foreach (var cell in result.Refused)
        {
            Start("refused");
            Cell(cell.Finding);
            if (cell.Finding.TuningValue is not null)
                w.WriteString("tuningValue", cell.Finding.TuningValue);
            if (cell.Finding.SimDataValue is not null)
                w.WriteString("simDataValue", cell.Finding.SimDataValue);
            w.WriteString("reason", cell.Reason);
            w.WriteEndObject();
        }
    }

    private static void WriteUpdateJsonSummary(Utf8JsonWriter w, UpdateTotals totals, int inputs, bool dryRun, bool partial,
        string? written, bool complete)
    {
        var cells = totals.Cells;
        w.WriteStartObject("summary");
        w.WriteBoolean("complete", complete);
        w.WriteNumber("inputs", inputs);
        w.WriteNumber("simData", totals.SimData);
        w.WriteNumber("pairs", totals.Pairs);
        w.WriteNumber("withDifferences", totals.WithDifferences);
        w.WriteNumber("toUpdate", totals.ToUpdate);
        w.WriteNumber("cellsToWrite", totals.CellsToWrite);
        w.WriteNumber("refused", totals.Refused);
        w.WriteNumber("noTuning", totals.NoTuning);
        w.WriteNumber("empty", totals.Empty);
        w.WriteNumber("errors", totals.Errors);
        w.WriteNumber("warnings", totals.Warnings);
        w.WriteNumber("notJudged", cells.NotJudged);
        w.WriteStartObject("notJudgedByReason");
        foreach (var reason in Reasons())
            w.WriteNumber(ReasonName(reason), cells.NotJudgedFor(reason));
        w.WriteEndObject();
        w.WriteBoolean("dryRun", dryRun);
        w.WriteBoolean("partial", partial);
        if (written is not null)
            w.WriteString("written", written);
        w.WriteEndObject();
    }
}
