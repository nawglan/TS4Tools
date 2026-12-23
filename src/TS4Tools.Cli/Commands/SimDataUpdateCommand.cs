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
    private sealed class UpdateItem
    {
        private readonly bool _hasNewData;

        public UpdateItem(SimDataUpdateResult result)
        {
            Result = result;
            _hasNewData = result.NewData is not null;
        }

        public SimDataUpdateResult Result { get; }

        /// <summary>For a SimData of a package: the place of its entry among the entries with its key (0 for the first).</summary>
        public int Occurrence { get; init; }

        /// <summary>For a SimData file: the bytes to write (binary, or XML for a file in the XML form).</summary>
        public byte[]? FileBytes { get; set; }

        /// <summary>For a SimData file: the bytes of the file as the run read it.</summary>
        public byte[]? OldFileBytes { get; set; }

        /// <summary>An error of the run for this SimData (for example XML that does not give back the new data), or null.</summary>
        public string? Error { get; set; }

        /// <summary>True when the run wrote the new data.</summary>
        public bool Written { get; set; }

        /// <summary>True when the run writes the new data, if it writes at all.</summary>
        public bool HasNewData => _hasNewData && Error is null;

        /// <summary>True after <see cref="Drop"/>: the item is only reported.</summary>
        public bool Dropped { get; private set; }

        /// <summary>Lets the data of an item that the run does not write go: only its cells are reported.</summary>
        public void Drop()
        {
            Result.NewData = null;
            FileBytes = null;
            OldFileBytes = null;
            Dropped = true;
        }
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

        public Dictionary<SimDataRefusalReason, int> RefusedBy { get; } = [];

        public int ToUpdate { get; set; }

        public int CellsToWrite { get; set; }
    }

    /// <summary>The state of one run, which the JSON guard of <see cref="UpdateAsync"/> reports when the run stops.</summary>
    private sealed class UpdateRun(bool dryRun, bool partial)
    {
        public bool DryRun { get; } = dryRun;

        public bool Partial { get; } = partial;

        public UpdateTotals Totals { get; } = new();

        public List<UpdateItem> Items { get; } = [];

        public List<InputSpec> InputErrors { get; } = [];

        public List<string> Notes { get; } = [];

        /// <summary>The warning for the keys that match no SimData of the inputs that were read, when an input was not read.</summary>
        public string? KeyWarning { get; set; }

        /// <summary>The keys of <see cref="KeyWarning"/>.</summary>
        public List<ResourceKey> UnmatchedKeys { get; } = [];

        public int Inputs { get; set; }

        /// <summary>The JSON document on standard output, once the report started it.</summary>
        public JsonOutput? Json { get; set; }

        /// <summary>True when the report ended the JSON document.</summary>
        public bool Complete { get; set; }

        /// <summary>True with <c>--key</c>: the run read only the selected SimData.</summary>
        public bool Keyed { get; init; }
    }

    private static async Task<int> UpdateAsync(ParsedArgs args, CliContext context)
    {
        if (args.Has("--all"))
            throw new UsageException("option --all is for 'simdata check', not 'simdata update'");
        bool asJson = args.Has("--json");
        bool force = args.Has("--force");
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

        // Usage errors (exit 2) end the run before the guard below, with no JSON, as in 'simdata check'.
        string? package = CheckPackagePaths(paths, output);
        var run = new UpdateRun(args.Has("--dry-run"), args.Has("--partial")) { Keyed = keys is not null };
        var packages = new List<DbpfPackage>();
        var filter = new InputFilter(keys) { SourcePath = package };
        try
        {
            bool outputExisted = false;
            if (package is not null)
            {
                // The output is checked before the long read, as 'blender' does: a folder, or a folder that does not
                // exist, would only fail at the rename at the end.
                CheckOutputPath(output!);
                outputExisted = File.Exists(output);
                if (outputExisted && !force)
                    throw new CliException($"output package exists: {output} (use --force to overwrite)");
            }

            // The inputs open the package through one handle (InputFilter.SourcePath), as the source of 'unpack --type'.
            // The write copies the bytes of that handle and stops when the file changed (see WritePackageAsync). A
            // package that cannot be opened is an input error, as in 'simdata check'.
            var (inputs, warnings) = await BuildInputsAsync(paths, packages, context, filter).ConfigureAwait(false);
            run.Inputs = inputs.Count;
            run.Totals.Warnings = warnings;
            if (keys is not null && keys.Where(k => !filter.Matched.Contains(k)).ToList() is { Count: > 0 } unmatched)
            {
                string named = $"--key {string.Join(",", unmatched.Select(KeyFormat.Compact))} {(unmatched.Count == 1 ? "matches" : "match")}";
                // A key can be in an input that was not read: with an input error, the input error is the error of
                // the run, and the key gets a warning (also when no input was read).
                if (!inputs.Any(i => i.Error is not null))
                    throw new CliException($"{named} no SimData of the input");
                run.KeyWarning = $"{named} no SimData of the inputs that were read. An input was not read, so the key can be in that input";
                run.UnmatchedKeys.AddRange(unmatched);
                run.Totals.Warnings++;
            }

            return await RunUpdateAsync(run, inputs, filter, package, filter.Source, output, outputExisted, asJson, context).ConfigureAwait(false);
        }
        finally
        {
            try
            {
                // Every exit 1 (an error, a failure or a cancel) still gives a valid JSON document: the findings so far
                // and a summary with "complete": false, as 'simdata check' does. A standard output that fails here
                // ends the run with that error, and the packages are still closed.
                if (asJson && !run.Complete)
                    EndJsonOfAStoppedRun(run, context);
                run.Json?.Dispose();
            }
            finally
            {
                foreach (var p in packages)
                    await p.DisposeAsync().ConfigureAwait(false);
                if (filter.Source is not null)
                    await filter.Source.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Refuses an output that is a folder, or whose folder does not exist (the rules of 'blender').</summary>
    private static void CheckOutputPath(string output)
    {
        if (Directory.Exists(output))
            throw new CliException($"the output is a folder: {output}");
        string? folder = Path.GetDirectoryName(output);
        if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
            throw new CliException($"the folder of the output does not exist: {folder}");
    }

    /// <summary>
    /// The rules of a package path, which are usage errors: it is the only path, and <c>--output</c> names another file.
    /// Returns the package path, or null when no path is a package.
    /// </summary>
    private static string? CheckPackagePaths(List<string> paths, string? output)
    {
        var kinds = paths.Select(p => (Path: p, Kind: KindOf(p))).ToList();
        var package = kinds.FirstOrDefault(k => k.Kind == PathKind.Package).Path;
        if (package is null)
        {
            // A path that does not exist or cannot be read gives the error of 'simdata check' (exit 1), not the
            // --output rule: the user can have meant a package there. With no input, the run writes nothing.
            const string Rule = "--output is for a package: give one package as the only <path>, or leave out --output to update an unpack folder or files in place";
            if (output is not null && kinds.Any(k => k.Kind is PathKind.Folder))
                throw new UsageException(Rule);
            // A file that the user can have meant as the package: say what is wrong with it.
            if (output is not null && kinds.FirstOrDefault(k => k.Kind is PathKind.Other).Path is { } file)
                throw new UsageException($"{Quote(file)}: the file is no package (it does not start with DBPF), and {Rule}");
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
        return package;
    }

    private enum PathKind
    {
        Missing,
        Unreadable,
        Folder,
        Package,
        Other,
    }

    private static PathKind KindOf(string path)
    {
        if (Directory.Exists(path))
            return PathKind.Folder;
        if (!File.Exists(path))
            return PathKind.Missing;
        try
        {
            return IsPackage(path) ? PathKind.Package : PathKind.Other;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return PathKind.Unreadable;
        }
    }

    private static async Task<int> RunUpdateAsync(UpdateRun run, List<InputSpec> inputs, InputFilter filter, string? package,
        SourcePackage? source, string? output, bool outputExisted, bool asJson, CliContext context)
    {
        var ct = context.CancellationToken;
        var options = new SimDataUpdateOptions { AllowPartial = run.Partial };
        var totals = run.Totals;
        var items = run.Items;
        bool dropAll = run.DryRun;

        // 1. Every result first. Nothing is written before all SimData are read and updated in memory.
        // Memory: the run keeps the new data (and for a file the old and the new bytes) of each SimData that it can
        // write, until it writes. That is at most the decompressed size of the SimData of the input that differ from
        // their tuning, two or three times, and each SimData is within the limits of its readers (SimDataXml and the
        // package reader). A dry run, and a run that a refusal or an error stops (without --partial), keep no data:
        // the run drops it as soon as it knows that it does not write.
        foreach (var spec in inputs)
        {
            if (spec.Input is null)
            {
                totals.Errors++;
                run.InputErrors.Add(spec);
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

                var item = new UpdateItem(result) { Occurrence = occurrence };
                if (!spec.IsPackage && filter.FileData.Remove(result.SimDataSource, out var old) && item.HasNewData)
                    item.OldFileBytes = old;
                // Also in a dry run: an XML form that does not give back the new data is an error of the run that writes.
                if (!spec.IsPackage && item.HasNewData)
                    PrepareFile(item, run.Notes, context);
                items.Add(item);
                CountUpdate(item, totals);
                if (!dropAll && !run.Partial && (totals.Errors > 0 || totals.Refused > 0))
                {
                    dropAll = true;
                    foreach (var earlier in items)
                        earlier.Drop();
                }
                else if (dropAll || !item.HasNewData)
                {
                    item.Drop();
                }

                context.AfterSimDataRead?.Invoke(result.SimDataSource);
            }
        }

        // 2. Write, when the rules allow it. Ctrl+C before this point changes nothing.
        ct.ThrowIfCancellationRequested();
        bool blocked = totals.Errors > 0 || totals.Refused > 0;
        bool write = !run.DryRun && (run.Partial || !blocked);
        var toWrite = write ? items.Where(i => i.HasNewData).ToList() : [];
        // A package run that succeeds writes --output also when no SimData needs an update: exit 0 means that the output
        // holds the result. A run that writes no SimData because of a refusal or an error leaves --output as it is.
        bool copy = write && package is not null && toWrite.Count == 0 && !blocked;
        string? writeError = null;
        var writeNotes = new List<string>();
        if (toWrite.Count > 0 || copy)
        {
            try
            {
                if (package is not null)
                    await WritePackageAsync(source!, output!, toWrite, context, ct).ConfigureAwait(false);
                else
                    await WriteFilesAsync(toWrite, context, ct).ConfigureAwait(false);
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
        string written = WrittenText(toWrite, package, output, outputExisted, copy, run, write, blocked, writeError);
        if (asJson)
        {
            // What the run wrote is also on standard error: when standard output is closed or full, the JSON is lost,
            // and the user still learns which files changed.
            if (writeError is null ? toWrite.Count > 0 || copy : toWrite.Any(i => i.Written))
                context.Err.WriteLine(Printable(context.Redactor.Redact(written)));
            StartJson(run, context);
            WriteJsonFindings(run, context);
            var w = run.Json!.Writer;
            w.WriteEndArray();
            WriteUpdateJsonSummary(w, run, written, complete: writeError is null);
            w.WriteEndObject();
            run.Complete = true;
        }
        else
        {
            foreach (var spec in run.InputErrors)
                context.Err.WriteLine($"error: {Quote(context.Redactor.Redact(spec.Path))}: {Printable(context.Redactor.Redact(spec.Error))}");
            if (run.KeyWarning is not null)
                context.Warn("simdata: " + run.KeyWarning);
            foreach (var item in items)
                WriteUpdateText(item, context);
            foreach (var note in run.Notes)
                context.Err.WriteLine("note: " + note);
            WriteUpdateSummary(run, written, context);
        }

        if (writeError is not null)
        {
            context.Err.WriteLine($"error: the write failed: {Printable(writeError)}");
            foreach (var note in writeNotes)
                context.Err.WriteLine("note: " + note);
        }

        return blocked || writeError is not null ? ExitCodes.Failure : ExitCodes.Success;
    }

    /// <summary>Starts the JSON document: the object and the list of findings.</summary>
    private static void StartJson(UpdateRun run, CliContext context)
    {
        run.Json = new JsonOutput(context.Out);
        run.Json.Writer.WriteStartObject();
        run.Json.Writer.WriteStartArray("findings");
    }

    /// <summary>Writes the findings of the run so far, and drains the writer after each SimData.</summary>
    private static void WriteJsonFindings(UpdateRun run, CliContext context)
    {
        var json = run.Json!;
        foreach (var spec in run.InputErrors)
        {
            json.Writer.WriteStartObject();
            json.Writer.WriteString("status", "error");
            json.Writer.WriteString("source", spec.Path);
            json.Writer.WriteString("text", context.Redactor.Redact(spec.Error ?? string.Empty));
            json.Writer.WriteEndObject();
            json.Drain();
        }

        if (run.KeyWarning is not null)
        {
            // No source: the warning is about an option, not about a path that a script opens.
            json.Writer.WriteStartObject();
            json.Writer.WriteString("status", "warning");
            json.Writer.WriteString("option", "--key");
            json.Writer.WriteStartArray("keys");
            foreach (var key in run.UnmatchedKeys)
                json.Writer.WriteStringValue(KeyFormat.Compact(key));
            json.Writer.WriteEndArray();
            json.Writer.WriteString("text", run.KeyWarning);
            json.Writer.WriteEndObject();
            json.Drain();
        }

        foreach (var item in run.Items)
        {
            WriteUpdateJson(json.Writer, item, context);
            json.Drain();
        }
    }

    /// <summary>
    /// Ends the JSON document of a run that stopped (an error, a failure or a cancel): the findings so far, then a summary
    /// with <c>"complete": false</c>. A document that the report started is closed where it stopped.
    /// </summary>
    private static void EndJsonOfAStoppedRun(UpdateRun run, CliContext context)
    {
        if (run.Json is null)
        {
            StartJson(run, context);
            WriteJsonFindings(run, context);
        }

        var w = run.Json!.Writer;
        while (w.CurrentDepth > 2)
            w.WriteEndObject();
        if (w.CurrentDepth == 2)
            w.WriteEndArray();
        if (w.CurrentDepth == 1)
        {
            WriteUpdateJsonSummary(w, run, written: null, complete: false);
            w.WriteEndObject();
        }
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
        foreach (var cell in result.Refused)
            totals.RefusedBy[cell.ReasonCode] = totals.RefusedBy.GetValueOrDefault(cell.ReasonCode) + 1;
        if (result.Outcome != SimDataUpdateOutcome.Error && item.Error is null && result.Updated.Count > 0)
        {
            totals.ToUpdate++;
            totals.CellsToWrite += result.Updated.Count;
        }
    }

    /// <summary>
    /// Writes the output package: a copy of the input in which each updated SimData entry has its new data. With no item,
    /// the output is a copy of the bytes of the input. The copy is made from the handle that the run read, and the
    /// package must not change before and during the copy: else nothing is written.
    /// </summary>
    private static async Task WritePackageAsync(SourcePackage source, string output, List<UpdateItem> items, CliContext context,
        CancellationToken ct)
    {
        void ThrowChanged() => throw new CliException(
            $"the package {source.Path} changed after 'simdata update' read it. Nothing was written. Run 'simdata update' again.");

        void CheckSource()
        {
            if (source.ChangedOrReplacedSinceOpen())
                ThrowChanged();
        }

        await PackageFiles.WriteEditedCopyAsync(source.Path, output, async (temp, token) =>
        {
            if (items.Count == 0)
                return;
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
        }, ct, async (temp, token) =>
        {
            context.BeforeSourceCheck?.Invoke(source.Path);
            CheckSource();
            await source.CopyToAsync(temp, token).ConfigureAwait(false);
            CheckSource();
            // A file with the same length and write time can take the place of the open file: the path must still hold
            // the bytes that were read. This reads the package once more.
            if (!await source.PathHoldsTheReadBytesAsync(token).ConfigureAwait(false))
                ThrowChanged();
        }).ConfigureAwait(false);

        // Only now is the output in place: the rename at the end of WriteEditedCopyAsync can still fail.
        foreach (var item in items)
            item.Written = true;
    }

    /// <summary>
    /// Writes each SimData file in place, through a temporary file beside it and a rename. A file that changed after the
    /// run read it stops the write.
    /// </summary>
    private static async Task WriteFilesAsync(List<UpdateItem> items, CliContext context, CancellationToken ct)
    {
        foreach (var item in items)
        {
            ct.ThrowIfCancellationRequested();
            string path = item.Result.SimDataSource;
            context.BeforeSourceCheck?.Invoke(path);
            byte[] now = await ReadSharedAsync(path, ct).ConfigureAwait(false);
            if (!now.AsSpan().SequenceEqual(item.OldFileBytes))
                throw new CliException($"{path} changed after 'simdata update' read it, so it is not written");
            await AsmCommand.WriteFileAsync(path, item.FileBytes!, ct).ConfigureAwait(false);
            item.Written = true;
        }
    }

    private static string WrittenText(List<UpdateItem> toWrite, string? package, string? output, bool outputExisted, bool copy,
        UpdateRun run, bool write, bool blocked, string? writeError)
    {
        // The write of a package goes to a temporary file that is renamed at the end, so an output that existed before
        // stays as it was when the run writes nothing.
        string existing = package is not null && outputExisted ? $". The existing {output} was not changed: it holds an older result" : "";
        if (writeError is not null)
        {
            int changed = toWrite.Count(i => i.Written);
            return package is not null || changed == 0
                ? "Wrote nothing: the write failed" + existing
                : string.Create(CultureInfo.InvariantCulture, $"Wrote {changed} of {toWrite.Count} file(s): the write failed");
        }

        if (run.DryRun)
            return "Wrote nothing: --dry-run";
        if (!write || (blocked && toWrite.Count == 0))
        {
            var totals = run.Totals;
            var why = new List<string>();
            if (totals.Refused > 0)
                why.Add(string.Create(CultureInfo.InvariantCulture, $"{totals.Refused} difference(s) refused"));
            if (totals.Errors > 0)
                why.Add(string.Create(CultureInfo.InvariantCulture, $"{totals.Errors} error(s)"));
            // The hint only when --partial would write something: a SimData with cells to write and no error.
            string hint = !run.Partial && totals.ToUpdate > 0 ? " (--partial writes the SimData that can be updated)" : "";
            return $"Wrote nothing: {string.Join(" and ", why)}{hint}{existing}";
        }

        if (copy)
        {
            return run.Keyed
                ? $"Wrote {output}: a copy, no selected SimData needed an update (--key: the other SimData were not read)"
                : $"Wrote {output}: a copy, no SimData needed an update";
        }
        if (toWrite.Count == 0)
            return "Wrote nothing: no SimData to update";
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
                context.Out.WriteLine($"{verb} {source} {Quote(f.TuningName ?? f.InstanceName)} {Quote(PathText(f))} tuning={Quote(f.TuningValue)} old={Quote(cell.OldValue)} new={Quote(cell.NewValue)}");
            }
        }

        foreach (var cell in result.Refused)
        {
            var f = cell.Finding;
            context.Out.WriteLine($"refused {source} {Quote(f.TuningName ?? f.InstanceName)} {Quote(PathText(f))} tuning={Quote(f.TuningValue)} simdata={Quote(f.SimDataValue)} reason={RefusalName(cell.ReasonCode)} text={Quote(cell.Reason)}");
        }
    }

    private static string PathText(SimDataCellFinding finding) => finding.Path.Length == 0 ? "(instance)" : finding.Path;

    /// <summary>
    /// The stable code of a refusal reason in the output (the <c>refused</c> line, the JSON and the summary). The codes
    /// are a contract of the CLI: a rename of a member of <see cref="SimDataRefusalReason"/> must not change them. A new
    /// member needs a code here, a line in the help of <c>simdata</c> and a row in docs/agent-guide.md.
    /// </summary>
    internal static string RefusalName(SimDataRefusalReason reason) => reason switch
    {
        SimDataRefusalReason.ItemCount => "item-count",
        SimDataRefusalReason.ItemOrder => "item-order",
        SimDataRefusalReason.VariantOption => "variant-option",
        SimDataRefusalReason.ResourceKey => "resource-key",
        SimDataRefusalReason.FloatVector => "float-vector",
        SimDataRefusalReason.MovedList => "moved-list",
        SimDataRefusalReason.UnsupportedValue => "unsupported-value",
        SimDataRefusalReason.UnreadableValue => "unreadable-value",
        SimDataRefusalReason.GameDoesNotRead => "game-does-not-read",
        SimDataRefusalReason.FormNotWritten => "form-not-written",
        SimDataRefusalReason.OutOfRange => "out-of-range",
        SimDataRefusalReason.InstanceName => "instance-name",
        SimDataRefusalReason.TwoDifferences => "two-differences",
        SimDataRefusalReason.XmlSizeLimit => "xml-size-limit",
        SimDataRefusalReason.NotExact => "not-exact",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "a refusal reason with no code"),
    };

    private static void WriteUpdateSummary(UpdateRun run, string written, CliContext context)
    {
        var totals = run.Totals;
        var cells = totals.Cells;
        context.Err.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Read {totals.Pairs} SimData resource(s) with tuning in {run.Inputs} input(s): {totals.WithDifferences} with differences, {totals.ToUpdate} to update ({totals.CellsToWrite} cell(s)), {totals.Refused} cell(s) refused, errors: {totals.Errors}, warnings: {totals.Warnings}"));
        context.Err.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"SimData without tuning in the input: {totals.NoTuning}, empty SimData skipped: {totals.Empty}"));
        if (totals.Refused > 0)
        {
            var parts = Enum.GetValues<SimDataRefusalReason>().Where(r => totals.RefusedBy.GetValueOrDefault(r) > 0)
                .Select(r => string.Create(CultureInfo.InvariantCulture, $"{RefusalName(r)} {totals.RefusedBy[r]}"));
            context.Err.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Refused: {totals.Refused} cell(s) ({string.Join(", ", parts)})"));
        }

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
            // A path that a script opens: the package path for a resource of a package, with the key in "key".
            w.WriteString("source", result.SimDataFile);
            if (result.SimDataKey is { } key)
                w.WriteString("key", KeyFormat.Compact(key));
        }

        void Cell(SimDataCellFinding f)
        {
            if (result.TuningFile is not null)
                w.WriteString("tuningSource", result.TuningFile);
            if (result.TuningKey is { } tuningKey)
                w.WriteString("tuningKey", KeyFormat.Compact(tuningKey));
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
                if (cell.Finding.TuningValue is not null)
                    w.WriteString("tuningValue", cell.Finding.TuningValue);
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
            w.WriteString("reason", RefusalName(cell.ReasonCode));
            w.WriteString("reasonText", cell.Reason);
            w.WriteEndObject();
        }
    }

    private static void WriteUpdateJsonSummary(Utf8JsonWriter w, UpdateRun run, string? written, bool complete)
    {
        var totals = run.Totals;
        var cells = totals.Cells;
        w.WriteStartObject("summary");
        w.WriteBoolean("complete", complete);
        w.WriteNumber("inputs", run.Inputs);
        w.WriteNumber("simData", totals.SimData);
        w.WriteNumber("pairs", totals.Pairs);
        w.WriteNumber("withDifferences", totals.WithDifferences);
        w.WriteNumber("toUpdate", totals.ToUpdate);
        w.WriteNumber("cellsToWrite", totals.CellsToWrite);
        w.WriteNumber("refused", totals.Refused);
        w.WriteStartObject("refusedByReason");
        foreach (var reason in Enum.GetValues<SimDataRefusalReason>())
            w.WriteNumber(RefusalName(reason), totals.RefusedBy.GetValueOrDefault(reason));
        w.WriteEndObject();
        w.WriteNumber("noTuning", totals.NoTuning);
        w.WriteNumber("empty", totals.Empty);
        w.WriteNumber("errors", totals.Errors);
        w.WriteNumber("warnings", totals.Warnings);
        w.WriteNumber("notJudged", cells.NotJudged);
        w.WriteStartObject("notJudgedByReason");
        foreach (var reason in Reasons())
            w.WriteNumber(ReasonName(reason), cells.NotJudgedFor(reason));
        w.WriteEndObject();
        w.WriteBoolean("dryRun", run.DryRun);
        w.WriteBoolean("partial", run.Partial);
        if (written is not null)
            w.WriteString("written", written);
        w.WriteEndObject();
    }
}
