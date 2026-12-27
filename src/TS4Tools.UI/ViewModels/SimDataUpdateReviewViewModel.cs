using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.UI.Services;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// One SimData in the review of an update from tuning (<see cref="SimDataUpdateReviewViewModel"/>): the dry run of the
/// update and the name of the SimData.
/// </summary>
/// <remarks>No legacy counterpart: s4pe does not compare a tuning with its SimData (GitHub issue 295, step 4).</remarks>
public sealed class SimDataReviewItem
{
    internal SimDataReviewItem(SimDataUpdateResult result, IResourceIndexEntry entry, string name, int place = 1,
        int sameKey = 1)
    {
        Result = result;
        Entry = entry;
        Key = entry.Key;
        Name = name;
        Place = place;
        SameKey = sameKey;
    }

    /// <summary>The dry run of the update of this SimData (with partial writes allowed, see the remarks of the review).</summary>
    public SimDataUpdateResult Result { get; }

    /// <summary>
    /// The index entry of the SimData that the dry run read. A package can hold two live SimData with one key: the
    /// update writes into this entry, not into the first entry with the key.
    /// </summary>
    public IResourceIndexEntry Entry { get; }

    /// <summary>The key of the SimData.</summary>
    public ResourceKey Key { get; }

    /// <summary>The place of the SimData among the live SimData of the package with its key, in index order, from 1.</summary>
    public int Place { get; }

    /// <summary>The number of live SimData of the package with its key (1 when the key is unique).</summary>
    public int SameKey { get; }

    /// <summary>The name of the SimData in the review: the name of its tuning, else of its row, else its key.</summary>
    public string Name { get; }

    /// <summary>
    /// The place of the SimData among the SimData with its key, as the texts after the review show it ("2nd of 2 with
    /// this key"), or null when the key is unique (<see cref="SimDataUpdateReviewViewModel.PlaceText"/>).
    /// </summary>
    public string? PlaceText => SimDataUpdateReviewViewModel.PlaceText(Place, SameKey);

    /// <summary>
    /// The name of the SimData in a text after the review (the status, the list of failures): <see cref="Name"/>, with
    /// its place in parentheses when another live SimData has its key, so that two such SimData do not read as one.
    /// </summary>
    public string ShownName => PlaceText is { } place ? $"{Name} ({place})" : Name;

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

    /// <summary>
    /// A combined tuning or a module tuning file that cannot be read: an error of that resource, shown above the
    /// SimData.
    /// </summary>
    TuningError,

    /// <summary>
    /// A sentence about the review as a whole, shown above the SimData: for example why the notice of a SimData went
    /// that has no tuning now, which the review does not list (GitHub issue 373).
    /// </summary>
    Note,
}

/// <summary>One line of the review.</summary>
/// <param name="Text">The text.</param>
/// <param name="Kind">The kind of the line.</param>
public sealed record SimDataReviewLine(string Text, SimDataReviewLineKind Kind)
{
    /// <summary>
    /// Whether the line is the first line of a SimData, the line of a combined tuning or a module tuning file that
    /// cannot be read, or a note about the review as a whole: it is bold. The last two are lines of their own, not
    /// below a SimData.
    /// </summary>
    public bool IsHeader => Kind is SimDataReviewLineKind.Header or SimDataReviewLineKind.TuningError
        or SimDataReviewLineKind.Note;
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
    private readonly IReadOnlyList<SimDataReviewLine> _tuningErrors;
    private readonly IReadOnlyList<SimDataReviewLine> _notes;

    /// <summary>Makes the review.</summary>
    /// <param name="items">The SimData with a difference or an error, in the order of the package.</param>
    /// <param name="readOnly">Whether the package is open read-only: then Update is disabled.</param>
    /// <param name="tuningErrors">The lines of the combined tuning that cannot be read
    /// (<see cref="CombinedTuningErrorLine"/>), shown above the SimData; null for none. The lines of the module
    /// tuning files that cannot be read come from <paramref name="items"/> (<see cref="ModuleTuningErrorLine"/>),
    /// after these.</param>
    /// <param name="notes">The lines about the review as a whole (<see cref="SimDataReviewLineKind.Note"/>), shown
    /// after the lines of the tuning that cannot be read and above the SimData; null for none. A review that took over
    /// a check gives here why the notice of a SimData went that has no tuning now (GitHub issue 373).</param>
    public SimDataUpdateReviewViewModel(IReadOnlyList<SimDataReviewItem> items, bool readOnly,
        IReadOnlyList<SimDataReviewLine>? tuningErrors = null, IReadOnlyList<SimDataReviewLine>? notes = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        Items = items;
        _readOnly = readOnly;
        _tuningErrors = tuningErrors ?? [];
        _notes = notes ?? [];
        HasRefusedValues = items.Any(i => i.HasRefused);
        Introduction = IntroductionFor(HasRefusedValues);
        Rebuild();
    }

