// Source: legacy s4pi and s4pe have no counterpart: legacy does not compare a tuning with its SimData. The nearest legacy
// code is the SimData reader (legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 48-72,
// 211-236, 416-427 and 572-593) and the FNV hashes (legacy_references/Sims4Tools/CS System Classes/FNVHash.cs). The
// rule comes from game data of December 2026: GitHub issue 295, step 1 ("the reduced rule"). Over the base game and
// 116 packs it found no difference between a tuning and a SimData of the same package.

using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.Wrappers;

/// <summary>What the check found for one cell of a SimData instance.</summary>
public enum SimDataCellStatus
{
    /// <summary>The SimData holds the value of the tuning.</summary>
    Agree,

    /// <summary>The SimData holds another value than the tuning.</summary>
    Differ,

    /// <summary>A list holds the same items as the tuning in another order. The game itself ships such lists.</summary>
    OrderOnly,

    /// <summary>The rule cannot judge the cell. <see cref="SimDataCellFinding.Reason"/> says why.</summary>
    NotJudged,
}

/// <summary>Why the check did not judge a cell.</summary>
public enum SimDataNotJudgedReason
{
    /// <summary>The cell was judged.</summary>
    None,

    /// <summary>
    /// The tuning does not state the tunable: the SimData holds the default of the game scripts, which the check
    /// cannot know. A column with no tunable of that name is in this class too.
    /// </summary>
    Default,

    /// <summary>The tuning holds an empty element (<c>&lt;T/&gt;</c>), which means the default.</summary>
    EmptyElement,

    /// <summary>An enum value: the tuning holds a name and the SimData a number, and the check has no enum table.</summary>
    Enum,

    /// <summary>The tuning states the option of a variant, but not the value that the SimData holds for it.</summary>
    VariantBody,

    /// <summary>
    /// The tuning has another shape than the column (for example a tuple for a number column): an older schema
    /// version, or a form that the rule does not know.
    /// </summary>
    Shape,

    /// <summary>An optional value that is not enabled, against a column that holds only the value.</summary>
    Optional,

    /// <summary>
    /// A resource key whose instance agrees, but whose type and group are not one of the known forms of the game.
    /// </summary>
    KeyForm,

    /// <summary>A value that the check cannot read as the type of its column.</summary>
    ValueFormat,

    /// <summary>A column type that the rule does not compare.</summary>
    ColumnType,

    /// <summary>
    /// A list with more items in another place than the check matches (<see cref="SimDataTuningCheck.MaxMatchedItems"/>),
    /// or a longer list than <see cref="SimDataTuningCheck.MaxMatchedListLength"/> with items in another place.
    /// </summary>
    ListTooLong,

    /// <summary>A SimData instance whose name is the name of no tuning of the input.</summary>
    NoTuning,
}

/// <summary>One cell that the check did not find in agreement: a difference, a list in another order, or a cell it did not judge.</summary>
/// <param name="InstanceName">The name of the SimData instance.</param>
/// <param name="TuningName">The name of the tuning that the instance was compared with, or null.</param>
/// <param name="Path">
/// The path of the cell: column names joined by <c>.</c>, <c>[n]</c> for item n of a list in the tuning,
/// <c>/option</c> for the value of a variant, and <c>(name)</c> for the name of the instance.
/// </param>
/// <param name="Status">What the check found.</param>
/// <param name="Reason">Why the cell was not judged; <see cref="SimDataNotJudgedReason.None"/> for other cells.</param>
/// <param name="Type">
/// The column type (<c>Int32</c>, <c>ResourceKey</c>, ...) or what was compared: <c>Vector length</c>,
/// <c>Variant choice</c>, <c>Variant value</c>, <c>Vector order</c> (a list in another order, or a list whose order the
/// check does not judge), <c>Vector items</c> (a difference when an item moved on a guess, an enum key for example, and
/// other items found no match: the SimData value is the text "(no order of the items agrees)"), <c>instance name</c> or
/// <c>instance</c>. A list with other items and no such guess gives a cell for each tuning item with no match, compared
/// in order with a SimData item that is left over.
/// </param>
/// <param name="TuningValue">The value of the tuning as text, or null.</param>
/// <param name="SimDataValue">The value of the SimData as text, or null.</param>
public sealed record SimDataCellFinding(string InstanceName, string? TuningName, string Path, SimDataCellStatus Status,
    SimDataNotJudgedReason Reason, string Type, string? TuningValue, string? SimDataValue);

/// <summary>Options of the check.</summary>
public sealed class SimDataCheckOptions
{
    /// <summary>
    /// True to keep the cells that were not judged and the lists in another order in
    /// <see cref="SimDataPairResult.Findings"/>. A difference is always kept.
    /// </summary>
    public bool KeepAll { get; init; }
}

/// <summary>What happened to one SimData resource.</summary>
public enum SimDataPairOutcome
{
    /// <summary>The SimData was compared with a tuning.</summary>
    Compared,

    /// <summary>No tuning of the input pairs with the SimData. This is not an error.</summary>
    NoTuning,

    /// <summary>The SimData has no data (the entry that marks a deleted resource). It was not read.</summary>
    Empty,

    /// <summary>The SimData or its tuning cannot be read, or the comparison passed a limit. <see cref="SimDataPairResult.Error"/> says why.</summary>
    Error,
}

/// <summary>The counts of the cells of a check.</summary>
public sealed class SimDataCellCounts
{
    private readonly int[] _notJudged = new int[Enum.GetValues<SimDataNotJudgedReason>().Length];

    /// <summary>Cells where the SimData holds the value of the tuning.</summary>
    public int Agree { get; private set; }

    /// <summary>Cells where the SimData holds another value.</summary>
    public int Differ { get; private set; }

    /// <summary>Lists with the same items in another order.</summary>
    public int OrderOnly { get; private set; }

    /// <summary>Cells that were not judged, in all.</summary>
    public int NotJudged { get; private set; }

    /// <summary>The cells that were judged: <see cref="Agree"/> plus <see cref="Differ"/>.</summary>
    public int Compared => Agree + Differ;

    /// <summary>The cells that were not judged for <paramref name="reason"/>.</summary>
    public int NotJudgedFor(SimDataNotJudgedReason reason) => _notJudged[(int)reason];

    internal void Clear()
    {
        Agree = Differ = OrderOnly = NotJudged = 0;
        Array.Clear(_notJudged);
    }

    internal void Add(SimDataCellStatus status, SimDataNotJudgedReason reason)
    {
        switch (status)
        {
            case SimDataCellStatus.Agree:
                Agree++;
                break;
            case SimDataCellStatus.Differ:
                Differ++;
                break;
            case SimDataCellStatus.OrderOnly:
                OrderOnly++;
                break;
            default:
                NotJudged++;
                _notJudged[(int)reason]++;
                break;
        }
    }

    /// <summary>Adds the counts of <paramref name="other"/> to these.</summary>
    public void Add(SimDataCellCounts other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Agree += other.Agree;
        Differ += other.Differ;
        OrderOnly += other.OrderOnly;
        NotJudged += other.NotJudged;
        for (int i = 0; i < _notJudged.Length; i++)
            _notJudged[i] += other._notJudged[i];
    }
}

