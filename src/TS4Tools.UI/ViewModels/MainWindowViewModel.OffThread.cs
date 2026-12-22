using TS4Tools.Package;
using TS4Tools.UI.Services;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The waits for file-system work that runs off the UI thread on a path that the user chose (GitHub issue 204): the
/// wait that Stop can abandon, the open of a package file, the check of dropped paths, and the status of the wait.
/// </summary>
/// <remarks>
/// Legacy has no counterpart: s4pe makes these calls on the UI thread and cannot stop them
/// (legacy_references/Sims4Tools/s4pe/MainForm.cs, Import/Import.cs).
/// </remarks>
public partial class MainWindowViewModel
{
    /// <summary>The outcome of <see cref="WaitUnlessStoppedAsync{T}"/>.</summary>
    /// <param name="Stopped">Whether the user pressed Stop before the work ended: <paramref name="Value"/> is then
    /// the default, and the work goes on with no one to wait for it.</param>
    /// <param name="Value">The result of the work.</param>
    private readonly record struct WaitOutcome<T>(bool Stopped, T Value);

    /// <summary>
    /// Awaits <paramref name="work"/>, which runs off the UI thread, until it ends or the user presses Stop of
    /// <paramref name="busy"/>. A Stop ends the wait at once, also when the work is blocked in a call that never
    /// returns (a hard-mounted share that is gone): the command can then release the busy state and tell the user.
    /// </summary>
    /// <remarks>
    /// The abandoned work is not ended: a blocked file-system call cannot be cut off. It is left to end by itself on
    /// its thread-pool thread. Each attempt of a command starts one such work item and abandons at most that one, so at
    /// most one thread per attempt is left behind, and a thread that never returns stays in the pool, which adds
    /// threads as it needs them. When the result arrives later, it is ignored: no command waits for it any more, so no
    /// package is opened late and no import starts. <paramref name="discardLate"/> frees what such a result holds (the
    /// file handle of a package), and an exception of the abandoned work is caught and only written to the debug
    /// output, because the user already stopped the command.
    /// </remarks>
    /// <param name="work">The work, started off the UI thread.</param>
    /// <param name="busy">The holder whose Stop ends the wait; its <see cref="BusyOperation.CanStop"/> must be true.</param>
    /// <param name="discardLate">Frees a result that arrives after a Stop; null when the result holds nothing.</param>
    private async Task<WaitOutcome<T>> WaitUnlessStoppedAsync<T>(Task<T> work, BusyOperation busy,
        Func<T, ValueTask>? discardLate = null)
    {
        try
        {
            return new WaitOutcome<T>(false, await work.WaitAsync(busy.Token));
        }
        catch (OperationCanceledException) when (busy.Token.IsCancellationRequested)
        {
            _ = DiscardLateAsync(work, discardLate);
            return new WaitOutcome<T>(true, default!);
        }
    }

    /// <summary>Waits for abandoned work off the UI thread, and frees its result (<see cref="WaitUnlessStoppedAsync{T}"/>).</summary>
    private async Task DiscardLateAsync<T>(Task<T> work, Func<T, ValueTask>? discardLate)
    {
        // Nobody waits for this task: it is no step of a holder of the busy state (MainWindowViewModel.AnswerWait.cs).
        LeaveHolderFlow();
        object? outcome;
        try
        {
            var late = await work.ConfigureAwait(false);
            outcome = late;
            if (discardLate != null) await discardLate(late).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            outcome = ex;
            Debug.WriteLine($"[TS4Tools] Work that the user stopped waiting for failed later: {ErrorText.Full(ex)}");
        }
        AbandonedWorkEndedForTesting?.Invoke(outcome);
    }

    /// <summary>
    /// Test seam: runs on a thread-pool thread when work that a Stop abandoned ended and its result was freed, with
    /// the result (or the exception). Null in the application.
    /// </summary>
    internal Action<object?>? AbandonedWorkEndedForTesting { get; set; }

