namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The failure report of Export to Folder: the limits of the failure log, the log itself, how the export ended, the
/// result of one export, its status text, and the texts of the failure dialog and of its Copy List. Nothing here
/// reads the state of <see cref="MainWindowViewModel"/> or touches the file system; the export loop and the dialogs
/// stay in the view model (MainWindowViewModel.ResourceOps.cs).
/// </summary>
/// <remarks>Not in legacy: an exception ends ExportBatch (legacy_references/Sims4Tools/s4pe/MainForm.cs lines
/// 1796-1864). Added for GitHub issues 169 and 198, and moved out of the view model for GitHub issue 201.</remarks>
internal static class ExportFailureReport
{
    /// <summary>Export to Folder stops after this many failures in a row with the same cause (GitHub issue 169).</summary>
    internal const int ExportFailureStreakLimit = 5;

    /// <summary>The number of failed files that the failure dialog of Export to Folder lists by name.</summary>
    internal const int ExportFailuresListed = 10;

    /// <summary>
    /// The number of failed files that Export to Folder keeps, with their cause, for Copy List in its failure dialog
    /// (GitHub issue 198). A batch can hold 100,000 files, so the list has a limit.
    /// </summary>
    internal const int ExportFailuresKept = 1000;

    /// <summary>What a failed write of Export to Folder can have left in the folder.</summary>
    internal enum ExportLeftover
    {
        /// <summary>Nothing to note: the file was not written, or the partial file was deleted.</summary>
        None,

        /// <summary>The write failed on a file that was there before, which may now hold part of the new data.</summary>
        ExistedBefore,

        /// <summary>
        /// The write failed on a file that the export created, and the partial file could not be deleted.
        /// </summary>
        PartialFile,
    }

    /// <summary>One file that Export to Folder could not write.</summary>
    /// <param name="FileName">The file name, without the folder.</param>
    /// <param name="Cause">The error text, redacted.</param>
    /// <param name="Leftover">What the failed write left in the folder.</param>
    internal readonly record struct ExportFailure(string FileName, string Cause, ExportLeftover Leftover);

    /// <summary>
    /// The files that Export to Folder could not write: how many, the first <see cref="ExportFailuresKept"/> with
    /// their cause, and the run of failures in a row with the same cause that stops the export (GitHub issue 169).
    /// The dialog lists the first <see cref="ExportFailuresListed"/>; Copy List copies the kept ones (GitHub issue 198).
    /// </summary>
    /// <remarks>Not in legacy: an exception ends ExportBatch (legacy_references/Sims4Tools/s4pe/MainForm.cs lines
    /// 1796-1864). The type does no file-system access.</remarks>
    internal sealed class ExportFailureLog
    {
        /// <summary>Windows ERROR_SHARING_VIOLATION as an HResult: another program holds the file open.</summary>
        private const int SharingViolation = unchecked((int)0x80070020);

        /// <summary>Windows ERROR_LOCK_VIOLATION as an HResult: another program has locked part of the file.</summary>
        private const int LockViolation = unchecked((int)0x80070021);

        // Not preallocated: most exports have no failure, or a few.
        private readonly List<ExportFailure> _kept = [];
        private (Type Type, int HResult)? _streakCause;
        private int _streak;

        /// <summary>The number of failed files.</summary>
        public int Count { get; private set; }

        /// <summary>The first <see cref="ExportFailuresKept"/> failed files, in order.</summary>
        public IReadOnlyList<ExportFailure> Kept => _kept;

        /// <summary>The first <see cref="ExportFailuresListed"/> failed files, in order: the lines of the dialog.</summary>
        public IReadOnlyList<ExportFailure> Listed =>
            _kept.Count <= ExportFailuresListed ? _kept : _kept.GetRange(0, ExportFailuresListed);

        /// <summary>
        /// The number of failed files that the dialog does not list (past the first <see cref="ExportFailuresListed"/>).
        /// It decides whether the dialog offers Copy List and whether its text describes it.
        /// </summary>
        public int NotListed => Count - Math.Min(_kept.Count, ExportFailuresListed);

        /// <summary>
        /// The number of failures past the first <see cref="ExportFailuresListed"/> that can have left a file with part
        /// of the data in the folder (<see cref="ExportLeftover.ExistedBefore"/> or <see cref="ExportLeftover.PartialFile"/>;
        /// GitHub issue 198). It is exact: every failure, also past the kept ones, carries what it left.
        /// </summary>
        public int LeftoversNotListed { get; private set; }

        /// <summary>A file was written: the run of failures in a row ends.</summary>
        public void Succeeded()
        {
            _streakCause = null;
            _streak = 0;
        }

