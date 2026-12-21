// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 649-673 (GetResource: decompressed resource bytes)
// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1796-1880 (ExportBatch/ExportFile: decompressed bytes, one file per
//   resource, named by TGIN; here the S4_ prefix and resource name are dropped and a manifest is added)
// --type has no legacy counterpart: s4pe exports the resources that the user selects in its list, and has no type
//   filter for an export. The filter uses the type list of 'list --type' (KeyFormat.ParseTypeList).

using TS4Tools.Package;

namespace TS4Tools.Cli.Commands;

/// <summary>
/// <c>ts4tools unpack &lt;package&gt; &lt;outdir&gt; [--force]</c>: writes every resource (decompressed) to
/// <c>outdir/resources/</c> and the header/index details to <c>outdir/manifest.json</c>.
/// </summary>
internal static class UnpackCommand
{
    /// <summary>
    /// The size above which a SimData is converted to XML only one at a time, through <see cref="LargeSimDataGate"/>.
    /// </summary>
    /// <remarks>
    /// The library allows XML of at most min(8 MiB, 32 x the data length + 64 KiB) for an exact conversion
    /// (<c>SimDataXml.MaxExactXmlBytes</c>). Measured: a conversion allocates up to 24 times the size of its XML
    /// (SimData of many small values; 18 times for larger values). Below this size the XML has at most
    /// 32 x 16 KiB + 64 KiB = 576 KiB, so a conversion costs at most 24 x 576 KiB = 13.5 MiB, and the 16 conversions of
    /// the default parallel degree at most 216 MiB. One conversion above this size costs at most 24 x 8 MiB = 192 MiB.
    /// Together that is about 410 MiB of memory that the conversions hold at one time. The process uses more, because
    /// the garbage collector does not free the memory of a conversion at once: 3,000 SimData just below this size
    /// peaked at 3.26 GB of resident memory. The gate limits what the conversions hold, not the peak of the process.
    /// In the game of December 2026 most SimData are smaller than this. The gate is for the whole process, so that two unpacks in one process
    /// cannot add their costs. The library has no gate: a caller decides how many conversions run at once.
    /// </remarks>
    internal const int LargeSimDataBytes = 16 * 1024;

    /// <summary>Lets one SimData above <see cref="LargeSimDataBytes"/> be converted at a time.</summary>
    internal static readonly SemaphoreSlim LargeSimDataGate = new(1, 1);

    public static readonly CommandSpec Spec = new(
        "unpack",
        "ts4tools unpack <package> <outdir> [--type 0xT[,0xT..]] [--force] [--parallel N] [--use-s4s-filenames]",
        "Extract every resource (decompressed) plus a manifest.json that 'pack' can rebuild from.",
        """
        Layout:
          <outdir>/manifest.json
          <outdir>/resources/<TTTTTTTT>_<GGGGGGGG>_<IIIIIIIIIIIIIIII>[.<n>]<ext>
        <ext> comes from the resource type (e.g. .stbl; unknown types use .bnry). The .<n> suffix
        (1, 2, ...) only appears on the second and later entries that share a key.

        Options:
          --type 0xT[,0xT..]
                         Write only the resources of these types (the syntax of 'list --type').
                         manifest.json still lists every resource of the package in index order,
                         and marks each resource that was not written with "unpacked": false. It
                         also names the package (path, size and SHA-256). 'pack' copies the
                         resources that were not written from that package, as they are. So keep
                         the package where it is, or give its new place to 'pack --source'. To
                         drop a resource of a type that was not written, unpack that type too and
                         delete its file. A type with no resource in the package gives a note.
                         manifest.json then holds the absolute path of the package, which can
                         show your profile folder and account name. Look at it before you share
                         the folder. A resource that was not written is not read, so a damaged
                         zlib stream in it gives no warning and 'pack' copies it as it is.
                         No other program may have the package open for writing, because
                         'unpack --type' and 'pack' read it through one handle that does not
                         share writing (a plain unpack does not need this).
          --force        Allow a non-empty <outdir>; its manifest.json and resources/ are replaced.
          --parallel N   Resources decompressed/written concurrently (default: CPU count, max 16).
          --use-s4s-filenames
                         Name tuning and SimData files as the Sims 4 Studio (S4S) export does:
                         <TTTTTTTT>!<GGGGGGGG>!<IIIIIIIIIIIIIIII>[.<n>][.<name>].<factory>.xml
                         <name> is the first n= or name= attribute of the resource, or the first
                         table name of a SimData. It is left out when there is none, and cut when
                         the file name would be longer than 255 bytes. SimData is written as the
                         XML that S4S writes, and 'pack' converts it back. SimData whose XML would
                         not give back the same bytes keeps its data and the name
                         <...>.SimData.data; <outdir>/binary-simdata.txt lists these files with
                         the reason, and 'pack' does not read it. Types without an S4S
                         factory name keep the underscore form above. 'pack' reads both forms.

        A warning names each resource whose stored zlib stream had a wrong checksum or was shorter
        than its index size (at most 20 by name). Its file holds the repaired data (missing bytes
        are zeros). <outdir>/repaired-reads.txt lists every such file; 'pack' does not read it.
        """,
        2, 2, ["--force", "--use-s4s-filenames"], ["--parallel", "--type"]);