/// <summary>
/// A module tuning file (type 0x03B33DDF) that cannot be read. An error result of a SimData whose class can be in such
/// a file holds every such file of the input (<see cref="SimDataPairResult.UnreadModuleTuning"/>), so that a caller
/// can give each file and its reason one time for many SimData and need not read them out of the text of the error
/// (GitHub issue 365).
/// </summary>
/// <remarks>
/// <para>No legacy counterpart: s4pi has no check of SimData against tuning.</para>
/// <para>Each object is one resource of the input, and it is equal only to itself. The type is a class and not a
/// record for that reason: two objects with the same four parts can be two resources. A package can hold two
/// resources with one key, and both then have the same name and can have the same reason. So <c>Distinct</c>, a set
/// and <see cref="SimDataUnreadModuleTuningSet"/> keep both, as the number of files of a result counts both. The
/// results of one call of <see cref="SimDataCheckInput.CheckAsync"/> or <see cref="SimDataCheckInput.UpdateAsync"/>
/// hold the same object for one resource. Another call makes new objects.</para>
/// </remarks>
/// <param name="source">The name of the file in messages (a file path, or a package path and a key).</param>
/// <param name="file">The path of the file that holds the tuning, as a script opens it: the package path for a
/// resource of a package, else <paramref name="source"/>.</param>
/// <param name="key">The key of the module tuning file.</param>
/// <param name="reason">Why the file cannot be read, as the reader of the tuning or of the data gives it.</param>
public sealed class SimDataUnreadModuleTuning(string source, string file, ResourceKey key, string reason)
{
    /// <summary>The name of the file in messages (a file path, or a package path and a key).</summary>
    public string Source { get; } = source ?? throw new ArgumentNullException(nameof(source));

    /// <summary>
    /// The path of the file that holds the tuning, as a script opens it: the package path for a resource of a
    /// package, else <see cref="Source"/>.
    /// </summary>
    public string File { get; } = file ?? throw new ArgumentNullException(nameof(file));

    /// <summary>The key of the module tuning file.</summary>
    public ResourceKey Key { get; } = key;

    /// <summary>Why the file cannot be read, as the reader of the tuning or of the data gives it.</summary>
    public string Reason { get; } = reason ?? throw new ArgumentNullException(nameof(reason));

    /// <summary>
    /// The full error of a SimData whose class can be in one of <paramref name="files"/>: the text of
    /// <see cref="SimDataPairResult.Error"/>. For one file it names the file and gives the reason. For several it
    /// gives their number, and the name and the reason of the first: the list has the others. The classes of the
    /// files are not known, so the text does not say that a file holds the class.
    /// </summary>
    /// <param name="files">The files, at least one.</param>
    public static string ErrorOf(IReadOnlyList<SimDataUnreadModuleTuning> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentOutOfRangeException.ThrowIfZero(files.Count);
        return files.Count == 1
            ? $"the module tuning {files[0].Source} cannot be read, so its classes are not known: {files[0].Reason}"
            : string.Create(CultureInfo.InvariantCulture,
                $"{files.Count} module tuning files cannot be read, so their classes are not known. The first is {files[0].Source}: {files[0].Reason}");
    }

    /// <summary>
    /// The short error of a SimData, for a caller that gives the reason of each file one time in a line of that
    /// file: it names the file only, or for several files their number and the first.
    /// </summary>
    /// <param name="files">The files, at least one.</param>
    public static string ShortErrorOf(IReadOnlyList<SimDataUnreadModuleTuning> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentOutOfRangeException.ThrowIfZero(files.Count);
        return files.Count == 1
            ? $"the module tuning {files[0].Source} cannot be read"
            : string.Create(CultureInfo.InvariantCulture,
                $"{files.Count} module tuning files cannot be read (the first is {files[0].Source})");
    }
}

/// <summary>
/// The module tuning files that cannot be read and that a caller gave already, for a caller that shows many results
/// and gives each file one time (<see cref="SimDataPairResult.UnreadModuleTuning"/>).
/// </summary>
/// <remarks>
/// <para>A set is for the results of one call of <see cref="SimDataCheckInput.CheckAsync"/> or
/// <see cref="SimDataCheckInput.UpdateAsync"/> for each input: those results share one list with the same objects.
/// Another call for the same input makes new objects, so its files are new to the set.</para>
/// <para>A file decides the number of unreadable module tuning files and the number of SimData with their error. A
/// loop over the list for each result would cost the product of the two numbers. So the set also keeps each list
/// that it saw, by reference, and does not look into it a second time. It knows a file by its object
/// (<see cref="SimDataUnreadModuleTuning"/> is equal only to itself): two objects with the same parts are two
/// resources with one key, and the count of a result has both (GitHub issue 365). No legacy counterpart: s4pi has
/// no check of SimData against tuning.</para>
/// </remarks>
public sealed class SimDataUnreadModuleTuningSet
{
    private readonly HashSet<IReadOnlyList<SimDataUnreadModuleTuning>> _lists = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<SimDataUnreadModuleTuning> _files = [];

    /// <summary>
    /// Adds the files of <paramref name="files"/> and gives those that the set did not hold yet, in their order. The
    /// result is empty for an empty list, for a list object that was added before, and when the set holds every
    /// object of the list.
    /// </summary>
    /// <param name="files">The list of a result.</param>
    public IReadOnlyList<SimDataUnreadModuleTuning> AddNew(IReadOnlyList<SimDataUnreadModuleTuning> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0 || !_lists.Add(files))
            return [];
        var added = new List<SimDataUnreadModuleTuning>();
        foreach (var file in files)
        {
            if (_files.Add(file))
                added.Add(file);
        }

        return added;
    }
}

/// <summary>The result of the check of one SimData resource.</summary>
public sealed class SimDataPairResult
{
    internal SimDataPairResult(string simDataSource, ResourceKey? simDataKey)
    {
        SimDataSource = simDataSource;
        SimDataKey = simDataKey;
    }

    /// <summary>The name of the SimData in messages (a file path, or a package path and a key).</summary>
    public string SimDataSource { get; }

    /// <summary>
    /// The key of the SimData, when it is known. For the error of a combined tuning that cannot be read, it is the key
    /// of that combined tuning, and <see cref="SimDataSource"/> is the name of that combined tuning.
    /// </summary>
    public ResourceKey? SimDataKey { get; }

    /// <summary>The name of the tuning in messages, when one paired with the SimData.</summary>
    public string? TuningSource { get; internal set; }

    /// <summary>
    /// The path of the file that holds the SimData, as a script opens it: the package path for a resource of a package,
    /// else <see cref="SimDataSource"/>.
    /// </summary>
    public string SimDataFile { get => field ?? SimDataSource; internal set; }

    /// <summary>The path of the file that holds the tuning (the package path for a package), when one paired.</summary>
    public string? TuningFile { get; internal set; }

    /// <summary>The key of the resource that holds the tuning (a tuning file or the combined tuning), when it is known.</summary>
    public ResourceKey? TuningKey { get; internal set; }

    /// <summary>The name of the tuning instance (or module class) of the first instance of the SimData that paired.</summary>
    public string? TuningName { get; internal set; }

    /// <summary>What happened.</summary>
    public SimDataPairOutcome Outcome { get; internal set; }

    /// <summary>For <see cref="SimDataPairOutcome.Error"/>, the reason; else null.</summary>
    public string? Error { get; internal set; }

    /// <summary>
    /// The module tuning files of the input that cannot be read, when that is the reason of <see cref="Error"/> (then
    /// <see cref="Error"/> is <see cref="SimDataUnreadModuleTuning.ErrorOf"/> of them): the class of the SimData can
    /// be in each of them. They are in the order of the reads. Empty for every other result. The results of one
    /// call that have this reason hold the same list object, with the same files, unless a file of the input changes
    /// during the call. Another call for the same input makes a new list with new objects. A caller that shows many results gives each file one time with
    /// <see cref="SimDataUnreadModuleTuningSet"/>.
    /// </summary>
    public IReadOnlyList<SimDataUnreadModuleTuning> UnreadModuleTuning { get; internal set; } = [];

    /// <summary>
    /// Warnings about the pairing, for example a group that is not the FNV-24 hash of the instance type of the tuning.
    /// They do not count as differences.
    /// </summary>
    public IReadOnlyList<string> Warnings => _warnings;

    /// <summary>The counts of the cells. All counts are zero for <see cref="SimDataPairOutcome.Error"/>.</summary>
    public SimDataCellCounts Counts { get; } = new();

    /// <summary>
    /// The differences, and with <see cref="SimDataCheckOptions.KeepAll"/> also the cells that were not judged and the
    /// lists in another order, in the order of the SimData. Empty for <see cref="SimDataPairOutcome.Error"/>: a
    /// comparison that stops at an error keeps nothing of what it found before, so that a reader never sees a part.
    /// </summary>
    public IReadOnlyList<SimDataCellFinding> Findings => _findings;

