// Source: legacy s4pi and s4pe have no counterpart: legacy does not pair a tuning with its SimData. The nearest legacy
// code is the resource index of a package (legacy_references/Sims4Tools/s4pi/Package/Package.cs, FindAll by key).
// The pairing rule comes from game data of December 2026 (GitHub issue 295, step 1): a SimData pairs with the tuning
// of the same instance, and module SimData (group 0x006CA304) with the module class of the name of its table.

namespace TS4Tools.Wrappers;

/// <summary>
/// The resources of one input of <c>simdata check</c> (a package, an unpack folder, or a set of files), and the check
/// (or the update) of each SimData of the input against the tuning of the same input.
/// </summary>
/// <remarks>
/// <para>Pairing: a SimData (type 0x545AC67A) pairs with a tuning file (XML with a root <c>&lt;I&gt;</c> or
/// <c>&lt;M&gt;</c>) of the same instance, else with the instance of the same ID in the combined tuning (0x62E94D38)
/// of the input. An instance of a SimData whose name is <c>module.Class</c> pairs with that class of module tuning
/// (tuning files of type 0x03B33DDF, and combined tuning). A tuning with no SimData is not reported, and neither the
/// check nor the update (<see cref="UpdateAsync"/>) makes a SimData.</para>
/// <para>What the check reads. With no SimData in the input, it reads nothing. Else it reads no resource other than
/// these: each SimData; each combined tuning; each other resource that has the instance of a SimData; and every
/// module tuning file (type 0x03B33DDF) that was not read yet, the first time that a SimData for which no instance
/// tuning was chosen (none has its instance, or several have it and none gives its group) has an instance name that
/// no module class that was read has. That name does not need the form of a module class, so a SimData that cannot
/// pair with a module class starts that read too. A module tuning file that the check does not read gives no error,
/// also when it is damaged. <see cref="CanBeTuning"/> decides if the data of a resource that is not a SimData is
/// tuning.</para>
/// <para>Errors. A SimData that cannot be read gives an error result, and the check goes on with the others. A
/// combined tuning that cannot be read gives one error result of its own, with the key of the combined tuning, before
/// the results of the SimData (<see cref="CheckAsync"/>): no SimData gets that error. A resource with the instance of
/// a SimData whose read fails (the data cannot be read, or the data is tuning by <see cref="CanBeTuning"/> and the
/// reader of the tuning refuses it) gives an error result to that SimData when no instance tuning (a tuning that is
/// not a module, in a tuning file or in a combined tuning) has its instance. When a tuning file of type 0x03B33DDF
/// cannot be read (the full XML reader decides, not a test of its first bytes), a SimData gets an error result that
/// names the file when no instance tuning has its instance and it has a name of the form <c>module.Class</c> that no
/// tuning that was read states: its class can be in that file. Each such result holds every module tuning file of the
/// input that cannot be read, with its reason, as data too (<see cref="SimDataPairResult.UnreadModuleTuning"/>).
/// Apart from the cases of this paragraph, a read that
/// fails gives no error to a SimData.</para>
/// </remarks>
public sealed class SimDataCheckInput
{
    /// <summary>The type of combined tuning.</summary>
    public const uint CombinedTuningTypeId = CombinedTuningResource.TypeId;

    /// <summary>The type of module tuning files.</summary>
    public const uint ModuleTuningTypeId = 0x03B33DDF;

    private readonly List<Entry> _entries = [];

    /// <summary>Reads the data of a resource. It throws <see cref="InvalidDataException"/> or <see cref="IOException"/> for data that cannot be read.</summary>
    public delegate ValueTask<ReadOnlyMemory<byte>> DataReader(CancellationToken cancellationToken);

    private sealed record Entry(ResourceKey Key, string Source, string File, long Size, DataReader Read);

    /// <summary>The number of resources added.</summary>
    public int Count => _entries.Count;