    /// <summary>
    /// The text at the top of the dialog. The first sentence holds also when the dialog lists only SimData whose
    /// update failed, and the sentence about the checkbox is there only when the checkbox is (a refused value). The
    /// checkbox is below this text.
    /// </summary>
    public string Introduction { get; }

    /// <summary>The text at the top of the dialog, with the sentence about the checkbox or without it.</summary>
    /// <param name="hasRefusedValues">Whether a SimData of the review has a refused value.</param>
    internal static string IntroductionFor(bool hasRefusedValues) =>
        "These SimData resources differ from their tuning, or could not be compared with it. Update writes the values " +
        "of the tuning into the SimData. A mod author can change a SimData on purpose, so write only what you mean to " +
        "change. " +
        (hasRefusedValues ? "A SimData with a refused value is not written at all, unless you choose the option below. " : string.Empty) +
        "Each SimData is written on its own: a SimData that cannot be written does not stop the others.";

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

    /// <summary>A failure of Copy, shown in the dialog; empty when there is none.</summary>
    [ObservableProperty]
    private string _clipboardMessage = string.Empty;

    /// <summary>Raised when the dialog must close: true for Update, false for Cancel.</summary>
    public event EventHandler<bool>? CloseRequested;

    /// <summary>
    /// The text that Copy puts on the clipboard: the summary, then each line of the list, in order, one on each line.
    /// The dialog is modal and the list is the only place with every refusal and error, so a user can paste it into
    /// an issue. The lines hide the profile folder as the rest of the application does (<see cref="ErrorText.Redact"/>).
    /// </summary>
    public string CopyText
    {
        get
        {
            var text = new StringBuilder();
            text.Append(Summary).Append(Environment.NewLine);
            foreach (var line in Lines)
                text.Append(line.Text).Append(Environment.NewLine);
            return text.ToString();
        }
    }

    /// <summary>Copy: puts <see cref="CopyText"/> on <paramref name="clipboard"/>.</summary>
    /// <remarks>
    /// A copy that cannot run (no clipboard, or the clipboard throws) sets <see cref="ClipboardMessage"/>, which the
    /// dialog shows: it must not close the dialog or crash the application (issue #257). No legacy counterpart.
    /// </remarks>
    public async Task CopyAsync(IClipboardService clipboard)
    {
        ArgumentNullException.ThrowIfNull(clipboard);
        var text = CopyText;
        ClipboardMessage = await ClipboardCall.TryAsync(() => clipboard.SetTextAsync(text)) is { } failure
            ? ClipboardCall.CopyFailed("The list", failure)
            : string.Empty;
    }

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
        foreach (var line in _tuningErrors)
            Lines.Add(line);
        foreach (var file in UnreadModuleTuningOf(Items))
            Lines.Add(ModuleTuningErrorLine(file));
        foreach (var line in _notes)
            Lines.Add(line);
        foreach (var item in Items)
        {
            foreach (var line in LinesOf(item, WriteOtherValues, _readOnly))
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
    /// <param name="item">The SimData.</param>
    /// <param name="writeOtherValues">The checkbox of the review.</param>
    /// <param name="readOnly">Whether the package is open read-only: then nothing is written.</param>
    internal static IEnumerable<SimDataReviewLine> LinesOf(SimDataReviewItem item, bool writeOtherValues, bool readOnly)
    {
        var result = item.Result;
        bool written = !readOnly && item.IsWritten(writeOtherValues);
        string state = result.Outcome == SimDataUpdateOutcome.Error
            ? "not written: the update failed"
            : written
                ? item.HasRefused
                    ? $"{Count(result.Updated.Count, "value")} to write, {Count(result.Refused.Count, "value")} refused"
                    : $"{Count(result.Updated.Count, "value")} to write"
                : readOnly && result.Updated.Count > 0
                    ? "nothing is written, because the package is open read-only"
                    : result.Updated.Count > 0
                        ? $"nothing is written, because {Count(result.Refused.Count, "value")} {(result.Refused.Count == 1 ? "is" : "are")} refused"
                        : "nothing can be written: each difference is refused";
        string place = item.PlaceText is { } placeText ? ", " + placeText : string.Empty;
        yield return new SimDataReviewLine($"{item.Name} ({KeyText(item.Key)}{place}): {state}", SimDataReviewLineKind.Header);

        // The reason of each module tuning file that cannot be read is in the line of that file (ModuleTuningErrorLine).
        if ((result.UnreadModuleTuning.Count > 0 ? SimDataUnreadModuleTuning.ShortErrorOf(result.UnreadModuleTuning) : result.Error) is { } error)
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
                $"    Refused {NameOf(f)} {PathOf(f)} ({SimDataRefusal.Code(cell.ReasonCode)}): {Printable(cell.Reason)}. Tuning: {Printable(f.TuningValue ?? "(none)")}. SimData: {Printable(f.SimDataValue ?? "(none)")}",
                SimDataReviewLineKind.Refused);
        }

