// Source: legacy_references/Sims4Tools/s4pi/WrapperDealer/WrapperDealer.cs lines 53-67 (GetResource: wrapper chosen by type,
//   default wrapper when none is registered) - the scan classifies each resource by what that lookup and parse yield.
// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 649-673 (GetResource: decompressed bytes fed to the wrapper)

using TS4Tools.Package;
using TS4Tools.Privacy;
using TS4Tools.Resources;
using TS4Tools.Wrappers;

namespace TS4Tools.Cli.Scan;

/// <summary>How one resource fared.</summary>
internal enum ScanClass
{
    Ok = 0,
    Unwrapped = 1,
    UnsupportedVersion = 2,
    ParseError = 3,
    RoundtripMismatch = 4,

    /// <summary>Zero-length resource (e.g. a 0xFFE0 deletion record in a Delta package): nothing to parse, not a problem.</summary>
    Empty = 5,

    /// <summary>
    /// The re-serialised bytes differ from the original only in fields the legacy writer always recomputes: the s4pi
    /// writer, or the TS4 MorphMaker writer for the chunk index of a BOND in its header layout (see
    /// <c>LegacyNormalization</c>), and in nothing else. Not a problem, and not ok either.
    /// </summary>
    LegacyNormalized = 6,

    /// <summary>
    /// The wrapper handled the resource, but the reader had to repair its ZLIB stream first: the checksum did not
    /// match, or the stream was shorter than the index size and was filled with zeros
    /// (see <c>ResourceReadRepair</c>). Not a problem for the exit code, and not ok either.
    /// </summary>
    RepairedRead = 7,
}

/// <summary>Scan settings.</summary>
/// <param name="Roundtrip">Also compare the wrapper's re-serialised Data with the original bytes.</param>
/// <param name="Parallelism">Packages scanned concurrently.</param>
/// <param name="Types">Only these resource types (null = all).</param>
internal sealed record ScanOptions(bool Roundtrip, int Parallelism, IReadOnlySet<uint>? Types);

/// <summary>A sample resource for a problem class.</summary>
internal sealed record ScanSample(string Package, ResourceKey Key, string Detail) : IComparable<ScanSample>
{
    public int CompareTo(ScanSample? other)
    {
        if (other is null) return 1;
        int c = string.CompareOrdinal(Package, other.Package);
        return c != 0 ? c : Key.CompareTo(other.Key);
    }
}

/// <summary>A package that could not be opened (or failed while being read).</summary>
internal sealed record ScanPackageFailure(string Package, string Message);

/// <summary>Per-resource-type tallies.</summary>
internal sealed class TypeStats(uint resourceType)
{
    public const int MaxSamples = 3;
    internal static readonly int ClassCount = Enum.GetValues<ScanClass>().Length;
    private const int MaxDistinctMessages = 12;
    internal const string OtherMessages = "(other messages)";

    public uint ResourceType { get; } = resourceType;
    public string Wrapper { get; set; } = string.Empty;
    public long Total { get; private set; }
    public long[] Counts { get; } = new long[ClassCount];

    /// <summary>Unsupported versions: (wrapper resource name, version, max supported) -> count.</summary>
    public Dictionary<(string Resource, uint Version, uint MaxSupported), long> Versions { get; } = [];

    /// <summary>Parse-error messages (digits normalised to '#') -> count.</summary>
    public Dictionary<string, long> Messages { get; } = new(StringComparer.Ordinal);

    /// <summary>Up to <see cref="MaxSamples"/> samples per problem class (the lowest by package, then key).</summary>
    public List<ScanSample>[] Samples { get; } = Enumerable.Range(0, ClassCount).Select(_ => new List<ScanSample>()).ToArray();

    /// <summary>Resources that need attention: everything but ok, empty, legacy-normalized and repaired-read.</summary>
    public long Problems => Total - Counts[(int)ScanClass.Ok] - Counts[(int)ScanClass.Empty]
        - Counts[(int)ScanClass.LegacyNormalized] - Counts[(int)ScanClass.RepairedRead];

    public void Add(ScanClass cls, string package, ResourceKey key, string? detail)
    {
        Total++;
        Counts[(int)cls]++;
        if (cls is not (ScanClass.Ok or ScanClass.Empty))
            AddSample(cls, new ScanSample(package, key, detail ?? string.Empty));
    }

