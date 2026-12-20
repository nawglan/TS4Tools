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
/// <param name="Type">The column type (<c>Int32</c>, <c>ResourceKey</c>, ...) or what was compared (<c>Vector length</c>, <c>Variant choice</c>).</param>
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

    /// <summary>The key of the SimData, when it is known.</summary>
    public ResourceKey? SimDataKey { get; }

    /// <summary>The name of the tuning in messages, when one paired with the SimData.</summary>
    public string? TuningSource { get; internal set; }

    /// <summary>The name of the tuning instance (or module class) of the first instance of the SimData that paired.</summary>
    public string? TuningName { get; internal set; }

    /// <summary>What happened.</summary>
    public SimDataPairOutcome Outcome { get; internal set; }

    /// <summary>For <see cref="SimDataPairOutcome.Error"/>, the reason; else null.</summary>
    public string? Error { get; internal set; }

    /// <summary>
    /// Warnings about the pairing, for example a group that is not the FNV-24 hash of the instance type of the tuning.
    /// They do not count as differences.
    /// </summary>
    public IReadOnlyList<string> Warnings => _warnings;

    /// <summary>The counts of the cells.</summary>
    public SimDataCellCounts Counts { get; } = new();

    /// <summary>
    /// The differences, and with <see cref="SimDataCheckOptions.KeepAll"/> also the cells that were not judged and the
    /// lists in another order, in the order of the SimData.
    /// </summary>
    public IReadOnlyList<SimDataCellFinding> Findings => _findings;

    private readonly List<string> _warnings = [];
    private readonly List<SimDataCellFinding> _findings = [];

    internal void Warn(string text) => _warnings.Add(text);

    internal void AddFinding(SimDataCellFinding finding) => _findings.Add(finding);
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
    /// <returns>The result. A SimData that cannot be read gives <see cref="SimDataPairOutcome.Error"/>, not an exception.</returns>
    public static SimDataPairResult Compare(IReadOnlyList<TuningInstance> tuning, ReadOnlyMemory<byte> simData,
        string simDataSource, ResourceKey? simDataKey = null, SimDataCheckOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(tuning);
        ArgumentNullException.ThrowIfNull(simDataSource);
        if (simData.IsEmpty)
            return new SimDataPairResult(simDataSource, simDataKey) { Outcome = SimDataPairOutcome.Empty };
        if (!TryReadTree(simData, out var tree, out var error))
            return new SimDataPairResult(simDataSource, simDataKey) { Outcome = SimDataPairOutcome.Error, Error = error };
        return Compare(tuning, tree, simDataSource, simDataKey, options);
    }

    /// <summary>Reads the tree of a SimData, or gives the reason why it cannot be read.</summary>
    internal static bool TryReadTree(ReadOnlyMemory<byte> simData, [NotNullWhen(true)] out SimDataValueTree? tree,
        [NotNullWhen(false)] out string? error)
    {
        try
        {
            tree = SimDataValueTree.Read(simData);
            error = null;
            return true;
        }
        catch (ResourceFormatException ex)
        {
            tree = null;
            error = "the SimData cannot be read: " + ex.Message;
            return false;
        }
    }

    /// <summary>The comparison of <see cref="Compare(IReadOnlyList{TuningInstance}, ReadOnlyMemory{byte}, string, ResourceKey?, SimDataCheckOptions?)"/> for a SimData already read.</summary>
    internal static SimDataPairResult Compare(IReadOnlyList<TuningInstance> tuning, SimDataValueTree tree,
        string simDataSource, ResourceKey? simDataKey, SimDataCheckOptions? options)
    {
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

        var comparer = new Comparer(result, options?.KeepAll ?? false);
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
                    // The name of the instance is a cell: the SimData of a renamed tuning keeps the old name.
                    bool same = string.Equals(instance.Name, paired.Name, StringComparison.Ordinal);
                    comparer.Record(instance.Name, paired.Name, "(name)", same ? SimDataCellStatus.Agree : SimDataCellStatus.Differ,
                        SimDataNotJudgedReason.None, "instance name", paired.Name, instance.Name);
                    CheckGroup(result, simDataKey, paired);
                }

                comparer.Instance(instance, paired);
            }
        }
        catch (MissingReferenceException ex)
        {
            result.Outcome = SimDataPairOutcome.Error;
            result.Error = $"the tuning refers to the shared node {TuningXml.Cut(ex.Id)}, which the combined tuning does not hold";
            return result;
        }
        catch (StepLimitException)
        {
            result.Outcome = SimDataPairOutcome.Error;
            result.Error = $"the comparison takes more than {MaxSteps} steps; the SimData or the tuning is too complex to compare";
            return result;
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

    /// <summary>The FNV-32 hash of the UTF-8 bytes of the lower-case text, as the game hashes a variant option.</summary>
    public static uint Fnv32Lower(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return FnvHash.Fnv32(Encoding.UTF8.GetBytes(text.ToLowerInvariant()));
    }

    /// <summary>The FNV-64 hash of the UTF-8 bytes of the lower-case text, as the game hashes a tuning name.</summary>
    public static ulong Fnv64Lower(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return FnvHash.Fnv64(Encoding.UTF8.GetBytes(text.ToLowerInvariant()));
    }

    /// <summary>The FNV-24 hash (FNV-32 folded) of the UTF-8 bytes of the lower-case text: the group of a SimData.</summary>
    public static uint Fnv24Lower(string text)
    {
        uint h = Fnv32Lower(text);
        return (h >> 24) ^ (h & 0xFFFFFF);
    }

    private sealed class StepLimitException : Exception;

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
    private sealed class Comparer(SimDataPairResult result, bool keepAll)
    {
        private long _steps;

        // In a test of equality (the matching of list items) nothing is counted or kept: the walk only looks for a
        // difference.
        private int _quiet;
        private bool _quietDiffer;

        private string _instance = string.Empty;
        private string? _tuning;

        public void Instance(SimDataInstanceValue instance, TuningInstance tuning)
        {
            _instance = instance.Name;
            _tuning = tuning.Name;
            Columns(tuning.Members, instance.Columns, string.Empty);
        }

        public void Record(string instance, string? tuning, string path, SimDataCellStatus status, SimDataNotJudgedReason reason,
            string type, string? tuningValue, string? simDataValue)
        {
            if (_quiet > 0)
            {
                if (status == SimDataCellStatus.Differ)
                    _quietDiffer = true;
                return;
            }

            result.Counts.Add(status, reason);
            if (status == SimDataCellStatus.Differ || (keepAll && status != SimDataCellStatus.Agree))
                result.AddFinding(new SimDataCellFinding(instance, tuning, path, status, reason, type, tuningValue, simDataValue));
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

        private void Step()
        {
            if (++_steps > MaxSteps)
                throw new StepLimitException();
        }

        private bool Stop => _quiet > 0 && _quietDiffer;

        private void Columns(IReadOnlyList<KeyValuePair<string, TuningNode>> tuning, List<KeyValuePair<string, SimDataValue>> columns,
            string path)
        {
            foreach (var (name, value) in columns)
            {
                if (Stop)
                    return;
                string p = path.Length == 0 ? name : path + "." + name;
                if (!TuningNode.TryGet(tuning, name, out var node))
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
                    Scalar(tuning, value.Text, value.Type, path, 0);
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

            uint expected = Fnv32Lower(option);
            if (expected != value.Choice)
            {
                Differ(path, "Variant choice", $"{option} ({Hex32(expected)})", choice);
                return;
            }

            Agree(path, "Variant choice");
            if (!value.HasVariantValue)
                return;
            string inner = path + "/" + option;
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
            for (int i = 0; i < n; i++)
            {
                if (Stop)
                    return;
                if (n == 1 || Equal(left[i], right[i]))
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
                for (int i = 0; i < n && !Stop; i++)
                    Node(left[i], right[i], $"{path}[{i}]");
                return;
            }

            if (unmatched.Count > MaxMatchedItems || n > MaxMatchedListLength)
            {
                NotJudged(path, SimDataNotJudgedReason.ListTooLong, "Vector order", Items(n), Items(n));
                return;
            }

            var equal = new Dictionary<long, bool>();
            var seen = new bool[n];
            int missing = 0;
            foreach (int a in unmatched)
            {
                if (Stop)
                    return;
                Array.Clear(seen);
                if (!Augment(a, n, seen, owner, equal, left, right))
                    missing++;
            }

            if (Stop)
                return;
            var match = new int[n];
            Array.Fill(match, -1);
            for (int j = 0; j < n; j++)
            {
                if (owner[j] >= 0)
                    match[owner[j]] = j;
            }

            if (missing == 0)
            {
                Cell(path, SimDataCellStatus.OrderOnly, SimDataNotJudgedReason.None, "Vector order", Items(n), Items(n));
                for (int i = 0; i < n && !Stop; i++)
                    Node(left[i], right[match[i]], $"{path}[{i}]");
                return;
            }

            // Not the same items: the matched ones agree, and each other item of the tuning is compared with an other
            // item of the SimData, in order, to show the difference.
            var freeRight = new Queue<int>(Enumerable.Range(0, n).Where(j => owner[j] < 0));
            for (int i = 0; i < n && !Stop; i++)
            {
                int j = match[i] >= 0 ? match[i] : freeRight.Dequeue();
                Node(left[i], right[j], $"{path}[{i}]");
            }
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
            while (frames.Count > 0)
            {
                var (a, b) = frames[^1];
                bool down = false;
                for (; b < n; b++)
                {
                    if (Stop)
                        return false;
                    if (seen[b])
                        continue;
                    long cell = ((long)a * n) + b;
                    if (!equal.TryGetValue(cell, out bool same))
                        equal[cell] = same = Equal(left[a], right[b]);
                    if (!same)
                        continue;
                    seen[b] = true;
                    if (owner[b] < 0)
                    {
                        owner[b] = a;
                        for (int k = frames.Count - 2; k >= 0; k--)
                            owner[via[k]] = frames[k].Item;
                        return true;
                    }

                    frames[^1] = (a, b + 1);
                    via.Add(b);
                    frames.Add((owner[b], 0));
                    down = true;
                    break;
                }

                if (!down)
                {
                    frames.RemoveAt(frames.Count - 1);
                    if (via.Count > 0)
                        via.RemoveAt(via.Count - 1);
                }
            }

            return false;
        }

        /// <summary>True when the walk of the two values finds no difference (cells not judged count as equal).</summary>
        private bool Equal(TuningNode tuning, SimDataValue value)
        {
            bool outer = _quietDiffer;
            _quiet++;
            _quietDiffer = false;
            try
            {
                Node(tuning, value, string.Empty);
                return !_quietDiffer;
            }
            finally
            {
                _quiet--;
                _quietDiffer = outer;
            }
        }

        private void Scalar(TuningNode tuning, string simData, SimDataType? type, string path, int depth)
        {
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
                        Judge(path, type, (key & 0xFFFFFFFF) == (stored & 0xFFFFFFFF), raw, simData);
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
            var parts = simData.Split(',');
            if (parts.Length != count)
            {
                NotJudged(path, SimDataNotJudgedReason.ValueFormat, TypeName(type), Show(tuning), simData);
                return;
            }

            for (int i = 0; i < count; i++)
            {
                string component = "xyzw"[i].ToString();
                string p = path + "." + component;
                if (!tuning.TryGetMember(component, out var member))
                    NotJudged(p, SimDataNotJudgedReason.Default, "Single", null, parts[i]);
                else if (member.Kind != TuningNodeKind.Text)
                    NotJudged(p, member.Kind == TuningNodeKind.Enum ? SimDataNotJudgedReason.Enum : SimDataNotJudgedReason.Shape, "Single", Show(member), parts[i]);
                else if ((member.Text ?? string.Empty).Trim() is { Length: > 0 } text)
                    SingleValue(text, member.Text!, parts[i], p, "Single");
                else
                    NotJudged(p, SimDataNotJudgedReason.EmptyElement, "Single", member.Text, parts[i]);
            }
        }

        private void SingleValue(string text, string raw, string simData, string path, string type)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double a)
                || !double.TryParse(simData, NumberStyles.Float, CultureInfo.InvariantCulture, out double b))
            {
                NotJudged(path, SimDataNotJudgedReason.ValueFormat, type, raw, simData);
                return;
            }

            float x = (float)a, y = (float)b;
            bool same = x.Equals(y) || Math.Abs(x - y) <= 1e-6 * Math.Max(1, Math.Abs(x));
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
            Int128 mask = (Int128.One << bits) - 1;
            if (text is "True" or "False")
            {
                Judge(path, type, (text == "True" ? 1 : 0) == stored, raw, simData);
                return;
            }

            if (TryInteger(text, out var value))
            {
                Judge(path, type, value == stored || (value & mask) == (stored & mask), raw, simData);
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

            foreach (var form in KeyForms)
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

        /// <summary>A decimal number, or a hex number with 0x, with an optional minus sign.</summary>
        private static bool TryInteger(string text, out Int128 value)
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
