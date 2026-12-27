// No legacy equivalent: s4pe (legacy_references/Sims4Tools/s4pe/) is GUI-only and does not compare a tuning with its
// SimData (GitHub issue 295). The rule and the pairing are in TS4Tools.Wrappers (SimDataTuningCheck,
// SimDataCheckInput, TuningXml); this command reads the paths and writes the result.

using TS4Tools.Package;
using TS4Tools.Wrappers;

namespace TS4Tools.Cli.Commands;

/// <summary><c>ts4tools simdata check &lt;path&gt;...</c>: list the SimData values that differ from the tuning of the same instance.</summary>
internal static partial class SimDataCommand
{
    public static readonly CommandSpec Spec = new(
        "simdata",
        "ts4tools simdata check <path>... [--json] [--all]\n" +
        "       ts4tools simdata update <path>... [--output <new.package>] [--dry-run] [--partial] [--key <key>[,<key>..]] [--force] [--json]",
        "Check that SimData (type 0x545AC67A) holds the values of its tuning XML, or write them into it.",
        """
        simdata check reads only. simdata update writes the values that check finds different.

        A <path> is a package, an unpack folder (file names in the _ form or the S4S form), or a
        file whose name is a key. All files that are given on their own form one input. A folder
        with no resources folder in which no file name holds a key is an error: give each package of
        a folder of packages as a path, or each subfolder of a Sims 4 Studio export. Such a folder in
        which a file name holds a key is read, and its package files are not: a warning gives their
        number.

        Each SimData pairs with the tuning of the same instance in the same input: a tuning file, or
        the combined tuning (0x62E94D38) of a game package. The group of the SimData is the FNV-24
        hash of the instance type of the tuning: it chooses between tunings of one instance. The
        SimData of module tuning pairs with the class of the name of its table (module.Class).
        A resource of another type than 0x03B33DDF and 0x62E94D38 is a tuning file when it is XML in
        UTF-8 or UTF-16 of at most 32 MiB whose first element is <I> or <M>. Other data of such a type
        with the instance of a SimData (an image, a tuning in UTF-32) is left out with no message. A
        tuning in UTF-16 whose XML declaration names another encoding (an editor that saves as UTF-16
        keeps encoding="utf-8") is an error: the game does not read it.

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
        goes on with the others), a warning line for a pairing that looks wrong, a path given two
        times or a folder whose package files are not read, and a summary.
        A module tuning file (type 0x03B33DDF) that cannot be read gives an error to each SimData
        whose class can be in it. The file gets one error line with the reason, before the first
        of them, and the line of each SimData names the file only. With several such files, each
        gets its line, and the line of a SimData gives their number and the first. The summary
        counts the SimData, not the lines of the files. With --json each file is one finding with
        the status unread-module-tuning (source, key, and the reason in text), before the first
        of those SimData. The error finding of each SimData keeps the full text and has the
        number of the files in unreadModuleTuning. errors of the summary counts the findings
        with the status error.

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

        simdata update takes the same paths, pairs SimData and tuning by the same rules, and
        writes each value that check lists as a differ line, when it is a scalar of a column that
        the SimData has: a Boolean, an integer, a Single, a String, a localization key, a
        reference (a number, or a plain name: the plain FNV-64 hash of the lower-case name, the
        form that the game data holds), or the name of the instance. A value in a list item is
        written when check paired each item of the list with the item in its place.
        It writes a value only from one plain text form: a Boolean as true, false, t or f (any
        letter case, no space around it), a number as decimal digits with an optional - and no
        leading zero, a localization key also as 0x hex, a float as digits with an optional sign,
        decimal point and exponent. A tunable of type bool reads only those four forms, and uses
        its default for any other text (game-does-not-read). Every other form, such as 007, 0x10,
        True for a number (also in a reference column), or nan, is refused (form-not-written):
        the update makes no claim about how the game reads it. In a reference column the same
        code refuses a text that is no plain name. A text gets the sentence of the first rule
        that it meets, in this order: one that starts with 0x, 0b or 0o after optional white
        space and an optional + or - (the prefix of a number in another base, also 0x1F), a
        number in another form (such as 007), one with the form of a number (only
        digits, +, -, _ and white space, such as +5, 1_000 or 1 2: a rule wider than Python's
        int() on purpose), one with white space around it (the check removes it before it
        hashes the name), one with a character that is not printable ASCII (the names of the
        game data have only those), and one with ., / or \ or with : as its second character
        (the game can hash only a part of it). So ' +5' gets the sentence of the form of a
        number, not the white space sentence. ASCII digits above 64 bits get out-of-range
        before these rules. The sentences of the prefix, the form of a number, a character
        that is not printable ASCII and ., / or \ or : say to write the instance number of
        the resource in plain decimal digits in the tuning: an FNV-64 number beside the tuning
        value is the hash of the text, which the update does not write for such a text.
        out-of-range, a number in another form and white space give no such step. check
        still reads all these texts (for example 1 for a Boolean, or 0x10 for an integer) and
        counts them as before.
        It refuses each other difference with a reason code:
          item-count          a list with another number of items
          item-order          list items that no order makes agree
          variant-option      the option of a variant
          resource-key        a resource key
          float-vector        a part of a vector of floats
          moved-list          a value in a list whose items moved
          unsupported-value   a value of another kind or column type
          unreadable-value    a text that the update cannot read as a value of the column
          game-does-not-read  a Boolean that a tunable of type bool does not read (see above)
          form-not-written    a text in a form that the update does not write (see above)
          out-of-range        a number outside the range of its column
          instance-name       an instance name that cannot be written (no instance, or too long)
          two-differences     two differences in one value
          xml-size-limit      a new value that would make the XML form of the SimData larger
                              than 8 MiB
          not-exact           a SimData whose XML form does not give back the same bytes
        It never writes a cell that check does not judge (an enum, a default and the others
        above): such a cell is not compared and can still differ from the tuning. It never makes a
        SimData for a tuning that has none. Before it returns new data, it reads that data again
        and checks that only the written cells changed.

        A package must be the only <path>, and --output is required: the package itself is never
        written. The output is a copy of the package in which each updated SimData has its new
        data, with the place and the compression label of its entry. When no SimData needs an
        update, the output is a plain copy of the package, so exit code 0 means that --output
        holds the result (except with --dry-run, which writes nothing). When a refusal or an
        error stops the writes, no output is written, and an --output that exists already stays
        as it was (the summary says so). The output is a copy of the bytes that the run read: a
        package that changed after the run read it is an error, and nothing is written. An
        unpack folder or files change in place: each SimData file through a temporary file beside
        it and a rename. A file that changed after the run read it is not written. A binary file
        stays binary, and a file of SimData XML stays XML (the XML of this tool, which can write
        a decimal with other digits than Sims 4 Studio, with the same value: a note: line says
        so). 'pack' converts such a file.

        All or nothing: when a difference is refused or a SimData gives an error, nothing is
        written. Every result is computed before the first write, and a cancel before the first
        write changes nothing. The run keeps the new data of each SimData that it writes in
        memory until it writes.

        Output: one line on standard output for each cell:
          updated <source> <tuning name> <column path> tuning=<value> old=<value> new=<value>
          refused <source> <tuning name> <column path> tuning=<value> simdata=<value> reason=<code> text=<sentence>
        A cell that the run does not write (--dry-run, or nothing written because of a refusal)
        has would-update in place of updated. The parts are written as in a differ line. Standard
        error gets the error, warning and note lines and a summary, with the refused cells by
        reason code.

        Options of update:
          --output <new.package>  The package to write (required for a package).
          --force                 Overwrite an existing --output package.
          --dry-run               Write nothing. The exit code is the code of the run that writes.
          --partial               Write the cells that can be written, also when others are
                                  refused or a SimData gives an error.
          --key <key>[,<key>..]   Update only the SimData with these keys (any key form of the
                                  tool). A SimData that an author changed on purpose then stays
                                  as it is. A key that matches no SimData of the input is an
                                  error. With an input error, that error is the error of the
                                  run, and such a key gets a warning: the key can be in the
                                  input that was not read.
          --json                  Write the result as JSON on standard output (findings with the
                                  status updated, would-update, refused, error, warning or
                                  unread-module-tuning, then a summary). A refused finding has
                                  the code in reason and the sentence in reasonText. Each run
                                  with exit code 1 still writes a valid document, with
                                  "complete": false when the run stopped. A usage error (exit
                                  code 2) writes no JSON, as in check. When the run writes a
                                  file, the Wrote line is also on standard error.

        Exit codes of update: 0 each difference of the selected SimData is written (with --dry-run:
        can be written) and nothing failed, 1 a difference is refused, a SimData or path gives an
        error (also a path that does not exist or a package that cannot be read), the <path> of
        --output is a folder or its folder does not exist, the package changed after the run read
        it, or a write failed, 2 usage error (also a package with no --output, or a <path> that is
        a folder or a file that is no package, given with --output).
        """,
        2, int.MaxValue, ["--json", "--all", "--dry-run", "--partial", "--force"], ["--output", "--key"]);

