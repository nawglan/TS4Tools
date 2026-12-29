// Source: legacy s4pi and s4pe have no counterpart: legacy does not compare a tuning with its SimData, and it does not
// write a SimData value (DataResource.UnParse returns the bytes that it read, legacy_references/Sims4Tools/s4pi
// Wrappers/DataResource/DataResource.cs lines 80-82). The nearest legacy code is that reader (lines 48-72, 211-236,
// 416-427 and 572-593). The rule is step 3 of GitHub issue 295: write the values that the check of SimDataTuningCheck
// finds different, start with scalar values of an existing column, and refuse the rest with a reason.

namespace TS4Tools.Wrappers;

/// <summary>What the update did with one SimData resource.</summary>
public enum SimDataUpdateOutcome
{
    /// <summary>The check found no difference. Nothing is written.</summary>
    NoDifference,

    /// <summary>Every difference was written. <see cref="SimDataUpdateResult.NewData"/> holds the new data.</summary>
    Updated,

    /// <summary>
    /// At least one difference is refused (<see cref="SimDataUpdateResult.Refused"/>). The new data is null, except with
    /// <see cref="SimDataUpdateOptions.AllowPartial"/> when at least one other difference was written.
    /// </summary>
    Refused,

    /// <summary>No tuning of the input pairs with the SimData. This is not an error, and nothing is written.</summary>
    NoTuning,

    /// <summary>The SimData has no data (the entry that marks a deleted resource). It was not read.</summary>
    Empty,

    /// <summary>
    /// The SimData or its tuning cannot be read, the comparison passed a limit, or the check of the new data failed.
    /// <see cref="SimDataUpdateResult.Error"/> says why. Nothing is written.
    /// </summary>
    Error,
}

/// <summary>Options of the update.</summary>
public sealed class SimDataUpdateOptions
{
    /// <summary>
    /// True to write the differences that the update can write when it refuses others. By default the update of one
    /// SimData is all or nothing: one refused difference stops the write of the whole SimData.
    /// </summary>
    public bool AllowPartial { get; init; }
}

/// <summary>A cell that the update writes (or would write, when the result has no new data).</summary>
/// <param name="Finding">The difference that the check found.</param>
/// <param name="OldValue">The value of the SimData before the update, as the XML form writes it.</param>
/// <param name="NewValue">The value that the update writes, as the XML form writes it.</param>
public sealed record SimDataUpdatedCell(SimDataCellFinding Finding, string OldValue, string NewValue);

/// <summary>
/// The class of the reason why the update does not write a difference. Each value has one stable code in the output of
/// <c>ts4tools simdata update</c> and in the review of the application: <see cref="SimDataRefusal.Code"/>. A new value
/// needs a code there, a line in the help of <c>simdata</c> and a row in the table of docs/agent-guide.md, "simdata
/// update".
/// </summary>
public enum SimDataRefusalReason
{
    /// <summary>The list has another number of items than the tuning. The update does not add or remove items.</summary>
    ItemCount,

    /// <summary>The items of the list differ, and no order of them agrees with the tuning.</summary>
    ItemOrder,

    /// <summary>The tuning chooses another option of a variant.</summary>
    VariantOption,

    /// <summary>The value is a resource key.</summary>
    ResourceKey,

    /// <summary>The value is a part of a vector of floats.</summary>
    FloatVector,

    /// <summary>The value is in a list whose items the check paired with items in other places.</summary>
    MovedList,

    /// <summary>The update does not write a value of this kind or column type.</summary>
    UnsupportedValue,

    /// <summary>The update cannot read the text of the tuning as a value of the column type.</summary>
    UnreadableValue,

    /// <summary>
    /// A Boolean whose text a tunable of type <c>bool</c> does not read, for example <c>1</c> or <c> True </c>: such a
    /// tunable reads only <c>true</c>, <c>t</c>, <c>false</c> or <c>f</c> (any letter case, no space around it) and
    /// uses its default for any other text (game scripts: <c>tunable.py</c> lines 57 and 132-151,
    /// <c>tunable_base.py</c> lines 240-255).
    /// </summary>
    GameDoesNotRead,

    /// <summary>
    /// The text is not in the one plain form that the update writes for the column type (for example <c>007</c>,
    /// <c>0x10</c>, <c>True</c> for a number, or <c>nan</c>). In a reference column the code also covers a text that is
    /// no plain name: a text with the form of a number, a text that starts with <c>0x</c>, <c>0b</c> or <c>0o</c> after
    /// an optional sign (also <c>0x1F</c>, which the check reads as a number), a text with a <c>.</c>, a path separator
    /// or a drive colon, a text with white space around it, and a text with a character that is not printable ASCII.
    /// For those, the sentence states the property that the rule tests, what the update does, and a next step. Only the
    /// sentence of a text with a <c>.</c>, a path separator or a drive colon says what the game's reader for a
    /// reference name (<c>get_resource_key</c>) can do with such a text. Apart from that, the update makes no claim
    /// about how the game reads a text of this code.
    /// </summary>
    FormNotWritten,

    /// <summary>The number is outside the range of the column.</summary>
    OutOfRange,


    /// <summary>The name of the instance cannot be written (no instance, or a name that is too long).</summary>
    InstanceName,

    /// <summary>The check found two differences in one value.</summary>
    TwoDifferences,

    /// <summary>The new value would make the XML form of the SimData larger than the limit.</summary>
    XmlSizeLimit,

    /// <summary>The XML form of the SimData does not give back the same bytes, so a write would change other bytes too.</summary>
    NotExact,
}

/// <summary>The stable code of each <see cref="SimDataRefusalReason"/>.</summary>
public static class SimDataRefusal
{
    /// <summary>
    /// The stable code of a refusal reason, for example <c>resource-key</c>. The codes are a contract of the output of
    /// <c>ts4tools simdata update</c> (the <c>refused</c> line, the JSON and the summary) and of the review dialog of
    /// the application, which both take them from here: a rename of a member must not change them. A new member needs
    /// a code here, a line in the help of <c>simdata</c> and a row in docs/agent-guide.md, "simdata update".
    /// </summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The code: lower-case words joined by <c>-</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of the enum.</exception>
    public static string Code(SimDataRefusalReason reason) => reason switch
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
}

/// <summary>A difference that the update does not write.</summary>
/// <param name="Finding">The difference that the check found.</param>
/// <param name="ReasonCode">The class of the reason, for a script.</param>
/// <param name="Reason">Why the update does not write it, as a sentence.</param>
public sealed record SimDataRefusedCell(SimDataCellFinding Finding, SimDataRefusalReason ReasonCode, string Reason);

/// <summary>The result of the update of one SimData resource.</summary>
public sealed class SimDataUpdateResult
{
    private readonly List<string> _warnings = [];
    private readonly List<SimDataUpdatedCell> _updated = [];
    private readonly List<SimDataRefusedCell> _refused = [];