    public void AddMessage(string normalised, long count = 1)
    {
        if (Messages.ContainsKey(normalised) || Messages.Count < MaxDistinctMessages)
            Messages[normalised] = Messages.GetValueOrDefault(normalised) + count;
        else
            Messages[OtherMessages] = Messages.GetValueOrDefault(OtherMessages) + count;
    }

    private void AddSample(ScanClass cls, ScanSample sample)
    {
        var list = Samples[(int)cls];
        if (list.Count >= MaxSamples && sample.CompareTo(list[^1]) >= 0) return;
        int at = list.BinarySearch(sample);
        list.Insert(at < 0 ? ~at : at, sample);
        if (list.Count > MaxSamples) list.RemoveAt(list.Count - 1);
    }

    public void Merge(TypeStats other)
    {
        Total += other.Total;
        for (int i = 0; i < Counts.Length; i++) Counts[i] += other.Counts[i];
        if (string.IsNullOrEmpty(Wrapper)) Wrapper = other.Wrapper;
        foreach (var (k, v) in other.Versions) Versions[k] = Versions.GetValueOrDefault(k) + v;
        foreach (var (k, v) in other.Messages)
        {
            if (k == OtherMessages) Messages[k] = Messages.GetValueOrDefault(k) + v;
            else AddMessage(k, v);
        }
        for (int c = 0; c < Samples.Length; c++)
            foreach (var s in other.Samples[c]) AddSample((ScanClass)c, s);
    }
}

/// <summary>
/// What a root name in the report stands for (<c>rootDetails</c> in the JSON report). Record equality compares
/// <see cref="PathArguments"/> by reference.
/// </summary>
/// <param name="Name">The name of the root, as in <see cref="ScanReport.Roots"/>.</param>
/// <param name="PathArguments">
/// The 1-based positions of the path arguments that name this root. Options do not count.
/// </param>
/// <param name="GeneratedName">True when the name has a number (<c>Mods#2</c>).</param>
internal sealed record ScanRootDetail(string Name, IReadOnlyList<int> PathArguments, bool GeneratedName)
{
    /// <summary>An immutable copy of the positions that the constructor got.</summary>
    public IReadOnlyList<int> PathArguments { get; } = [.. PathArguments];
}

/// <summary>
/// A path argument that names the same root as another argument, so the root is scanned one time. It holds no
/// typed path: the redactor cannot hide every spelling of the profile folder (a symbolic link to it, for example).
/// </summary>
/// <param name="PathArgument">The 1-based position of the dropped path among the path arguments.</param>
/// <param name="KeptPathArgument">The 1-based position of the kept spelling (<see cref="ScanRoot.GivenPosition"/>).</param>
/// <param name="Name">The name of the root in the report.</param>
/// <param name="IsFile">True when the root is a file (a package), false when it is a folder.</param>
internal sealed record ScanDroppedRoot(int PathArgument, int KeptPathArgument, string Name, bool IsFile);

/// <summary>What a scan root is on the disk.</summary>
internal enum ScanRootKind
{
    /// <summary>The path does not exist.</summary>
    Missing,

    /// <summary>The path is a file (a package).</summary>
    File,

    /// <summary>The path is a folder.</summary>
    Folder,
}

/// <summary>Aggregated scan result.</summary>
internal sealed class ScanReport
{
    /// <summary>One entry per root, in command-line order. This is the one store of the roots.</summary>
    public List<ScanRootDetail> RootDetails { get; } = [];

    /// <summary>The root names, in the order of <see cref="RootDetails"/>.</summary>
    public IReadOnlyList<string> Roots => [.. RootDetails.Select(d => d.Name)];

    public bool Roundtrip { get; init; }
    public IReadOnlySet<uint>? TypeFilter { get; init; }
    public int PackagesScanned { get; set; }
    public long Resources => Types.Values.Sum(t => t.Total);
    public SortedDictionary<uint, TypeStats> Types { get; } = [];
    public List<ScanPackageFailure> FailedPackages { get; } = [];
    public TimeSpan Elapsed { get; set; }

    public long Count(ScanClass cls) => Types.Values.Sum(t => t.Counts[(int)cls]);

    public bool HasProblems => FailedPackages.Count > 0 || Types.Values.Any(t => t.Problems > 0);
}

/// <summary>
/// Opens every package (streamed, parallel across packages), resolves each resource's wrapper and classifies it.
/// No resource data is retained: each resource is read, parsed, optionally re-serialised, then released.
/// </summary>
internal static partial class ScanEngine
{
    /// <summary>The length at which a resource-level failure message is cut, after the redaction.</summary>
    internal const int MaxMessageLength = 200;