    public static async Task<int> RunAsync(ParsedArgs args, CliContext context)
    {
        if (args.Positionals[0] == "update")
            return await UpdateAsync(args, context).ConfigureAwait(false);
        if (args.Positionals[0] != "check")
            throw new UsageException($"unknown action '{args.Positionals[0]}' for 'simdata' (check, update)");
        foreach (var option in UpdateOnlyFlags.Where(args.Has).Concat(UpdateOnlyValues.Where(o => args.Get(o) is not null)))
            throw new UsageException($"option {option} is for 'simdata update', not 'simdata check'");
        bool all = args.Has("--all");
        bool asJson = args.Has("--json");
        var packages = new List<DbpfPackage>();
        try
        {
            List<InputSpec> inputs;
            int warnings;
            try
            {
                (inputs, warnings) = await BuildInputsAsync(args.Positionals.Skip(1).ToList(), packages, context).ConfigureAwait(false);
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

            return await CheckAsync(inputs, warnings, asJson, all, context).ConfigureAwait(false);
        }
        finally
        {
            foreach (var package in packages)
                await package.DisposeAsync().ConfigureAwait(false);
        }
    }

    // ---- inputs ----

    /// <summary>One input of the check, or a path that cannot be read as one (<see cref="Error"/>).</summary>
    /// <param name="Path">The path as given.</param>
    /// <param name="Input">The resources of the input, or null.</param>
    /// <param name="Error">Why the path cannot be read, or null.</param>
    /// <param name="IsPackage">True for a package file.</param>
    private sealed record InputSpec(string Path, SimDataCheckInput? Input, string? Error, bool IsPackage = false);

    /// <summary>
    /// What <c>simdata update</c> adds to the reading of the inputs: the keys of the SimData to read (null: all), the
    /// keys that matched a SimData, and the bytes of each SimData file as it was read (by its path).
    /// </summary>
    private sealed class InputFilter(IReadOnlySet<ResourceKey>? keys)
    {
        public HashSet<ResourceKey> Matched { get; } = [];

        public Dictionary<string, byte[]> FileData { get; } = new(StringComparer.Ordinal);

        /// <summary>
        /// The path of the package of a <c>simdata update</c> with <c>--output</c>, which the inputs open as a
        /// <see cref="SourcePackage"/> (read through one handle, so that the write can copy the bytes that were read and
        /// see a change of the file). Null for every other run.
        /// </summary>
        public string? SourcePath { get; init; }

        /// <summary>The package of <see cref="SourcePath"/> once it is open, or null. The caller closes it.</summary>
        public SourcePackage? Source { get; set; }

        /// <summary>True for a resource that the input reads: every resource that is not SimData, and the selected SimData.</summary>
        public bool Takes(ResourceKey key)
        {
            if (key.ResourceType != SimDataTuningCheck.SimDataTypeId)
                return true;
            if (keys is not null && !keys.Contains(key))
                return false;
            Matched.Add(key);
            return true;
        }
    }

    /// <summary>
    /// The inputs of the paths, in their order, with the loose files as one input at the end. A path that cannot be
    /// read gives an <see cref="InputSpec"/> with an error, and the other paths are still checked. A path that names
    /// the same folder or file as an earlier one is checked one time, with a warning, as <c>scan</c> does. The packages
    /// that it opens go to <paramref name="packages"/>, which the caller closes.
    /// </summary>
    private static async Task<(List<InputSpec> Inputs, int Warnings)> BuildInputsAsync(IReadOnlyList<string> paths,
        List<DbpfPackage> packages, CliContext context, InputFilter? filter = null)
    {
        int warnings = 0;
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
                warnings++;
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
                    // The rule is shared with 'asm' (UnpackFolder).
                    var folder = FolderInput(path, out bool hasResources, filter);
                    if (folder.Count > 0 || hasResources)
                    {
                        inputs.Add(new InputSpec(path, folder, null));
                        if (UnpackFolder.PackageFilesNotReadWarning(path, hasResources, context.CancellationToken) is { } warning)
                        {
                            context.Warn($"simdata: {Quote(context.Redactor.Redact(path))}: {warning}");
                            warnings++;
                        }
                    }
                    else
                    {
                        inputs.Add(new InputSpec(path, null, UnpackFolder.NoUnpackFolderError(path, context.CancellationToken)));
                    }
                }
                else if (filter?.SourcePath is { } sourcePath && string.Equals(sourcePath, path, StringComparison.Ordinal))
                {
                    SourcePackage source;
                    try
                    {
                        source = await SourcePackage.OpenAsync(path, null, context.Redactor, context.CancellationToken).ConfigureAwait(false);
                    }
                    catch (CliException ex)
                    {
                        // The error of 'simdata check' for the same file: open it as check does. A damaged or missing
                        // file throws there, and the catch below gives the line of check. When that open works, the
                        // file is a package that this run cannot read through one handle, and the line gives why.
                        var plain = await DbpfPackage.OpenAsync(path, readWrite: false, context.CancellationToken).ConfigureAwait(false);
                        await plain.DisposeAsync().ConfigureAwait(false);
                        inputs.Add(new InputSpec(path, null, "cannot be read: " + context.Redactor.Redact(ex.Message)));
                        continue;
                    }

                    filter.Source = source;
                    inputs.Add(new InputSpec(path, PackageInput(path, source.Package, context, filter), null, IsPackage: true));
                }
                else if (IsPackage(path))
                {
                    var package = await DbpfPackage.OpenAsync(path, readWrite: false, context.CancellationToken).ConfigureAwait(false);
                    packages.Add(package);
                    inputs.Add(new InputSpec(path, PackageInput(path, package, context, filter), null, IsPackage: true));
                }
                else if (KeyOf(Path.GetFileName(path)) is { } key)
                {
                    files ??= new SimDataCheckInput();
                    AddFile(files, key, path, filter);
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
        return (inputs, warnings);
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

    private static SimDataCheckInput PackageInput(string path, DbpfPackage package, CliContext context, InputFilter? filter)
    {
        var input = new SimDataCheckInput();
        foreach (var entry in package.Resources)
        {
            if (entry.IsDeleted || (filter is not null && !filter.Takes(entry.Key)))
                continue;
            var e = entry;
            input.Add(e.Key, path + ":" + KeyFormat.Compact(e.Key), path, e.MemorySize, async ct =>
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

    /// <summary>The resource files of an unpack folder.</summary>
    private static SimDataCheckInput FolderInput(string path, out bool hasResources, InputFilter? filter)
    {
        string folder = UnpackFolder.ResourceFolder(path, out hasResources);
        var input = new SimDataCheckInput();
        foreach (var file in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
        {
            // Files whose names are not keys (manifest.json, the lists of unpack) are not resources.
            if (KeyOf(Path.GetFileName(file)) is { } key)
                AddFile(input, key, file, filter);
        }

        return input;
    }

    private static void AddFile(SimDataCheckInput input, ResourceKey key, string file, InputFilter? filter)
    {
        if (filter is not null && !filter.Takes(key))
            return;
        input.Add(key, file, new FileInfo(file).Length, async ct =>
        {
            var data = await ReadSharedAsync(file, ct).ConfigureAwait(false);
            // The update writes a SimData file back in the form that it was read in, so it keeps the bytes.
            if (filter is not null && key.ResourceType == SimDataTuningCheck.SimDataTypeId)
                filter.FileData[file] = data;
            return data;
        });
    }

    /// <summary>The key of a file name, by the rule that the folder rule uses (<see cref="UnpackFolder.KeyOf(string)"/>).</summary>
    private static ResourceKey? KeyOf(string fileName) => UnpackFolder.KeyOf(fileName);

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

    private static async Task<int> CheckAsync(List<InputSpec> inputs, int warnings, bool asJson, bool all, CliContext context)
    {
        var options = new SimDataCheckOptions { KeepAll = all };
        var totals = new Totals { Warnings = warnings };
        JsonOutput? json = asJson ? new JsonOutput(context.Out) : null;
        bool complete = false;
        try
        {
            json?.Writer.WriteStartObject();
            json?.Writer.WriteStartArray("findings");
            var unreadModuleTuning = new SimDataUnreadModuleTuningSet();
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
                        WriteJson(json.Writer, result, all, unreadModuleTuning, context);
                        json.Drain();
                    }
                    else
                    {
                        WriteText(result, all, unreadModuleTuning, context);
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

    /// <summary>
    /// The text of the error of a SimData on standard error, redacted and escaped. For a SimData whose class can be in
    /// a module tuning file that cannot be read (<paramref name="files"/> is not empty), it first writes one error
    /// line with the reason for each of those files that <paramref name="written"/> does not hold yet, and it gives
    /// the short error that names the file only.
    /// </summary>
    /// <remarks>
    /// One file can give this error to each module SimData of an input (the game holds 487 of them, 141 in one
    /// package). A line with the same long reason for each one hides the error of another SimData (GitHub issue
    /// 365). The line of a file is no result: the summary counts the SimData, as before. The JSON output follows the
    /// same rule (<see cref="WriteUnreadModuleTuning"/>). No legacy counterpart: s4pe has no check of SimData
    /// against tuning.
    /// </remarks>
    private static string ErrorLineText(string? error, IReadOnlyList<SimDataUnreadModuleTuning> files,
        SimDataUnreadModuleTuningSet written, CliContext context)
    {
        if (files.Count == 0)
            return Printable(context.Redactor.Redact(error));
        foreach (var file in written.AddNew(files))
        {
            context.Err.WriteLine(
                $"error: {Quote(context.Redactor.Redact(file.Source))}: the module tuning cannot be read, so its classes are not known: {Printable(context.Redactor.Redact(file.Reason))}");
        }

        return Printable(context.Redactor.Redact(SimDataUnreadModuleTuning.ShortErrorOf(files)));
    }

    /// <summary>The status of the JSON finding of a module tuning file that cannot be read.</summary>
    internal const string UnreadModuleTuningStatus = "unread-module-tuning";

    /// <summary>
    /// Writes one JSON finding with the status <see cref="UnreadModuleTuningStatus"/> for each file of
    /// <paramref name="files"/> that <paramref name="written"/> does not hold yet: <c>source</c> (a path that a script
    /// opens), <c>key</c> and <c>text</c> (the reason, with the profile folder hidden). The caller writes it before the
    /// error finding of the SimData, which holds the number of the files in <c>unreadModuleTuning</c>
    /// (<see cref="WriteUnreadModuleTuningCount"/>).
    /// </summary>
    /// <remarks>
    /// Each file is written one time, not in each finding: the input decides the number of such files and the number
    /// of SimData with their error, and a list in each finding would make the output grow with the product of the
    /// two. The finding of a file is no result, as its line in the text output: <c>errors</c> of the summary counts
    /// the findings with the status <c>error</c>.
    /// </remarks>
    private static void WriteUnreadModuleTuning(Utf8JsonWriter w, IReadOnlyList<SimDataUnreadModuleTuning> files,
        SimDataUnreadModuleTuningSet written, CliContext context)
    {
        foreach (var file in written.AddNew(files))
        {
            w.WriteStartObject();
            w.WriteString("status", UnreadModuleTuningStatus);
            w.WriteString("source", file.File);
            w.WriteString("key", KeyFormat.Compact(file.Key));
            w.WriteString("text", context.Redactor.Redact(file.Reason));
            w.WriteEndObject();
        }
    }

    /// <summary>
    /// The field <c>unreadModuleTuning</c> of an error finding whose reason is module tuning that cannot be read: the
    /// number of those files. A script finds such findings by it and does not parse <c>text</c>. Nothing is written
    /// for another error.
    /// </summary>
    private static void WriteUnreadModuleTuningCount(Utf8JsonWriter w, IReadOnlyList<SimDataUnreadModuleTuning> files)
    {
        if (files.Count > 0)
            w.WriteNumber("unreadModuleTuning", files.Count);
    }

    private static void WriteText(SimDataPairResult result, bool all, SimDataUnreadModuleTuningSet unreadModuleTuning,
        CliContext context)
    {
        // Standard output keeps the path as it is. Standard error hides the profile folder: the raw text is redacted
        // first, because the escape doubles each backslash of a Windows path, and then escaped.
        string source = Quote(result.SimDataSource);
        string errSource = Quote(context.Redactor.Redact(result.SimDataSource));
        if (result.Outcome == SimDataPairOutcome.Error)
            context.Err.WriteLine($"error: {errSource}: {ErrorLineText(result.Error, result.UnreadModuleTuning, unreadModuleTuning, context)}");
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

    private static void WriteJson(Utf8JsonWriter w, SimDataPairResult result, bool all,
        SimDataUnreadModuleTuningSet unreadModuleTuning, CliContext context)
    {
        void Start(string status)
        {
            w.WriteStartObject();
            w.WriteString("status", status);
            // A path that a script opens: the package path for a resource of a package, with the key in "key".
            w.WriteString("source", result.SimDataFile);
            if (result.SimDataKey is { } key)
                w.WriteString("key", KeyFormat.Compact(key));
        }

        if (result.Outcome == SimDataPairOutcome.Error)
        {
            WriteUnreadModuleTuning(w, result.UnreadModuleTuning, unreadModuleTuning, context);
            Start("error");
            w.WriteString("text", context.Redactor.Redact(result.Error ?? string.Empty));
            WriteUnreadModuleTuningCount(w, result.UnreadModuleTuning);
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
            if (result.TuningFile is not null)
                w.WriteString("tuningSource", result.TuningFile);
            if (result.TuningKey is { } tuningKey)
                w.WriteString("tuningKey", KeyFormat.Compact(tuningKey));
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
