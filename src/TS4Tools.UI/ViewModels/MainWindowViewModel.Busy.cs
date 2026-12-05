using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The busy state: one operation at a time (a batch or a save) holds it. While it is held, the commands that
/// change, save, close or replace the package cannot run; the status bar shows the operation, its progress and a
/// Stop button (issue #159).
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 853-863, 888-899, 918-927 (a save under
/// Application.UseWaitCursor) and legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 314-503
/// (ImportPackagesCommon runs on the UI thread). Legacy runs these operations on the UI thread, so nothing else can
/// run until they end, and they cannot be stopped. Here they run asynchronously and the window stays responsive, so
/// the same exclusion is the busy state. Progress and Stop have no legacy counterpart.
/// <para>How a batch operation uses it (Duplicate Resource in MainWindowViewModel.ResourceOps.cs is the reference):</para>
/// <list type="number">
/// <item>The command has <c>[RelayCommand(CanExecute = nameof(IsIdle))]</c>. When the state changes, every command
/// of this view model is told to query CanExecute again (<see cref="NotifyCommandsOfBusyChange"/>, which finds them
/// by reflection), so a new command needs no notification of its own. A test (BusyStateTests) fails for a command
/// that can run while the state is held and is not on its list of read-only commands.</item>
/// <item>The command makes its own checks (<see cref="RefuseWhileBusy"/>, or EnsureWritable for a change), then
/// calls <see cref="TryBeginBusy"/> before its first await. Null means that another operation holds the state; the
/// status bar already says so. It releases the state with <c>using</c> or a <c>finally</c> block
/// (<see cref="BusyOperation.Dispose"/>).</item>
/// <item>It reports its count with <see cref="BusyOperation.Report"/> ("Duplicating: 12 of 40 resources").</item>
/// <item>Before each item (never inside one) it calls <see cref="BusyOperation.ContinueAsync"/> with the index of
/// the item. False means that the user pressed Stop: the batch ends there and keeps what it did. The call also lets
/// the window handle input and repaint from time to time, so that Stop can be pressed during a batch whose items
/// never await. The batch does not pass the token of the holder to the work of one item, so that no resource is
/// left half added.</item>
/// <item>After it released the state, a batch that was stopped reports with <see cref="ReportBatchStoppedAsync"/>
/// (and <see cref="StoppedSummary"/>, <see cref="UnsavedNothingWritten"/>): a dialog if it changed the package,
/// else the status bar.</item>
/// <item>A batch that saves while it holds the state (an import with auto-save) passes its holder to the save:
/// <c>SaveCurrentPackageAsync(busy, editsAsked)</c>, with the edits that a commit prompt asked about before the
/// batch took the state (null if none), for a Save As. The save then runs as a phase of the same
/// holder: <see cref="IsSaving"/> is set, the progress bar shows the save, Stop cancels the save (until it starts
/// to replace the file) and the token of the batch, and the batch's own progress comes back after the save. A
/// save without the holder is refused while the batch holds the state.</item>
/// <item>A holder that must ask a question that cannot run under the busy state (a commit prompt) releases the state
/// for the time of the question with <see cref="BusyOperation.Suspend"/> and takes it again with
/// <see cref="BusyOperation.TryResume"/>, as the same object: its token, its Stop, its name and its record of dropped
/// edits stay, and the caller keeps its variable and its <c>finally</c>. Only a holder that did not change the package
/// yet may do this (today only AskBeforeAutoSaveAsNeededAsync, issue #245), and after the resume it looks at the state
/// again. If the resume fails (another operation holds the state), the holder stays released and its Dispose does
/// not touch the state of the other operation.</item>
/// </list>
/// <para>
/// Inside the holder the package cannot be closed, replaced or saved by anything else, so the batch does not need to
/// wait for a save or to find its entries again. External editors and helpers that were started before the batch
/// (and file pickers that do not block the window) can still finish during it. Before they change the package they
/// wait until no operation holds the state (<see cref="WaitUntilIdleAsync"/>), then find their entry again, as
/// described in MainWindowViewModel.Saving.cs.
/// </para>
/// <para>
/// Helpers that a batch calls while it holds the state take the holder as <c>owner</c>
/// (<see cref="RefuseWhileBusy"/>, EnsureWritable, NewResource, MergeNameMapAsync): a check refuses only for an
/// operation that is not the caller's, and a helper with an owner never waits for the state to be released (it would
/// wait for itself). A selection change that the holder makes (an import selects the resource it added) goes through
/// <see cref="SelectAsHolder"/>; any other selection change is undone while the state is held.
/// </para>
/// </remarks>
public partial class MainWindowViewModel
{
    /// <summary>The operation that holds the busy state, or null.</summary>
    private BusyOperation? _busy;

    /// <summary>The commands of this view model, found once by reflection (see <see cref="NotifyCommandsOfBusyChange"/>).</summary>
    private static readonly PropertyInfo[] CommandProperties = [.. typeof(MainWindowViewModel)
        .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
        .Where(p => typeof(IRelayCommand).IsAssignableFrom(p.PropertyType) && p.GetIndexParameters().Length == 0)];

    /// <summary>
    /// Whether an operation (a batch or a save) holds the busy state. While it is set, the commands that change,
    /// save, close or replace the package cannot run.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool _isBusy;

    /// <summary>Whether Stop is available: an operation holds the state and can be stopped now.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StopBusyCommand))]
    private bool _canStopBusy;

    /// <summary>Progress bar value: items done, resources written, or bytes copied while a file is replaced.</summary>
    [ObservableProperty]
    private double _progressValue;

    /// <summary>Progress bar maximum (at least 1).</summary>
    [ObservableProperty]
    private double _progressMaximum = 1;

    /// <summary>Whether the progress bar shows activity without a count (before the first report).</summary>
    [ObservableProperty]
    private bool _isProgressIndeterminate = true;

    /// <summary>The count next to the progress bar, such as "Duplicating: 12 of 40 resources".</summary>
    [ObservableProperty]
    private string _progressText = string.Empty;

    /// <summary>The CanExecute of every command that must not run while the busy state is held.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>
    /// Test seam: awaited by <see cref="BusyOperation.ContinueAsync"/>, between two items of a batch (not before
    /// the first). A test can hold a batch there, try other commands, or press Stop.
    /// </summary>
    internal Func<BusyOperation, Task>? BetweenItemsForTesting { get; set; }

    /// <summary>
    /// The longest time a batch runs on the UI thread before <see cref="BusyOperation.ContinueAsync"/> lets the
    /// window handle input and repaint. Short enough that Stop and the progress bar respond, long enough that the
    /// yield costs a batch of small items little. A test can set it to zero.
    /// </summary>
    internal TimeSpan BusyYieldInterval { get; set; } = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// Test seam: replaces the yield to the window that <see cref="BusyOperation.ContinueAsync"/> makes when
    /// <see cref="BusyYieldInterval"/> passed. A test can press Stop there, as a user does during the yield.
    /// </summary>
    internal Func<BusyOperation, Task>? YieldForTesting { get; set; }

    partial void OnIsBusyChanged(bool value) => NotifyCommandsOfBusyChange();

    /// <summary>
    /// Tells every command of this view model to query CanExecute again. The commands are found by reflection, so a
    /// new command whose CanExecute is <see cref="IsIdle"/> is greyed out with no notification of its own.
    /// </summary>
    private void NotifyCommandsOfBusyChange()
    {
        foreach (var property in CommandProperties)
        {
            (property.GetValue(this) as IRelayCommand)?.NotifyCanExecuteChanged();
        }
    }

    /// <summary>
    /// Takes the busy state for an operation. Call it after the operation's own checks and before its first await,
    /// and dispose the result in a finally block (or with <c>using</c>).
    /// </summary>
    /// <param name="name">The operation as a present participle for the status bar, such as "Duplicating".</param>
    /// <param name="unit">The unit of the count, such as "resources"; null shows the count alone.</param>
    /// <returns>The holder; null if another operation holds the state (the status bar then says so).</returns>
    internal BusyOperation? TryBeginBusy(string name, string? unit = null)
    {
        if (RefuseWhileBusy()) return null;
        return BeginBusy(new BusyOperation(this, name, unit), $"{name}...");
    }

    /// <summary>Makes <paramref name="operation"/> the holder of the busy state.</summary>
    private BusyOperation BeginBusy(BusyOperation operation, string status)
    {
        _busy = operation;
        _busyStarted++;
        try
        {
            ResetProgress();
            CanStopBusy = operation.CanStop;
            IsBusy = true;
            StatusMessage = status;
        }
        catch
        {
            // A property-changed subscriber threw: do not leave the state on with no operation to end it.
            operation.Dispose();
            throw;
        }
        return operation;
    }

    /// <summary>
    /// Ends <paramref name="operation"/> (called once, by its Dispose): releases the busy state if the operation holds
    /// it, and reports a drop of uncommitted edits that it recorded.
    /// </summary>
    /// <remarks>
    /// An operation that is suspended (<see cref="BusyOperation.Suspend"/>), or that could not take the state again,
    /// does not hold the state: the state is released already, or another operation holds it now and keeps it. Its end
    /// is still the end of the operation, so the drop is reported here and not at the suspend.
    /// </remarks>
    private void EndBusy(BusyOperation operation)
    {
        if (ReferenceEquals(_busy, operation)) ReleaseBusy();

        // Every operation passes here once, also when it is stopped or fails, so this is where a drop of uncommitted
        // edits is reported (SupersedeEntry).
        if (operation.ReplacedEditsDropped is { } drop) EndReplacedEditsDrop(drop);
    }

    /// <summary>Clears the busy state: no operation holds it, and the commands that wait for it can run.</summary>
    private void ReleaseBusy()
    {
        _busy = null;
        ResetProgress();
        CanStopBusy = false;
        IsBusy = false;
    }

    /// <summary>
    /// The suspend of <paramref name="operation"/> (<see cref="BusyOperation.Suspend"/>): releases the state as the end
    /// of an operation does, but reports nothing (<see cref="EndBusy"/> does that at the real end).
    /// </summary>
    private void SuspendBusy(BusyOperation operation)
    {
        Debug.Assert(_activeSave == null, "a holder is not suspended while its save runs");
        if (ReferenceEquals(_busy, operation)) ReleaseBusy();
    }

    /// <summary>
    /// The resume of <paramref name="operation"/> (<see cref="BusyOperation.TryResume"/>): makes it the holder again,
    /// with its count, and keeps the status of the moment.
    /// </summary>
    /// <returns>False if another operation holds the state (the status bar then says so).</returns>
    private bool TryResumeBusy(BusyOperation operation)
    {
        if (RefuseWhileBusy()) return false;
        BeginBusy(operation, StatusMessage);
        ApplyBusyProgress(operation);
        return true;
    }

    /// <summary>
    /// If an operation other than <paramref name="owner"/> holds the busy state, says so in the status bar and
    /// returns true; the caller then does nothing.
    /// </summary>
    /// <param name="owner">The holder of the caller, for a helper that a batch calls while it holds the state.</param>
    /// <returns>True if the caller must not continue.</returns>
    private bool RefuseWhileBusy(BusyOperation? owner = null)
    {
        if (_busy is not { } busy || ReferenceEquals(busy, owner)) return false;
        StatusMessage = _activeSave is { } save
            ? $"Saving {save.FileName}... Wait for the save to finish."
            : busy.DescribeForRefusal();
        return true;
    }

    /// <summary>The status message when a close of the window is refused while the busy state is held.</summary>
    private string CloseRefusedMessage() => _activeSave is { } save
        ? $"Saving {save.FileName}. Close the window after the save."
        : $"{_busy?.DescribeProgress()}. Close the window after it ends, or press Stop.";

    /// <summary>Stops the operation that holds the busy state, at its next safe point (button and Escape).</summary>
    [RelayCommand(CanExecute = nameof(CanStopBusy))]
    private void StopBusy()
    {
        // CanStopBusy, not the holder's CanStop: a save that runs as a phase of the holder disables Stop while it
        // replaces the file.
        if (!CanStopBusy || _busy is not { } busy) return;
        busy.RequestStop();
        StatusMessage = _activeSave != null ? "Stopping the save..." : $"Stopping: {busy.Name.ToLowerInvariant()}...";
    }

    private void ResetProgress()
    {
        IsProgressIndeterminate = true;
        ProgressValue = 0;
        ProgressMaximum = 1;
        ProgressText = string.Empty;
    }

    /// <summary>Clears the count of <paramref name="operation"/>, unless a save of it shows its own progress.</summary>
    private void ResetBusyProgress(BusyOperation operation)
    {
        if (ReferenceEquals(_busy, operation) && _activeSave == null) ResetProgress();
    }

    /// <summary>
    /// Makes <paramref name="item"/> the selected resource for the holder <paramref name="owner"/> (an import selects
    /// the resource it added, as legacy ImportSingle does). Other selection changes are undone while an operation
    /// holds the busy state (see HandleSelectedResourceChangedAsync).
    /// </summary>
    private void SelectAsHolder(ResourceItemViewModel item, BusyOperation owner)
    {
        var before = _selectingHolder;
        _selectingHolder = owner;
        try
        {
            SelectedResource = item;
        }
        finally
        {
            _selectingHolder = before;
        }
    }

    /// <summary>The holder that changes the selection now (<see cref="SelectAsHolder"/>), or null.</summary>
    private BusyOperation? _selectingHolder;

    /// <summary>Shows a count of <paramref name="operation"/>, unless a save of it shows its own progress.</summary>
    private void ApplyBusyProgress(BusyOperation operation)
    {
        if (!ReferenceEquals(_busy, operation) || _activeSave != null || operation.Total <= 0) return;

        ProgressMaximum = operation.Total;
        ProgressValue = Math.Clamp(operation.Completed, 0, operation.Total);
        IsProgressIndeterminate = false;
        ProgressText = $"{operation.Name}: {operation.DescribeCount()}";
    }

    /// <summary>Makes Stop available or not, if <paramref name="operation"/> holds the state.</summary>
    private void ApplyCanStop(BusyOperation operation)
    {
        if (ReferenceEquals(_busy, operation) && _activeSave == null) CanStopBusy = operation.CanStop;
    }

    /// <summary>The first sentence of the message after a stop, such as "Stopped. 12 of 40 resources duplicated."</summary>
    /// <param name="done">Items done before the stop.</param>
    /// <param name="total">Items the batch had to do.</param>
    /// <param name="unit">The plural noun of the items, such as "resources".</param>
    /// <param name="pastParticiple">What was done to them, such as "duplicated".</param>
    internal static string StoppedSummary(int done, int total, string unit, string pastParticiple) =>
        $"Stopped. {done:N0} of {total:N0} {unit} {pastParticiple}.";

    /// <summary>What a stop means for the file, for a batch that changed the package and did not save it.</summary>
    internal const string UnsavedNothingWritten = "The package has unsaved changes. Nothing was written to the file.";

    /// <summary>
    /// Ends a batch that was stopped: the summary goes to the status bar, and a batch that changed the package also
    /// shows it in a dialog with what it means for the file. Call it after the busy state is released.
    /// </summary>
    /// <param name="title">The dialog title (the command name).</param>
    /// <param name="summary">The result, from <see cref="StoppedSummary"/>.</param>
    /// <param name="packageState">What the result means for the package and its file (for example
    /// <see cref="UnsavedNothingWritten"/>); null if the batch did not change the package (no dialog).</param>
    /// <remarks>
    /// If the batch dropped uncommitted edits, the end of its busy state started a message about them
    /// (<see cref="EndReplacedEditsDrop"/>). The dialog waits until the user closed that message: the dialogs open one
    /// at a time, in the order of the events, and the stop report does not lie on top of the message about lost work.
    /// </remarks>
    private async Task ReportBatchStoppedAsync(string title, string summary, string? packageState)
    {
        StatusMessage = summary;
        if (packageState != null)
        {
            await ReplacedEditsNoticeTask; // never faults
            await ResourceOpsDialogs.ShowMessageAsync($"{summary}\n\n{packageState}", title);
        }
    }

    /// <summary>
    /// One operation that holds the busy state: its name and count for the status bar, the token that Stop cancels,
    /// and the end of the state when it is disposed.
    /// </summary>
    /// <remarks>
    /// Reports and Stop are made on the UI thread. A report from another thread is posted to the synchronization
    /// context the holder was created on (the UI thread); with none (tests) it is applied at once.
    /// </remarks>
    internal sealed class BusyOperation : IDisposable
    {
        private readonly MainWindowViewModel _owner;
        private readonly CancellationTokenSource _stop = new();
        private readonly SynchronizationContext? _context = SynchronizationContext.Current;
        private TaskCompletionSource _finished = NewFinished();
        private bool _canStop = true;
        private bool _disposed;
        private bool _suspended;
        private long _lastYield = Stopwatch.GetTimestamp();

        internal BusyOperation(MainWindowViewModel owner, string name, string? unit)
        {
            _owner = owner;
            Name = name;
            Unit = unit;
            Token = _stop.Token;
        }

        /// <summary>The operation for the status bar, such as "Duplicating".</summary>
        public string Name { get; private set; }

        /// <summary>The unit of the count, such as "resources", or null.</summary>
        public string? Unit { get; private set; }

        /// <summary>
        /// Starts a new phase of the operation with its own name and unit (an import of packages, then of files;
        /// the clean up after a DBC import), with a count of 0 of <paramref name="total"/>.
        /// </summary>
        public void BeginPhase(string name, string? unit, int total)
        {
            Name = name;
            Unit = unit;

            // A phase with no count must not leave the count of the phase before on screen.
            Post(static op => op._owner.ResetBusyProgress(op));
            Report(0, total);
        }

        /// <summary>
        /// Completes when the holder released the state (see <see cref="WaitUntilIdleAsync"/>): at its end, or at a
        /// <see cref="Suspend"/>. After a resume it is a new task, for the work that waits from then on.
        /// </summary>
        public Task Finished => _finished.Task;

        private static TaskCompletionSource NewFinished() => new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// Releases the busy state for a time, and keeps this object: its token (a Stop that the user already pressed
        /// stays), <see cref="CanStop"/>, <see cref="Name"/>, <see cref="Unit"/>, its count and the record of dropped
        /// edits. Until <see cref="TryResume"/>, no operation holds the state: <see cref="IsBusy"/> is false, a commit
        /// prompt and a commit can run, and the work that waits for the state wakes (<see cref="Finished"/>). Nothing
        /// is reported: the end of the operation is its <see cref="Dispose"/> (see <see cref="EndBusy"/>).
        /// </summary>
        /// <remarks>
        /// Only for a holder that must ask a question that cannot run under the busy state, before it changed the
        /// package (today only AskBeforeAutoSaveAsNeededAsync, issue #245). After the resume it must look at the state
        /// again: anything can happen while the state is released. No legacy counterpart: the legacy import runs on the
        /// UI thread, and its questions block the window.
        /// </remarks>
        internal void Suspend()
        {
            Debug.Assert(!_disposed && !_suspended && ReferenceEquals(_owner._busy, this),
                "only the holder of the busy state is suspended, once");
            if (_disposed || _suspended) return;
            _suspended = true;
            _owner.SuspendBusy(this);
            _finished.TrySetResult();
        }

        /// <summary>
        /// Takes the busy state again after <see cref="Suspend"/>, as the same holder. Call it with no await after the
        /// last look at the state.
        /// </summary>
        /// <returns>False if another operation holds the state now (the status bar then says so). This object then
        /// stays released, and its <see cref="Dispose"/> does not touch the state of the other operation.</returns>
        internal bool TryResume()
        {
            Debug.Assert(_suspended && !_disposed, "only a suspended holder is resumed");
            if (!_suspended || _disposed) return false;

            // The waiters of the suspend were released: the next waiters wait for the next release.
            var finished = _finished;
            _finished = NewFinished();
            if (!_owner.TryResumeBusy(this))
            {
                _finished = finished;
                return false;
            }

            _suspended = false;
            return true;
        }

        /// <summary>Cancelled when the user presses Stop. A save run as a phase of this holder uses it.</summary>
        public CancellationToken Token { get; }

        /// <summary>Whether the user pressed Stop.</summary>
        public bool IsStopRequested => Token.IsCancellationRequested;

        /// <summary>Items done, from the last report.</summary>
        public int Completed { get; private set; }

        /// <summary>Items to do, from the last report (0 before the first report).</summary>
        public int Total { get; private set; }

        /// <summary>
        /// Whether MergeNameMapAsync showed its failure dialog for this operation. A batch merges names for each row
        /// or each source name map and can fail on every one: the dialog is shown once per batch, and the status bar
        /// gets each failure.
        /// </summary>
        internal bool NameMapFailureShown { get; set; }

        /// <summary>
        /// The uncommitted edits that the operation dropped because it replaced their resource (SupersedeEntry), or
        /// null. The end of the busy state tells the user, once per operation (EndReplacedEditsDrop).
        /// </summary>
        internal ReplacedEditsDrop? ReplacedEditsDropped { get; private set; }

        /// <summary>Records a drop of uncommitted edits (see <see cref="ReplacedEditsDropped"/>).</summary>
        /// <param name="drop">The drop.</param>
        /// <remarks>
        /// The first drop counts. A second one cannot happen today: after a drop no resource has uncommitted edits,
        /// and the editor is disabled while the operation holds the state.
        /// </remarks>
        internal void RecordReplacedEditsDropped(ReplacedEditsDrop drop)
        {
            Debug.Assert(ReplacedEditsDropped == null, "an operation drops uncommitted edits at most once");
            ReplacedEditsDropped ??= drop;
        }

        /// <summary>
        /// Whether Stop is available. An operation sets it to false for a step that must not be interrupted.
        /// </summary>
        public bool CanStop
        {
            get => _canStop;
            set
            {
                _canStop = value;
                Post(static op => op._owner.ApplyCanStop(op));
            }
        }

        /// <summary>Reports a count: <paramref name="completed"/> of <paramref name="total"/> items done.</summary>
        public void Report(int completed, int total)
        {
            Total = Math.Max(total, 0);
            Completed = Math.Clamp(completed, 0, Total);
            Post(static op => op._owner.ApplyBusyProgress(op));
        }

        /// <summary>
        /// Call before each item of a batch (never inside one), with the index of the item in the batch.
        /// </summary>
        /// <remarks>
        /// One method holds the rules that each batch loop needs. Before the first item it only checks Stop: the
        /// user can press Stop during the awaits between the start of the holder and the loop (a prompt, the open
        /// of a target), and then no item must start. Between two items it also yields to the window when
        /// <see cref="BusyYieldInterval"/> passed. A batch whose items never await (a paste, data that is already
        /// in memory) otherwise runs as one block on the UI thread, and the Stop button, the Escape key and the
        /// progress bar get no turn. No legacy counterpart (legacy batches block and cannot be stopped).
        /// </remarks>
        /// <param name="index">The zero-based index of the item that is about to start.</param>
        /// <returns>False if the user pressed Stop: the batch must not start the item.</returns>
        public async ValueTask<bool> ContinueAsync(int index)
        {
            if (index > 0)
            {
                if (_owner.BetweenItemsForTesting is { } hook) await hook(this);
                await YieldIfDueAsync();
            }

            return !IsStopRequested;
        }

        private async ValueTask YieldIfDueAsync()
        {
            if (Stopwatch.GetElapsedTime(_lastYield) < _owner.BusyYieldInterval) return;

            if (_owner.YieldForTesting is { } yield)
            {
                await yield(this);
            }
            else if (_context is Avalonia.Threading.AvaloniaSynchronizationContext)
            {
                // Background is below Input and Render, so the pending key presses, clicks and repaints run first.
                // With no dispatcher (view model tests) nothing waits for a turn, and there is nothing to yield to.
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(static () => { },
                    Avalonia.Threading.DispatcherPriority.Background);
            }

            _lastYield = Stopwatch.GetTimestamp();
        }

        /// <summary>"12 of 40 resources" (or "12 of 40" with no unit).</summary>
        internal string DescribeCount() =>
            Unit == null ? $"{Completed:N0} of {Total:N0}" : $"{Completed:N0} of {Total:N0} {Unit}";

        /// <summary>"Duplicating 12 of 40", or "Duplicating" before the first report.</summary>
        internal string DescribeProgress() => Total > 0 ? $"{Name} {Completed:N0} of {Total:N0}" : Name;

        /// <summary>The status message for a command that is refused while this operation runs.</summary>
        internal string DescribeForRefusal() =>
            CanStop ? $"{DescribeProgress()}. Wait, or press Stop." : $"{DescribeProgress()}. Wait for it to finish.";

        /// <summary>Asks the operation to stop at its next safe point.</summary>
        internal void RequestStop()
        {
            if (_disposed) return;
            _stop.Cancel();
        }

        /// <summary>
        /// Ends the operation (once): releases the busy state if this object holds it, also after a
        /// <see cref="TryResume"/> that failed, where another operation holds it and keeps it.
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                _owner.EndBusy(this);
            }
            finally
            {
                _stop.Dispose();

                // Always release the work that waits for the state (WaitUntilIdleAsync).
                _finished.TrySetResult();
            }
        }

        private void Post(Action<BusyOperation> apply)
        {
            if (_context == null || ReferenceEquals(SynchronizationContext.Current, _context))
            {
                apply(this);
                return;
            }

            _context.Post(static state =>
            {
                var (op, action) = ((BusyOperation, Action<BusyOperation>))state!;
                action(op);
            }, (this, apply));
        }
    }
}