        foreach (var warning in result.Warnings)
            yield return new SimDataReviewLine("    Warning: " + Printable(ErrorText.Redact(warning)), SimDataReviewLineKind.Warning);
    }

    /// <summary>
    /// The line of a combined tuning that cannot be read. The error of the library has the key of the combined tuning
    /// and no SimData, so it is no SimData of the review.
    /// </summary>
    internal static SimDataReviewLine CombinedTuningErrorLine(ResourceKey key, string? error) =>
        new($"Combined tuning {KeyText(key)} was not used: {WithoutFinalPeriod(Printable(ErrorText.Redact(error ?? "it cannot be read")))}",
            SimDataReviewLineKind.TuningError);

    /// <summary>
    /// The module tuning files that cannot be read and that give their error to a SimData of
    /// <paramref name="items"/>, each one time, in the order of the first SimData that has it.
    /// </summary>
    internal static IEnumerable<SimDataUnreadModuleTuning> UnreadModuleTuningOf(IEnumerable<SimDataReviewItem> items)
    {
        var seen = new SimDataUnreadModuleTuningSet();
        return items.SelectMany(i => seen.AddNew(i.Result.UnreadModuleTuning));
    }

    /// <summary>
    /// The line of a module tuning file that cannot be read, with the reason. It is shown one time above the SimData,
    /// and each SimData whose class can be in the file names the file only (<see cref="LinesOf"/>): one file can give
    /// its error to every module SimData of a package, and the same long reason under each one hides the other lines
    /// (GitHub issue 365). The command line does the same. No legacy counterpart.
    /// </summary>
    internal static SimDataReviewLine ModuleTuningErrorLine(SimDataUnreadModuleTuning file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return new(Printable(ErrorText.Redact(ModuleTuningErrorText(file))), SimDataReviewLineKind.TuningError);
    }

    /// <summary>
    /// The text of <see cref="ModuleTuningErrorLine"/> as it is, with no final period: the caller hides the profile
    /// folder and makes it printable.
    /// </summary>
    internal static string ModuleTuningErrorText(SimDataUnreadModuleTuning file) =>
        $"Module tuning {file.Source} was not read, so its classes are not known: {WithoutFinalPeriod(file.Reason)}";

    /// <summary>
    /// <paramref name="text"/> without white space and one period at its end, so that an error text of the library
    /// can go into a sentence that adds its own period or more text. An ellipsis ("...") stays.
    /// </summary>
    internal static string WithoutFinalPeriod(string text)
    {
        var trimmed = text.TrimEnd();
        if (trimmed.EndsWith('.') && !trimmed.EndsWith("..", StringComparison.Ordinal)) trimmed = trimmed[..^1].TrimEnd();
        return trimmed;
    }

    /// <summary>
    /// The place of a SimData among the live SimData with its key ("2nd of 2 with this key"), or null when no other
    /// live SimData has its key. The one text of the place: the review, the status and the list of failures use it.
    /// </summary>
    /// <param name="place">The place, from 1.</param>
    /// <param name="sameKey">The number of live SimData with the key.</param>
    internal static string? PlaceText(int place, int sameKey) =>
        sameKey > 1 ? string.Create(CultureInfo.InvariantCulture, $"{Ordinal(place)} of {sameKey} with this key") : null;

    /// <summary>"1st", "2nd", "3rd", "4th", "11th", "21st".</summary>
    internal static string Ordinal(int number)
    {
        string suffix = (number % 100) is 11 or 12 or 13
            ? "th"
            : (number % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return string.Create(CultureInfo.InvariantCulture, $"{number:N0}{suffix}");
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