    /// <summary>A registry with exactly the TS4Tools wrappers (no plugins), default factory for everything else.</summary>
    public static ResourceHandlerRegistry CreateRegistry()
    {
        var registry = new ResourceHandlerRegistry();
        registry.DiscoverHandlers(typeof(UnsupportedResourceVersionException).Assembly);
        return registry;
    }

    /// <summary>
    /// Finds *.package files under each root (a root may also be a single package file). The display paths do not
    /// hold the folders that the redactor of <paramref name="roots"/> hides (see
    /// <see cref="ScanPaths.PackageDisplayPath"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A package that two roots hold goes to the deepest of them, in any command-line order (GitHub issue 206). So for
    /// <c>scan /a /a/Mods</c> the path of <c>/a/Mods/x.package</c> is <c>Mods/x.package</c>. The messages
    /// (<see cref="ScanPaths.WithRoots"/>) replace the longest root path, so they show the same root.
    /// </para>
    /// <para>
    /// The package rule (the longest identity) and the message rule (the longest path text) pick the same root only
    /// because the search does not follow a link below a root (<see cref="FileAttributes.ReparsePoint"/>). A change of
    /// that option needs a new rule.
    /// </para>
    /// </remarks>
    /// <param name="roots">
    /// The named roots and the redactor with the aliases of the hidden folders (<see cref="NamedRoots"/>).
    /// </param>
    /// <exception cref="CliException">A root does not exist.</exception>
    public static List<(string FullPath, string Display)> FindPackages(ScanRootSet roots)
    {
        var redactor = roots.Redactor;
        // Keyed by identity (the root's identity plus the path below the root), so a package that two roots hold is
        // scanned one time, also when one root reaches it through a symbolic link or another letter case. The files are
        // still opened under the path as given, so messages keep the user's spelling. The identity has the limits of
        // ScanPaths.Identity: a hard link counts as another file.
        // Each key starts with the identity of the root that finds it, so of two roots with one key the deeper root has
        // the longer identity. Two such identities of the same length are one root, and NameRoots joins them. The first
        // root in command-line order still wins a tie, so the result does not depend on chance.
        // IsRoot: the package file is the root itself, so it shows as the root's name. Prefix: the prefix of the root
        // in the display path, built one time for each root.
        var found = new Dictionary<string, (ScanRoot Root, string FullPath, bool IsRoot, string Prefix)>(StringComparer.Ordinal);
        void Offer(string key, ScanRoot root, string fullPath, bool isRoot, string prefix)
        {
            if (!found.TryGetValue(key, out var other) || root.Identity.Length > other.Root.Identity.Length)
                found[key] = (root, fullPath, isRoot, prefix);
        }

        bool several = roots.Roots.Count > 1;
        foreach (var root in roots.Roots)
        {
            string full = root.FullPath;
            if (File.Exists(full))
            {
                Offer(root.Identity, root, full, isRoot: true, string.Empty);
                continue;
            }
            if (!Directory.Exists(full))
                throw new CliException($"path not found: {redactor.Redact(root.Given)}");
            string prefix = several ? ScanPaths.Prefix(redactor, root.Name) : string.Empty;
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                MatchCasing = MatchCasing.CaseInsensitive,
                // Do not follow a link below a root. The package rule (the longest identity) and the message rule of
                // ScanPaths.WithRoots (the longest path text) pick the same root only because of this. A change of this
                // option needs a new rule.
                AttributesToSkip = FileAttributes.ReparsePoint,
            };
            foreach (var file in Directory.EnumerateFiles(full, "*.package", options))
                Offer(Path.Join(root.Identity, Path.GetRelativePath(full, file)), root, file, isRoot: false, prefix);
        }
        // The display path only for the root that wins each package. A package file given as a root shows as the
        // root's name.
        var result = found.Values.Select(p => (p.FullPath, Display: p.IsRoot
            ? p.Root.Name
            : ScanPaths.PackageDisplayPath(redactor, p.Root.FullPath, p.FullPath, p.Prefix))).ToList();
        result.Sort((a, b) => string.CompareOrdinal(a.Display, b.Display));
        return result;
    }

    /// <summary>
    /// Scans every package under <paramref name="roots"/>. Every text in the report (root names, package paths,
    /// messages) hides the folders of <paramref name="redactor"/>, and in messages each root's full path is replaced
    /// with its name. <see cref="ScanPaths.NameRoots"/> gives each root a distinct name. A hidden folder below a root
    /// that is a symbolic link is hidden too (<see cref="ScanRootSet.Redactor"/>).
    /// </summary>
    /// <param name="droppedRoot">
    /// Called for each path argument that names the same root as another argument, in command-line order, before any
    /// package is found or read (<see cref="DroppedRoots"/>).
    /// </param>
    public static async Task<ScanReport> ScanAsync(
        IReadOnlyList<string> roots,
        ScanOptions options,
        IResourceHandlerRegistry registry,
        PathRedactor redactor,
        Action<int, int>? progress,
        Action<ScanDroppedRoot>? droppedRoot,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var named = NamedRoots(roots, redactor, cancellationToken);
        var report = new ScanReport { Roundtrip = options.Roundtrip, TypeFilter = options.Types };
        report.RootDetails.AddRange(named.Roots.Select(r => new ScanRootDetail(r.Name, r.PathArguments, r.GeneratedName)));
        // Before FindPackages, so the caller can tell it also when a later root does not exist.
        if (droppedRoot != null)
            foreach (var dropped in DroppedRoots(named.Roots, PathKind)) droppedRoot(dropped);
        var packages = FindPackages(named);
        var messages = ScanPaths.WithRoots(named);

        // Largest first, so the big packages do not form a long single-threaded tail.
        var order = packages
            .Select(p => (p.FullPath, p.Display, Length: SafeLength(p.FullPath)))
            .OrderByDescending(p => p.Length)
            .ThenBy(p => p.Display, StringComparer.Ordinal)
            .ToList();

        var gate = new object();
        int done = 0;
        await Parallel.ForEachAsync(order,
            new ParallelOptions { MaxDegreeOfParallelism = options.Parallelism, CancellationToken = cancellationToken },
            async (p, token) =>
            {
                var local = new Dictionary<uint, TypeStats>();
                string? failure = await ScanPackageAsync(p.FullPath, p.Display, options, registry, messages, local, token)
                    .ConfigureAwait(false);
                lock (gate)
                {
                    foreach (var (type, stats) in local)
                    {
                        if (report.Types.TryGetValue(type, out var global)) global.Merge(stats);
                        else report.Types[type] = stats;
                    }
                    if (failure != null) report.FailedPackages.Add(new ScanPackageFailure(p.Display, failure));
                    report.PackagesScanned++;
                    done++;
                    progress?.Invoke(done, order.Count);
                }
            }).ConfigureAwait(false);

        report.FailedPackages.Sort((a, b) => string.CompareOrdinal(a.Package, b.Package));
        report.Elapsed = sw.Elapsed;
        return report;
    }

    /// <summary>
    /// The named roots (<see cref="ScanPaths.NameRoots"/>), and <paramref name="redactor"/> plus each hidden folder as
    /// a root reaches it (<see cref="ScanRootSet.Redactor"/>). The root names come from
    /// <paramref name="redactor"/> and the identities of its hidden folders (<see cref="ScanPaths.HiddenFolders"/>).
    /// This method reads the file system for the identities, and <see cref="ScanRootSet.Create"/> does the rest.
    /// </summary>
    /// <remarks>
    /// The <see cref="PathCanonicalizer"/> is a local of this method and not of the async <see cref="ScanAsync"/>. In
    /// a Debug build the compiler keeps every local of an async method until the method ends. In this helper the
    /// folder listings that the canonicalizer keeps are released before the packages are read, in every build (GitHub
    /// issue 210).
    /// </remarks>
    internal static ScanRootSet NamedRoots(
        IReadOnlyList<string> roots, PathRedactor redactor, CancellationToken cancellationToken)
    {
        // One instance for all roots and hidden folders: it lists each folder one time.
        var canonicalizer = new PathCanonicalizer();
        var spellings = Spellings(roots, canonicalizer, cancellationToken);
        var hidden = ScanPaths.HiddenFolders(redactor, canonicalizer, cancellationToken);
        return ScanRootSet.Create(redactor, spellings, hidden);
    }

    /// <summary>The given spelling, the full path and the identity of each root, in command-line order.</summary>
    private static List<(string Given, string FullPath, string Identity)> Spellings(
        IReadOnlyList<string> roots, PathCanonicalizer canonicalizer, CancellationToken cancellationToken)
    {
        var spellings = new List<(string Given, string FullPath, string Identity)>(roots.Count);
        foreach (string r in roots)
        {
            // The identity reads the file system, so a long list of roots stops when the user cancels.
            cancellationToken.ThrowIfCancellationRequested();
            string full = Path.GetFullPath(r);
            spellings.Add((r, full, ScanPaths.Identity(canonicalizer, full)));
        }
        return spellings;
    }

    /// <summary>
    /// Every path argument of <paramref name="named"/> that is not the kept spelling of its root, in command-line order.
    /// A root that is neither a file nor a folder gives none: <see cref="FindPackages"/> reports that it does not exist.
    /// </summary>
    /// <param name="named">The roots.</param>
    /// <param name="kind">
    /// Tells what a full path is. The method calls it only for a root with two or more path arguments.
    /// <see cref="ScanAsync"/> passes <see cref="PathKind"/>, the one reader of the disk.
    /// </param>
    internal static List<ScanDroppedRoot> DroppedRoots(IEnumerable<ScanRoot> named, Func<string, ScanRootKind> kind)
    {
        var dropped = new List<ScanDroppedRoot>();
        foreach (var root in named)
        {
            if (root.PathArguments.Count < 2) continue;
            var rootKind = kind(root.FullPath);
            if (rootKind == ScanRootKind.Missing) continue;
            foreach (int position in root.PathArguments)
                if (position != root.GivenPosition)
                    dropped.Add(new ScanDroppedRoot(position, root.GivenPosition, root.Name, rootKind == ScanRootKind.File));
        }
        dropped.Sort((a, b) => a.PathArgument.CompareTo(b.PathArgument));
        return dropped;
    }

    /// <summary>What <paramref name="fullPath"/> is on the disk.</summary>
    private static ScanRootKind PathKind(string fullPath) =>
        File.Exists(fullPath) ? ScanRootKind.File
        : Directory.Exists(fullPath) ? ScanRootKind.Folder
        : ScanRootKind.Missing;

    private static long SafeLength(string path)
    {
        try { return new FileInfo(path).Length; }
        catch (IOException) { return 0; }
    }

    /// <summary>Scans one package into <paramref name="stats"/>; returns a failure message if it could not be read.</summary>
    internal static async Task<string?> ScanPackageAsync(
        string path,
        string display,
        ScanOptions options,
        IResourceHandlerRegistry registry,
        PathRedactor redactor,
        Dictionary<uint, TypeStats> stats,
        CancellationToken cancellationToken)
    {
        DbpfPackage package;
        try
        {
            package = await DbpfPackage.OpenAsync(path, readWrite: false, cancellationToken).ConfigureAwait(false);
        }
        // One unreadable package is reported and the scan goes on, whatever it throws.
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            return redactor.Describe(ex);
        }

        await using (package.ConfigureAwait(false))
        {
            foreach (var entry in package.Resources)
            {
                cancellationToken.ThrowIfCancellationRequested();
                uint type = entry.Key.ResourceType;
                if (options.Types != null && !options.Types.Contains(type)) continue;

                var factory = registry.GetFactory(type);
                if (!stats.TryGetValue(type, out var ts))
                {
                    ts = new TypeStats(type) { Wrapper = factory is null ? "(default)" : WrapperName(factory) };
                    stats[type] = ts;
                }

                if (entry.MemorySize == 0)
                {
                    ts.Add(ScanClass.Empty, display, entry.Key, null);
                    continue;
                }

                if (factory is null)
                {
                    // No TS4Tools wrapper: the data is never parsed, so it is not even read.
                    ts.Add(ScanClass.Unwrapped, display, entry.Key, null);
                    continue;
                }

                var (cls, detail) = await ClassifyAsync(package, entry, factory, options.Roundtrip, ts, redactor, cancellationToken)
                    .ConfigureAwait(false);
                ts.Add(cls, display, entry.Key, detail);
            }
        }
        return null;
    }

    private static async Task<(ScanClass, string?)> ClassifyAsync(
        DbpfPackage package,
        IResourceIndexEntry entry,
        IResourceFactory factory,
        bool roundtrip,
        TypeStats stats,
        PathRedactor redactor,
        CancellationToken cancellationToken)
    {
        ResourceReadResult read;
        try
        {
            read = await package.GetResourceDataWithRepairAsync(entry, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ParseError(stats, "read: " + Describe(ex, redactor));
        }

        var (cls, detail) = Classify(entry, factory, roundtrip, stats, redactor, read.Data);
        if (!read.Repair.IsRepaired) return (cls, detail);

        // The reader repaired the stream, so the wrapper saw data that the file does not hold as such. A result
        // without a problem becomes repaired-read; a problem keeps its class and gets the note.
        string note = "read: " + read.Repair.Describe();
        return cls is ScanClass.Ok or ScanClass.LegacyNormalized
            ? (ScanClass.RepairedRead, detail is null ? note : note + "; " + detail)
            : (cls, detail is null ? note : detail + "; " + note);
    }

    private static (ScanClass, string?) Classify(
        IResourceIndexEntry entry,
        IResourceFactory factory,
        bool roundtrip,
        TypeStats stats,
        PathRedactor redactor,
        ReadOnlyMemory<byte> data)
    {
        IResource resource;
        try
        {
            resource = factory.Create(entry.Key, data);
        }
        catch (UnsupportedResourceVersionException ex)
        {
            var k = (ex.ResourceName, ex.Version, ex.MaxSupportedVersion);
            stats.Versions[k] = stats.Versions.GetValueOrDefault(k) + 1;
            // A version at or below the maximum is an unverified gap, not a newer version.
            return (ScanClass.UnsupportedVersion, ex.Version > ex.MaxSupportedVersion
                ? $"{ex.ResourceName} version 0x{ex.Version:X} (max 0x{ex.MaxSupportedVersion:X})"
                : $"{ex.ResourceName} version 0x{ex.Version:X} (no verified layout; max 0x{ex.MaxSupportedVersion:X})");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ParseError(stats, Describe(ex, redactor));
        }

        using (resource)
        {
            if (!roundtrip) return (ScanClass.Ok, null);
            ReadOnlyMemory<byte> written;
            try
            {
                written = resource.Data;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return (ScanClass.RoundtripMismatch, "serialise threw " + Describe(ex, redactor));
            }
            if (written.Span.SequenceEqual(data.Span)) return CheckWriter(resource, data, redactor);
            int at = written.Span.CommonPrefixLength(data.Span);
            string difference = $"{data.Length} bytes in, {written.Length} out, first difference at 0x{at:X}";

            // Only fields the legacy writer always recomputes differ, and every other byte is unchanged:
            // a stored value the port deliberately does not keep, not a wrapper bug.
            if (LegacyNormalization.TryPredict(factory.GetType(), data.Span, out var legacy, out var field)
                && written.Span.SequenceEqual(legacy))
                return (ScanClass.LegacyNormalized, $"{difference}; only a field the legacy writer recomputes differs ({field})");

            return (ScanClass.RoundtripMismatch, difference);
        }
    }

    // Data of a wrapper with IWriterCheck returns the stored bytes until an edit, so the comparison above did not run
    // its writer. Legacy has no counterpart (issue #264). The LegacyNormalization branch does not apply here.
    private static (ScanClass, string?) CheckWriter(IResource resource, ReadOnlyMemory<byte> data, PathRedactor redactor)
    {
        ReadOnlyMemory<byte>? result;
        try
        {
            result = WriterCheck.RunWriter(resource);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (ScanClass.RoundtripMismatch, "writer threw " + Describe(ex, redactor));
        }

        if (result is not { } written || written.Span.SequenceEqual(data.Span)) return (ScanClass.Ok, null);
        int at = written.Span.CommonPrefixLength(data.Span);
        return (ScanClass.RoundtripMismatch,
            $"{data.Length} bytes in, {written.Length} out of the writer, first difference at 0x{at:X}; Data returns the stored bytes until an edit");
    }

    private static (ScanClass, string?) ParseError(TypeStats stats, string message)
    {
        stats.AddMessage(Normalise(message));
        return (ScanClass.ParseError, message);
    }

    /// <summary>One line for a resource-level failure: redacted first, then cut to <see cref="MaxMessageLength"/> characters.</summary>
    internal static string Describe(Exception ex, PathRedactor redactor) => redactor.DescribeShort(ex, MaxMessageLength);

    /// <summary>Groups messages that differ only in numbers (offsets, counts, versions).</summary>
    internal static string Normalise(string message) => DigitsRegex().Replace(message, "#");

    internal static string WrapperName(IResourceFactory factory)
    {
        string name = factory.GetType().Name;
        return name.EndsWith("Factory", StringComparison.Ordinal) && name.Length > 7 ? name[..^7] : name;
    }

    [GeneratedRegex(@"(0x)?[0-9A-Fa-f]*[0-9][0-9A-Fa-f]*", RegexOptions.CultureInvariant)]
    private static partial Regex DigitsRegex();
}
