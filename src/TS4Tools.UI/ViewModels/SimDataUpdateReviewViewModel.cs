using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// One SimData in the review of an update from tuning (<see cref="SimDataUpdateReviewViewModel"/>): the dry run of the
/// update and the name of the SimData.
/// </summary>
/// <remarks>No legacy counterpart: s4pe does not compare a tuning with its SimData (GitHub issue 295, step 4).</remarks>
public sealed class SimDataReviewItem
{
    internal SimDataReviewItem(SimDataUpdateResult result, ResourceKey key, string name)
    {
        Result = result;
        Key = key;
        Name = name;
    }

    /// <summary>The dry run of the update of this SimData (with partial writes allowed, see the remarks of the review).</summary>
    public SimDataUpdateResult Result { get; }

    /// <summary>The key of the SimData.</summary>
    public ResourceKey Key { get; }

    /// <summary>The name of the SimData in the review: the name of its tuning, else of its row, else its key.</summary>
    public string Name { get; }

    /// <summary>Whether the update refuses at least one difference of this SimData.</summary>
    public bool HasRefused => Result.Refused.Count > 0;

    /// <summary>
    /// Whether Update writes this SimData: the dry run made new data, and either nothing is refused or the user chose
    /// to write the other values of a SimData with a refused value.
    /// </summary>
    /// <param name="writeOtherValues">The checkbox of the review.</param>
    public bool IsWritten(bool writeOtherValues) => Result.NewData != null && (writeOtherValues || !HasRefused);
}

/// <summary>The kind of a line of the review, for its style.</summary>
public enum SimDataReviewLineKind
{
    /// <summary>The first line of one SimData: its name, key and what Update does with it.</summary>
    Header,

    /// <summary>A value that Update writes.</summary>
    Write,

    /// <summary>A value that the update could write, but that Update does not write (a refused value stops it).</summary>
    NotWritten,

    /// <summary>A value that the update refuses, with the reason.</summary>
    Refused,

    /// <summary>A warning of the check or of the pairing.</summary>
    Warning,

    /// <summary>An error: the SimData or its tuning cannot be read, or the update failed.</summary>
    Error,
}

/// <summary>One line of the review.</summary>
/// <param name="Text">The text.</param>
/// <param name="Kind">The kind of the line.</param>
public sealed record SimDataReviewLine(string Text, SimDataReviewLineKind Kind)
{
    /// <summary>Whether the line is the first line of a SimData.</summary>
    public bool IsHeader => Kind == SimDataReviewLineKind.Header;
}

/// <summary>
/// The review of an update of SimData from tuning: for each SimData, the values to write (old value and new value), the
/// refused values with the reason, the warnings and the errors. Update and Cancel close it. Cancel is the default.
/// </summary>
/// <remarks>
/// <para>No legacy counterpart: s4pe does not compare a tuning with its SimData. The rules come from GitHub issue 295,
/// step 4, and from the update of the command line (<c>ts4tools simdata update</c>, DECISIONS.md D-0007).</para>
/// <para>By default a SimData with a refused value is not written at all, as in the command line. The checkbox
/// <see cref="WriteOtherValues"/> gives the partial update of <c>--partial</c> for each SimData. The dry run is one run
/// with <see cref="SimDataUpdateOptions.AllowPartial"/>: its <see cref="SimDataUpdateResult.NewData"/> holds the
/// partial data, and the review writes it only when the box is on or nothing of that SimData is refused. With no
/// refusal, a partial run and a run that is all or nothing give the same data.</para>
/// <para>A planned difference from the command line: the review writes each SimData on its own. A SimData that cannot
/// be written (a refused value with the box off, an error, a change since the review) does not stop the others. The
/// command line writes nothing when one SimData of the run cannot be written. The user sees the full list here before
/// the choice, and the text of the dialog says so.</para>
/// </remarks>
public sealed partial class SimDataUpdateReviewViewModel : ViewModelBase
{
    private readonly bool _readOnly;