    /// <summary>
    /// Test seam: runs on the thread-pool thread of <see cref="OpenPackageFileAsync"/>, with the path, before the open:
    /// a test can block it as an open on a dropped share blocks.
    /// </summary>
    internal Action<string>? BeforePackageOpenForTesting { get; set; }

    /// <summary>
    /// Opens a package file that the user chose, off the UI thread: <see cref="DbpfPackage.OpenAsync(string, bool,
    /// CancellationToken)"/> opens the file with a synchronous <c>new FileStream</c> on the calling thread, and on a
    /// dropped share that open can block for seconds.
    /// </summary>
    /// <remarks>
    /// The hop is here and not in Core: the CLI and the library scripts call OpenAsync from threads where a blocking
    /// open does no harm, and Core's documented behavior stays as it is. The package object has no affinity to the
    /// thread that opened it: OpenAsync and every await inside DbpfPackage use ConfigureAwait(false), so no context
    /// is captured, and its one event (ResourceIndexInvalidated) is raised on the thread that changes the index, which
    /// is the UI thread here. It is used on the UI thread after the await, as a package opened there was.
    /// </remarks>
    private Task<DbpfPackage> OpenPackageFileAsync(string path, bool readWrite)
    {
        var before = BeforePackageOpenForTesting;
        return Task.Run(async () =>
        {
            before?.Invoke(path);
            return await DbpfPackage.OpenAsync(path, readWrite).ConfigureAwait(false);
        });
    }

    /// <summary>Frees a package whose open the user stopped waiting for.</summary>
    private static ValueTask DisposeLatePackageAsync(DbpfPackage package) => package.DisposeAsync();

    /// <summary>The status after a Stop that abandoned the wait for <paramref name="path"/> before an open.</summary>
    internal static string OpenNoAnswerStatus(string path) =>
        $"Stopped waiting for {ErrorText.Redact(path)}: it did not answer. Nothing was opened.";

    /// <summary>
    /// The status while a file that the user chose is read with no busy state held (an import into the resource in the
    /// editor, Replace Resource): on a slow or dropped share the read can take minutes, and the user must see that the
    /// command still waits.
    /// </summary>
    internal static string ReadingStatus(string path) => $"Reading {ErrorText.Redact(path)}...";

    /// <summary>The outcome of <see cref="ReadFileUnlessStoppedAsync"/>.</summary>
    /// <param name="Data">The bytes of the file; null when the user pressed Stop.</param>
    /// <param name="NoAnswer">Whether the Stop abandoned the read before it returned (the file did not answer).</param>
    private readonly record struct FileRead(byte[]? Data, bool NoAnswer)
    {
        /// <summary>Whether the user pressed Stop: nothing of the file may be used.</summary>
        public bool Stopped => Data == null;
    }

    /// <summary>
    /// Reads a file that the user chose, for a command that holds <paramref name="busy"/> (GitHub issue 317). Stop
    /// ends the wait at once, also when the read is blocked (a share that dropped): the command can then release the
    /// busy state and keep what it did before. A holder with no Stop offers Stop for the read alone, because a read
    /// that never returns would hold the state for good, and stops offering it after the read.
    /// </summary>
    /// <remarks>
    /// A Stop pressed in the moment between the end of the read and this method counts too: the user asked to stop
    /// before the data was used, and a holder with no Stop would otherwise keep a Stop request that it never handles.
    /// The data that an abandoned read returns later is ignored (<see cref="WaitUnlessStoppedAsync{T}"/>): it holds
    /// no handle, so there is nothing to free. Planned difference from legacy: s4pe and its DDS helper read the file
    /// on the UI thread and cannot stop the read (legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 791-794,
    /// ImportFile; legacy_references/Sims4Tools/s4pe Helpers/DDSHelper/Import.cs line 59).
    /// </remarks>
    private async Task<FileRead> ReadFileUnlessStoppedAsync(string path, BusyOperation busy)
    {
        var offerStop = !busy.CanStop;
        if (offerStop) busy.CanStop = true;
        try
        {
            var read = await WaitUnlessStoppedAsync(_fileSystem.ReadAllBytesAsync(path), busy);
            if (read.Stopped) return new FileRead(null, NoAnswer: true);
            return busy.IsStopRequested ? new FileRead(null, NoAnswer: false) : new FileRead(read.Value, false);
        }
        finally
        {
            if (offerStop) busy.CanStop = false;
        }
    }

