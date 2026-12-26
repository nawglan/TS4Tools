using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.UI.Services;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The list of the SimData whose update failed, each with its reason, shown after the writes of a review of an
/// update of SimData from tuning (GitHub issue 347, point 1). Copy puts the list on the clipboard, Close closes it.
/// </summary>
/// <remarks>
/// <para>No legacy counterpart: s4pe does not compare a tuning with its SimData. The status after Update names only the
/// first failure, and a new run of the command makes a new review, which cannot show a reason such as "changed since
/// the review". So this dialog is the only place with every reason. A SimData that is not written because a value is
/// refused is no failure: the review showed it with its reason, the status counts it, and it is not in this
/// list.</para>
/// <para>The dialog shows only text: the lines are made before it opens, and nothing reads the package or the review
/// after it closes, so a close of the package while it is open changes nothing.</para>
/// </remarks>
public sealed partial class SimDataUpdateFailuresViewModel : ViewModelBase
{
    /// <summary>Makes the list.</summary>
    /// <param name="lines">One line for each SimData whose update failed: its name, a colon and the reason. The
    /// caller makes each reason printable and hides the profile folder, as the review does.</param>
    /// <param name="stopped">Whether the user pressed Stop before the writes ended.</param>
    /// <param name="failedInReview">How many of the lines are of a SimData whose update failed in the review
    /// already (its dry run gave an error); the others failed after it. The reason of each such line starts with
    /// <see cref="FailedInReviewMark"/>.</param>
    public SimDataUpdateFailuresViewModel(IReadOnlyList<string> lines, bool stopped, int failedInReview = 0)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentOutOfRangeException.ThrowIfNegative(failedInReview);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(failedInReview, lines.Count);
        Lines = lines;
        Introduction = IntroductionFor(lines.Count, stopped, failedInReview);
    }

    /// <summary>The text at the top of the dialog.</summary>
    public string Introduction { get; }

    /// <summary>The text at the top of the dialog for <paramref name="count"/> SimData.</summary>
    /// <param name="count">The number of SimData whose update failed.</param>
    /// <param name="stopped">Whether the user pressed Stop before the writes ended.</param>
    /// <param name="failedInReview">How many of them failed in the review already.</param>
    /// <remarks>
    /// The end of the text is what the user does next, and it depends on when a SimData failed. After the review (it
    /// changed since the review, it waited at Stop, its write failed): a new run of the command makes a new review,
    /// which can write it (<see cref="NextStep"/>). In the review (the dry run gave an error, which the review
    /// showed): a new run gives the same error while its cause is there (<see cref="FailedInReviewStep"/>), so the
    /// text must not send the user to a new run for it.
    /// </remarks>
    internal static string IntroductionFor(int count, bool stopped, int failedInReview = 0) =>
        (stopped ? "The update was stopped. " : string.Empty)
        + (count == 1
            ? "The update of 1 SimData resource failed, and it was not written. The reason is after its name."
            : string.Create(CultureInfo.InvariantCulture, $"The update of {count:N0} SimData resources failed, and they were not written. The reason of each is after its name."))
        + (failedInReview < count ? NextStep : string.Empty)
        + (failedInReview > 0 ? FailedInReviewStep : string.Empty);

    /// <summary>The next step for a SimData that failed after the review.</summary>
    internal const string NextStep = " To try again, run Tools > Update SimData from Tuning: it makes a new review of the data as it is now.";

    /// <summary>
    /// The start of the reason of a SimData whose update failed in the review already (its dry run gave an error). It
    /// marks the lines that <see cref="FailedInReviewStep"/> is about: both kinds can be in one list, and a reason
    /// such as "cannot be read" has the same form in both.
    /// </summary>
    internal const string FailedInReviewMark = "failed in the review";

    /// <summary>
    /// The end of the reason of a SimData that names only the module tuning that cannot be read: the reason of each
    /// of those files is in the line of the first SimData with that error, which is earlier in the list (GitHub
    /// issue 365).
    /// </summary>
    internal const string ReasonAboveNote = " (the reason is with the first SimData of that module tuning above)";

    /// <summary>The next step for a SimData whose update failed in the review already.</summary>
    internal const string FailedInReviewStep = " A line with \"" + FailedInReviewMark + "\" fails again in a new review until the cause that it names is gone.";

    /// <summary>The lines of the list, one for each SimData whose update failed.</summary>
    public IReadOnlyList<string> Lines { get; }

    /// <summary>A failure of Copy, shown in the dialog; empty when there is none.</summary>
    [ObservableProperty]
    private string _clipboardMessage = string.Empty;

    /// <summary>Raised when the dialog must close.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>
    /// The text that Copy puts on the clipboard: the introduction, then each line of the list, in order, one on each
    /// line, as the review does (<see cref="SimDataUpdateReviewViewModel.CopyText"/>).
    /// </summary>
    public string CopyText
    {
        get
        {
            var text = new StringBuilder();
            text.Append(Introduction).Append(Environment.NewLine);
            foreach (var line in Lines)
                text.Append(line).Append(Environment.NewLine);
            return text.ToString();
        }
    }

    /// <summary>Copy: puts <see cref="CopyText"/> on <paramref name="clipboard"/>.</summary>
    /// <remarks>
    /// A copy that cannot run sets <see cref="ClipboardMessage"/>, which the dialog shows: it must not close the dialog
    /// or crash the application (issue #257), as in <see cref="SimDataUpdateReviewViewModel.CopyAsync"/>.
    /// </remarks>
    public async Task CopyAsync(IClipboardService clipboard)
    {
        ArgumentNullException.ThrowIfNull(clipboard);
        var text = CopyText;
        ClipboardMessage = await ClipboardCall.TryAsync(() => clipboard.SetTextAsync(text)) is { } failure
            ? ClipboardCall.CopyFailed("The list", failure)
            : string.Empty;
    }

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