    private readonly List<string> _warnings = [];
    private readonly List<SimDataCellFinding> _findings = [];

    /// <summary>The steps that the comparison took (see <see cref="SimDataTuningCheck.MaxSteps"/>), for tests.</summary>
    internal long Steps { get; set; }

    internal void Warn(string text) => _warnings.Add(text);

    internal void AddFinding(SimDataCellFinding finding) => _findings.Add(finding);

    /// <summary>Makes this an <see cref="SimDataPairOutcome.Error"/> result, with no findings and zero counts.</summary>
    internal void Fail(string error)
    {
        Outcome = SimDataPairOutcome.Error;
        Error = error;
        _findings.Clear();
        Counts.Clear();
    }
}

/// <summary>
/// Compares the values of a SimData resource with the tuning of the same instance, and lists the values that differ.
/// It only reads.
/// </summary>
/// <remarks>
/// <para>The rule (GitHub issue 295): only the tunables that the tuning states are compared. Each column is found by
/// its name in the SimData's own schema, and objects, vectors and variants are followed. Values are compared with fixed
/// conversions: a Boolean as true/false against 1/0, a number as the same value (also with the bits of a negative
/// value), a float as a 32-bit float, a localization key as 32 bits, a reference written as a name as the FNV-64 hash
/// of the lower-case name (only in <c>TableSetReference</c> and <c>UInt64</c> columns, with or without the high bit),
/// a resource key by its instance and a known form of its type and group, a variant by the FNV-32 hash of the
/// lower-case name of its option. An optional value is a variant (<c>enabled</c>, <c>disabled</c>) or the value itself
/// in a column of its type. Lists, sets and mappings are compared as multisets: the same items in another order are an
/// order-only finding and not a difference.</para>
/// <para>What it does not judge is counted, never left out: enums, defaults that the tuning does not state, empty
/// elements, variant values that the tuning does not state, shapes or schema versions that it does not know, key forms
/// outside the known set, and values that it cannot read. A value that it cannot read is never a difference.</para>
/// <para>Nothing of this was checked in the game: the rule says that game data agrees with itself, not that the game
/// reads a changed value from the SimData.</para>
/// </remarks>
public static class SimDataTuningCheck
{
    /// <summary>The type of SimData resources.</summary>
    public const uint SimDataTypeId = 0x545AC67A;

    /// <summary>The group of the SimData of module tuning.</summary>
    public const uint ModuleGroup = 0x006CA304;

    /// <summary>The most items in another place in one list that the check matches; a longer list is not judged.</summary>
    public const int MaxMatchedItems = 512;

    /// <summary>The longest list whose items in another place the check matches; a longer one is not judged.</summary>
    public const int MaxMatchedListLength = 8192;

    /// <summary>The most steps that the check of one SimData resource takes before it stops with an error.</summary>
    public const long MaxSteps = 50_000_000;

    private const int MaxOptionalDepth = 16;

    // The most chars of a path that a finding keeps.
    private const int MaxFindingPathLength = 1024;

    // The most results of item comparisons that the matching of one list keeps: about 40 MB.
    private const int MaxCachedComparisons = 1_000_000;