    /// <summary>Makes the review.</summary>
    /// <param name="items">The SimData with a difference or an error, in the order of the package.</param>
    /// <param name="readOnly">Whether the package is open read-only: then Update is disabled.</param>
    public SimDataUpdateReviewViewModel(IReadOnlyList<SimDataReviewItem> items, bool readOnly)
    {
        ArgumentNullException.ThrowIfNull(items);
        Items = items;
        _readOnly = readOnly;
        HasRefusedValues = items.Any(i => i.HasRefused);
        Rebuild();
    }

    /// <summary>The text at the top of the dialog.</summary>
    public const string Introduction =
        "The tuning of these SimData resources holds other values than the SimData. Update writes the values of the " +
        "tuning into the SimData. A mod author can change a SimData on purpose, so write only what you mean to change. " +
        "A SimData with a refused value is not written at all, unless you choose the option below. Each SimData is " +
        "written on its own: a SimData that cannot be written does not stop the others.";

    /// <summary>The text of the checkbox.</summary>
    public const string WriteOtherValuesText = "Also write the other values of a SimData that has a refused value";

    /// <summary>The SimData of the review.</summary>
    public IReadOnlyList<SimDataReviewItem> Items { get; }

    /// <summary>Whether a SimData of the review has a refused value: the checkbox is shown only then.</summary>
    public bool HasRefusedValues { get; }

    /// <summary>The lines of the list. They change with <see cref="WriteOtherValues"/>.</summary>
    public ObservableCollection<SimDataReviewLine> Lines { get; } = [];

    /// <summary>
    /// Also write the other values of a SimData that has a refused value (the partial update). Off by default.
    /// </summary>
    [ObservableProperty]
    private bool _writeOtherValues;

    /// <summary>What Update writes, or why nothing can be written.</summary>
    [ObservableProperty]
    private string _summary = string.Empty;

    /// <summary>Whether Update can write at least one SimData.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UpdateCommand))]
    private bool _canUpdate;

    /// <summary>Raised when the dialog must close: true for Update, false for Cancel.</summary>
    public event EventHandler<bool>? CloseRequested;

    /// <summary>The SimData that Update writes, with the current value of the checkbox.</summary>
    public IEnumerable<SimDataReviewItem> ItemsToWrite => _readOnly ? [] : Items.Where(i => i.IsWritten(WriteOtherValues));

    partial void OnWriteOtherValuesChanged(bool value) => Rebuild();

    [RelayCommand(CanExecute = nameof(CanUpdate))]
    private void Update() => CloseRequested?.Invoke(this, true);

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(this, false);

    private void Rebuild()
    {
        Lines.Clear();
        foreach (var item in Items)
        {
            foreach (var line in LinesOf(item, WriteOtherValues))
                Lines.Add(line);
        }

        var written = ItemsToWrite.ToList();
        int values = written.Sum(i => i.Result.Updated.Count);
        CanUpdate = written.Count > 0;
        Summary = written.Count > 0
            ? $"Update writes {Count(values, "value")} into {Count(written.Count, "SimData resource")}."
            : _readOnly
                ? "Nothing can be written: the package is open read-only."
                : !WriteOtherValues && Items.Any(i => i.HasRefused && i.Result.NewData != null)
                    ? "Nothing can be written now: each SimData with values to write also has a refused value. Choose the option above to write the other values."
                    : "Nothing can be written: the update refuses each difference, or it failed.";
    }