        /// <summary>
        /// Records a failed file and returns true when it makes <see cref="ExportFailureStreakLimit"/> failures in a
        /// row with the same cause.
        /// </summary>
        /// <param name="ex">The failure.</param>
        /// <param name="fileName">The file name, without the folder.</param>
        /// <param name="leftover">
        /// What the failed write left in the folder. <see cref="ExportLeftover.None"/> for a failed read of the resource.
        /// The stop rule and <see cref="LeftoversNotListed"/> read it, so pass the real value for every failure.
        /// </param>
        public bool Record(Exception ex, string fileName, ExportLeftover leftover)
        {
            if (Count >= ExportFailuresListed && leftover != ExportLeftover.None) LeftoversNotListed++;
            Count++;
            if (_kept.Count < ExportFailuresKept)
            {
                _kept.Add(new ExportFailure(fileName, ErrorText.Of(ex), leftover));
            }

            // Only a failure that says something about the folder or the package counts toward the stop: a failed
            // read, or a failed write whose cause is the folder (full disk, dropped share, missing folder), also when
            // it overwrote a file that was there before. A failure of one item neither counts nor ends a run: a
            // damaged resource, or a failed overwrite of a file that was there before whose cause is that file
            // (read-only, or held open or locked by another program), after which other files can still be written.
            // On Linux and macOS a sharing violation comes only from another .NET process and carries a raw errno as
            // its HResult (IOException 0x0000000B on Linux), so it counts: accepted.
            if (ex is PackageFormatException || (leftover == ExportLeftover.ExistedBefore && IsCauseOfOneFile(ex))) return false;

            // The cause is compared by type and HResult, not by message: the message names the file.
            var cause = (ex.GetType(), ex.HResult);
            _streak = cause == _streakCause ? _streak + 1 : 1;
            _streakCause = cause;
            return _streak >= ExportFailureStreakLimit;
        }

        private static bool IsCauseOfOneFile(Exception ex) =>
            ex is UnauthorizedAccessException or IOException { HResult: SharingViolation or LockViolation };
    }

    /// <summary>How Export to Folder ended.</summary>
    internal enum ExportEnd
    {
        /// <summary>Every file was tried.</summary>
        Completed,

        /// <summary>The user pressed Stop.</summary>
        Stopped,

        /// <summary>The user chose Abandon in the overwrite prompt.</summary>
        Abandoned,

        /// <summary>The export stopped after <see cref="ExportFailureStreakLimit"/> failures in a row with the same cause.</summary>
        StoppedAfterFailures,
    }

    /// <summary>The result of one Export to Folder: what the failure dialog, its list and the status bar report.</summary>
    /// <param name="Folder">The folder that the files were written to (not redacted).</param>
    /// <param name="Total">The number of files that the export was asked to write.</param>
    /// <param name="Exported">The number of files that were written.</param>
    /// <param name="End">How the export ended.</param>
    /// <param name="NotTried">The number of files that were not tried because the export ended early.</param>
    /// <param name="Log">The files that could not be written.</param>
    /// <remarks>Not in legacy: added for GitHub issue 201, so that the texts take one value.</remarks>
    internal sealed record ExportOutcome(string Folder, int Total, int Exported, ExportEnd End, int NotTried, ExportFailureLog Log);

    /// <summary>
    /// The status-bar text at the end of Export to Folder: after a stop, how many of how many files were written to
    /// the folder (redacted when files failed); after <see cref="ExportFailureStreakLimit"/> failures in a row, why it
    /// stopped and how many files were written and not tried; otherwise (also after Abandon) how many files were
    /// exported, and how many failed if any. The failure dialog puts the result of Copy List in front of it.
    /// </summary>
    /// <remarks>Not in legacy: ExportBatch (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1796-1864) sets no
    /// status text. Moved out of the view model for GitHub issue 201, so that the text takes one value.</remarks>
    internal static string ExportStatusText(ExportOutcome outcome)
    {
        var (folder, total, exported, errors) = (outcome.Folder, outcome.Total, outcome.Exported, outcome.Log.Count);
        return outcome.End switch
        {
            ExportEnd.Stopped => errors > 0
                ? ErrorText.Redact($"Stopped. {exported:N0} of {total:N0} files written to {folder} ({errors:N0} errors).")
                : $"Stopped. {exported:N0} of {total:N0} files written to {folder}.",
            ExportEnd.StoppedAfterFailures =>
                $"Export stopped after {ExportFailureStreakLimit} failures in a row with the same cause. " +
                $"{exported:N0} of {total:N0} files written; {outcome.NotTried:N0} not tried.",
            _ => errors > 0
                ? $"Exported {exported:N0} resources ({errors:N0} errors)"
                : $"Exported {exported:N0} resources to folder",
        };
    }