    /// <summary>
    /// Compares one SimData resource with tuning: each instance of the SimData with the tuning instance of the same
    /// name, or, for a SimData with one instance, with the only instance tuning of <paramref name="tuning"/>.
    /// </summary>
    /// <param name="tuning">
    /// The tuning of the input: the instance of the same instance ID as the SimData, and the module classes.
    /// </param>
    /// <param name="simData">The SimData, binary or in the XML form of Sims 4 Studio.</param>
    /// <param name="simDataSource">The name of the SimData in messages.</param>
    /// <param name="simDataKey">The key of the SimData, when it is known: its group is checked against the instance type.</param>
    /// <param name="options">The options, or null for the defaults.</param>
    /// <param name="cancellationToken">Cancels the comparison. It is checked every few thousand steps.</param>
    /// <returns>The result. A SimData that cannot be read gives <see cref="SimDataPairOutcome.Error"/>, not an exception.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static SimDataPairResult Compare(IReadOnlyList<TuningInstance> tuning, ReadOnlyMemory<byte> simData,
        string simDataSource, ResourceKey? simDataKey = null, SimDataCheckOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tuning);
        ArgumentNullException.ThrowIfNull(simDataSource);
        if (simData.IsEmpty)
            return new SimDataPairResult(simDataSource, simDataKey) { Outcome = SimDataPairOutcome.Empty };
        if (!TryReadTree(simData, out var tree, out var error))
            return new SimDataPairResult(simDataSource, simDataKey) { Outcome = SimDataPairOutcome.Error, Error = error };
        return Compare(tuning, tree, simDataSource, simDataKey, options, cancellationToken: cancellationToken);
    }

    /// <summary>Reads the tree of a SimData, or gives the reason why it cannot be read.</summary>
    internal static bool TryReadTree(ReadOnlyMemory<byte> simData, [NotNullWhen(true)] out SimDataValueTree? tree,
        [NotNullWhen(false)] out string? error) =>
        TryReadTree(simData, keepElements: false, out tree, out _, out error);

    /// <summary>
    /// <see cref="TryReadTree(ReadOnlyMemory{byte}, out SimDataValueTree?, out string?)"/>, and the binary form of the
    /// data. With <paramref name="keepElements"/> the tree keeps its XML elements, for an update.
    /// </summary>
    internal static bool TryReadTree(ReadOnlyMemory<byte> simData, bool keepElements, [NotNullWhen(true)] out SimDataValueTree? tree,
        out ReadOnlyMemory<byte> binary, [NotNullWhen(false)] out string? error)
    {
        try
        {
            tree = SimDataValueTree.Read(simData, keepElements, out binary);
            error = null;
            return true;
        }
        catch (ResourceFormatException ex)
        {
            tree = null;
            binary = default;
            error = "the SimData cannot be read: " + ex.Message;
            return false;
        }
    }

    /// <summary>
    /// The comparison of <see cref="Compare(IReadOnlyList{TuningInstance}, ReadOnlyMemory{byte}, string, ResourceKey?, SimDataCheckOptions?, CancellationToken)"/>
    /// for a SimData already read. <paramref name="maxSteps"/> replaces <see cref="MaxSteps"/> in tests.
    /// <paramref name="differCells"/>, when not null, receives one entry for each difference, with the SimData value that differs
    /// (for <see cref="SimDataTuningUpdate"/>). It does not change the result.
    /// </summary>
    internal static SimDataPairResult Compare(IReadOnlyList<TuningInstance> tuning, SimDataValueTree tree,
        string simDataSource, ResourceKey? simDataKey, SimDataCheckOptions? options,
        long maxSteps = MaxSteps, List<SimDataDifferCell>? differCells = null, CancellationToken cancellationToken = default)
    {
        // The loops over the tuning instances and over the SimData instances below have the bounds of the readers:
        // the instances of one ID in the input, and the values of a SimData (SimDataEncoder.MaxValues). The walk of
        // each instance is counted by the steps of the comparer.
        var result = new SimDataPairResult(simDataSource, simDataKey);
        var byName = new Dictionary<string, TuningInstance>(StringComparer.Ordinal);
        TuningInstance? onlyInstance = null;
        int instanceTunings = 0;
        foreach (var t in tuning)
        {
            byName[t.Name] = t;
            if (!t.IsModuleClass)
            {
                onlyInstance = t;
                instanceTunings++;
            }
        }

        var pairs = new List<(SimDataInstanceValue Instance, TuningInstance? Tuning)>();
        foreach (var instance in tree.Instances)
        {
            if (byName.TryGetValue(instance.Name, out var named))
                pairs.Add((instance, named));
            else if (tree.Instances.Count == 1 && instanceTunings == 1)
                pairs.Add((instance, onlyInstance));
            else
                pairs.Add((instance, null));
        }

        if (!pairs.Any(p => p.Tuning is not null))
        {
            result.Outcome = SimDataPairOutcome.NoTuning;
            return result;
        }

        var comparer = new Comparer(result, options?.KeepAll ?? false, maxSteps, differCells, cancellationToken);
        try
        {
            foreach (var (instance, paired) in pairs)
            {
                if (paired is null)
                {
                    comparer.Record(instance.Name, null, string.Empty, SimDataCellStatus.NotJudged, SimDataNotJudgedReason.NoTuning,
                        "instance", null, instance.Name);
                    continue;
                }

                result.TuningName ??= paired.Name;
                if (!paired.IsModuleClass)
                {
                    comparer.InstanceName(instance, paired);
                    CheckGroup(result, simDataKey, paired);
                }

                comparer.Instance(instance, paired);
            }
        }
        catch (MissingReferenceException ex)
        {
            differCells?.Clear();
            result.Fail($"the tuning refers to the shared node {TuningXml.Cut(ex.Id)}, which the combined tuning does not hold");
            return result;
        }
        catch (StepLimitException)
        {
            differCells?.Clear();
            result.Fail(string.Create(CultureInfo.InvariantCulture,
                $"the comparison takes more than {maxSteps} steps: the SimData or the tuning is too complex to compare"));
            return result;
        }
        finally
        {
            result.Steps = comparer.Steps;
        }

        result.Outcome = SimDataPairOutcome.Compared;
        return result;
    }

    /// <summary>
    /// The group of the SimData of an instance tuning is the FNV-24 hash of the lower-case instance type (for example
    /// <c>buff</c> gives 0x0017E8F6). One SimData of the game does not keep this rule, so a mismatch is a warning.
    /// </summary>
    private static void CheckGroup(SimDataPairResult result, ResourceKey? key, TuningInstance tuning)
    {
        if (key is not { } k || tuning.InstanceType is not { Length: > 0 } type)
            return;
        uint expected = Fnv24Lower(type);
        if (k.ResourceGroup != expected)
        {
            result.Warn(string.Create(CultureInfo.InvariantCulture,
                $"the group 0x{k.ResourceGroup:X8} is not the FNV-24 hash of the instance type '{TuningXml.Cut(type)}' (0x{expected:X8})"));
        }
    }

    // Planned difference from FnvHash.Fnv32Lower and Fnv64Lower (legacy FNVHash.cs, ToLowerInvariant then one byte
    // for each char): these hash the UTF-8 bytes of the lower-case text. The two agree for ASCII text, which is all
    // the game data of December 2026 holds in option, tuning and instance type names (issue 295, step 1). For a
    // non-ASCII name in a mod, UTF-8 is the form that the tuning file stores and that Python hashes, so a char
    // truncated to one byte would give a hash that no game code makes. They are internal so that they do not compete
    // with FnvHash in the public API.

    /// <summary>The FNV-32 hash of the UTF-8 bytes of the lower-case text, as the game hashes a variant option.</summary>
    internal static uint Fnv32Lower(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return FnvHash.Fnv32(Encoding.UTF8.GetBytes(text.ToLowerInvariant()));
    }

    /// <summary>The FNV-64 hash of the UTF-8 bytes of the lower-case text, as the game hashes a tuning name.</summary>
    internal static ulong Fnv64Lower(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return FnvHash.Fnv64(Encoding.UTF8.GetBytes(text.ToLowerInvariant()));
    }

    /// <summary>The FNV-24 hash (FNV-32 folded) of the UTF-8 bytes of the lower-case text: the group of a SimData.</summary>
    internal static uint Fnv24Lower(string text)
    {
        uint h = Fnv32Lower(text);
        return (h >> 24) ^ (h & 0xFFFFFF);
    }

    /// <summary>A decimal number, or a hex number with 0x, with an optional minus sign.</summary>
    internal static bool TryInteger(string text, out Int128 value)
    {
        var span = text.AsSpan().Trim();
        bool negative = span.StartsWith("-");
        if (negative)
            span = span[1..];
        bool parsed;
        if (span.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            parsed = UInt128.TryParse(span[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex)
                && hex <= (UInt128)ulong.MaxValue;
            value = parsed ? (Int128)hex : 0;
        }
        else
        {
            parsed = UInt128.TryParse(span, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                && number <= (UInt128)ulong.MaxValue;
            value = parsed ? (Int128)number : 0;
        }

        if (negative)
            value = -value;
        return parsed;
    }

    /// <summary>
    /// True when the two values have the same low <paramref name="bits"/> bits and both are in the range of a
    /// column of that width, signed or unsigned: [-2^(bits-1), 2^bits). So -1 agrees with 4294967295 in a 32-bit
    /// column, but 4294967298 does not agree with 2.
    /// </summary>
    internal static bool SameBits(Int128 a, Int128 b, int bits)
    {
        Int128 low = -(Int128.One << (bits - 1)), high = Int128.One << bits;
        if (a < low || a >= high || b < low || b >= high)
            return false;
        Int128 mask = high - 1;
        return (a & mask) == (b & mask);
    }

    private sealed class StepLimitException : Exception;

    /// <summary>
    /// The lookup of a tuning member by name. A short member list is searched from its end (the last member of a name
    /// wins, as in <see cref="TuningNode.TryGetMember"/>), so each lookup costs at most <see cref="LinearLimit"/>
    /// turns. A longer list gets a dictionary one time, kept with the list for as long as the list lives.
    /// </summary>
    private static class MemberIndex
    {
        public const int LinearLimit = 16;

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<KeyValuePair<string, TuningNode>>, Dictionary<string, TuningNode>> Indexes = new();

        /// <summary>The steps that the first lookup in a long list costs: one for each member.</summary>
        public static long Cost(IReadOnlyList<KeyValuePair<string, TuningNode>> members) =>
            Indexes.TryGetValue(members, out _) ? 1 : members.Count;

        public static bool TryGet(IReadOnlyList<KeyValuePair<string, TuningNode>> members, string name,
            [NotNullWhen(true)] out TuningNode? member)
        {
            if (members.Count <= LinearLimit)
                return TuningNode.TryGet(members, name, out member);
            var index = Indexes.GetValue(members, Build);
            return index.TryGetValue(name, out member);
        }

        private static Dictionary<string, TuningNode> Build(IReadOnlyList<KeyValuePair<string, TuningNode>> members)
        {
            var index = new Dictionary<string, TuningNode>(members.Count, StringComparer.Ordinal);
            foreach (var (key, value) in members)
                index[key] = value; // the last member of a name wins
            return index;
        }
    }

    private sealed class MissingReferenceException(string id) : Exception
    {
        public string Id { get; } = id;
    }

    /// <summary>
    /// The pairs of (type:group of the tuning, type:group of the SimData) that the game data holds for one resource key
    /// with the same instance, besides the same key. Source: the game data of December 2026 (issue 295, step 1):
    /// images 2F7D0004:0 as 00B2D882:0 (38,860 cells), audio 39B2AA4A:0 as FD04E3BE:001407EC (37,231) or FD04E3BE:0
    /// (490). Mods also hold 00B2D882:0 written back as 2F7D0004:0.
    /// </summary>
    private static readonly (uint TuningType, uint TuningGroup, uint SimDataType, uint SimDataGroup)[] KeyForms =
    [
        (0x2F7D0004, 0, 0x00B2D882, 0),
        (0x00B2D882, 0, 0x2F7D0004, 0),
        (0x39B2AA4A, 0, 0xFD04E3BE, 0x001407EC),
        (0x39B2AA4A, 0, 0xFD04E3BE, 0),
    ];

    /// <summary>Walks one SimData instance and its tuning in step.</summary>
    private sealed class Comparer(SimDataPairResult result, bool keepAll, long maxSteps, List<SimDataDifferCell>? differCells,
        CancellationToken cancellationToken)
    {
        private const int CancelCheckInterval = 4096;

        private long _steps;
        private long _nextCancelCheck;

        // In a strict test of equality, a cell that is not judged for another reason than a default counts as a
        // difference too: it is a value that can tell two items apart, so a match must not rest on it.
        private bool _strict;
        private SimDataNotJudgedReason _quietReason;

        // The reason of the first pair that failed in the matching of the current list (see Same).
        private SimDataNotJudgedReason _matchReason;

        // In a test of equality (the matching of list items) nothing is counted or kept: the walk only looks for a
        // difference.
        private int _quiet;
        private bool _quietDiffer;

        private string _instance = string.Empty;
        private string? _tuning;

        // What a difference hands to differCells (for the update): the instance, the SimData value and the tuning
        // node of the scalar cell that is compared (null outside a scalar), the part of a vector of floats (-1: none),
        // and the levels of lists whose items the check paired with items in another place.
        private SimDataInstanceValue? _instanceValue;
        private SimDataValue? _cellValue;
        private TuningNode? _cellTuning;
        private int _component = -1;
        private int _movedDepth;

        public long Steps => _steps;

        public void Instance(SimDataInstanceValue instance, TuningInstance tuning)
        {
            _instance = instance.Name;
            _tuning = tuning.Name;
            _instanceValue = instance;
            Columns(tuning.Members, instance.Columns, string.Empty);
        }

        /// <summary>
        /// The name of the instance is a cell: the SimData of a renamed tuning keeps the old name.
        /// </summary>
        public void InstanceName(SimDataInstanceValue instance, TuningInstance tuning)
        {
            _instanceValue = instance;
            bool same = string.Equals(instance.Name, tuning.Name, StringComparison.Ordinal);
            Record(instance.Name, tuning.Name, "(name)", same ? SimDataCellStatus.Agree : SimDataCellStatus.Differ,
                SimDataNotJudgedReason.None, "instance name", tuning.Name, instance.Name);
        }

        public void Record(string instance, string? tuning, string path, SimDataCellStatus status, SimDataNotJudgedReason reason,
            string type, string? tuningValue, string? simDataValue)
        {
            if (_quiet > 0)
            {
                if (status == SimDataCellStatus.Differ)
                {
                    _quietDiffer = true;
                }
                else if (_strict && status == SimDataCellStatus.NotJudged
                    && reason is not (SimDataNotJudgedReason.Default or SimDataNotJudgedReason.EmptyElement))
                {
                    _quietDiffer = true;
                    if (_quietReason == SimDataNotJudgedReason.None)
                        _quietReason = reason;
                }

                return;
            }

            result.Counts.Add(status, reason);
            if (status == SimDataCellStatus.Differ || (keepAll && status != SimDataCellStatus.Agree))
            {
                var finding = new SimDataCellFinding(instance, tuning, TuningXml.Cut(path, MaxFindingPathLength), status, reason,
                    type, tuningValue, simDataValue);
                result.AddFinding(finding);
                if (status == SimDataCellStatus.Differ)
                {
                    differCells?.Add(new SimDataDifferCell(finding, _instanceValue, _cellValue, _cellTuning, _component,
                        _movedDepth > 0));
                }
            }
        }

        private void Cell(string path, SimDataCellStatus status, SimDataNotJudgedReason reason, string type,
            string? tuningValue, string? simDataValue) =>
            Record(_instance, _tuning, path, status, reason, type, tuningValue, simDataValue);

        private void Agree(string path, string type) =>
            Cell(path, SimDataCellStatus.Agree, SimDataNotJudgedReason.None, type, null, null);

        private void Differ(string path, string type, string? tuningValue, string? simDataValue) =>
            Cell(path, SimDataCellStatus.Differ, SimDataNotJudgedReason.None, type, tuningValue, simDataValue);

        private void NotJudged(string path, SimDataNotJudgedReason reason, string type, string? tuningValue, string? simDataValue) =>
            Cell(path, SimDataCellStatus.NotJudged, reason, type, tuningValue, simDataValue);

        /// <summary>
        /// Counts <paramref name="cost"/> units of work, so that one counter bounds the whole comparison of a SimData
        /// resource. Each loop of the walk of the two trees and of the list matching either calls it for each turn,
        /// or has a bound that the comment at the loop states (at most 4 turns, for example). Text that is hashed,
        /// parsed or compared costs one unit for each 64 chars, so a name of megabytes is charged too.
        /// </summary>
        private void Step(long cost = 1)
        {
            _steps += cost;
            if (_steps > maxSteps)
                throw new StepLimitException();
            if (_steps >= _nextCancelCheck)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _nextCancelCheck = _steps + CancelCheckInterval;
            }
        }

        // A path is built only outside a test of equality, where a cell can be recorded, and it costs one step for each
        // 64 chars. An option name of any length shows cut in a path, as in other shown text.
        private string ChildPath(string path, string name) =>
            _quiet > 0 ? string.Empty : Charged(path.Length == 0 ? name : path + "." + name);

        private string OptionPath(string path, string option) =>
            _quiet > 0 ? string.Empty : Charged(path + "/" + TuningXml.Cut(option));

        private string ItemPath(string path, int index) =>
            _quiet > 0 ? string.Empty : Charged(string.Create(CultureInfo.InvariantCulture, $"{path}[{index}]"));

        /// <summary><see cref="ChargeText"/>, then the text itself.</summary>
        private string Charged(string text)
        {
            ChargeText(text);
            return text;
        }

        /// <summary>Charges the work on <paramref name="text"/>: one unit for each 64 chars.</summary>
        private void ChargeText(string? text)
        {
            if (text is { Length: > 64 })
                Step(text.Length / 64);
        }

        private bool Stop => _quiet > 0 && _quietDiffer;

        private void Columns(IReadOnlyList<KeyValuePair<string, TuningNode>> tuning, List<KeyValuePair<string, SimDataValue>> columns,
            string path)
        {
            // A large member list gets an index one time (charged by its size), so each column costs one step.
            if (tuning.Count > MemberIndex.LinearLimit)
                Step(MemberIndex.Cost(tuning));
            foreach (var (name, value) in columns)
            {
                Step();
                if (Stop)
                    return;
                string p = ChildPath(path, name);
                if (!MemberIndex.TryGet(tuning, name, out var node))
                {
                    NotJudged(p, SimDataNotJudgedReason.Default, TypeName(value), null, Show(value));
                    continue;
                }

                Node(node, value, p);
            }
        }

        private void Node(TuningNode tuning, SimDataValue value, string path)
        {
            Step();
            if (tuning.Kind == TuningNodeKind.MissingReference)
                throw new MissingReferenceException(tuning.Text ?? string.Empty);
            switch (value.Kind)
            {
                case SimDataValueKind.Text:
                    // Scalar calls no Node, so the fields name this value for each difference that it records.
                    _cellValue = value;
                    Scalar(tuning, value.Text, value.Type, path, 0);
                    _cellValue = null;
                    _cellTuning = null;
                    break;
                case SimDataValueKind.Object:
                    if (tuning.Kind != TuningNodeKind.Tuple)
                        NotJudged(path, SimDataNotJudgedReason.Shape, "Object", Show(tuning), Show(value));
                    else
                        Columns(tuning.Members, value.Columns, path);
                    break;
                case SimDataValueKind.Vector:
                    if (tuning.Kind != TuningNodeKind.List)
                        NotJudged(path, SimDataNotJudgedReason.Shape, "Vector", Show(tuning), Show(value));
                    else
                        List(tuning, value, path);
                    break;
                default:
                    if (tuning.Kind != TuningNodeKind.Variant)
                        NotJudged(path, SimDataNotJudgedReason.Shape, "Variant", Show(tuning), Show(value));
                    else
                        Variant(tuning, value, path);
                    break;
            }
        }

        private void Variant(TuningNode tuning, SimDataValue value, string path)
        {
            string choice = Hex32(value.Choice);
            if (tuning.Text is not { } option)
            {
                // <V/> with no option: the default option, which only the scripts know.
                NotJudged(path, SimDataNotJudgedReason.Default, "Variant choice", null, choice);
                return;
            }

            ChargeText(option);
            uint expected = Fnv32Lower(option);
            if (expected != value.Choice)
            {
                Differ(path, "Variant choice", $"{option} ({Hex32(expected)})", choice);
                return;
            }

            Agree(path, "Variant choice");
            if (!value.HasVariantValue)
                return;
            string inner = OptionPath(path, option);
            if (tuning.Value is not { } body)
            {
                NotJudged(inner, SimDataNotJudgedReason.VariantBody, "Variant value", null, Show(value));
                return;
            }

            if (value.Schema is not null)
            {
                if (body.Kind != TuningNodeKind.Tuple)
                    NotJudged(inner, SimDataNotJudgedReason.Shape, "Object", Show(body), Show(value));
                else
                    Columns(body.Members, value.Columns, inner);
                return;
            }

            Node(body, value.Value!, inner);
        }

        private void List(TuningNode tuning, SimDataValue value, string path)
        {
            var left = tuning.Items;
            var right = value.Items;
            if (left.Count > 0 && right.Count > 0 && !SameShape(left[0], right[0]))
            {
                // The items have another shape than the items of the tuning (for example numbers against variants):
                // an older schema, or a vector that the rule does not know. Its length is not a difference then.
                NotJudged(path, SimDataNotJudgedReason.Shape, "Vector", Show(tuning), Show(value));
                return;
            }

            if (left.Count != right.Count)
            {
                Differ(path, "Vector length", Items(left.Count), Items(right.Count));
                return;
            }

            Agree(path, "Vector length");
            int n = left.Count;
            if (n == 0)
                return;

            // First the items that agree in their place. Then a maximum matching (Kuhn's algorithm) that starts from
            // them and can move them: an item of the tuning that states no column (all defaults) agrees with every
            // item, and its place must not take the item that another one needs.
            var owner = new int[n]; // owner[j]: the item of the tuning that item j of the SimData is matched with
            var unmatched = new List<int>();

            // The results of the first pass go into the cache of the matching, which would compare these pairs again.
            var equal = new Dictionary<long, bool>();
            var firstReason = SimDataNotJudgedReason.None;
            for (int i = 0; i < n; i++)
            {
                Step();
                if (Stop)
                    return;
                bool same = n == 1;
                if (!same)
                {
                    same = Equal(left[i], right[i], out var reason);
                    equal[((long)i * n) + i] = same;
                    if (!same && firstReason == SimDataNotJudgedReason.None)
                        firstReason = reason;
                }

                if (same)
                {
                    owner[i] = i;
                }
                else
                {
                    owner[i] = -1;
                    unmatched.Add(i);
                }
            }

            if (unmatched.Count == 0)
            {
                // In a test of equality the first pass already walked each item and found no difference. A second
                // walk would double the work at each level of nested lists.
                if (_quiet > 0 && n > 1)
                    return;
                for (int i = 0; i < n && !Stop; i++)
                    Node(left[i], right[i], ItemPath(path, i)); // Node steps
                return;
            }

            if (unmatched.Count > MaxMatchedItems || n > MaxMatchedListLength)
            {
                NotJudged(path, SimDataNotJudgedReason.ListTooLong, "Vector order", Items(n), Items(n));
                return;
            }

            var seen = new bool[n];
            int missing = 0;

            // The matching of a nested list has its own reason, so the field of this list is saved and restored.
            var outerMatchReason = _matchReason;
            _matchReason = SimDataNotJudgedReason.None;
            SimDataNotJudgedReason matchReason;
            try
            {
                foreach (int a in unmatched)
                {
                    Step();
                    if (Stop)
                        return;

                    // An item of the SimData that a failed search reached cannot lead to a free item while no match
                    // moves, so the marks stay until a search succeeds. Each failed search then adds only new items.
                    if (Augment(a, n, seen, owner, equal, left, right))
                    {
                        Step(n); // the clear of the marks
                        Array.Clear(seen);
                    }
                    else
                        missing++;
                }
            }
            finally
            {
                matchReason = _matchReason;
                _matchReason = outerMatchReason;
            }

            if (Stop)
                return;

            // In a test of equality the matching gives the answer: every item matched, or not. The matching used the
            // same mode as the test, so in a strict test a match never rests on a cell that is not judged, and the
            // check of the moved items below finds nothing. The reason of a failed strict test is the one that the
            // first pass found, and when the first pass found none, the one that the matching found.
            if (_quiet > 0)
            {
                if (missing > 0)
                {
                    _quietDiffer = true;
                    if (_quietReason == SimDataNotJudgedReason.None)
                        _quietReason = firstReason != SimDataNotJudgedReason.None ? firstReason : matchReason;
                }

                return;
            }

            var match = new int[n];
            Array.Fill(match, -1);
            Step(n); // one turn for each item, without a call in the loop
            for (int j = 0; j < n; j++)
            {
                if (owner[j] >= 0)
                    match[owner[j]] = j;
            }

            // An item that moved must agree also when the cells that the check does not judge count: an enum key, for
            // example, can tell two items apart, and a match that only it allows is a guess. (Issue 295, review: tuning
            // sheep 3 / goat 5 against SimData sheep 5 / goat 3 matched by the counts.) Defaults and empty elements
            // do not count: they are one value for every item of the tuning, so they cannot tell items apart.
            // A list whose order rests on such a guess is not judged when the matching found every item, and it is a
            // difference when it did not: then no order of the items agrees, whatever the cells that it cannot judge
            // hold. The check does not try a consistent map of enum names to numbers: in the example above the swapped
            // map is consistent too, so the map cannot decide it.
            var guess = SimDataNotJudgedReason.None;
            for (int i = 0; i < n && guess == SimDataNotJudgedReason.None && !Stop; i++)
            {
                Step();
                if (match[i] >= 0 && match[i] != i)
                    guess = StrictlyEqual(left[i], right[match[i]]);
            }

            if (Stop)
                return;
            if (guess != SimDataNotJudgedReason.None)
            {
                if (missing == 0)
                    NotJudged(path, guess, "Vector order", Items(n), Items(n));
                else
                    Differ(path, "Vector items", Items(n), "(no order of the items agrees)");
                return;
            }

            if (missing == 0)
            {
                Cell(path, SimDataCellStatus.OrderOnly, SimDataNotJudgedReason.None, "Vector order", Items(n), Items(n));

                // In a test of equality the matching already compared each pair: no second walk.
                if (_quiet > 0)
                    return;
                _movedDepth++;
                for (int i = 0; i < n && !Stop; i++)
                    Node(left[i], right[match[i]], ItemPath(path, i));
                _movedDepth--;
                return;
            }

            // Not the same items: the matched ones agree, and each other item of the tuning is compared with an other
            // item of the SimData, in order, to show the difference.
            Step(n); // the queue of the free items: one turn for each item
            var freeRight = new Queue<int>(Enumerable.Range(0, n).Where(j => owner[j] < 0));
            var pairs = new int[n];
            bool moved = false;
            for (int i = 0; i < n; i++) // one turn for each item, which the step above paid for
            {
                pairs[i] = match[i] >= 0 ? match[i] : freeRight.Dequeue();
                moved |= pairs[i] != i;
            }

            // An update of an item that the check paired with an item in another place can make the list an
            // order-only list, so the update refuses the differences below such a list.
            if (moved)
                _movedDepth++;
            for (int i = 0; i < n && !Stop; i++)
                Node(left[i], right[pairs[i]], ItemPath(path, i));
            if (moved)
                _movedDepth--;
        }

        /// <summary>
        /// True when a tuning value can have the form of a SimData value: a tuple for an object, a list for a vector,
        /// a variant for a variant, and a text, an enum, a tuple (a vector of floats) or an optional value (a variant
        /// with the option <c>enabled</c> or <c>disabled</c>) for a value written as text.
        /// </summary>
        private static bool SameShape(TuningNode tuning, SimDataValue value) => value.Kind switch
        {
            SimDataValueKind.Object => tuning.Kind == TuningNodeKind.Tuple,
            SimDataValueKind.Vector => tuning.Kind == TuningNodeKind.List,
            SimDataValueKind.Variant => tuning.Kind == TuningNodeKind.Variant,
            _ => tuning.Kind is TuningNodeKind.Text or TuningNodeKind.Enum or TuningNodeKind.Tuple
                || (tuning.Kind == TuningNodeKind.Variant && tuning.Text is "enabled" or "disabled"),
        };

        /// <summary>
        /// Looks for an augmenting path from item <paramref name="root"/> of the tuning, without recursion, and moves
        /// the matches along it when it finds one.
        /// </summary>
        private bool Augment(int root, int n, bool[] seen, int[] owner, Dictionary<long, bool> equal,
            IReadOnlyList<TuningNode> left, List<SimDataValue> right)
        {
            var frames = new List<(int Item, int Cursor)> { (root, 0) };
            var via = new List<int>(); // via[k]: the item of the SimData that frame k goes through to frame k + 1

            // Each new frame first looks for a free item that it agrees with, so a search does not go deep while a
            // free item is at hand. This pass and the search below each cost one step for each item.
            if (TakeFree(root, n, seen, owner, equal, left, right, frames, via))
                return true;
            while (frames.Count > 0)
            {
                var (a, b) = frames[^1];
                bool down = false;
                for (; b < n; b++)
                {
                    Step();
                    if (Stop)
                        return false;
                    if (seen[b] || !Same(a, b, n, equal, left, right))
                        continue;
                    seen[b] = true;
                    if (owner[b] < 0)
                    {
                        Move(b, a, owner, frames, via);
                        return true;
                    }

                    frames[^1] = (a, b + 1);
                    via.Add(b);
                    frames.Add((owner[b], 0));
                    down = true;
                    break;
                }

                if (down)
                {
                    if (TakeFree(frames[^1].Item, n, seen, owner, equal, left, right, frames, via))
                        return true;
                }
                else
                {
                    frames.RemoveAt(frames.Count - 1);
                    if (via.Count > 0)
                        via.RemoveAt(via.Count - 1);
                }
            }

            return false;
        }

        /// <summary>Matches item <paramref name="a"/> of the tuning with a free item of the SimData that it agrees with, if there is one.</summary>
        private bool TakeFree(int a, int n, bool[] seen, int[] owner, Dictionary<long, bool> equal, IReadOnlyList<TuningNode> left,
            List<SimDataValue> right, List<(int Item, int Cursor)> frames, List<int> via)
        {
            for (int b = 0; b < n; b++)
            {
                Step();
                if (Stop)
                    return false;
                if (owner[b] < 0 && !seen[b] && Same(a, b, n, equal, left, right))
                {
                    seen[b] = true;
                    Move(b, a, owner, frames, via);
                    return true;
                }
            }

            return false;
        }

        /// <summary>Matches free item <paramref name="b"/> with <paramref name="a"/>, and moves each match along the path of the frames.</summary>
        private static void Move(int b, int a, int[] owner, List<(int Item, int Cursor)> frames, List<int> via)
        {
            owner[b] = a;
            for (int k = frames.Count - 2; k >= 0; k--) // one turn for each frame, which a step paid for
                owner[via[k]] = frames[k].Item;
        }

        /// <summary>Whether item <paramref name="a"/> of the tuning agrees with item <paramref name="b"/> of the SimData, from the cache when it can.</summary>
        private bool Same(int a, int b, int n, Dictionary<long, bool> equal, IReadOnlyList<TuningNode> left, List<SimDataValue> right)
        {
            long cell = ((long)a * n) + b;
            // A cached false keeps no reason: the reason of a pair is taken the first time that it is compared.
            if (equal.TryGetValue(cell, out bool same))
                return same;
            same = Equal(left[a], right[b], out var reason);
            if (!same && _matchReason == SimDataNotJudgedReason.None)
                _matchReason = reason;
            if (equal.Count < MaxCachedComparisons)
                equal[cell] = same;
            return same;
        }

        /// <summary>True when the walk of the two values finds no difference (cells not judged count as equal).</summary>
        private bool Equal(TuningNode tuning, SimDataValue value) => Equal(tuning, value, out _);

        /// <summary>
        /// <see cref="Equal(TuningNode, SimDataValue)"/>, and in a strict test the reason of the first cell that made it
        /// fail. The mode fields of the caller are restored, so that a nested test that fails and is then passed over
        /// (a matching that found another pair) leaves no reason behind.
        /// </summary>
        private bool Equal(TuningNode tuning, SimDataValue value, out SimDataNotJudgedReason reason)
        {
            bool outerDiffer = _quietDiffer;
            var outerReason = _quietReason;
            _quiet++;
            _quietDiffer = false;
            _quietReason = SimDataNotJudgedReason.None;
            try
            {
                Node(tuning, value, string.Empty);
                reason = _quietReason;
                return !_quietDiffer;
            }
            finally
            {
                _quiet--;
                _quietDiffer = outerDiffer;
                _quietReason = outerReason;
            }
        }

        /// <summary>
        /// <see cref="SimDataNotJudgedReason.None"/> when the two values agree also in the cells that the check does not
        /// judge (except defaults and empty elements), else the reason of the first such cell. A difference gives
        /// <see cref="SimDataNotJudgedReason.Shape"/>, but the matching never passes a pair that differs.
        /// </summary>
        private SimDataNotJudgedReason StrictlyEqual(TuningNode tuning, SimDataValue value)
        {
            // A moved item can hold a reordered list, whose matching calls this again: each call restores the mode of
            // its caller, so that the rest of the outer item stays strict.
            bool outerStrict = _strict;
            var outerReason = _quietReason;
            _strict = true;
            _quietReason = SimDataNotJudgedReason.None;
            try
            {
                if (Equal(tuning, value, out var reason))
                    return SimDataNotJudgedReason.None;
                return reason == SimDataNotJudgedReason.None ? SimDataNotJudgedReason.Shape : reason;
            }
            finally
            {
                _strict = outerStrict;
                _quietReason = outerReason;
            }
        }

        private void Scalar(TuningNode tuning, string simData, SimDataType? type, string path, int depth)
        {
            _cellTuning = tuning; // the inner value of an optional value replaces the outer one
            if (tuning.Kind == TuningNodeKind.MissingReference)
                throw new MissingReferenceException(tuning.Text ?? string.Empty);
            if (tuning.Kind == TuningNodeKind.Enum)
            {
                NotJudged(path, SimDataNotJudgedReason.Enum, TypeName(type), tuning.Text, simData);
                return;
            }

            if (tuning.Kind == TuningNodeKind.Tuple && type is SimDataType.Float2 or SimDataType.Float3 or SimDataType.Float4)
            {
                FloatVector(tuning, simData, type.Value, path);
                return;
            }

            if (tuning.Kind == TuningNodeKind.Variant && type is not null)
            {
                // An optional value that the SimData holds as the value itself.
                // At most MaxOptionalDepth levels.
                if (tuning.Text == "enabled" && tuning.Value is { } enabled && depth < MaxOptionalDepth)
                {
                    Scalar(enabled, simData, type, path, depth + 1);
                    return;
                }

                NotJudged(path, depth >= MaxOptionalDepth ? SimDataNotJudgedReason.Shape : SimDataNotJudgedReason.Optional,
                    TypeName(type), Show(tuning), simData);
                return;
            }

            if (tuning.Kind != TuningNodeKind.Text)
            {
                NotJudged(path, SimDataNotJudgedReason.Shape, TypeName(type), Show(tuning), simData);
                return;
            }

            string raw = tuning.Text ?? string.Empty;

            // Trim, parse, compare and hash: each one walks the text one time.
            ChargeText(raw);
            ChargeText(simData);
            string text = raw.Trim();
            if (text.Length == 0)
            {
                NotJudged(path, SimDataNotJudgedReason.EmptyElement, TypeName(type), raw, simData);
                return;
            }

            switch (type)
            {
                case SimDataType.LocalizationKey:
                    if (TryInteger(text, out var key) && TryInteger(simData, out var stored))
                        Judge(path, type, key == stored || SameBits(key, stored, 32), raw, simData);
                    else
                        NotJudged(path, SimDataNotJudgedReason.ValueFormat, TypeName(type), raw, simData);
                    break;
                case SimDataType.Int8 or SimDataType.UInt8 or SimDataType.Int16 or SimDataType.UInt16 or SimDataType.Int32
                    or SimDataType.UInt32 or SimDataType.Int64 or SimDataType.UInt64 or SimDataType.TableSetReference:
                    Integer(text, raw, simData, type.Value, path);
                    break;
                case SimDataType.Boolean:
                {
                    bool? value = text.ToLowerInvariant() switch
                    {
                        "true" or "1" => true,
                        "false" or "0" => false,
                        _ => null,
                    };
                    bool? storedValue = simData.Trim() switch { "1" => true, "0" => false, _ => null };
                    if (value is null || storedValue is null)
                        NotJudged(path, SimDataNotJudgedReason.ValueFormat, TypeName(type), raw, simData);
                    else
                        Judge(path, type, value == storedValue, raw, simData);
                    break;
                }

                case SimDataType.Single:
                    SingleValue(text, raw, simData, path, "Single");
                    break;
                case SimDataType.String or SimDataType.HashedString:
                    Judge(path, type, text == simData || raw == simData, raw, simData);
                    break;
                case SimDataType.ResourceKey:
                    ResourceKeyValue(text, raw, simData, path);
                    break;
                default:
                    NotJudged(path, SimDataNotJudgedReason.ColumnType, TypeName(type), raw, simData);
                    break;
            }
        }

        private void Judge(string path, SimDataType? type, bool same, string tuning, string simData)
        {
            if (same)
                Agree(path, TypeName(type));
            else
                Differ(path, TypeName(type), tuning, simData);
        }

        private void FloatVector(TuningNode tuning, string simData, SimDataType type, string path)
        {
            int count = type switch { SimDataType.Float2 => 2, SimDataType.Float3 => 3, _ => 4 };
            ChargeText(simData);
            if (tuning.Members.Count > MemberIndex.LinearLimit)
                Step(MemberIndex.Cost(tuning.Members));
            var parts = simData.Split(',');
            if (parts.Length != count)
            {
                NotJudged(path, SimDataNotJudgedReason.ValueFormat, TypeName(type), Show(tuning), simData);
                return;
            }

            for (int i = 0; i < count; i++) // at most 4 turns
            {
                _component = i;
                string component = "xyzw"[i].ToString();
                string p = ChildPath(path, component);
                if (!MemberIndex.TryGet(tuning.Members, component, out var member))
                    NotJudged(p, SimDataNotJudgedReason.Default, "Single", null, parts[i]);
                else if (member.Kind != TuningNodeKind.Text)
                    NotJudged(p, member.Kind == TuningNodeKind.Enum ? SimDataNotJudgedReason.Enum : SimDataNotJudgedReason.Shape, "Single", Show(member), parts[i]);
                else if (Charged(member.Text ?? string.Empty).Trim() is { Length: > 0 } text)
                    SingleValue(text, member.Text!, parts[i], p, "Single");
                else
                    NotJudged(p, SimDataNotJudgedReason.EmptyElement, "Single", member.Text, parts[i]);
            }

            _component = -1;
        }

        private void SingleValue(string text, string raw, string simData, string path, string type)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double a)
                || !double.TryParse(simData, NumberStyles.Float, CultureInfo.InvariantCulture, out double b))
            {
                NotJudged(path, SimDataNotJudgedReason.ValueFormat, type, raw, simData);
                return;
            }

            // Equality of the 32-bit floats, with no tolerance: the game data agrees so (issue 295, step 1). Equals
            // also makes NaN equal to NaN.
            float x = (float)a, y = (float)b;
            bool same = x.Equals(y);
            if (same)
                Agree(path, type);
            else
                Differ(path, type, raw, simData);
        }

        private void Integer(string text, string raw, string simData, SimDataType type, string path)
        {
            if (!TryInteger(simData, out var stored))
            {
                NotJudged(path, SimDataNotJudgedReason.ValueFormat, TypeName(type), raw, simData);
                return;
            }

            int bits = SimDataTypes.Size(type) * 8;
            if (text is "True" or "False")
            {
                Judge(path, type, (text == "True" ? 1 : 0) == stored, raw, simData);
                return;
            }

            if (TryInteger(text, out var value))
            {
                Judge(path, type, value == stored || SameBits(value, stored, bits), raw, simData);
                return;
            }

            if (type is SimDataType.TableSetReference or SimDataType.UInt64)
            {
                // A reference written as the name of the tuning: its instance ID is the FNV-64 hash of the lower-case
                // name, sometimes with the high bit.
                ulong hash = Fnv64Lower(text);
                ulong storedValue = (ulong)(stored & ulong.MaxValue);
                bool same = hash == storedValue || (hash | (1UL << 63)) == storedValue;
                if (same)
                    Agree(path, TypeName(type));
                else
                    Differ(path, TypeName(type), string.Create(CultureInfo.InvariantCulture, $"{raw} (FNV-64 {hash})"), simData);
                return;
            }

            // A word in another integer column is the name of an enum value.
            NotJudged(path, SimDataNotJudgedReason.Enum, TypeName(type), raw, simData);
        }

        private void ResourceKeyValue(string text, string raw, string simData, string path)
        {
            if (!TryKey(text, ':', out var tuning) || !TryKey(simData, '-', out var stored))
            {
                NotJudged(path, SimDataNotJudgedReason.ValueFormat, "ResourceKey", raw, simData);
                return;
            }

            if (tuning == stored)
            {
                Agree(path, "ResourceKey");
                return;
            }

            if (tuning.Instance != stored.Instance)
            {
                Differ(path, "ResourceKey", raw, simData);
                return;
            }

            foreach (var form in KeyForms) // 4 turns
            {
                if (form.TuningType == tuning.Type && form.TuningGroup == tuning.Group && form.SimDataType == stored.Type
                    && form.SimDataGroup == stored.Group)
                {
                    Agree(path, "ResourceKey");
                    return;
                }
            }

            NotJudged(path, SimDataNotJudgedReason.KeyForm, "ResourceKey", raw, simData);
        }

        private static bool TryKey(string text, char separator, out (uint Type, uint Group, ulong Instance) key)
        {
            key = default;
            var parts = text.Trim().Split(separator);
            if (parts.Length != 3)
                return false;
            if (!uint.TryParse(StripHex(parts[0]), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint type)
                || !uint.TryParse(StripHex(parts[1]), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint group)
                || !ulong.TryParse(StripHex(parts[2]), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong instance))
            {
                return false;
            }

            key = (type, group, instance);
            return true;
        }

        private static string StripHex(string text) =>
            text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text;

        private static string Items(int count) => count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " item" : " items");

        private static string Hex32(uint value) => "0x" + value.ToString("X8", CultureInfo.InvariantCulture);

        private static string TypeName(SimDataType? type) => type?.ToString() ?? "unknown";

        private static string TypeName(SimDataValue value) => TypeName(value.Type);

        private static string Show(SimDataValue value) => value.Kind switch
        {
            SimDataValueKind.Text => value.Text,
            SimDataValueKind.Object => $"(object {value.Schema})",
            SimDataValueKind.Vector => $"({Items(value.Items.Count)})",
            _ => $"(variant {Hex32(value.Choice)})",
        };

        private static string Show(TuningNode node) => node.Kind switch
        {
            TuningNodeKind.Text => node.Text ?? string.Empty,
            TuningNodeKind.Enum => node.Text ?? string.Empty,
            TuningNodeKind.List => $"(list of {Items(node.Items.Count)})",
            TuningNodeKind.Tuple => "(tuple)",
            _ => $"(variant {node.Text})",
        };
    }
}