    internal SimDataUpdateResult(string simDataSource, ResourceKey? simDataKey)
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

    /// <summary>What the update did.</summary>
    public SimDataUpdateOutcome Outcome { get; internal set; }

    /// <summary>For <see cref="SimDataUpdateOutcome.Error"/>, the reason; else null.</summary>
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

    /// <summary>The warnings of the check and of the pairing. They do not stop the update.</summary>
    public IReadOnlyList<string> Warnings => _warnings;

    /// <summary>
    /// The check of the SimData before the update, with the cells that it did not judge and the lists in another order
    /// (<see cref="SimDataCheckOptions.KeepAll"/>). Null when the SimData was not compared.
    /// </summary>
    public SimDataPairResult? Check { get; internal set; }

    /// <summary>
    /// The cells that the update writes, in the order of the SimData. When <see cref="NewData"/> is null, nothing was
    /// written: these are the cells that the update could write if it refused nothing. Empty for
    /// <see cref="SimDataUpdateOutcome.Error"/>.
    /// </summary>
    public IReadOnlyList<SimDataUpdatedCell> Updated => _updated;

    /// <summary>The differences that the update does not write, in the order of the SimData. Empty for <see cref="SimDataUpdateOutcome.Error"/>.</summary>
    public IReadOnlyList<SimDataRefusedCell> Refused => _refused;

    /// <summary>
    /// The new SimData in the binary form, or null when nothing is written. The update checked it: each written cell
    /// now agrees with the tuning, and every other value is the same as before.
    /// </summary>
    public byte[]? NewData { get; internal set; }

    internal void Warn(string text) => _warnings.Add(text);

    internal void AddUpdated(SimDataUpdatedCell cell) => _updated.Add(cell);

    internal void AddRefused(SimDataRefusedCell cell) => _refused.Add(cell);

    /// <summary>Makes this an <see cref="SimDataUpdateOutcome.Error"/> result, with no cells and no new data.</summary>
    internal void Fail(string error)
    {
        Outcome = SimDataUpdateOutcome.Error;
        Error = error;
        NewData = null;
        _updated.Clear();
        _refused.Clear();
    }

    /// <summary>The update result for a check result that ends the work on a SimData before a comparison.</summary>
    internal static SimDataUpdateResult From(SimDataPairResult done)
    {
        var result = new SimDataUpdateResult(done.SimDataSource, done.SimDataKey)
        {
            Outcome = done.Outcome switch
            {
                SimDataPairOutcome.Empty => SimDataUpdateOutcome.Empty,
                SimDataPairOutcome.NoTuning => SimDataUpdateOutcome.NoTuning,
                _ => SimDataUpdateOutcome.Error,
            },
            Error = done.Error,
            UnreadModuleTuning = done.UnreadModuleTuning,
            TuningName = done.TuningName,
            TuningSource = done.TuningSource,
            TuningFile = done.TuningFile,
            TuningKey = done.TuningKey,
            SimDataFile = done.SimDataFile,
        };
        foreach (var warning in done.Warnings)
            result.Warn(warning);
        return result;
    }
}

/// <summary>
/// One difference that the check found, with the SimData value that differs. The check fills a list of them for the
/// update (see <see cref="SimDataTuningCheck"/>).
/// </summary>
/// <param name="Finding">The finding of the check.</param>
/// <param name="Instance">The SimData instance of the cell.</param>
/// <param name="Value">The SimData value of a scalar cell, or null (a list length, a variant choice, the instance name).</param>
/// <param name="Tuning">The tuning node that the scalar cell was compared with (the inner value of an optional value), or null.</param>
/// <param name="Component">The part (0 to 3) of a vector of floats, or -1.</param>
/// <param name="InMovedList">True when the cell is below a list whose items the check paired with items in another place.</param>
internal sealed record SimDataDifferCell(SimDataCellFinding Finding, SimDataInstanceValue? Instance, SimDataValue? Value,
    TuningNode? Tuning, int Component, bool InMovedList);

/// <summary>
/// Writes the values of the tuning into a SimData resource of the same instance, where the check of
/// <see cref="SimDataTuningCheck"/> finds a difference and the value is a scalar of an existing column. It never
/// writes a value that the check does not find different, and it never makes a SimData.
/// </summary>
/// <remarks>
/// <para>What it writes: a Boolean, an integer of any width (also <c>TableSetReference</c> and a reference in a
/// <c>UInt64</c> column, given as a number or as a name, whose plain FNV-64 hash it writes), a <c>Single</c>, a <c>String</c> or <c>HashedString</c>, a
/// localization key, and the name of the instance. A value in a list item is written when the check paired each item
/// with the item in the same place.</para>
/// <para>What it refuses, each with a reason: a list with another number of items, list items that no order makes
/// agree, the option of a variant, a resource key, a number outside the range of its column, a part of a vector of floats, a
/// cell in a list whose items the check paired with items in other places, and a SimData whose XML form does not give
/// back the same bytes (a write would change other bytes too).</para>
/// <para>How it writes: it changes the text of the element of the value in the XML form of
/// <see cref="SimDataXml.ToXml"/> and converts the XML back with <see cref="SimDataXml.FromXml"/>. Then it reads the new
/// data again and runs the check again. Each written cell must agree, the other findings and counts must be the same,
/// and every other value must be the same. Else the result is an error and holds no new data.</para>
/// <para>Bounds: each of the two comparisons has the step limit of the check (<see cref="SimDataTuningCheck.MaxSteps"/>)
/// and the same cancellation. The rest is in proportion to the data: one conversion to XML (the limit of
/// <see cref="SimDataXml.ToXml"/>), at most three conversions from XML, and two walks of the values (at most
/// <see cref="SimDataEncoder.MaxValues"/>). The XML before the edit must keep the limit of the exact XML form, and the
/// edited XML at most 8 MiB (<see cref="MaxEditedXmlBytes"/>): a new value that would pass it is refused.</para>
/// <para>The update makes the SimData agree with the tuning by the rule of the check, not by what the game reads. A
/// test in the game (issue #341) showed that the game reads a number, a localization key and an instance name that the
/// update wrote. A written reference was not seen in the game.</para>
/// </remarks>
public static class SimDataTuningUpdate
{
    private static readonly SimDataCheckOptions KeepAll = new() { KeepAll = true };

    private const int CancelCheckInterval = 4096;

    /// <summary>
    /// The largest XML that an update converts back: the largest exact XML form of any SimData
    /// (<see cref="SimDataXml.MaxExactXmlCap"/>, 8 MiB). A new value that would pass it is refused.
    /// </summary>
    internal const int MaxEditedXmlBytes = SimDataXml.MaxExactXmlCap;