    public static async Task<int> RunAsync(ParsedArgs args, CliContext context)
    {
        string packagePath = args.Positionals[0];
        string outDir = args.Positionals[1];
        int parallel = ParseParallel(args.Get("--parallel"), Math.Min(Environment.ProcessorCount, 16));
        bool s4sNames = args.Has("--use-s4s-filenames");
        // Parsed before anything is removed, so a bad value keeps a previous unpack. The order of the option is kept
        // for the manifest.
        string? typeText = args.Get("--type");
        HashSet<uint>? types = typeText is null ? null : KeyFormat.ParseTypeList(typeText);
        var ct = context.CancellationToken;

        string manifestPath = Path.Combine(outDir, PackageManifest.FileName);
        string resourcesDir = Path.Combine(outDir, PackageManifest.ResourcesDirectory);
        string repairedPath = Path.Combine(outDir, RepairedReadsFileName);
        string binarySimDataPath = Path.Combine(outDir, BinarySimDataFileName);
        bool clearOutput = false;
        if (Directory.Exists(outDir) && Directory.EnumerateFileSystemEntries(outDir).Any())
        {
            if (!args.Has("--force"))
                throw new CliException($"output directory is not empty: {outDir} (use --force to replace its contents)");
            clearOutput = true;
        }

        var sw = Stopwatch.StartNew();
        // Open (and so validate) the package before removing a previous unpack, so a bad input keeps it.
        // With --type the hash of the manifest must describe the bytes that are read, so the hash and the reads use
        // one handle (SourcePackage).
        await using var source = types is null ? null
            : await SourcePackage.OpenAsync(packagePath, checkSize: null, context.Redactor, ct).ConfigureAwait(false);
        await using var opened = source is null ? await PackageFiles.OpenReadAsync(packagePath, ct).ConfigureAwait(false) : null;
        DbpfPackage package = source?.Package ?? opened ?? throw new InvalidOperationException("no package was opened");
        if (clearOutput)
        {
            // Only remove what unpack itself writes, never anything else in the directory.
            if (Directory.Exists(resourcesDir)) Directory.Delete(resourcesDir, recursive: true);
            if (File.Exists(manifestPath)) File.Delete(manifestPath);
            if (File.Exists(repairedPath)) File.Delete(repairedPath);
            if (File.Exists(binarySimDataPath)) File.Delete(binarySimDataPath);
        }
        Directory.CreateDirectory(resourcesDir);

        // File names are assigned in index order so duplicate suffixes are deterministic. With --use-s4s-filenames
        // the name part still needs the decompressed data, so those names are finished in the read loop below.
        var entries = package.Resources;
        var names = new string[entries.Count];
        var dups = new int[entries.Count];
        var seen = new Dictionary<ResourceKey, int>();
        for (int i = 0; i < entries.Count; i++)
        {
            var key = entries[i].Key;
            int dup = seen.TryGetValue(key, out int n) ? n : 0;
            seen[key] = dup + 1;
            dups[i] = dup;
            names[i] = KeyFormat.FileName(key, dup);
        }

        // The entries to write: all of them, or those of the --type list.
        var selected = types is null
            ? Enumerable.Range(0, entries.Count).ToList()
            : Enumerable.Range(0, entries.Count).Where(i => types.Contains(entries[i].Key.ResourceType)).ToList();

        var hashes = new string[entries.Count];
        var converted = new bool[entries.Count];
        var binaryReasons = new string?[entries.Count];
        var repairs = new ResourceReadRepair[entries.Count];
        long totalBytes = 0;
        try
        {
            await Parallel.ForEachAsync(selected,
                new ParallelOptions { MaxDegreeOfParallelism = parallel, CancellationToken = ct },
                async (i, token) =>
                {
                    var read = await package.GetResourceDataWithRepairAsync(entries[i], token).ConfigureAwait(false);
                    var data = read.Data;
                    // Each index is written by one iteration only, so the arrays need no lock.
                    if (s4sNames)
                    {
                        // The conversion of a large SimData takes a while and does not look at the token.
                        token.ThrowIfCancellationRequested();
                        bool large = entries[i].Key.ResourceType == S4sName.SimDataType && data.Length > LargeSimDataBytes;
                        if (large)
                            await LargeSimDataGate.WaitAsync(token).ConfigureAwait(false);
                        try
                        {
                            (names[i], data, converted[i], binaryReasons[i]) = S4sName.ToFile(entries[i].Key, dups[i], data);
                        }
                        finally
                        {
                            if (large)
                                LargeSimDataGate.Release();
                        }
                    }
                    await using (var fs = new FileStream(Path.Combine(resourcesDir, names[i]), FileMode.CreateNew,
                                     FileAccess.Write, FileShare.None, 65536, useAsync: true))
                    {
                        await fs.WriteAsync(data, token).ConfigureAwait(false);
                    }
                    // Recorded only once the file exists, so a warning always names a file that was written.
                    repairs[i] = read.Repair;
                    hashes[i] = Convert.ToHexStringLower(SHA256.HashData(data.Span));
                    Interlocked.Add(ref totalBytes, data.Length);
                }).ConfigureAwait(false);
        }
        finally
        {
            // Also when the unpack stops part way (disk full, cancel): the files already written look like clean
            // data, and 'pack' stores them with a correct checksum.
            WarnRepaired(context, names, repairs, repairedPath);
        }

        ManifestFilter? filter = null;
        if (source is not null)
        {
            // Linux and macOS let another program write the file while it is open. The files are then a mix of two
            // packages, and the hash names neither.
            context.BeforeSourceCheck?.Invoke(source.Path);
            if (source.ChangedSinceOpen())
                throw new CliException(
                    $"the package {packagePath} changed during the unpack, so nothing that was written can be trusted. {outDir} holds files of this run and no {PackageManifest.FileName}. Run 'unpack' again with --force.");
            filter = DescribeSource(source, typeText!);
        }
        var manifest = new PackageManifest
        {
            FormatVersion = filter is not null ? PackageManifest.FilteredFormatVersion
                : converted.Contains(true) ? PackageManifest.ConvertedFormatVersion
                : PackageManifest.CurrentFormatVersion,
            Source = Path.GetFileName(packagePath),
            Filter = filter,
            Header = ManifestHeader.From(package),
        };
        var written = new bool[entries.Count];
        foreach (int i in selected) written[i] = true;
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            manifest.Resources.Add(new ManifestResource
            {
                Type = KeyFormat.Hex32(e.Key.ResourceType),
                Group = KeyFormat.Hex32(e.Key.ResourceGroup),
                Instance = KeyFormat.Hex64(e.Key.Instance),
                File = written[i] ? PackageManifest.ResourcesDirectory + "/" + names[i] : null,
                Unpacked = written[i] ? null : false,
                SourceIndex = written[i] ? null : i,
                CompressionType = KeyFormat.Hex16(e.CompressionType),
                Unknown2 = DbpfPackage.GetUnknown2(e),
                MemSize = e.MemorySize,
                Sha256 = hashes[i],
                Form = converted[i] ? ManifestResource.SimDataXmlForm : null,
            });
        }
        await manifest.WriteAsync(manifestPath, ct).ConfigureAwait(false);
        await NoteBinarySimDataAsync(context, names, binaryReasons, binarySimDataPath, ct).ConfigureAwait(false);