    /// <summary>
    /// The text of the dialog that reports the files that Export to Folder could not write: how many out of how many
    /// (<see cref="ExportOutcome.Total"/>), the folder (redacted), why the export ended early if it did, the files in
    /// <see cref="ExportFailureLog.Listed"/> with their cause, and how many failed files the list leaves out. When it
    /// leaves files out, it also says how many of them can have left part of the data in the folder and what Copy List
    /// does (GitHub issue 198).
    /// </summary>
    internal static string ExportFailuresMessage(ExportOutcome outcome)
    {
        var log = outcome.Log;
        var text = new StringBuilder();
        AppendExportFailuresSummary(text, outcome.Folder, outcome.Total, log.Count, outcome.End, outcome.NotTried);
        text.AppendJoin('\n', log.Listed.Select(ExportFailureLine));
        var more = log.NotListed;
        if (more > 0)
        {
            text.Append(CultureInfo.CurrentCulture, $"\n...and {more:N0} more.");
            var leftovers = log.LeftoversNotListed;
            if (leftovers > 0 && more == 1)
            {
                text.Append(" It can have left a file with part of the data in the folder.");
            }
            else if (leftovers > 0)
            {
                text.Append(CultureInfo.CurrentCulture, $" {leftovers:N0} of them can have left a file with part of the data in the folder.");
            }

            if (log.Count > ExportFailuresKept)
            {
                text.Append(CultureInfo.CurrentCulture,
                    $"\n\nCopy List puts the name and the cause of the first {ExportFailuresKept:N0} failed files on the clipboard.");
            }
            else
            {
                text.Append("\n\nCopy List puts the name and the cause of each failed file on the clipboard.");
            }
        }
        return text.ToString();
    }

    /// <summary>
    /// The text that Copy List of the Export to Folder failure dialog puts on the clipboard: the summary of the dialog,
    /// then each failure in <see cref="ExportFailureLog.Kept"/> with its cause, then how many failed files the list
    /// leaves out (GitHub issue 198). The lines are separated by <c>\n</c>, as in the dialog; the caller converts the
    /// line ends with <see cref="MainWindowViewModel.NormaliseLines"/> before it puts the text on the clipboard.
    /// </summary>
    internal static string ExportFailuresListText(ExportOutcome outcome)
    {
        var log = outcome.Log;
        var text = new StringBuilder();
        AppendExportFailuresSummary(text, outcome.Folder, outcome.Total, log.Count, outcome.End, outcome.NotTried);
        text.AppendJoin('\n', log.Kept.Select(ExportFailureLine));
        if (log.Count > log.Kept.Count)
        {
            text.Append(CultureInfo.CurrentCulture, $"\n...and {log.Count - log.Kept.Count:N0} more.");
        }
        return text.ToString();
    }

    /// <summary>
    /// The first lines of the Export to Folder failure dialog and of its list: how many files failed out of how many,
    /// the folder (redacted), and why the export ended early if it did.
    /// </summary>
    private static void AppendExportFailuresSummary(StringBuilder text, string folder, int total, int failureCount, ExportEnd end, int notTried)
    {
        text.Append(CultureInfo.CurrentCulture, $"{failureCount:N0} of {total:N0} files could not be written to {ErrorText.Redact(folder)}.\n\n");
        var notTriedText = notTried == 1 ? "1 file was not tried." : $"{notTried:N0} files were not tried.";
        if (end == ExportEnd.StoppedAfterFailures)
        {
            text.Append(CultureInfo.CurrentCulture,
                $"The export stopped after {ExportFailureStreakLimit} failures in a row with the same cause. {notTriedText}\n\n");
        }
        else if (end is ExportEnd.Stopped or ExportEnd.Abandoned)
        {
            text.Append(CultureInfo.CurrentCulture, $"The export was stopped. {notTriedText}\n\n");
        }
    }

    /// <summary>One failed file in the Export to Folder failure dialog and its list: the name, the cause and a note.</summary>
    private static string ExportFailureLine(ExportFailure f) => f.Leftover switch
    {
        ExportLeftover.ExistedBefore => $"{f.FileName}: {f.Cause} The file was there before and may now hold part of the new data.",
        ExportLeftover.PartialFile => $"{f.FileName}: {f.Cause} A file with part of the data is still in the folder.",
        _ => $"{f.FileName}: {f.Cause}",
    };
}