    /// <summary>
    /// The most bytes that <paramref name="text"/> takes in the written XML: its UTF-8 size, and 5 bytes more for each
    /// character that the writer can escape (<c>&amp;</c>, <c>&lt;</c>, <c>&gt;</c>, a quote mark, a carriage return, a
    /// line feed or a tab in an attribute).
    /// </summary>
    private static long EscapedSize(string text)
    {
        long size = Encoding.UTF8.GetByteCount(text);
        foreach (char c in text)
        {
            if (c is '&' or '<' or '>' or '"' or '\r' or '\n' or '\t')
                size += 5;
        }

        return size;
    }

    /// <summary>
    /// Updates one SimData resource from tuning. The pairing of SimData instances and tuning is the pairing of
    /// <see cref="SimDataTuningCheck.Compare(IReadOnlyList{TuningInstance}, ReadOnlyMemory{byte}, string, ResourceKey?, SimDataCheckOptions?, CancellationToken)"/>.
    /// </summary>
    /// <param name="tuning">The tuning of the input: the instance of the same instance ID as the SimData, and the module classes.</param>
    /// <param name="simData">The SimData, binary or in the XML form of Sims 4 Studio. The new data is always binary.</param>
    /// <param name="simDataSource">The name of the SimData in messages.</param>
    /// <param name="simDataKey">The key of the SimData, when it is known.</param>
    /// <param name="options">The options, or null for the defaults.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>The result. A SimData that cannot be read gives <see cref="SimDataUpdateOutcome.Error"/>, not an exception.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static SimDataUpdateResult Update(IReadOnlyList<TuningInstance> tuning, ReadOnlyMemory<byte> simData,
        string simDataSource, ResourceKey? simDataKey = null, SimDataUpdateOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tuning);
        ArgumentNullException.ThrowIfNull(simDataSource);
        if (simData.IsEmpty)
            return new SimDataUpdateResult(simDataSource, simDataKey) { Outcome = SimDataUpdateOutcome.Empty };
        if (!SimDataTuningCheck.TryReadTree(simData, keepElements: true, out var tree, out var binary, out var error))
            return new SimDataUpdateResult(simDataSource, simDataKey) { Outcome = SimDataUpdateOutcome.Error, Error = error };
        return Update(tuning, tree, binary, simDataSource, simDataKey, options, cancellationToken);
    }

    /// <summary>
    /// The update of a SimData already read. <paramref name="tree"/> must keep its elements, and the update changes
    /// its document, so a tree serves one update. <paramref name="maxSteps"/> replaces the step limit, and
    /// <paramref name="beforeEncode"/> changes the document before the conversion, in tests.
    /// </summary>
    internal static SimDataUpdateResult Update(IReadOnlyList<TuningInstance> tuning, SimDataValueTree tree,
        ReadOnlyMemory<byte> binary, string simDataSource, ResourceKey? simDataKey, SimDataUpdateOptions? options,
        CancellationToken cancellationToken, long maxSteps = SimDataTuningCheck.MaxSteps,
        Action<SimDataValueTree>? beforeEncode = null)
    {
        if (tree.Document is null)
            throw new ArgumentException("The tree must keep its XML elements.", nameof(tree));

        var result = new SimDataUpdateResult(simDataSource, simDataKey);
        var cells = new List<SimDataDifferCell>();
        var check = SimDataTuningCheck.Compare(tuning, tree, simDataSource, simDataKey, KeepAll, maxSteps, cells, cancellationToken);
        result.Check = check;
        result.TuningName = check.TuningName;
        foreach (var warning in check.Warnings)
            result.Warn(warning);
        switch (check.Outcome)
        {
            case SimDataPairOutcome.NoTuning:
                result.Outcome = SimDataUpdateOutcome.NoTuning;
                return result;
            case SimDataPairOutcome.Compared:
                break;
            default:
                result.Fail(check.Error ?? "the SimData cannot be compared");
                return result;
        }

        if (check.Counts.Differ == 0)
        {
            result.Outcome = SimDataUpdateOutcome.NoDifference;
            return result;
        }

        if (cells.Count != check.Counts.Differ)
        {
            result.Fail(string.Create(CultureInfo.InvariantCulture,
                $"the check found {check.Counts.Differ} differences, but gave the values of {cells.Count}"));
            return result;
        }

        // Each difference is written or refused. The loop has one turn for each difference, at most one for each
        // value of the SimData.
        var plan = new List<(SimDataDifferCell Cell, string NewText)>();
        var planIndex = new List<int>(); // the index of each planned cell in cells, for the order of the refusals
        var refused = new List<(int Index, SimDataRefusedCell Cell)>();
        var targets = new HashSet<object>(ReferenceEqualityComparer.Instance);

        // The bound of the edited XML: the XML before the edit plus the escaped UTF-8 size of each new text must stay
        // within MaxEditedXmlBytes. A String cell takes the tuning text as it is, and a tuning can hold megabytes (a
        // tuning file has up to TuningXml.MaxTuningFileSize, and a shared node of combined tuning can be named by many
        // cells). The old text is not taken off, so the edited XML is never larger than this sum, and the conversion
        // below never reads more.
        byte[] originalXml = Serialize(tree.Document);
        long xmlSize = originalXml.Length;
        for (int i = 0; i < cells.Count; i++)
        {
            if (i % CancelCheckInterval == 0)
                cancellationToken.ThrowIfCancellationRequested();
            var cell = cells[i];
            Refusal? reason = Classify(cell, out string newText);
            object? target = cell.Value ?? (object?)cell.Instance;
            if (reason is null && (target is null || !targets.Add(target)))
                reason = new(SimDataRefusalReason.TwoDifferences, "the check found two differences in this value");
            if (reason is null)
            {
                long added = EscapedSize(newText);
                if (xmlSize + added > MaxEditedXmlBytes)
                {
                    reason = new(SimDataRefusalReason.XmlSizeLimit, string.Create(CultureInfo.InvariantCulture,
                        $"the new value has {added:N0} bytes of XML, and the XML form of the SimData would pass the limit of {MaxEditedXmlBytes:N0} bytes"));
                }
                else
                {
                    xmlSize += added;
                }
            }
            if (reason is { } r)
            {
                refused.Add((i, new SimDataRefusedCell(cell.Finding, r.Code, r.Text)));
            }
            else
            {
                plan.Add((cell, newText));
                planIndex.Add(i);
            }
        }

        if (plan.Count > 0 && !TryExact(originalXml, binary, out string? exactReason))
        {
            // A write would change bytes outside the written cells, so the whole SimData is refused.
            string reason = $"the XML form of this SimData does not give back the same bytes, so a write would change other bytes too: {exactReason}";
            for (int i = 0; i < plan.Count; i++)
                refused.Add((planIndex[i], new SimDataRefusedCell(plan[i].Cell.Finding, SimDataRefusalReason.NotExact, reason)));
            plan.Clear();
        }

        foreach (var (cell, newText) in plan)
            result.AddUpdated(new SimDataUpdatedCell(cell.Finding, cell.Value?.Text ?? cell.Instance!.Name, newText));
        foreach (var (_, cell) in refused.OrderBy(r => r.Index))
            result.AddRefused(cell);

        bool allowPartial = options?.AllowPartial ?? false;
        if (plan.Count == 0 || (refused.Count > 0 && !allowPartial))
        {
            result.Outcome = SimDataUpdateOutcome.Refused;
            return result;
        }

        foreach (var (cell, newText) in plan)
        {
            if (cell.Value is { } value)
                value.Element!.Value = newText;
            else
                cell.Instance!.Element!.SetAttributeValue("name", newText);
        }

        beforeEncode?.Invoke(tree);
        byte[] newData;
        try
        {
            newData = SimDataXml.FromXml(Serialize(tree.Document));
        }
        catch (ResourceFormatException ex)
        {
            result.Fail("the updated SimData cannot be written: " + MessageText.Printable(ex.Message, escapeBackslash: false));
            return result;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (CheckNewData(tuning, tree, check, plan, newData, simDataSource, simDataKey, maxSteps, cancellationToken) is { } failure)
        {
            result.Fail("the check of the updated SimData failed, so nothing is written: " + failure);
            return result;
        }

        result.NewData = newData;
        result.Outcome = refused.Count > 0 ? SimDataUpdateOutcome.Refused : SimDataUpdateOutcome.Updated;
        return result;
    }

    /// <summary>A reason why the update does not write a difference: its class and its sentence.</summary>
    private readonly record struct Refusal(SimDataRefusalReason Code, string Text);

    /// <summary>
    /// The text that the update writes for a difference, or the reason why it does not write it. The text has the form
    /// that <see cref="SimDataXml.ToXml"/> writes for the column type, so that the new data shows the same text.
    /// </summary>
    /// <remarks>
    /// Planned difference from the check (<see cref="SimDataTuningCheck"/>): the check reads some tuning texts as values
    /// in more forms than one, for example <c>1</c> or <c> True </c> for a Boolean, and <c>True</c> or <c>0x10</c> for
    /// an integer. A tunable of type <c>bool</c> does not read <c>1</c> and uses its default, so the SimData value that
    /// the game reads from the tuning is then not the value of the text: the update refuses such a Boolean with
    /// <see cref="SimDataRefusalReason.GameDoesNotRead"/>. Every other text that is not in the one plain form of the
    /// column type (see <see cref="GameText"/>) is refused with <see cref="SimDataRefusalReason.FormNotWritten"/>. In a
    /// reference column, a text that the check compares as a name is written as its plain FNV-64 hash. The game
    /// scripts do not say which tunable class stands in which column type, so these sentences claim nothing about the
    /// game beyond the Python reader that they name. The check stays as it is: it counts such a cell as before.
    /// </remarks>
    private static Refusal? Classify(SimDataDifferCell cell, out string newText)
    {
        newText = string.Empty;
        var finding = cell.Finding;
        switch (finding.Type)
        {
            case "instance name":
                return InstanceName(cell, out newText);
            case "Vector length":
                return new(SimDataRefusalReason.ItemCount,
                    $"the list has {finding.SimDataValue} and the tuning {finding.TuningValue}: the update does not add or remove items");
            case "Vector items":
                return new(SimDataRefusalReason.ItemOrder,
                    "the items of the list differ, and no order of them agrees with the tuning: the update does not choose which item to change");
            case "Variant choice":
                return new(SimDataRefusalReason.VariantOption, "the tuning chooses another option of the variant: the update does not change an option");
            case "ResourceKey":
                return new(SimDataRefusalReason.ResourceKey, "the update does not write a resource key");
        }

        if (cell.Component >= 0)
            return new(SimDataRefusalReason.FloatVector, "the value is a part of a vector of floats: the update does not write vectors of floats");
        if (cell.InMovedList)
        {
            return new(SimDataRefusalReason.MovedList, "the value is in a list whose items the check paired with items in other places: a write "
                + "could make the list a list in another order");
        }

        if (cell.Value is not { Kind: SimDataValueKind.Text, Element: not null, Type: { } type }
            || cell.Tuning is not { Kind: TuningNodeKind.Text } tuning)
        {
            return new(SimDataRefusalReason.UnsupportedValue, $"the update does not write a value of the kind '{finding.Type}'");
        }

        string raw = tuning.Text ?? string.Empty;
        switch (type)
        {
            case SimDataType.Boolean:
                return GameText.Boolean(raw) switch
                {
                    true => Written("1", out newText),
                    false => Written("0", out newText),
                    null => new(SimDataRefusalReason.GameDoesNotRead, $"a tunable of type bool reads only true, t, false or f (any letter "
                        + $"case, no space around it), and uses its default for '{TuningXml.Cut(raw)}': the update does not write it"),
                };

            case SimDataType.LocalizationKey:
            {
                if (!SimDataTuningCheck.TryInteger(raw, out var key))
                    return new(SimDataRefusalReason.UnreadableValue, $"the update cannot read '{TuningXml.Cut(raw)}' as a localization key");
                if (!GameText.IntegerBase0(raw))
                {
                    return FormNotWritten(raw,
                        "the update writes a localization key only from decimal digits with an optional '-' and no leading zero, or from 0x hex");
                }

                return Integer(key, 32, signed: false, type, raw.Trim(), out newText, hex: true);
            }

            case SimDataType.Int8 or SimDataType.Int16 or SimDataType.Int32 or SimDataType.Int64:
            case SimDataType.UInt8 or SimDataType.UInt16 or SimDataType.UInt32 or SimDataType.UInt64 or SimDataType.TableSetReference:
            {
                bool signed = type is SimDataType.Int8 or SimDataType.Int16 or SimDataType.Int32 or SimDataType.Int64;
                int bits = SimDataTypes.Size(type) * 8;
                bool readable = SimDataTuningCheck.TryInteger(raw, out var number);
                if (readable && GameText.Integer(raw))
                    return Integer(number, bits, signed, type, raw.Trim(GameText.Space), out newText, hex: false);
                bool reference = type is SimDataType.TableSetReference or SimDataType.UInt64;
                if (raw.Trim() is "True" or "False")
                {
                    // The check compares True and False with 1 and 0 in every integer column, also in a reference
                    // column (SimDataTuningCheck.Integer), so a hash of the name would not agree with the check. The
                    // sentence claims nothing about the game.
                    return new(SimDataRefusalReason.FormNotWritten, reference
                        ? $"the column is a reference, and the check reads '{TuningXml.Cut(raw)}' as 1 or 0, not as a name, so the update "
                            + "does not write it: give the number or the name of the reference in the tuning, or change the SimData by hand"
                        : $"Python's int() refuses '{TuningXml.Cut(raw)}' with and without base 0, so the update does not write it as a number");
                }

                if (reference && !readable && GameText.AsciiDecimal(raw))
                {
                    // ASCII digits that SimDataTuningCheck.TryInteger does not read: the number is larger than 64 bits.
                    // The check hashes such a text as a name, and the game reads it with int(). In another integer
                    // column the check does not judge it, so the update never sees it.
                    return new(SimDataRefusalReason.OutOfRange,
                        $"the number {TuningXml.Cut(raw.Trim())} is outside the range of the column ({type})");
                }

                if (reference && GameText.BasePrefix(raw))
                {
                    // 0x, 0b or 0o after optional white space and an optional sign: the prefix of a number in another
                    // base. A reader with base 0 (tunable.py line 1390, int(text, 0)) can read such a text as a number,
                    // and 0xylo is a name, so the update cannot tell the two apart. The test trims the text as the check
                    // does, so that " 0x1F " and " 0b101" get this sentence too. It comes before the branch of a
                    // readable number, so that 0x1F and -0x1F in a reference column get the next step too. The check
                    // reads 0x1F and -0x1F as a number (no FNV-64 number beside the tuning value), and it hashes 0b101,
                    // +0x1F or 0xylo as a name.
                    return new(SimDataRefusalReason.FormNotWritten,
                        $"'{TuningXml.Cut(raw)}' starts with 0x, 0b or 0o after optional white space and an optional + or -, the prefix of a "
                        + "number in another base, and the update does not tell such a number from a name that starts so, so it does not write "
                        + $"the text as a name, and it writes a number only from plain decimal digits: {Step(readable)}");
                }

                if (readable)
                {
                    // For example 007, 0x10, -0x10, or a number with white space that is not ASCII around it. The
                    // update writes only the plain decimal form, and makes no claim about how the game reads the others.
                    return FormNotWritten(raw,
                        "the update writes a number only from decimal digits with an optional '-', no leading zero and only ASCII white space around them");
                }

                if (reference && GameText.IntCanRead(raw))
                {
                    // For example +5, 1_000, 1 2, a fullwidth or an Arabic-Indic digit. get_resource_key (resources.py
                    // lines 254-265) tries int(text) first and hashes the text only when int() refuses it. The rule is
                    // wider than int() (it also takes 1 2 or 5-5), so the sentence states only the form of the text.
                    return new(SimDataRefusalReason.FormNotWritten,
                        $"'{TuningXml.Cut(raw)}' has only digits, '+', '-', '_', white space and control characters, so it has the form of a "
                        + $"number, and the update does not write it as a name: {Step(readable: false)}");
                }

                if (reference && raw.Length != raw.Trim().Length)
                {
                    // The check trims the text before it hashes it. The sentence states nothing about the game: for
                    // " a/b", get_resource_key hashes only "b".
                    return new(SimDataRefusalReason.FormNotWritten,
                        $"'{TuningXml.Cut(raw)}' has white space around it, which the check removes before it hashes the name, and the update "
                        + "writes the hash of a name only from a text with none: remove the white space in the tuning");
                }

                if (reference && !GameText.PrintableAscii(raw))
                {
                    // Each name of the game data of December 2026 has only printable ASCII characters (a space inside
                    // four of them). The lower-case rule of the game for the hash of other characters is not visible.
                    return new(SimDataRefusalReason.FormNotWritten,
                        $"'{TuningXml.Cut(raw)}' has a character that is not printable ASCII, and the update writes the hash of a name only from "
                        + $"printable ASCII characters, because the names of the game data have only those: {Step(readable: false)}");
                }

                if (reference && !GameText.PlainName(raw))
                {
                    // get_resource_key hashes os.path.splitext(os.path.split(text)[1])[0], not the whole text.
                    // "can": for .abc, splitext keeps the whole text, and a drive counts only on Windows.
                    return new(SimDataRefusalReason.FormNotWritten,
                        $"'{TuningXml.Cut(raw)}' has a '.', a path separator or a drive colon, and the game's reader for a reference name "
                        + $"(get_resource_key) can hash only a part of such a text, so the update does not write the hash of the whole text: "
                        + Step(readable: false));
                }

                if (reference)
                {
                    // A reference that the tuning gives as a plain name. The check hashes the trimmed text with
                    // SimDataTuningCheck.Fnv64Lower and takes the hash with or without the high bit as agreeing: it is
                    // wider than the game data on purpose, because it reads mods too. The update writes the one form
                    // that the game data holds, the plain hash, and never adds or clears the high bit. Measured on the
                    // game data of December 2026 (game version 1.130.60.1030, 413 Simulation*.package files, 208,579
                    // pairs): 20,564 cells give a name (18,416 UInt64, 2,148 TableSetReference), each holds the plain
                    // FNV-64 hash of the lower-case name, 10,780 of those hashes have the high bit set by the hash
                    // itself, and no cell has the high bit added. A written reference was not seen in the game (issue
                    // #341).
                    ulong hash = SimDataTuningCheck.Fnv64Lower(raw.Trim());
                    return Integer(hash, bits, signed: false, type, raw.Trim(), out newText, hex: false);
                }

                return new(SimDataRefusalReason.UnreadableValue, $"the update cannot read '{TuningXml.Cut(raw)}' as a number");
            }

            case SimDataType.Single:
            {
                if (!GameText.Float(raw))
                {
                    return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
                        ? FormNotWritten(raw, "the update writes a float only from digits with an optional sign, decimal point and exponent")
                        : new(SimDataRefusalReason.UnreadableValue, $"the update cannot read '{TuningXml.Cut(raw)}' as a number");
                }

                string text = raw.Trim(GameText.Space);
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                    return new(SimDataRefusalReason.UnreadableValue, $"the update cannot read '{TuningXml.Cut(raw)}' as a number");
                float single = (float)number;
                if (float.IsInfinity(single))
                    return new(SimDataRefusalReason.OutOfRange, $"the number {TuningXml.Cut(text)} does not fit in a 32-bit float");
                newText = single.ToString("R", CultureInfo.InvariantCulture);
                return null;
            }

            case SimDataType.String or SimDataType.HashedString:
                // The text as the tuning holds it: the check agrees with it, and the game reads it from the tuning so.
                newText = raw;
                return null;
            default:
                return new(SimDataRefusalReason.UnsupportedValue, $"the update does not write a value of the type {type}");
        }
    }

    private static Refusal? Written(string text, out string newText)
    {
        newText = text;
        return null;
    }

    /// <summary>
    /// The next step of a refusal of a reference name. When the check did not read the text as a number, it shows the
    /// FNV-64 hash of the text beside the tuning value, and the step says that the update does not write that hash.
    /// </summary>
    private static string Step(bool readable) => readable
        ? "write the instance number of the resource in plain decimal digits in the tuning, or change the SimData by hand"
        : "write the instance number of the resource in plain decimal digits in the tuning, or change the SimData by hand (the "
            + "FNV-64 number beside the tuning value is the hash of the text, which the update does not write for this text)";

    private static Refusal FormNotWritten(string raw, string rule) =>
        new(SimDataRefusalReason.FormNotWritten, $"{rule}, so it does not write '{TuningXml.Cut(raw)}'");

    /// <summary>
    /// The text of an integer in a column of <paramref name="bits"/> bits, or the reason why the column cannot hold it.
    /// The check takes a value as agreeing when it has the same low bits and is in the range of a signed or an unsigned
    /// column of that width (-1 agrees with 4294967295 in a 32-bit column), so the same range is allowed here.
    /// </summary>
    private static Refusal? Integer(Int128 value, int bits, bool signed, SimDataType type, string text, out string newText,
        bool hex)
    {
        newText = string.Empty;
        Int128 low = -(Int128.One << (bits - 1)), high = Int128.One << bits;
        if (value < low || value >= high)
            return new(SimDataRefusalReason.OutOfRange, $"the number {TuningXml.Cut(text)} is outside the range of the column ({type})");
        Int128 stored = value & (high - 1);
        if (signed && stored >= (Int128.One << (bits - 1)))
            stored -= high;
        newText = hex
            ? "0x" + ((uint)stored).ToString("X8", CultureInfo.InvariantCulture)
            : stored.ToString(CultureInfo.InvariantCulture);
        return null;
    }

    /// <summary>The name of the tuning as the new name of the instance, or the reason why it cannot be written.</summary>
    private static Refusal? InstanceName(SimDataDifferCell cell, out string newText)
    {
        newText = cell.Finding.TuningValue ?? string.Empty;
        if (cell.Instance?.Element is null || cell.Finding.TuningValue is null)
            return new(SimDataRefusalReason.InstanceName, "the update does not find the instance of the name");
        if (Encoding.UTF8.GetByteCount(newText) > SimDataDecoder.MaxNameBytes)
        {
            return new(SimDataRefusalReason.InstanceName, string.Create(CultureInfo.InvariantCulture,
                $"the name of the tuning has more than {SimDataDecoder.MaxNameBytes:N0} bytes, the most that a SimData name holds"));
        }

        return null;
    }

    /// <summary>
    /// True when the document of the tree, written and converted back, gives exactly <paramref name="binary"/>: then a
    /// write changes no byte outside the written cells. This covers what <see cref="SimDataXml.TryToExactXml"/> covers
    /// (data that the XML form holds in another layout, a row that many values share), and also the text that the tree
    /// reader drops (a text of only white space).
    /// </summary>
    internal static bool TryExact(XDocument document, ReadOnlyMemory<byte> binary, [NotNullWhen(false)] out string? reason) =>
        TryExact(Serialize(document), binary, out reason);

    /// <summary><see cref="TryExact(XDocument, ReadOnlyMemory{byte}, out string?)"/> for the written document.</summary>
    private static bool TryExact(byte[] xml, ReadOnlyMemory<byte> binary, [NotNullWhen(false)] out string? reason)
    {
        int limit = SimDataXml.MaxExactXmlBytes(binary.Length);
        if (xml.Length > limit)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"its XML has {xml.Length:N0} bytes, more than the limit of {limit:N0} bytes for this size");
            return false;
        }

        try
        {
            if (SimDataXml.FromXml(xml).AsSpan().SequenceEqual(binary.Span))
            {
                reason = null;
                return true;
            }
        }
        catch (ResourceFormatException ex)
        {
            reason = "its XML does not convert back: " + MessageText.Printable(ex.Message, escapeBackslash: false);
            return false;
        }

        // The exact conversion names the cause in more cases (for example a row that many values share).
        reason = SimDataXml.TryToExactXmlWithReason(binary, out _, out string? exact)
            ? "the XML does not give back the same bytes (a text of only white space, which the update cannot keep)"
            : exact;
        return false;
    }

    /// <summary>Writes the document as UTF-8 XML. A carriage return in a text is written as a reference, so that it stays.</summary>
    internal static byte[] Serialize(XDocument document)
    {
        using var stream = new MemoryStream();
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = true,
            NewLineHandling = NewLineHandling.Entitize,
        };
        using (var writer = XmlWriter.Create(stream, settings))
            document.Save(writer);
        return stream.ToArray();
    }

    /// <summary>
    /// Reads the new data again, runs the check again, and gives the first thing that is not as the update planned,
    /// or null. Planned: each written cell agrees, the other findings (with the cells that are not judged and the lists
    /// in another order) and the counts are the same, and every value outside the written cells is the same.
    /// </summary>
    private static string? CheckNewData(IReadOnlyList<TuningInstance> tuning, SimDataValueTree before, SimDataPairResult check,
        List<(SimDataDifferCell Cell, string NewText)> plan, byte[] newData, string simDataSource, ResourceKey? simDataKey,
        long maxSteps, CancellationToken cancellationToken)
    {
        SimDataValueTree after;
        try
        {
            after = SimDataValueTree.Read(newData);
        }
        catch (ResourceFormatException ex)
        {
            return "the new data cannot be read: " + MessageText.Printable(ex.Message, escapeBackslash: false);
        }

        var written = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        var renamed = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (cell, newText) in plan)
        {
            if (cell.Value is { } value)
            {
                written[value] = newText;
            }
            else
            {
                written[cell.Instance!] = newText;
                renamed[cell.Instance!.Name] = newText;
            }
        }

        var walk = new TreeWalk(written, cancellationToken);
        if (walk.FirstChange(before, after) is { } change)
            return $"the value {change} is not the value that the update planned";

        var again = SimDataTuningCheck.Compare(tuning, after, simDataSource, simDataKey, KeepAll, maxSteps, cancellationToken: cancellationToken);
        if (again.Outcome != SimDataPairOutcome.Compared)
            return "the new data cannot be compared: " + (again.Error ?? again.Outcome.ToString());

        string Rename(string name) => renamed.TryGetValue(name, out var newName) ? newName : name;

        var differ = again.Findings.Where(f => f.Status == SimDataCellStatus.Differ)
            .Select(f => (f.InstanceName, f.Path)).ToHashSet();
        foreach (var (cell, _) in plan)
        {
            if (differ.Contains((Rename(cell.Finding.InstanceName), cell.Finding.Path)))
                return $"the cell {Describe(cell.Finding)} still differs";
        }

        var writtenFindings = plan.Select(p => p.Cell.Finding).ToHashSet(ReferenceEqualityComparer.Instance);
        var expected = check.Findings.Where(f => !writtenFindings.Contains(f))
            .Select(f => renamed.Count > 0 ? f with { InstanceName = Rename(f.InstanceName) } : f).ToList();
        for (int i = 0; i < Math.Max(expected.Count, again.Findings.Count); i++)
        {
            var a = i < again.Findings.Count ? again.Findings[i] : null;
            var b = i < expected.Count ? expected[i] : null;
            if (a != b)
            {
                return a is null
                    ? $"the check no longer finds the cell {Describe(b!)} ({b!.Status})"
                    : $"the check finds the cell {Describe(a)} ({a.Status}), which it did not find so before";
            }
        }

        var c0 = check.Counts;
        var c1 = again.Counts;
        bool same = c1.Agree == c0.Agree + plan.Count && c1.Differ == c0.Differ - plan.Count && c1.OrderOnly == c0.OrderOnly
            && Enum.GetValues<SimDataNotJudgedReason>().All(r => c1.NotJudgedFor(r) == c0.NotJudgedFor(r));
        if (!same)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the counts of the check changed: {c0.Agree} agree, {c0.Differ} differ, {c0.OrderOnly} order only, {c0.NotJudged} not judged before, {c1.Agree}, {c1.Differ}, {c1.OrderOnly}, {c1.NotJudged} after, with {plan.Count} cells written");
        }

        return null;
    }

    private static string Describe(SimDataCellFinding finding) =>
        $"'{TuningXml.Cut(finding.Path, 256)}' of the instance '{TuningXml.Cut(finding.InstanceName)}'";

    /// <summary>
    /// Compares two trees, value for value. A written value must hold its new text, every other value its old one.
    /// One turn for each value (at most <see cref="SimDataEncoder.MaxValues"/>), and the recursion follows the nesting of
    /// the values (at most <see cref="SimDataEncoder.MaxDepth"/> levels).
    /// </summary>
    private sealed class TreeWalk(Dictionary<object, string> written, CancellationToken cancellationToken)
    {
        private long _turns;

        public string? FirstChange(SimDataValueTree before, SimDataValueTree after)
        {
            if (before.Instances.Count != after.Instances.Count)
                return "of the number of instances";
            for (int i = 0; i < before.Instances.Count; i++)
            {
                Turn();
                var b = before.Instances[i];
                var a = after.Instances[i];
                string name = written.TryGetValue(b, out var newName) ? newName : b.Name;
                if (a.Name != name || a.Schema != b.Schema)
                    return $"'(name)' of the instance '{TuningXml.Cut(b.Name)}'";
                if (Columns(b.Columns, a.Columns) is { } path)
                    return $"'{TuningXml.Cut(path, 256)}' of the instance '{TuningXml.Cut(b.Name)}'";
            }

            return null;
        }

        private void Turn()
        {
            if (++_turns % CancelCheckInterval == 0)
                cancellationToken.ThrowIfCancellationRequested();
        }

        private string? Columns(List<KeyValuePair<string, SimDataValue>> before, List<KeyValuePair<string, SimDataValue>> after)
        {
            if (before.Count != after.Count)
                return "(columns)";
            for (int i = 0; i < before.Count; i++)
            {
                if (before[i].Key != after[i].Key)
                    return before[i].Key;
                if (Value(before[i].Value, after[i].Value) is { } path)
                    return path.Length == 0 ? before[i].Key : before[i].Key + Join(path);
            }

            return null;
        }

        private static string Join(string path) => path[0] is '[' or '/' ? path : "." + path;

        /// <summary>The path of the first change below the value ("" for the value itself), or null.</summary>
        private string? Value(SimDataValue before, SimDataValue after)
        {
            Turn();
            if (before.Kind != after.Kind || before.Type != after.Type || before.Schema != after.Schema
                || before.Choice != after.Choice || before.Items.Count != after.Items.Count
                || (before.Value is null) != (after.Value is null))
            {
                return string.Empty;
            }

            string text = written.TryGetValue(before, out var newText) ? newText : before.Text;
            if (after.Text != text)
                return string.Empty;
            if (Columns(before.Columns, after.Columns) is { } columns)
                return columns;
            for (int i = 0; i < before.Items.Count; i++)
            {
                if (Value(before.Items[i], after.Items[i]) is { } path)
                    return string.Create(CultureInfo.InvariantCulture, $"[{i}]") + (path.Length == 0 ? "" : Join(path));
            }

            if (before.Value is not null && Value(before.Value, after.Value!) is { } inner)
                return "/value" + (inner.Length == 0 ? "" : Join(inner));
            return null;
        }
    }
}