    /// <summary>The lines of one SimData.</summary>
    internal static IEnumerable<SimDataReviewLine> LinesOf(SimDataReviewItem item, bool writeOtherValues)
    {
        var result = item.Result;
        bool written = item.IsWritten(writeOtherValues);
        string state = result.Outcome == SimDataUpdateOutcome.Error
            ? "not written: the update failed"
            : written
                ? item.HasRefused
                    ? $"{Count(result.Updated.Count, "value")} to write, {Count(result.Refused.Count, "value")} refused"
                    : $"{Count(result.Updated.Count, "value")} to write"
                : result.Updated.Count > 0
                    ? $"nothing is written, because {Count(result.Refused.Count, "value")} {(result.Refused.Count == 1 ? "is" : "are")} refused"
                    : "nothing can be written: each difference is refused";
        yield return new SimDataReviewLine($"{item.Name} ({KeyText(item.Key)}): {state}", SimDataReviewLineKind.Header);

        if (result.Error is { } error)
            yield return new SimDataReviewLine("    Error: " + Printable(ErrorText.Redact(error)), SimDataReviewLineKind.Error);
        foreach (var cell in result.Updated)
        {
            var f = cell.Finding;
            string text = $"{NameOf(f)} {PathOf(f)}: {Printable(cell.OldValue)} -> {Printable(cell.NewValue)}";
            yield return written
                ? new SimDataReviewLine("    Write " + text, SimDataReviewLineKind.Write)
                : new SimDataReviewLine("    Not written " + text, SimDataReviewLineKind.NotWritten);
        }

        foreach (var cell in result.Refused)
        {
            var f = cell.Finding;
            yield return new SimDataReviewLine(
                $"    Refused {NameOf(f)} {PathOf(f)} ({RefusalCode(cell.ReasonCode)}): {Printable(cell.Reason)}. Tuning: {Printable(f.TuningValue ?? "(none)")}. SimData: {Printable(f.SimDataValue ?? "(none)")}",
                SimDataReviewLineKind.Refused);
        }

        foreach (var warning in result.Warnings)
            yield return new SimDataReviewLine("    Warning: " + Printable(ErrorText.Redact(warning)), SimDataReviewLineKind.Warning);
    }

    /// <summary>The key of a resource as the review and the status show it.</summary>
    internal static string KeyText(ResourceKey key) =>
        string.Create(CultureInfo.InvariantCulture, $"{key.ResourceType:X8}:{key.ResourceGroup:X8}:{key.Instance:X16}");

    /// <summary>"1 value", "3 values".</summary>
    internal static string Count(int count, string noun) =>
        string.Create(CultureInfo.InvariantCulture, $"{count:N0} {noun}{(count == 1 ? string.Empty : "s")}");

    private static string NameOf(SimDataCellFinding finding) => Printable(finding.TuningName ?? finding.InstanceName);

    /// <summary>The path of a cell, as the command line shows it: "(instance)" for the name of the instance.</summary>
    private static string PathOf(SimDataCellFinding finding) => finding.Path.Length == 0 ? "(instance)" : Printable(finding.Path);

    /// <summary>
    /// The code of a refusal reason, as <c>ts4tools simdata update</c> prints it (SimDataUpdateCommand.RefusalName in
    /// TS4Tools.Cli, which this project does not reference). The codes are a contract of the command line, and the
    /// review shows the same code, so that a user can look it up in docs/agent-guide.md, "simdata update". A test
    /// makes sure that each member has a code.
    /// </summary>
    internal static string RefusalCode(SimDataRefusalReason reason) => reason switch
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

    /// <summary>
    /// A text of a file on one line: a line break, a tab or another control character is written as an escape
    /// (<c>\n</c>, <c>\t</c>, <c>\u0001</c>), and a backslash as <c>\\</c>, so that two texts cannot look the same.
    /// </summary>
    internal static string Printable(string text)
    {
        if (!text.Any(c => char.IsControl(c) || c == '\\')) return text;
        var builder = new StringBuilder(text.Length + 8);
        foreach (char c in text)
        {
            switch (c)
            {
                case '\\': builder.Append(@"\\"); break;
                case '\n': builder.Append(@"\n"); break;
                case '\r': builder.Append(@"\r"); break;
                case '\t': builder.Append(@"\t"); break;
                default:
                    if (char.IsControl(c)) builder.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}");
                    else builder.Append(c);
                    break;
            }
        }
        return builder.ToString();
    }
}