    /// <summary>Adds a resource of the input.</summary>
    /// <param name="key">The key of the resource.</param>
    /// <param name="source">The name of the resource in messages.</param>
    /// <param name="size">The size of its data in bytes, or -1 when it is not known. A larger tuning file than
    /// <see cref="TuningXml.MaxTuningFileSize"/> is not read.</param>
    /// <param name="read">Reads its data, only when the check needs it.</param>
    public void Add(ResourceKey key, string source, long size, DataReader read) => Add(key, source, source, size, read);

    /// <summary>Adds a resource of the input that is held in a file with other resources (a package).</summary>
    /// <param name="key">The key of the resource.</param>
    /// <param name="source">The name of the resource in messages, for example the package path and the key.</param>
    /// <param name="file">The path of the file that holds the resource, as a script opens it.</param>
    /// <param name="size">The size of its data in bytes, or -1 when it is not known.</param>
    /// <param name="read">Reads its data, only when the check needs it.</param>
    public void Add(ResourceKey key, string source, string file, long size, DataReader read)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(read);
        _entries.Add(new Entry(key, source, file, size, read));
    }

    /// <summary>
    /// Checks each SimData of the input, in the order of the resources, and gives one result for each. A combined
    /// tuning that cannot be read gives one result with <see cref="SimDataPairOutcome.Error"/> for that resource first.
    /// </summary>
    /// <param name="options">The options, or null for the defaults.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public async IAsyncEnumerable<SimDataPairResult> CheckAsync(SimDataCheckOptions? options = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var (done, pair) in PairAsync(keepElements: false, cancellationToken).ConfigureAwait(false))
        {
            if (done is not null)
            {
                yield return done;
                continue;
            }

            yield return pair!.Compare(options, cancellationToken);
        }
    }

    /// <summary>
    /// Updates each SimData of the input from the tuning of the same input (see <see cref="SimDataTuningUpdate"/>), in
    /// the order of the resources, and gives one result for each. The pairing is the pairing of
    /// <see cref="CheckAsync"/>. It does not write: <see cref="SimDataUpdateResult.NewData"/> holds the new data.
    /// A combined tuning that cannot be read gives one result with <see cref="SimDataUpdateOutcome.Error"/> for that
    /// resource first.
    /// </summary>
    /// <param name="options">The options, or null for the defaults.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    public async IAsyncEnumerable<SimDataUpdateResult> UpdateAsync(SimDataUpdateOptions? options = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var (done, pair) in PairAsync(keepElements: true, cancellationToken).ConfigureAwait(false))
        {
            if (done is not null)
            {
                yield return SimDataUpdateResult.From(done);
                continue;
            }

            var result = SimDataTuningUpdate.Update(pair!.Tuning, pair.Tree, pair.Binary, pair.Source, pair.Key, options,
                cancellationToken);
            // As in the check: the tuning source is set when the SimData was compared, also for an update that failed later.
            if (result.Check is { Outcome: SimDataPairOutcome.Compared } check)
            {
                check.TuningSource = pair.TuningSource;
                result.TuningSource = pair.TuningSource;
                check.TuningFile = result.TuningFile = pair.TuningFile;
                check.TuningKey = result.TuningKey = pair.TuningKey;
            }

            result.SimDataFile = pair.File;
            if (result.Check is { } any)
                any.SimDataFile = pair.File;
            if (pair.PairingWarning is not null)
                result.Warn(pair.PairingWarning);
            yield return result;
        }
    }

    /// <summary>One SimData of the input, read, with the tuning that pairs with it.</summary>
    /// <param name="Key">The key of the SimData.</param>
    /// <param name="Source">The name of the SimData in messages.</param>
    /// <param name="Binary">The SimData in the binary form (converted when the input holds the XML form).</param>
    /// <param name="Tree">The tree of the SimData.</param>
    /// <param name="Tuning">The tuning instances that pair with it (empty when none does).</param>
    /// <param name="TuningSource">The name of the tuning in messages, or null.</param>
    /// <param name="PairingWarning">A warning about the pairing, or null.</param>
    /// <param name="File">The path of the file that holds the SimData.</param>
    /// <param name="TuningFile">The path of the file that holds the tuning, or null.</param>
    /// <param name="TuningKey">The key of the resource that holds the tuning, or null.</param>
    internal sealed record Pairing(ResourceKey Key, string Source, ReadOnlyMemory<byte> Binary, SimDataValueTree Tree,
        List<TuningInstance> Tuning, string? TuningSource, string? PairingWarning, string File, string? TuningFile, ResourceKey? TuningKey)
    {
        /// <summary>The check of the pair, as <see cref="CheckAsync"/> gives it.</summary>
        public SimDataPairResult Compare(SimDataCheckOptions? options, CancellationToken cancellationToken)
        {
            var result = SimDataTuningCheck.Compare(Tuning, Tree, Source, Key, options, cancellationToken: cancellationToken);
            result.SimDataFile = File;
            if (result.Outcome == SimDataPairOutcome.Compared)
            {
                result.TuningSource = TuningSource;
                result.TuningFile = TuningFile;
                result.TuningKey = TuningKey;
            }

            if (PairingWarning is not null)
                result.Warn(PairingWarning);
            return result;
        }
    }

    /// <summary>
    /// The pairing of each SimData of the input, in the order of the resources: either a result that ends the work on
    /// a resource (an error, or empty data), or the SimData with its tuning. <paramref name="keepElements"/> keeps the
    /// XML elements in the tree, for an update.
    /// </summary>
    internal async IAsyncEnumerable<(SimDataPairResult? Done, Pairing? Pair)> PairAsync(bool keepElements,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var simData = _entries.Where(e => e.Key.ResourceType == SimDataTuningCheck.SimDataTypeId).ToList();
        if (simData.Count == 0)
            yield break;
        var wanted = simData.Select(e => e.Key.Instance).ToHashSet();
        var candidates = new Dictionary<ulong, List<Entry>>();
        foreach (var entry in _entries)
        {
            uint type = entry.Key.ResourceType;
            if (type is SimDataTuningCheck.SimDataTypeId or CombinedTuningTypeId || !wanted.Contains(entry.Key.Instance))
                continue;
            if (!candidates.TryGetValue(entry.Key.Instance, out var list))
                candidates.Add(entry.Key.Instance, list = []);
            list.Add(entry);
        }

        // The combined tuning of the input: the instances of the SimData, and all module classes.
        // Each tuning keeps the entry that holds it, so that the source, the file and the key of the chosen tuning are
        // the ones of that entry. Two entries can share a source (the public Add does not ask for a unique one).
        var combinedInstances = new Dictionary<ulong, List<(TuningInstance Instance, Entry Entry)>>();
        var modules = new Dictionary<string, (TuningInstance Class, Entry Entry)>(StringComparer.Ordinal);
        var moduleNames = new Dictionary<string, Entry>(StringComparer.Ordinal); // module name -> entry
        // The length of the longest module name. A scan of the names for each SimData would cost the number of module
        // names times the number of SimData, and a file decides both. So every module name goes in through
        // AddModuleName, which keeps the length up to date.
        int longestModuleName = 0;
        void AddModuleName(string name, Entry source)
        {
            moduleNames.TryAdd(name, source);
            longestModuleName = Math.Max(longestModuleName, name.Length);
        }

        foreach (var entry in _entries.Where(e => e.Key.ResourceType == CombinedTuningTypeId))
        {
            cancellationToken.ThrowIfCancellationRequested();
            CombinedTuningInstances? combined = null;
            string? error = null;
            try
            {
                var data = await entry.Read(cancellationToken).ConfigureAwait(false);
                if (!CanBeTuning(entry.Key, data.Span))
                    continue;
                combined = TuningXml.ReadCombined(new CombinedTuningResource(entry.Key, data), wanted);
            }
            catch (Exception ex) when (IsReadFailure(ex))
            {
                error = "the combined tuning cannot be read: " + ex.Message;
            }

            if (combined is null)
            {
                yield return (ErrorResult(entry, error ?? "the combined tuning cannot be read"), null);
                continue;
            }

            foreach (var (id, list) in combined.Instances)
            {
                if (!combinedInstances.TryGetValue(id, out var known))
                    combinedInstances.Add(id, known = []);
                known.AddRange(list.Select(i => (i, entry)));
            }
            foreach (var (name, moduleClass) in combined.ModuleClasses)
                modules.TryAdd(name, (moduleClass, entry));
            foreach (var name in combined.ModuleNames)
                AddModuleName(name, entry);
        }

        bool moduleFilesRead = false;
        // The module tuning files that could not be read, by the read of the tuning of an instance or by the read
        // of the module files (both below), each one time, in the order of the reads. A SimData with a module class
        // that no tuning states then gets an error, not "no tuning" and not a comparison with defaults: its class can
        // be in one of those files (GitHub issue 355). Such an error comes only after the read of every module file
        // (the condition of that read holds whenever the condition of the error does), so each of those results has
        // every file. A file with the instance of a SimData is read again as the tuning of that instance: the set
        // keeps it out of the list then. Only a file that could be read the first time and cannot be read that
        // second time (it changed during the run) makes the list longer after a result took it.
        var unreadModules = new List<SimDataUnreadModuleTuning>();
        var unreadModuleEntries = new HashSet<Entry>(ReferenceEqualityComparer.Instance);
        // The list as the results hold it. It is made again only when the list grew, so the results share one array.
        SimDataUnreadModuleTuning[] unreadModuleFiles = [];
        void AddUnreadModule(Entry file, string error)
        {
            if (unreadModuleEntries.Add(file))
                unreadModules.Add(new SimDataUnreadModuleTuning(file.Source, file.File, file.Key, error));
        }
        var read = new HashSet<Entry>(ReferenceEqualityComparer.Instance);
        foreach (var entry in simData)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadOnlyMemory<byte> data;
            string? readError = null;
            try
            {
                data = await entry.Read(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (IsReadFailure(ex))
            {
                data = default;
                readError = "the SimData cannot be read: " + ex.Message;
            }

            if (readError is not null)
            {
                yield return (ErrorResult(entry, readError), null);
                continue;
            }

            if (data.IsEmpty)
            {
                yield return (new SimDataPairResult(entry.Source, entry.Key) { Outcome = SimDataPairOutcome.Empty, SimDataFile = entry.File }, null);
                continue;
            }

            // The instance tunings of the same instance: tuning files first, then combined tuning.
            var found = new List<(TuningInstance Instance, Entry Entry)>();
            string? tuningError = null;
            if (candidates.TryGetValue(entry.Key.Instance, out var files))
            {
                foreach (var file in files)
                {
                    var (instances, error) = await ReadTuningAsync(file, cancellationToken).ConfigureAwait(false);
                    read.Add(file);
                    if (error is not null)
                    {
                        tuningError ??= $"the tuning {file.Source} cannot be read: {error}";

                        // The read of the module files below leaves out a file that was read here. So its error is
                        // kept here too, for a module SimData of another instance whose class can be in this file.
                        if (file.Key.ResourceType == ModuleTuningTypeId)
                            AddUnreadModule(file, error);
                        continue;
                    }

                    if (instances?.ModuleName is { } moduleName)
                        AddModuleName(moduleName, file);
                    foreach (var instance in instances?.Instances ?? [])
                    {
                        if (instance.IsModuleClass)
                            modules.TryAdd(instance.Name, (instance, file));
                        else
                            found.Add((instance, file));
                    }
                }
            }

            if (combinedInstances.TryGetValue(entry.Key.Instance, out var fromCombined))
                found.AddRange(fromCombined);

            // The group of a SimData is the FNV-24 hash of the instance type of its tuning. It chooses between
            // instances of one ID. A single instance pairs also with another group, with a warning of the comparison.
            var tuning = new List<TuningInstance>();
            Entry? tuningEntry = null;
            string? pairingWarning = null;
            var byGroup = found.Where(f => f.Instance.InstanceType is { Length: > 0 } t
                && SimDataTuningCheck.Fnv24Lower(t) == entry.Key.ResourceGroup).ToList();
            if (byGroup.Count > 0 || found.Count == 1)
            {
                var chosen = byGroup.Count > 0 ? byGroup[0] : found[0];
                tuning.Add(chosen.Instance);
                tuningEntry = chosen.Entry;
            }
            else if (found.Count > 1)
            {
                pairingWarning = string.Create(CultureInfo.InvariantCulture,
                    $"{found.Count} tunings have the instance of the SimData, and the instance type of none of them gives the group 0x{entry.Key.ResourceGroup:X8}");
            }

            if (tuningEntry is null && pairingWarning is null && tuningError is not null)
            {
                yield return (ErrorResult(entry, tuningError), null);
                continue;
            }

            if (!SimDataTuningCheck.TryReadTree(data, keepElements, out var tree, out var binary, out var treeError))
            {
                yield return (ErrorResult(entry, treeError), null);
                continue;
            }

            // Module classes: by the names of the instances of the SimData. The module tuning files are read the first
            // time that a SimData needs one.
            var names = tree.Instances.Select(i => i.Name).ToList();
            if (!moduleFilesRead && tuningEntry is null && names.Any(n => !modules.ContainsKey(n)))
            {
                moduleFilesRead = true;
                foreach (var file in _entries.Where(e => e.Key.ResourceType == ModuleTuningTypeId && !read.Contains(e)))
                {
                    var (instances, moduleError) = await ReadTuningAsync(file, cancellationToken).ConfigureAwait(false);
                    if (moduleError is not null)
                        AddUnreadModule(file, moduleError);
                    if (instances?.ModuleName is { } moduleName)
                        AddModuleName(moduleName, file);
                    foreach (var instance in instances?.Instances.Where(i => i.IsModuleClass) ?? [])
                        modules.TryAdd(instance.Name, (instance, file));
                }
            }

            // A set of the classes that are in the list: a search of the list for each name is quadratic in the number
            // of instances, which a file decides (a SimData with 160,000 instances took 18 s there).
            var added = new HashSet<TuningInstance>(ReferenceEqualityComparer.Instance);
            // The module of each name is found one time: the rows of a table can share one long name, and a file
            // decides how many rows there are.
            var moduleOf = new Dictionary<string, Entry?>(StringComparer.Ordinal);
            bool hasInstanceTuning = tuningEntry is not null;
            foreach (var name in names)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (modules.TryGetValue(name, out var moduleClass))
                {
                    if (added.Add(moduleClass.Class))
                    {
                        tuning.Add(moduleClass.Class);
                        tuningEntry ??= moduleClass.Entry;
                    }
                }
                else if (ModuleOf(name, moduleNames, longestModuleName, moduleOf) is { } module)
                {
                    // The module tuning states nothing for this class: every column holds a default.
                    tuning.Add(TuningInstance.EmptyModuleClass(name));
                    tuningEntry ??= module;
                }
            }

            // A module tuning file cannot be read, no instance tuning (a tuning with a root <I>, in a file or in a
            // combined tuning) has the instance of the SimData, and a name of the SimData
            // has the form of a module class (module.Class) that no tuning that was read states: the class can be in
            // that file, so the pair is an error. That is so also when another source (a combined tuning, another
            // module file) names the module of the class: the comparison would then take every column as a default,
            // and the file that cannot be read can state a value. A SimData with no dot in its names cannot pair with
            // a module class, and it stays a SimData with no tuning.
            if (!hasInstanceTuning && pairingWarning is null && unreadModules.Count > 0
                && names.Any(n => n.Contains('.', StringComparison.Ordinal) && !modules.ContainsKey(n)))
            {
                if (unreadModuleFiles.Length != unreadModules.Count)
                    unreadModuleFiles = [.. unreadModules];
                var failed = ErrorResult(entry, SimDataUnreadModuleTuning.ErrorOf(unreadModuleFiles));
                failed.UnreadModuleTuning = unreadModuleFiles;
                yield return (failed, null);
                continue;
            }

            yield return (null, new Pairing(entry.Key, entry.Source, binary, tree, tuning, tuningEntry?.Source, pairingWarning, entry.File,
                tuningEntry?.File, tuningEntry?.Key));
        }
    }

    /// <summary>
    /// The entry (or another value) of the module whose name is the longest prefix of <paramref name="className"/>
    /// (<c>module.Class</c>), or null. A name can have 4,096 bytes and about 2,000 dots, and a small file can repeat
    /// it in thousands of rows. So the search keeps its answer for each name in <paramref name="known"/>, tries no
    /// prefix that is longer than the longest module name, and makes no string for a prefix.
    /// </summary>
    internal static T? ModuleOf<T>(string className, Dictionary<string, T> moduleNames, int longestModuleName,
        Dictionary<string, T?> known)
        where T : class
    {
        if (longestModuleName == 0)
            return null;
        if (known.TryGetValue(className, out var answer))
            return answer;
        var lookup = moduleNames.GetAlternateLookup<ReadOnlySpan<char>>();
        int from = Math.Min(className.Length - 1, longestModuleName);
        for (int dot = className.LastIndexOf('.', from); dot > 0; dot = className.LastIndexOf('.', dot - 1))
        {
            if (lookup.TryGetValue(className.AsSpan(0, dot), out answer))
                break;
        }

        known.Add(className, answer);
        return answer;
    }

    /// <summary>
    /// True for an exception that a reader of resource data can throw for one resource: damaged or unreadable data, a
    /// file that is gone or locked, or no permission. The check reports it for that resource and goes on.
    /// </summary>
    internal static bool IsReadFailure(Exception ex) =>
        ex is InvalidDataException or IOException or UnauthorizedAccessException or ResourceFormatException
            or PackageFormatException;

    private static SimDataPairResult ErrorResult(Entry entry, string error) =>
        new(entry.Source, entry.Key) { Outcome = SimDataPairOutcome.Error, Error = error, SimDataFile = entry.File };

    /// <summary>
    /// True when a resource of type <paramref name="type"/> is tuning by its type alone: a combined tuning
    /// (<see cref="CombinedTuningTypeId"/>) or a module tuning file (<see cref="ModuleTuningTypeId"/>). The quick
    /// test of the start of the data does not apply to it: the reader of the tuning decides if it can be read. The
    /// remarks of <see cref="SimDataCheckInput"/> say which result gets the error of a read that fails.
    /// </summary>
    private static bool IsTuningByType(uint type) => type is CombinedTuningTypeId or ModuleTuningTypeId;

    /// <summary>
    /// True when the check takes a resource with this key and this data as tuning: when it reads the resource, it
    /// gives the data to the reader of the tuning. This is the one rule for "is this resource tuning". The check
    /// uses it for each resource that it reads to find tuning: each combined tuning, each module tuning file that
    /// it reads, and each other resource that has the instance of a SimData. A caller that must know if data that
    /// was written is tuning for the check (the application, after a commit) uses it too.
    /// </summary>
    /// <param name="key">The key of the resource.</param>
    /// <param name="data">The decompressed data of the resource.</param>
    /// <returns>
    /// False for a SimData (type <see cref="SimDataTuningCheck.SimDataTypeId"/>): the check reads it, but not as
    /// tuning. False for empty data, the mark of a deleted resource. True for a combined tuning
    /// (<see cref="CombinedTuningTypeId"/>) and a module tuning file (<see cref="ModuleTuningTypeId"/>) with any other
    /// data: the type decides. For each other type, true when the data is within
    /// <see cref="TuningXml.MaxTuningFileSize"/> and its start looks like tuning
    /// (<see cref="TuningXml.LooksLikeTuning"/>): XML in UTF-8 or UTF-16 whose first element is <c>&lt;I</c> or
    /// <c>&lt;M</c>.
    /// </returns>
    /// <remarks>
    /// <para>The quick test of the start keeps images and other data of the same instance out, with no error. It
    /// does not decide for a module tuning file. The XML reader reads that file, and a failure has the reason
    /// of the reader (too large, no XML, another root). The remarks of <see cref="SimDataCheckInput"/> say which
    /// SimData gets that failure as an error. The quick test says no to some tuning that the reader
    /// reads (UTF-32, see <see cref="TuningXml.LooksLikeTuning"/>), and a module tuning file that is left out with no
    /// error makes a module SimData a SimData with no tuning, which the check of the application takes as "agrees"
    /// (GitHub issue 355). Until GitHub issue 372 the quick test also said no to UTF-16 and to a first element after
    /// the first 4 KiB, and a plain tuning of that form was left out with no error (DECISIONS.md D-0019). The data of a combined tuning can be the binary <c>DATA</c> form or <c>&lt;combined&gt;</c> XML, and it
    /// can be far larger than the size limit of a tuning file.</para>
    /// <para>Legacy has no counterpart: s4pi has no check of SimData against tuning. Two copies of this rule, one
    /// here and one in the application, differed one time, and a commit of a module tuning file in UTF-16 then
    /// started no check (GitHub issue 364).</para>
    /// <para>The method judges one key with one data. It does not say if a change of a resource can change a result
    /// of the check. A caller that watches changes must handle three cases itself: a change of a SimData, a delete
    /// (empty data), and new data that is not tuning in the place of data that was tuning.</para>
    /// </remarks>
    public static bool CanBeTuning(ResourceKey key, ReadOnlySpan<byte> data)
    {
        if (key.ResourceType == SimDataTuningCheck.SimDataTypeId || data.IsEmpty)
            return false;
        if (IsTuningByType(key.ResourceType))
            return true;
        return data.Length <= TuningXml.MaxTuningFileSize && TuningXml.LooksLikeTuning(data);
    }

    /// <summary>
    /// Reads a resource that can be a tuning file. Null instances and a null error: it is not a tuning file (another
    /// resource of the same instance, for example an image), or it has no data (the mark of a deleted resource).
    /// </summary>
    /// <remarks>
    /// <see cref="CanBeTuning"/> decides if the data is a tuning file. The test of the size before the read uses
    /// the size that the entry states, so that a file over the limit is not read: for a type that is tuning by its
    /// type this method gives an error, and for another type the resource is left out, as <see cref="CanBeTuning"/>
    /// leaves out its data. A combined tuning does not come here: the pairing reads each one, and it asks
    /// <see cref="CanBeTuning"/> for the data too.
    /// </remarks>
    private static async ValueTask<(TuningDocument? Instances, string? Error)> ReadTuningAsync(Entry file,
        CancellationToken cancellationToken)
    {
        bool tuningByType = IsTuningByType(file.Key.ResourceType);
        if (file.Size > TuningXml.MaxTuningFileSize)
        {
            return (null, tuningByType
                ? string.Create(CultureInfo.InvariantCulture,
                    $"The tuning file has {file.Size} bytes, more than the limit of {TuningXml.MaxTuningFileSize}.")
                : null);
        }

        ReadOnlyMemory<byte> data;
        try
        {
            data = await file.Read(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            return (null, ex.Message);
        }

        if (!CanBeTuning(file.Key, data.Span))
            return (null, null);
        try
        {
            return (TuningXml.Read(data), null);
        }
        catch (ResourceFormatException ex)
        {
            return (null, ex.Message);
        }
    }
}