/// <summary>
/// The tuning texts that the game reads as a value of a type. The update writes a value only from such a text (see
/// <c>SimDataTuningUpdate.Classify</c>). Each rule refuses at least what the game refuses, and it can refuse more: a text
/// that it refuses is not written, and the cell stays as it is.
/// </summary>
/// <remarks>
/// Source: the decompiled game scripts (Python 3.7) of December 2026, not in the repository:
/// <list type="bullet">
/// <item><c>core/sims4/tuning/tunable.py</c> lines 132-151: <c>Tunable.load_etree_node</c> passes the raw text of the
/// element (<c>node.text</c>, with no trim) to <c>self._type(content)</c>. On a <c>ValueError</c> it logs an error
/// and uses the default of the tunable. So a plain integer is <c>int(text)</c> and a float is <c>float(text)</c>.</item>
/// <item><c>core/sims4/tuning/tunable_base.py</c> lines 240-253: <c>BoolWrapper</c> takes only <c>true</c>, <c>t</c>,
/// <c>false</c> and <c>f</c> in any letter case, with no trim (<c>data.lower()</c>). Any other text raises
/// <c>ValueError</c>.</item>
/// <item><c>core/sims4/resources.py</c> lines 254-265: <c>get_resource_key</c> reads a reference with <c>int(text)</c>
/// first. Only when <c>int()</c> refuses the text, it takes the FNV-64 hash of
/// <c>os.path.splitext(os.path.split(text)[1])[0]</c>: the text with no trim, after the last path separator (on
/// Windows also after a drive such as <c>a:</c>) and before the extension.</item>
/// <item><c>core/sims4/tuning/tunable.py</c> line 1390 (<c>TunableResourceKeyReferenceBase.load_etree_node</c>) and
/// <c>core/sims4/localization/__init__.py</c> line 112 (<c>TunableLocalizedStringFactory._convert_to_value</c>) read
/// with <c>int(text, 0)</c>, which also takes <c>0x</c> hex.</item>
/// </list>
/// Python's <c>int(text)</c> takes white space around the number, a sign, decimal digits with leading zeros and
/// underscores between digits, and Unicode digits. <c>int(text, 0)</c> takes the prefixes <c>0x</c>, <c>0o</c> and
/// <c>0b</c>, and refuses leading zeros of a decimal number. The rules below take less: ASCII white space around the
/// text (Python strips it too), an optional <c>-</c>, and ASCII digits with no leading zero, because the same column
/// can hold a value that the game reads with <c>int(text, 0)</c>. A localization key also takes <c>0x</c> hex.
/// Python's <c>float(text)</c> takes white space around the number, a sign, digits with a decimal point and an exponent,
/// <c>inf</c>, <c>infinity</c> and <c>nan</c>, and underscores between digits. The rule takes no word and no
/// underscore.
/// </remarks>
internal static class GameText
{
    /// <summary>
    /// True when the text has the form of a number: after the removal of every white space, every control character,
    /// <c>_</c>, <c>+</c> and <c>-</c>, at least one character is left and each one is a decimal digit (Unicode category
    /// Nd in the Unicode version of .NET, also outside the Basic Multilingual Plane). Python's <c>int(text)</c> takes
    /// white space around the number, one sign, decimal digits and <c>_</c> between digits. The rule is wider on
    /// purpose, so that it takes each text that <c>int()</c> reads: it also takes <c>1 2</c>, <c>5-5</c>, <c>--5</c>
    /// or <c>_5</c>, which <c>int()</c> refuses. The game's Python 3.7 has Unicode 11.0.0 and .NET 10 has a newer
    /// version, so the rule also takes digits that the game's <c>int()</c> refuses (for example U+16AC5 and U+1FBF5).
    /// </summary>
    internal static bool IntCanRead(string text)
    {
        bool digit = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune) || Rune.IsControl(rune) || rune.Value is '_' or '+' or '-')
                continue;
            if (Rune.GetUnicodeCategory(rune) != UnicodeCategory.DecimalDigitNumber)
                return false;
            digit = true;
        }

        return digit;
    }

    /// <summary>
    /// True when the text, after the removal of the white space around it (the trim of the check), starts, after an
    /// optional <c>+</c> or <c>-</c>, with <c>0x</c>, <c>0b</c> or <c>0o</c> in any letter case: the prefix of a number
    /// in another base. Such a text can also be a name (<c>0xylo</c>). In a reference column the update does not write
    /// such a text as a name, and it does not write it as a number either (it writes a number only from plain decimal
    /// digits).
    /// </summary>
    internal static bool BasePrefix(string text)
    {
        var span = text.AsSpan().Trim();
        if (span.StartsWith("+") || span.StartsWith("-"))
            span = span[1..];
        return span.Length >= 2 && span[0] == '0' && (span[1] | 0x20) is 'x' or 'b' or 'o';
    }

    /// <summary>
    /// True when each character is printable ASCII (0x20 to 0x7E). Measured on the game data of December 2026: the
    /// 1,414 names that the check compares as a name use only space, <c>0</c>-<c>9</c>, <c>A</c>-<c>Z</c>, <c>_</c>
    /// and <c>a</c>-<c>z</c>, and four of them have a space inside (for example <c>puheadModifier_ Ears_RotateIn</c>).
    /// </summary>
    internal static bool PrintableAscii(string text) => text.AsSpan().IndexOfAnyExceptInRange(' ', '~') < 0;

    /// <summary>True for ASCII digits with an optional <c>-</c>, after the removal of white space around them.</summary>
    internal static bool AsciiDecimal(string text)
    {
        var span = text.AsSpan().Trim();
        if (span.StartsWith("-"))
            span = span[1..];
        return span.Length > 0 && span.IndexOfAnyExceptInRange('0', '9') < 0;
    }

    /// <summary>
    /// True when get_resource_key hashes the whole text on Windows and on macOS: it has no <c>.</c>, no <c>/</c>, no
    /// <c>\</c>, and no <c>:</c> as its second character (a drive for <c>ntpath</c>).
    /// </summary>
    internal static bool PlainName(string text) =>
        text.AsSpan().IndexOfAny('.', '/', '\\') < 0 && !(text.Length >= 2 && text[1] == ':');

    /// <summary>The white space that Python strips around a number and that the rules take: ASCII only.</summary>
    internal static readonly char[] Space = [' ', '\t', '\n', '\r', '\v', '\f'];

    /// <summary>The value of a Boolean text that the game reads, or null when it does not read it.</summary>
    internal static bool? Boolean(string text) => text.ToLowerInvariant() switch
    {
        "true" or "t" => true,
        "false" or "f" => false,
        _ => null,
    };

    /// <summary>True for a decimal integer that both <c>int(text)</c> and <c>int(text, 0)</c> read, with the same value.</summary>
    internal static bool Integer(string text) => Decimal(text.AsSpan().Trim(Space));

    /// <summary>True for an integer that <c>int(text, 0)</c> reads: <see cref="Integer"/>, or <c>0x</c> hex with an optional <c>-</c>.</summary>
    internal static bool IntegerBase0(string text)
    {
        var span = text.AsSpan().Trim(Space);
        if (Decimal(span))
            return true;
        if (span.StartsWith("-"))
            span = span[1..];
        return span.Length > 2 && span[0] == '0' && span[1] is 'x' or 'X' && All(span[2..], char.IsAsciiHexDigit);
    }

    /// <summary>
    /// True for a decimal number that <c>float(text)</c> reads: an optional sign, digits with an optional decimal point
    /// (at least one digit), and an optional exponent, with ASCII white space around it.
    /// </summary>
    internal static bool Float(string text)
    {
        var span = text.AsSpan().Trim(Space);
        if (span.Length > 0 && span[0] is '+' or '-')
            span = span[1..];
        int exponent = span.IndexOfAny('e', 'E');
        var mantissa = exponent < 0 ? span : span[..exponent];
        int point = mantissa.IndexOf('.');
        var whole = point < 0 ? mantissa : mantissa[..point];
        var fraction = point < 0 ? [] : mantissa[(point + 1)..];
        if (whole.Length + fraction.Length == 0 || !All(whole, char.IsAsciiDigit) || !All(fraction, char.IsAsciiDigit))
            return false;
        if (exponent < 0)
            return true;
        var power = span[(exponent + 1)..];
        if (power.Length > 0 && power[0] is '+' or '-')
            power = power[1..];
        return power.Length > 0 && All(power, char.IsAsciiDigit);
    }

    private static bool Decimal(ReadOnlySpan<char> span)
    {
        if (span.StartsWith("-"))
            span = span[1..];
        return span.Length > 0 && All(span, char.IsAsciiDigit) && (span[0] != '0' || span.Length == 1);
    }

    private static bool All(ReadOnlySpan<char> span, Func<char, bool> test)
    {
        foreach (char c in span)
        {
            if (!test(c))
                return false;
        }

        return true;
    }
}
