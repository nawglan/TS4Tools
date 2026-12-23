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

/// <summary>A difference that the update does not write.</summary>
/// <param name="Finding">The difference that the check found.</param>
/// <param name="Reason">Why the update does not write it.</param>
public sealed record SimDataRefusedCell(SimDataCellFinding Finding, string Reason);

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

    /// <summary>The key of the SimData, when it is known.</summary>
    public ResourceKey? SimDataKey { get; }

    /// <summary>The name of the tuning in messages, when one paired with the SimData.</summary>
    public string? TuningSource { get; internal set; }

    /// <summary>The name of the tuning instance (or module class) of the first instance of the SimData that paired.</summary>
    public string? TuningName { get; internal set; }

    /// <summary>What the update did.</summary>
    public SimDataUpdateOutcome Outcome { get; internal set; }

    /// <summary>For <see cref="SimDataUpdateOutcome.Error"/>, the reason; else null.</summary>
    public string? Error { get; internal set; }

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
            TuningName = done.TuningName,
            TuningSource = done.TuningSource,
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
/// <c>UInt64</c> column, when the tuning gives a number), a <c>Single</c>, a <c>String</c> or <c>HashedString</c>, a
/// localization key, and the name of the instance. A value in a list item is written when the check paired each item
/// with the item in the same place.</para>
/// <para>What it refuses, each with a reason: a list with another number of items, list items that no order makes
/// agree, the option of a variant, a resource key, a reference that the tuning gives as a name (the SimData can hold
/// its hash with or without the high bit), a number outside the range of its column, a part of a vector of floats, a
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
/// <para>Nothing of this was checked in the game: the update makes the SimData agree with the tuning by the rule of
/// the check, not by what the game reads.</para>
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
            string? reason = Classify(cell, out string newText);
            object? target = cell.Value ?? (object?)cell.Instance;
            if (reason is null && (target is null || !targets.Add(target)))
                reason = "the check found two differences in this value";
            if (reason is null)
            {
                long added = EscapedSize(newText);
                if (xmlSize + added > MaxEditedXmlBytes)
                {
                    reason = string.Create(CultureInfo.InvariantCulture,
                        $"the new value has {added:N0} bytes of XML, and the XML form of the SimData would pass the limit of {MaxEditedXmlBytes:N0} bytes");
                }
                else
                {
                    xmlSize += added;
                }
            }
            if (reason is null)
            {
                plan.Add((cell, newText));
                planIndex.Add(i);
            }
            else
                refused.Add((i, new SimDataRefusedCell(cell.Finding, reason)));
        }

        if (plan.Count > 0 && !TryExact(originalXml, binary, out string? exactReason))
        {
            // A write would change bytes outside the written cells, so the whole SimData is refused.
            string reason = $"the XML form of this SimData does not give back the same bytes, so a write would change other bytes too: {exactReason}";
            for (int i = 0; i < plan.Count; i++)
                refused.Add((planIndex[i], new SimDataRefusedCell(plan[i].Cell.Finding, reason)));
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

    /// <summary>
    /// The text that the update writes for a difference, or the reason why it does not write it. The text has the form
    /// that <see cref="SimDataXml.ToXml"/> writes for the column type, so that the new data shows the same text.
    /// </summary>
    private static string? Classify(SimDataDifferCell cell, out string newText)
    {
        newText = string.Empty;
        var finding = cell.Finding;
        switch (finding.Type)
        {
            case "instance name":
                return InstanceName(cell, out newText);
            case "Vector length":
                return $"the list has {finding.SimDataValue} and the tuning {finding.TuningValue}: the update does not add or remove items";
            case "Vector items":
                return "the items of the list differ, and no order of them agrees with the tuning: the update does not choose which item to change";
            case "Variant choice":
                return "the tuning chooses another option of the variant: the update does not change an option";
            case "ResourceKey":
                return "the update does not write a resource key";
        }

        if (cell.Component >= 0)
            return "the value is a part of a vector of floats: the update does not write vectors of floats";
        if (cell.InMovedList)
        {
            return "the value is in a list whose items the check paired with items in other places: a write could make "
                + "the list a list in another order";
        }

        if (cell.Value is not { Kind: SimDataValueKind.Text, Element: not null, Type: { } type }
            || cell.Tuning is not { Kind: TuningNodeKind.Text } tuning)
        {
            return $"the update does not write a value of the kind '{finding.Type}'";
        }

        string raw = tuning.Text ?? string.Empty;
        string text = raw.Trim();
        switch (type)
        {
            case SimDataType.Boolean:
                switch (text.ToLowerInvariant())
                {
                    case "true" or "1":
                        newText = "1";
                        return null;
                    case "false" or "0":
                        newText = "0";
                        return null;
                    default:
                        return $"the update cannot read '{TuningXml.Cut(raw)}' as a Boolean";
                }

            case SimDataType.LocalizationKey:
                if (!SimDataTuningCheck.TryInteger(text, out var key))
                    return $"the update cannot read '{TuningXml.Cut(raw)}' as a localization key";
                return Integer(key, 32, signed: false, type, text, out newText, hex: true);
            case SimDataType.Int8 or SimDataType.Int16 or SimDataType.Int32 or SimDataType.Int64:
            case SimDataType.UInt8 or SimDataType.UInt16 or SimDataType.UInt32 or SimDataType.UInt64 or SimDataType.TableSetReference:
            {
                bool signed = type is SimDataType.Int8 or SimDataType.Int16 or SimDataType.Int32 or SimDataType.Int64;
                int bits = SimDataTypes.Size(type) * 8;
                if (text is "True" or "False")
                    return Integer(text == "True" ? 1 : 0, bits, signed, type, text, out newText, hex: false);
                if (SimDataTuningCheck.TryInteger(text, out var number))
                    return Integer(number, bits, signed, type, text, out newText, hex: false);
                if (type is SimDataType.TableSetReference or SimDataType.UInt64)
                {
                    return "the tuning gives the reference as a name, and the SimData can hold its hash with or without "
                        + "the high bit: the update does not guess which one";
                }

                return $"the update cannot read '{TuningXml.Cut(raw)}' as a number";
            }

            case SimDataType.Single:
            {
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                    return $"the update cannot read '{TuningXml.Cut(raw)}' as a number";
                float single = (float)number;
                if (float.IsInfinity(single) && !double.IsInfinity(number))
                    return $"the number {TuningXml.Cut(text)} does not fit in a 32-bit float";
                newText = single.ToString("R", CultureInfo.InvariantCulture);
                return null;
            }

            case SimDataType.String or SimDataType.HashedString:
                // The text as the tuning holds it: the check agrees with it, and the game reads it from the tuning so.
                newText = raw;
                return null;
            default:
                return $"the update does not write a value of the type {type}";
        }
    }

    /// <summary>
    /// The text of an integer in a column of <paramref name="bits"/> bits, or the reason why the column cannot hold it.
    /// The check takes a value as agreeing when it has the same low bits and is in the range of a signed or an unsigned
    /// column of that width (-1 agrees with 4294967295 in a 32-bit column), so the same range is allowed here.
    /// </summary>
    private static string? Integer(Int128 value, int bits, bool signed, SimDataType type, string text, out string newText,
        bool hex)
    {
        newText = string.Empty;
        Int128 low = -(Int128.One << (bits - 1)), high = Int128.One << bits;
        if (value < low || value >= high)
            return $"the number {TuningXml.Cut(text)} is outside the range of the column ({type})";
        Int128 stored = value & (high - 1);
        if (signed && stored >= (Int128.One << (bits - 1)))
            stored -= high;
        newText = hex
            ? "0x" + ((uint)stored).ToString("X8", CultureInfo.InvariantCulture)
            : stored.ToString(CultureInfo.InvariantCulture);
        return null;
    }

    /// <summary>The name of the tuning as the new name of the instance, or the reason why it cannot be written.</summary>
    private static string? InstanceName(SimDataDifferCell cell, out string newText)
    {
        newText = cell.Finding.TuningValue ?? string.Empty;
        if (cell.Instance?.Element is null || cell.Finding.TuningValue is null)
            return "the update does not find the instance of the name";
        if (Encoding.UTF8.GetByteCount(newText) > SimDataDecoder.MaxNameBytes)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the name of the tuning has more than {SimDataDecoder.MaxNameBytes:N0} bytes, the most that a SimData name holds");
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