    /// <summary>
    /// The status after a Stop that abandoned the read of <paramref name="path"/> in an import, with the result of the
    /// import (such as "Nothing was imported." or "2 of 5 files imported.").
    /// </summary>
    internal static string ReadNoAnswerStatus(string path, string result) =>
        $"Stopped waiting for {ErrorText.Redact(path)}: it did not answer. {result}";

    /// <summary>The result of an import of one item that a Stop ended before it changed the package.</summary>
    internal const string NothingImported = "Nothing was imported.";

    /// <summary>The status after a Stop in the moment after the read of one item, before it was imported.</summary>
    internal const string SingleImportStoppedStatus = "Stopped. " + NothingImported;

    /// <summary>The status after a Stop ended the read of <paramref name="path"/>, the one file of an import.</summary>
    private static string SingleImportStopStatus(string path, FileRead read) =>
        read.NoAnswer ? ReadNoAnswerStatus(path, NothingImported) : SingleImportStoppedStatus;

    /// <summary>The status after a Stop while the old package closed, before the open of the new one.</summary>
    internal const string LoadStoppedStatus = "Stopped. Nothing was opened.";

    /// <summary>The status after a Stop during the check of dropped or listed files.</summary>
    internal const string ImportCheckStoppedStatus = "Stopped while the files were checked. Nothing was imported.";

    /// <summary>
    /// Whether <paramref name="status"/> is a text that <paramref name="busy"/> caused while it held the state: its
    /// start text <paramref name="startText"/>, or the last text that it recorded (a refusal of another command, a
    /// refusal of a close of the window, its Stop text: <see cref="BusyOperation.LastOwnStatus"/>). A command restores
    /// the status from before its wait only then, so that a newer status (from a command that does not need the busy
    /// state) is not replaced. The rule goes by the record, not by a text built again from the holder: its count and
    /// the name of its phase change after a refusal was shown.
    /// </summary>
    private static bool IsStatusOfHolder(BusyOperation busy, string status, string startText) =>
        status == startText || status == busy.LastOwnStatus;

    /// <summary>
    /// What each path of <paramref name="paths"/> is, asked off the UI thread for a command that holds
    /// <paramref name="busy"/>. Stop ends the check: between two paths through the token, and at once when a query
    /// waits (<see cref="WaitUnlessStoppedAsync{T}"/>). A list longer than one step of the progress shows the count of
    /// paths checked as a phase "Checking" of the holder.
    /// </summary>
    /// <remarks>The count arrives through a <see cref="Progress{T}"/>, which posts it to the context of the caller (the
    /// UI thread). With no context (a test that calls the command directly) no count is shown: the posts would run on
    /// thread-pool threads.</remarks>
    private async Task<WaitOutcome<IReadOnlyList<PathKind>>> CheckPathKindsAsync(IReadOnlyList<string> paths,
        BusyOperation busy)
    {
        var showCount = paths.Count > FileSystemService.PathKindsProgressStep && SynchronizationContext.Current != null;
        var checking = showCount;
        var (name, unit) = (busy.Name, busy.Unit);
        if (showCount) busy.BeginPhase("Checking", "paths", paths.Count);
        var progress = showCount
            ? new Progress<int>(count =>
            {
                if (checking && busy.HoldsBusyState) busy.Report(count, paths.Count);
            })
            : null;
        try
        {
            return await WaitUnlessStoppedAsync(_fileSystem.GetPathKindsAsync(paths, progress, busy.Token), busy);
        }
        finally
        {
            // The holder goes on with its own name and unit (an import names its count of files).
            checking = false;
            if (showCount && busy.HoldsBusyState) busy.BeginPhase(name, unit, 0);
        }
    }
}