        if (types is not null)
        {
            foreach (uint type in types.Where(t => !entries.Any(e => e.Key.ResourceType == t)).Order())
                context.Err.WriteLine($"note: the package holds no resource of type {KeyFormat.Hex32(type)}");
            context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Unpacked {selected.Count} of {entries.Count} resources ({totalBytes:N0} bytes) to {outDir} in {sw.Elapsed.TotalSeconds:F1}s; 'pack' copies the other {entries.Count - selected.Count} from {packagePath}"));
        }
        else
        {
            context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Unpacked {entries.Count} resources ({totalBytes:N0} bytes) to {outDir} in {sw.Elapsed.TotalSeconds:F1}s"));
        }
        return ExitCodes.Success;
    }

    /// <summary>
    /// The record of a filtered unpack: the types in the order of the option, and the facts that identify the source
    /// package. <c>pack</c> checks the size and the SHA-256 of the whole file before it copies a resource from it,
    /// because a package with the same name and other contents would give other resources.
    /// </summary>
    private static ManifestFilter DescribeSource(SourcePackage source, string typeText)
    {
        var types = new List<string>();
        foreach (string part in typeText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // ParseTypeList accepted the list, so each part is a valid type.
            if (!KeyFormat.TryParseHex32(part, out uint type)) continue;
            string hex = KeyFormat.Hex32(type);
            if (!types.Contains(hex)) types.Add(hex);
        }
        return new ManifestFilter
        {
            Types = types,
            SourcePath = source.Path,
            SourceFullPath = Path.GetFullPath(source.Path),
            SourceSize = source.Size,
            SourceSha256 = source.Sha256,
        };
    }

    /// <summary>The file in the unpack directory that lists each SimData that stays binary, with the reason.</summary>
    internal const string BinarySimDataFileName = "binary-simdata.txt";

    /// <summary>
    /// Writes the list of the SimData that stays binary, one line for each file (<c>resources/&lt;name&gt;: &lt;reason&gt;</c>),
    /// and a note that names the list. The count alone did not say which files or why.
    /// </summary>
    private static async Task NoteBinarySimDataAsync(CliContext context, string[] names, string?[] reasons,
        string listPath, CancellationToken ct)
    {
        var lines = new List<string>();
        for (int i = 0; i < reasons.Length; i++)
        {
            if (reasons[i] is string reason)
                lines.Add($"{PackageManifest.ResourcesDirectory}/{names[i]}: {reason}");
        }
        if (lines.Count == 0) return;
        await File.WriteAllLinesAsync(listPath, lines, ct).ConfigureAwait(false);
        context.Err.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"note: {lines.Count} SimData file(s) keep the data of the package (.SimData.data), because they have no XML form that gives back the same bytes; {listPath} lists each with the reason"));
    }

    /// <summary>The most repair warnings one unpack prints by name; the rest are counted in one line.</summary>
    internal const int MaxRepairWarnings = 20;

    /// <summary>The file in the unpack directory that lists every repaired resource file.</summary>
    internal const string RepairedReadsFileName = "repaired-reads.txt";

    /// <summary>
    /// Warns about the repaired files and writes the complete list to <paramref name="listPath"/>. The list is a
    /// file because the warnings are capped and no other command can find these resources again: 'scan' does not
    /// read types without a wrapper. Runs in a finally block, so it must not throw.
    /// </summary>
    private static void WarnRepaired(CliContext context, string[] names, ResourceReadRepair[] repairs, string listPath)
    {
        var lines = new List<string>();
        for (int i = 0; i < repairs.Length; i++)
        {
            if (repairs[i].IsRepaired)
                lines.Add($"{PackageManifest.ResourcesDirectory}/{names[i]}: damaged zlib stream, {repairs[i].Describe()}");
        }
        if (lines.Count == 0) return;

        foreach (string line in lines.Take(MaxRepairWarnings))
            context.Warn(line);

        bool listed;
        try
        {
            File.WriteAllLines(listPath, lines);
            listed = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The unpack may be stopping because the disk is full; the original error must stay the one reported.
            listed = false;
        }

        if (lines.Count > MaxRepairWarnings)
            context.Warn($"{lines.Count - MaxRepairWarnings} more resource(s) with a damaged zlib stream" +
                         (listed ? $"; {listPath} lists all {lines.Count}" : "; the list could not be written"));
        else if (listed)
            context.Warn($"{listPath} lists the {lines.Count} resource(s) with a damaged zlib stream");
    }

    /// <exception cref="UsageException">Not a positive integer.</exception>
    internal static int ParseParallel(string? text, int defaultValue)
    {
        if (text is null) return defaultValue;
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n < 1 || n > 256)
            throw new UsageException($"--parallel must be an integer from 1 to 256, got '{text}'");
        return n;
    }
}
