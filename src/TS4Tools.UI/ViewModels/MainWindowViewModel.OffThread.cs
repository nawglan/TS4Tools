using TS4Tools.Package;
using TS4Tools.UI.Services;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The waits for file-system work that runs off the UI thread on a path that the user chose (GitHub issue 204): the
/// wait that Stop can abandon, the open of a package file, the check of dropped paths, and the status of the wait.
/// </summary>
/// <remarks>
/// Legacy has no counterpart: s4pe makes these calls on the UI thread and cannot stop them
/// (legacy_references/Sims4Tools/s4pe/MainForm.cs, Import/Import.cs). The saves of a package run off the UI thread
/// too (GitHub issue 316, <see cref="SavePackageFileAsync"/>).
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
    private Task<WaitOutcome<T>> WaitUnlessStoppedAsync<T>(Task<T> work, BusyOperation busy,
        Func<T, ValueTask>? discardLate = null) => WaitUnlessCancelledAsync(work, busy.Token, discardLate);

    /// <summary>
    /// <see cref="WaitUnlessStoppedAsync{T}"/> with the token that ends the wait: the token of a holder, or of a scope
    /// of <see cref="BusyOperation.OfferStopAgain"/>.
    /// </summary>
    private async Task<WaitOutcome<T>> WaitUnlessCancelledAsync<T>(Task<T> work, CancellationToken stop,
        Func<T, ValueTask>? discardLate = null)
    {
        try
        {
            return new WaitOutcome<T>(false, await work.WaitAsync(stop));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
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

    /// <summary>How <see cref="SavePackageFileAsync"/> ended when it did not throw.</summary>
    private enum SaveWait
    {
        /// <summary>The save ended and wrote its file.</summary>
        Saved,

        /// <summary>
        /// The user pressed Stop before the save opened its temporary file. The save goes on with no one to wait for
        /// it, and it ends as a cancellation that changes nothing.
        /// </summary>
        Abandoned,
    }

    /// <summary>
    /// Test seam: runs on the thread-pool thread of <see cref="SavePackageFileAsync"/>, with the path of the target,
    /// before the save starts: a test can block it as the open of a temporary file on a dropped share blocks.
    /// </summary>
    internal Action<string>? BeforePackageSaveForTesting { get; set; }

    /// <summary>
    /// Test seam: runs on the thread of a save of <see cref="SavePackageFileAsync"/>, with the path of the target, at
    /// its first progress report, after the stage before the temporary file is open ended: a test can hold the save
    /// there and press Stop, which then waits for the save.
    /// </summary>
    internal Action<string>? SaveWritingForTesting { get; set; }

    /// <summary>
    /// Test seam: runs on the thread of a save of <see cref="SavePackageFileAsync"/>, with the path of the target, after
    /// Core returned and before the window learns that the save ended: a test can press Stop there, as a user does
    /// while Core closes and moves the temporary file and no longer looks at the token.
    /// </summary>
    internal Action<string>? SaveWrittenForTesting { get; set; }

    /// <summary>
    /// Saves a package off the UI thread (GitHub issue 316). <see cref="DbpfPackage.SaveAsync(IProgress{PackageSaveProgress}?,
    /// CancellationToken)"/> and SaveAsAsync check the target path and open the temporary file
    /// (<c>&lt;target&gt;.tmp-xxxxxxxx</c>) with synchronous calls on the calling thread, and on a share that does not
    /// answer those calls can block for minutes. Every save of a package that the main window makes goes through here:
    /// Save, Save As, Save Copy As, the auto-save of a batch, and Export to Package.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The hop is here and not in Core, as for <see cref="OpenPackageFileAsync"/>. The package has no tie to a thread:
    /// every await in DbpfPackage uses ConfigureAwait(false). Two things that the save calls run on the pool thread
    /// now. The progress goes to <paramref name="progress"/>: <see cref="SaveSession.Report"/> posts each report to the
    /// UI thread, and Export to Package passes none. The event ResourceIndexInvalidated at the end of a save in place
    /// has one subscriber in the application, <see cref="LiveEntryIndex"/>, which only sets a flag that it reads with a
    /// volatile read. The caller does the work of the UI after this method returns, on the UI thread.
    /// </para>
    /// <para>
    /// Stop before the temporary file is open. The stage ends when Core makes its first progress report. Core makes no
    /// report before the open of the temporary file, and it makes one before it writes the first resource
    /// (PackageWriter.WriteAsync reports 0 before its loop). The report goes through <see cref="SaveStartGate"/>, and
    /// that gate and Stop decide the stage with one atomic change of its state. If Stop comes first, the wait ends at
    /// once (as in <see cref="WaitUnlessStoppedAsync{T}"/>), the token of the save is cancelled, and the result is
    /// <see cref="SaveWait.Abandoned"/>. If the report comes first, Stop cancels the token and this method waits for
    /// the save, as before: Core honours the token until it starts to replace the file.
    /// </para>
    /// <para>
    /// Why an abandoned save changes nothing. Up to the open of the temporary file, Core only reads fields of the
    /// package and checks the path. Right after the open it checks the token, which is cancelled, and throws: the
    /// stream is disposed and the temporary file deleted (DbpfPackage.SaveAsync and SaveAsAsync, GitHub issue 316). If
    /// the token was cancelled after that check, the save writes the header into its own temporary file and counts the
    /// entries, and then the gate throws at the first report. An exception of the progress ends the save like a
    /// cancellation, and the temporary file is deleted. So an abandoned save never writes a resource, never moves a
    /// file into place, never takes the lock of the package stream, and never changes the index, the dirty state or
    /// the file of the package. <paramref name="discardLate"/> runs after the abandoned save ended: Export to Package
    /// disposes its target there, and not before.
    /// </para>
    /// <para>
    /// A second save while the abandoned one still waits is safe: each save opens a temporary file of its own (a new
    /// random name), the abandoned save ends before it reads the package, and it never takes the lock of the package
    /// stream that a save in place holds while it replaces the file. If the package is closed or replaced meanwhile,
    /// the abandoned save throws when it reaches the package (ObjectDisposedException) or at the check of the token, and
    /// only the debug output sees it. Each Stop leaves at most one pool thread behind.
    /// </para>
    /// <para>
    /// A save whose token is cancelled already does not start: it throws <see cref="OperationCanceledException"/> at
    /// once, as Core does after the open. A holder whose Stop was pressed before a save with another token (Export to
    /// Package writes the resources that it copied before a Stop, with no token) offers Stop once more for the stage
    /// before the temporary file is open (<see cref="BusyOperation.OfferStopAgain"/>), with the status
    /// <see cref="StopAgainWaitStatus"/>. The next Stop then abandons the save as above. Without it, a target that does
    /// not answer holds the busy state with no Stop, and the only way out is the forced close of the window, which
    /// loses the unsaved edits of the open package. Planned difference from legacy: s4pe saves on the UI thread under
    /// a wait cursor and cannot stop the save (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 841-928).
    /// </para>
    /// </remarks>
    /// <param name="targetPath">The file that the save writes, for the test seam.</param>
    /// <param name="busy">The holder whose Stop ends the wait. A holder with no Stop offers Stop for the stage before
    /// the temporary file is open, and stops offering it after that stage. A holder whose Stop was pressed offers it
    /// once more for that stage. When the offer ends with no Stop, a refusal that the user caused during the stage
    /// and that says to press Stop goes away (<see cref="ForgetStopTextOfHolder"/>).</param>
    /// <param name="save">The call of Core, with the progress and the token to pass on.</param>
    /// <param name="progress">Receives the progress of the save; null for none.</param>
    /// <param name="cancellationToken">The token of the save. Stop of a save session cancels it.</param>
    /// <param name="discardLate">Frees what the abandoned save holds, after it ended; null for nothing.</param>
    /// <returns>Whether the save wrote its file or was abandoned. An exception of the save is thrown.</returns>
    private async Task<SaveWait> SavePackageFileAsync(string targetPath, BusyOperation busy,
        Func<IProgress<PackageSaveProgress>, CancellationToken, ValueTask> save, IProgress<PackageSaveProgress>? progress,
        CancellationToken cancellationToken, Func<ValueTask>? discardLate = null)
    {
        // Core throws for this token right after the open of the temporary file, which can block: end here instead.
        cancellationToken.ThrowIfCancellationRequested();

        var before = BeforePackageSaveForTesting;
        var writing = SaveWritingForTesting;
        var written = SaveWrittenForTesting;
        var gate = new SaveStartGate(progress, writing == null ? null : () => writing(targetPath));
        var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var work = Task.Run(async () =>
        {
            before?.Invoke(targetPath);
            await save(gate, cancel.Token).ConfigureAwait(false);
            written?.Invoke(targetPath);
        });

        var stopped = false;
        try
        {
            if (!busy.IsStopRequested)
            {
                var offerStop = !busy.CanStop;
                if (offerStop) busy.CanStop = true;
                try
                {
                    await Task.WhenAny(work, gate.Started).WaitAsync(busy.Token);
                }
                catch (OperationCanceledException) when (busy.Token.IsCancellationRequested)
                {
                    stopped = true;
                }
                finally
                {
                    if (offerStop) busy.CanStop = false;
                }
            }
            else
            {
                // The holder handled its Stop already and saves anyway (see the remarks): Stop ends this stage once more.
                using var again = busy.OfferStopAgain(StopAgainWaitStatus(targetPath));
                try
                {
                    await Task.WhenAny(work, gate.Started).WaitAsync(again.Token);
                }
                catch (OperationCanceledException) when (again.Token.IsCancellationRequested)
                {
                    stopped = true;
                }
            }
        }
        catch
        {
            // The offer of Stop failed: a subscriber of the busy state threw when Stop was turned on or off. The save
            // runs already, and the caller ends its command now. It must not release the busy state, or dispose the
            // package, while the save still reads the package or replaces the file. So the save is cancelled and
            // awaited here, and then the failure of the offer goes on to the caller. A save that was past the point
            // where it looks at the token ends as saved, and the caller still reports the failure.
            await cancel.CancelAsync();
            try
            {
                await work;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[TS4Tools] A save ended after its offer of Stop failed: {ErrorText.Full(ex)}");
            }
            cancel.Dispose();
            throw;
        }

        // After the first report, Stop is a cancel that the save honours: wait for it below. A save that the holder
        // goes on with after its Stop has no such cancel, and it runs to its end.
        if (stopped && gate.TryAbandon())
        {
            cancel.Cancel();
            _ = EndAbandonedSaveAsync(work, cancel, discardLate);
            return SaveWait.Abandoned;
        }

        try
        {
            await work;
        }
        finally
        {
            cancel.Dispose();
        }
        return SaveWait.Saved;
    }

    /// <summary>
    /// Waits off the UI thread for a save that the user stopped waiting for, and then frees what it holds
    /// (<see cref="SavePackageFileAsync"/>). The save ends as a cancellation, so its exception is only written to the
    /// debug output.
    /// </summary>
    private async Task EndAbandonedSaveAsync(Task work, CancellationTokenSource cancel, Func<ValueTask>? discardLate)
    {
        // Nobody waits for this task: it is no step of a holder of the busy state (MainWindowViewModel.AnswerWait.cs).
        LeaveHolderFlow();
        object? outcome = null;
        try
        {
            await work.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            outcome = ex;
            Debug.WriteLine($"[TS4Tools] A save that the user stopped waiting for ended: {ErrorText.Full(ex)}");
        }
        cancel.Dispose();
        if (discardLate != null)
        {
            try
            {
                await discardLate().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[TS4Tools] What a stopped save held could not be freed: {ErrorText.Full(ex)}");
            }
        }
        AbandonedWorkEndedForTesting?.Invoke(outcome);
    }

    /// <summary>
    /// The progress that <see cref="SavePackageFileAsync"/> gives to Core: it marks the end of the stage before the
    /// temporary file is open (the first report), and passes each report on.
    /// </summary>
    /// <remarks>
    /// Stop (<see cref="TryAbandon"/>, on the UI thread) and the first report (on the thread of the save) change the
    /// state with one compare-and-swap each, so exactly one of them wins. A report after a Stop that won throws an
    /// <see cref="OperationCanceledException"/>, which ends the save like a cancellation before it writes a resource.
    /// </remarks>
    /// <param name="inner">Receives each report; null for none.</param>
    /// <param name="started">Test seam: runs at the first report, after the stage ended; null for none.</param>
    private sealed class SaveStartGate(IProgress<PackageSaveProgress>? inner, Action? started) : IProgress<PackageSaveProgress>
    {
        private const int Waiting = 0;
        private const int Writing = 1;
        private const int Abandoned = 2;

        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _state = Waiting;

        /// <summary>Completes at the first report: the temporary file is open, and the save writes.</summary>
        public Task Started => _started.Task;

        /// <summary>Marks the save as abandoned if it made no report yet; false if it did.</summary>
        public bool TryAbandon() => Interlocked.CompareExchange(ref _state, Abandoned, Waiting) == Waiting;

        public void Report(PackageSaveProgress value)
        {
            if (Volatile.Read(ref _state) != Writing)
            {
                if (Interlocked.CompareExchange(ref _state, Writing, Waiting) == Abandoned)
                {
                    throw new OperationCanceledException("The user stopped waiting for this save before it wrote anything.");
                }
                _started.TrySetResult();
                started?.Invoke();
            }
            inner?.Report(value);
        }
    }

    /// <summary>
    /// The status after a Stop that abandoned the wait for <paramref name="path"/> before a save opened its temporary
    /// file, or before Save As or Save Copy As found out whether the path is the open package.
    /// </summary>
    internal static string SaveNoAnswerStatus(string path) =>
        $"Stopped waiting for {ErrorText.Redact(path)}: it did not answer. Nothing was saved.";

    /// <summary>The status after a Stop that abandoned the wait for <paramref name="path"/> in the write of an export.</summary>
    internal static string ExportNoAnswerStatus(string path) =>
        $"Stopped waiting for {ErrorText.Redact(path)}: it did not answer. Nothing was exported.";

    /// <summary>
    /// The status while a holder whose Stop was pressed waits for <paramref name="path"/> to answer, and offers Stop
    /// once more for that wait (<see cref="BusyOperation.OfferStopAgain"/>).
    /// </summary>
    internal static string StopAgainWaitStatus(string path) =>
        $"Waiting for {ErrorText.Redact(path)} to answer. Press Stop to stop waiting.";

    /// <summary>
    /// The status after a second Stop that abandoned the write of an export target, which the export went on with
    /// after the first Stop: the resources were copied in memory only, and nothing reached the file.
    /// </summary>
    internal static string ExportStopAgainNoAnswerStatus(string path) =>
        $"Stopped waiting for {ErrorText.Redact(path)}: it did not answer. Nothing was written to the file.";

    /// <summary>The status while Save As or Save Copy As finds out whether <paramref name="path"/> is the open package.</summary>
    internal static string CheckingTargetStatus(string path) => $"Checking {ErrorText.Redact(path)}...";

    /// <summary>
    /// Whether <paramref name="path"/> names the file of the open package (<see cref="FileIdentity.Compare"/>), asked
    /// off the UI thread for Save As and Save Copy As (GitHub issue 316). The comparison reads the folders of both
    /// paths, and on a share that does not answer that can block for minutes.
    /// </summary>
    /// <remarks>
    /// With no <paramref name="owner"/>, the check holds the busy state itself, with the status
    /// <see cref="CheckingTargetStatus"/> and Stop. It releases the state before it returns, and the caller takes the
    /// save state with no await in between, so nothing can change the package in the gap. With an owner (the auto-save
    /// of a batch), the check runs under the owner, and Stop of the owner ends it. An owner that was stopped before the
    /// check starts no check (<see cref="SaveCheckStoppedStatus"/>). Stop ends the wait at once, also
    /// when the check does not return (<see cref="WaitUnlessStoppedAsync{T}"/>); the late answer is ignored. Planned
    /// difference from legacy: s4pe saves with no such check, on the UI thread
    /// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 867-928).
    /// </remarks>
    /// <param name="path">The path that the user chose.</param>
    /// <param name="openPath">The file of the open package.</param>
    /// <param name="owner">The holder of a batch that saves, or null.</param>
    /// <returns>The match; null when the check was refused (another operation holds the busy state) or stopped. The
    /// status then says why.</returns>
    private async Task<FileMatch?> CompareWithOpenPackageAsync(string path, string openPath, BusyOperation? owner)
    {
        BusyOperation busy;
        if (owner != null)
        {
            // The batch was stopped before the check: no check starts, and nothing is saved.
            if (owner.IsStopRequested)
            {
                StatusMessage = SaveCheckStoppedStatus;
                return null;
            }
            busy = owner;
        }
        else
        {
            if (RefuseWhileBusy()) return null;
            busy = BeginBusy(new BusyOperation(this, "Checking", null), CheckingTargetStatus(path));
        }

        var offerStop = !busy.CanStop;
        if (offerStop) busy.CanStop = true;
        WaitOutcome<FileMatch> check;
        try
        {
            var before = BeforeTargetCheckForTesting;
            check = await WaitUnlessStoppedAsync(Task.Run(() =>
            {
                before?.Invoke(path);
                return FileIdentity.Compare(path, openPath);
            }), busy);
        }
        finally
        {
            if (offerStop) busy.CanStop = false;
            if (owner == null) busy.Dispose();
        }
        if (!check.Stopped && !busy.IsStopRequested) return check.Value;
        StatusMessage = check.Stopped ? SaveNoAnswerStatus(path) : SaveCheckStoppedStatus;
        return null;
    }

    /// <summary>
    /// Test seam: runs on the thread-pool thread of <see cref="CompareWithOpenPackageAsync"/>, with the chosen path,
    /// before the check: a test can block it as a check on a dropped share blocks.
    /// </summary>
    internal Action<string>? BeforeTargetCheckForTesting { get; set; }

    /// <summary>The status after a Stop in the moment after the check of <see cref="CompareWithOpenPackageAsync"/> ended.</summary>
    internal const string SaveCheckStoppedStatus = "Stopped. Nothing was saved.";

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
