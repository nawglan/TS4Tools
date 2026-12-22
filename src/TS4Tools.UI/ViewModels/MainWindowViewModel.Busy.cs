using TS4Tools.Package;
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
/// of this view model is told to query CanExecute again (<see cref="CommandsOfBusyChange"/>, which finds them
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
/// <c>SaveCurrentPackageAsync(busy, editsAsked)</c>, with the edits that a commit prompt asked about while the batch
/// had released the state for its questions (null if none, see the next item), for a Save As. The save then runs as a phase of the same
/// holder: <see cref="IsSaving"/> is set, the progress bar shows the save, Stop cancels the save (until it starts
/// to replace the file) and the token of the batch, and the batch's own progress comes back after the save. A
/// save without the holder is refused while the batch holds the state.</item>
/// <item>A holder that must ask a question that cannot run under the busy state (a commit prompt) releases the state
/// for the time of the question with <see cref="BusyOperation.Suspend"/> and takes it again with
/// <see cref="BusyOperation.TryResume"/>, as the same object: its token, its Stop, its name and its record of dropped
/// edits stay, and the caller keeps its variable and its <c>finally</c>. Only a holder that did not change the package
/// since it took the state, and whose save does not run, may do this: Suspend throws otherwise. Today only the import
/// of packages does it, at its start (ImportPackagesCommonAsync and AskBeforeAutoSaveAsNeededAsync, issue #245), and
/// after the resume it looks at the state again. If the resume fails (another operation holds the state), or the
/// holder gives up the resume (<see cref="BusyOperation.Abandon"/>), the holder is released for good: it never takes
/// the state again, and its Dispose does not touch the state of the other operation.</item>
/// <item>A dialog or a file picker that the holder shows while it holds the state needs no code of its own: the
/// services of the view model mark the holder as waiting for an answer for the time of the call
/// (<see cref="BusyOperation.AwaitsAnswer"/>, MainWindowViewModel.AnswerWait.cs, issue #319). The state stays held,
/// and the status bar shows no Stop and no moving bar.</item>
/// <item>A holder whose Stop was pressed, and that then waits for a file that may not answer (the write of an export
/// target, the open of the file that Save As wrote), offers Stop once more for that wait alone with
/// <see cref="BusyOperation.OfferStopAgain"/> (GitHub issue 316). The next press of Stop ends that wait and changes
/// nothing else of the holder. A text of the holder that tells the user to press Stop during such a wait (a refusal)
/// goes through <see cref="SetStatusOf"/> with <c>namesStop</c> true, so that it goes away when the offer ends with no
/// Stop. The text of the offer itself is written with false, because the scope removes it at its Dispose. Inside a
/// save session a refusal names Stop only for the wait whose caller sets <see cref="SaveSession.ReopenPath"/>
/// (<see cref="StoppableReopenWait"/>). Every other refusal during a save keeps the save text of issue #158. A new
/// wait inside a save session that Stop can end extends <see cref="StoppableReopenWait"/>.</item>
/// </list>
/// <para>
/// Inside the holder the package cannot be closed, replaced or saved by anything else, so the batch does not need to
/// wait for a save or to find its entries again. External editors and helpers that were started before the batch
/// (and file pickers that do not block the window) can still finish during it. Before they change the package they
/// wait until no operation holds the state (<see cref="WaitUntilIdleAsync"/>), then find their entry again, as
/// described in MainWindowViewModel.Saving.cs.
/// </para>
/// <para>
/// Helpers that a batch calls while it holds the state take the holder as <c>owner</c> (EnsureWritable,
/// NewResource, MergeNameMapAsync, the saves): their first step is <see cref="ThrowIfNotHolder"/>, which passes for an
/// owner that holds the state and throws for an owner that does not (suspended, released or ended, or the holder of
/// another view model), and a helper with an owner never waits for the state to be released (it would wait for
/// itself). A selection change that the holder
/// makes (an import selects the resource it added) goes through <see cref="SelectAsHolder"/>; any other selection
/// change is undone while the state is held.
/// </para>
/// </remarks>
public partial class MainWindowViewModel
{
    /// <summary>
    /// The busy state: idle, or held by one operation, with or without a save as its phase. The one value from which
    /// <see cref="IsBusy"/>, <see cref="IsSaving"/> and <see cref="CanStopBusy"/> are computed. Only
    /// <see cref="SetBusyState"/> changes it.
    /// </summary>
    private BusyState _busyState;

    /// <summary>The operation that holds the busy state, or null.</summary>
    private BusyOperation? BusyHolder => _busyState.Holder;

    /// <summary>The save that is running, or null. Its reports are the only ones shown.</summary>
    private SaveSession? ActiveSave => _busyState.Save;

    /// <summary>Test seam: the busy state (<see cref="_busyState"/>).</summary>
    internal BusyState BusyStateForTesting => _busyState;

    /// <summary>The phase of the busy state (<see cref="BusyState.Phase"/>).</summary>
    internal enum BusyPhase
    {
        /// <summary>No operation holds the busy state.</summary>
        Idle,

        /// <summary>An operation (a batch, or a save that took the state) holds it, and no save runs.</summary>
        Running,

        /// <summary>A save runs: on its own, or as a phase of a batch that holds the state.</summary>
        Saving,
    }

    /// <summary>
    /// The busy state as one value (issue #172 point 1): idle, or held by one operation, with a save as its phase or
    /// with none. Before, about ten fields held parts of it (<c>_busy</c> and <c>IsBusy</c>, <c>_activeSave</c> and
    /// <c>IsSaving</c>, <c>CanStopBusy</c>, which was written in seven places), and a subscriber that threw between two
    /// writes could leave them in disagreement.
    /// </summary>
    /// <remarks>
    /// Only the factories make a value. A saving state takes its holder from its save, so no value can say "saving"
    /// with no holder, or "saving" under a holder that is not the holder of the save. The transitions are in
    /// <see cref="BeginBusy"/> (idle to running or saving), <see cref="TryBeginSave"/> (running to saving, for a save
    /// that runs as a phase of the holder), <see cref="EndSave"/> (saving to running) and <see cref="ReleaseBusy"/>
    /// (to idle). No legacy counterpart: legacy blocks the UI thread during these operations.
    /// </remarks>
    internal readonly record struct BusyState
    {
        private BusyState(BusyOperation? holder, SaveSession? save)
        {
            Holder = holder;
            Save = save;
        }

        /// <summary>No operation holds the state. The default value.</summary>
        public static BusyState Idle => default;

        /// <summary><paramref name="holder"/> holds the state, and no save runs.</summary>
        /// <param name="holder">The holder.</param>
        public static BusyState Running(BusyOperation holder) =>
            new(holder ?? throw new ArgumentNullException(nameof(holder)), null);

        /// <summary><paramref name="save"/> runs under its holder (<see cref="SaveSession.Busy"/>).</summary>
        /// <param name="save">The save.</param>
        public static BusyState Saving(SaveSession save) =>
            new((save ?? throw new ArgumentNullException(nameof(save))).Busy, save);

        /// <summary>The operation that holds the state, or null when idle.</summary>
        public BusyOperation? Holder { get; }

        /// <summary>The save that runs, or null.</summary>
        public SaveSession? Save { get; }

        /// <summary>The phase of the state.</summary>
        public BusyPhase Phase => Holder == null ? BusyPhase.Idle : Save == null ? BusyPhase.Running : BusyPhase.Saving;

        /// <summary>
        /// Whether Stop can do something now: the holder can be stopped, or for a save, the save can be stopped (not
        /// while it replaces the file or shows the saved file). Also while the holder offers Stop once more for one
        /// wait (<see cref="BusyOperation.OffersStopAgain"/>). Never while the holder waits for an answer of the user
        /// in a dialog (<see cref="BusyOperation.AwaitsAnswer"/>, issue #319): no work runs then.
        /// </summary>
        public bool CanStop => Phase switch
        {
            BusyPhase.Idle => false,
            BusyPhase.Running => (Holder!.CanStop || Holder.OffersStopAgain) && !Holder.AwaitsAnswer,
            BusyPhase.Saving => (Save!.CanStop || Holder!.OffersStopAgain) && !Holder!.AwaitsAnswer,
            _ => throw new UnreachableException($"Unknown busy phase: {Phase}"),
        };

        /// <summary>Whether the holder waits for an answer of the user in a dialog (<see cref="BusyOperation.AwaitsAnswer"/>).</summary>
        public bool AwaitsAnswer => Holder?.AwaitsAnswer == true;
    }

    /// <summary>
    /// The values of <see cref="IsBusy"/>, <see cref="IsSaving"/> and <see cref="CanStopBusy"/> that were last
    /// announced (<see cref="NotifyBusyStateChanged"/>). Null: not known, because an announcement of the part runs or
    /// failed; the next call announces it whatever the value.
    /// </summary>
    private (bool? IsBusy, bool? IsSaving, bool? CanStop, BusyDisplay? Display) _announcedBusyState =
        (false, false, false, default(BusyDisplay));

    /// <summary>
    /// How many announcements of each part of <see cref="_announcedBusyState"/> started. An announcement that sees
    /// another number at its end than at its start knows that a subscriber started one inside it, and leaves the
    /// record of the part as that inner one left it.
    /// </summary>
    private (int IsBusy, int IsSaving, int CanStop, int Display) _busyAnnouncements;

    /// <summary>
    /// What the status bar shows of the busy state: <see cref="IsBusyAwaitingAnswer"/>,
    /// <see cref="IsBusyProgressShown"/> and <see cref="IsStopBusyShown"/>. One group of
    /// <see cref="NotifyBusyStateChanged"/> announces them together.
    /// </summary>
    private readonly record struct BusyDisplay(bool AwaitsAnswer, bool ProgressShown, bool StopShown);

    /// <summary>The current <see cref="BusyDisplay"/>, computed from the state and the kind of the progress bar.</summary>
    private BusyDisplay CurrentBusyDisplay => new(IsBusyAwaitingAnswer, IsBusyProgressShown, IsStopBusyShown);

    /// <summary>
    /// The only place that changes <see cref="_busyState"/>: sets it and announces each computed property that
    /// changed.
    /// </summary>
    /// <param name="next">The new state.</param>
    private void SetBusyState(BusyState next)
    {
        _busyState = next;
        NotifyBusyStateChanged();
    }

    /// <summary>
    /// Announces <see cref="CanStopBusy"/>, <see cref="IsBusy"/>, <see cref="IsSaving"/> and what the status bar
    /// shows of the state (<see cref="BusyDisplay"/>) for each one whose value differs from the one last announced.
    /// Called by <see cref="SetBusyState"/>, when the holder or the save changes whether it can be stopped
    /// (<see cref="BusyOperation.CanStop"/>, <see cref="SaveSession.CanStop"/>), when the holder starts or ends a wait
    /// for an answer (<see cref="BusyOperation.BeginAnswerWait"/>), and when the progress bar changes between a count
    /// and no count (<see cref="IsProgressIndeterminate"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The state is set before the first announcement, and the properties are computed from it, so they always agree
    /// with the state. There are four groups: CanStopBusy with the Stop command; IsBusy, IsIdle and CanCommit with
    /// the CanExecute of every command; IsSaving; the display (IsBusyAwaitingAnswer, IsBusyProgressShown and
    /// IsStopBusyShown). Each group compares the current value with its part of
    /// <see cref="_announcedBusyState"/>. Before the groups, a text of the holder that says to press Stop goes away
    /// when Stop can no longer end the holder (<see cref="ForgetStopTextOfHolder"/>).
    /// </para>
    /// <para>
    /// A subscriber that throws costs only the rest of the invocation list of that one event: every other event of
    /// every group is still raised (<see cref="RaiseKeepingFirstError"/>). A group whose event threw leaves its part
    /// unknown (null), so the next call announces it again. After all groups, the first exception is thrown again
    /// with its own stack.
    /// </para>
    /// <para>
    /// A subscriber may change the busy state from inside an event (a command that it runs takes or releases the
    /// state). The inner call then sees the part of the running group as unknown, announces the new value and
    /// records it, or leaves it unknown when one of its events threw. The outer group keeps what the inner call
    /// left and does not write its own older value over it (<see cref="_busyAnnouncements"/>): the subscriber may
    /// catch the exception of the inner call, and the outer group then has no failure of its own. Each group reads
    /// the current value when it starts, so a group after the inner call compares with the newest state.
    /// </para>
    /// <para>
    /// On main before issue #161, each write of the busy flags raised its own events between the writes, and a throw
    /// skipped the writes after it for good, which left the window disabled (issue #161 point 2).
    /// </para>
    /// </remarks>
    private void NotifyBusyStateChanged()
    {
        ExceptionDispatchInfo? first = null;

        // A text of the holder that says to press Stop is false once Stop cannot end the holder: it goes before the
        // announcements, so that no subscriber sees it next to a disabled Stop.
        if (BusyHolder is { } holder)
        {
            var statusFailed = false;
            RaiseKeepingFirstError(() => ForgetStopTextOfHolder(holder), ref first, ref statusFailed);
        }

        var canStop = _busyState.CanStop;
        if (_announcedBusyState.CanStop != canStop)
        {
            _announcedBusyState.CanStop = null;
            var run = ++_busyAnnouncements.CanStop;
            var failed = false;
            // Stop is the way out again. A later phase with no Stop starts with a plain refusal.
            if (canStop) _closeRefusedWithNoStop = null;
            RaiseKeepingFirstError(() => OnPropertyChanged(nameof(CanStopBusy)), ref first, ref failed);
            RaiseKeepingFirstError(StopBusyCommand.NotifyCanExecuteChanged, ref first, ref failed);
            if (failed) _announcedBusyState.CanStop = null;
            else if (_busyAnnouncements.CanStop == run) _announcedBusyState.CanStop = canStop;
        }

        var isBusy = IsBusy;
        if (_announcedBusyState.IsBusy != isBusy)
        {
            _announcedBusyState.IsBusy = null;
            var run = ++_busyAnnouncements.IsBusy;
            var failed = false;
            RaiseKeepingFirstError(() => OnPropertyChanged(nameof(IsBusy)), ref first, ref failed);
            RaiseKeepingFirstError(() => OnPropertyChanged(nameof(IsIdle)), ref first, ref failed);
            RaiseKeepingFirstError(() => OnPropertyChanged(nameof(CanCommit)), ref first, ref failed);
            foreach (var command in CommandsOfBusyChange())
            {
                RaiseKeepingFirstError(command.NotifyCanExecuteChanged, ref first, ref failed);
            }
            if (failed) _announcedBusyState.IsBusy = null;
            else if (_busyAnnouncements.IsBusy == run) _announcedBusyState.IsBusy = isBusy;
        }

        var isSaving = IsSaving;
        if (_announcedBusyState.IsSaving != isSaving)
        {
            _announcedBusyState.IsSaving = null;
            var run = ++_busyAnnouncements.IsSaving;
            var failed = false;
            RaiseKeepingFirstError(() => OnPropertyChanged(nameof(IsSaving)), ref first, ref failed);
            if (failed) _announcedBusyState.IsSaving = null;
            else if (_busyAnnouncements.IsSaving == run) _announcedBusyState.IsSaving = isSaving;
        }

        AnnounceBusyDisplay(ref first);

        first?.Throw();
    }

    /// <summary>
    /// Announces what the status bar shows of the state (<see cref="BusyDisplay"/>) if it changed, and nothing else:
    /// after a change of the kind of the progress bar (<see cref="IsProgressIndeterminate"/>).
    /// </summary>
    private void NotifyBusyDisplayChanged()
    {
        ExceptionDispatchInfo? first = null;
        AnnounceBusyDisplay(ref first);
        first?.Throw();
    }

    /// <summary>The display group of <see cref="NotifyBusyStateChanged"/>, with its rules.</summary>
    private void AnnounceBusyDisplay(ref ExceptionDispatchInfo? first)
    {
        var display = CurrentBusyDisplay;
        if (_announcedBusyState.Display != display)
        {
            _announcedBusyState.Display = null;
            var run = ++_busyAnnouncements.Display;
            var failed = false;
            RaiseKeepingFirstError(() => OnPropertyChanged(nameof(IsBusyAwaitingAnswer)), ref first, ref failed);
            RaiseKeepingFirstError(() => OnPropertyChanged(nameof(IsBusyProgressShown)), ref first, ref failed);
            RaiseKeepingFirstError(() => OnPropertyChanged(nameof(IsStopBusyShown)), ref first, ref failed);
            if (failed) _announcedBusyState.Display = null;
            else if (_busyAnnouncements.Display == run) _announcedBusyState.Display = display;
        }
    }

    /// <summary>
    /// Raises one event of <see cref="NotifyBusyStateChanged"/>. An exception of a subscriber is caught, so the other
    /// events still run; the first one is kept in <paramref name="first"/>, and <paramref name="failed"/> is set.
    /// </summary>
    private static void RaiseKeepingFirstError(Action raise, ref ExceptionDispatchInfo? first, ref bool failed)
    {
        try
        {
            raise();
        }
        catch (Exception ex)
        {
            failed = true;
            first ??= ExceptionDispatchInfo.Capture(ex);
        }
    }

    /// <summary>The commands of this view model, found once by reflection (see <see cref="CommandsOfBusyChange"/>).</summary>
    private static readonly PropertyInfo[] CommandProperties = [.. typeof(MainWindowViewModel)
        .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
        .Where(p => typeof(IRelayCommand).IsAssignableFrom(p.PropertyType) && p.GetIndexParameters().Length == 0)];

    /// <summary>
    /// Whether an operation (a batch or a save) holds the busy state. While it is set, the commands that change,
    /// save, close or replace the package cannot run. Computed from <see cref="_busyState"/>.
    /// </summary>
    public bool IsBusy => _busyState.Phase != BusyPhase.Idle;

    /// <summary>
    /// Whether a save (Save, Save As, Save Copy As, or the save offered when closing or importing) is running, on its
    /// own or as a phase of a batch that holds the busy state. While it is set, the whole window is disabled and the
    /// package cannot be changed, closed, replaced or saved again. Computed from <see cref="_busyState"/>.
    /// </summary>
    public bool IsSaving => _busyState.Phase == BusyPhase.Saving;

    /// <summary>
    /// Whether Stop is available: an operation holds the state and can be stopped now. Computed from
    /// <see cref="_busyState"/> (<see cref="BusyState.CanStop"/>).
    /// </summary>
    public bool CanStopBusy => _busyState.CanStop;

    /// <summary>
    /// Whether the operation that holds the busy state waits for an answer of the user in a dialog or a file picker
    /// that it showed (issue #319). The state stays held, so every other command and a close of the window stay
    /// refused, but no work runs: Stop is not available (<see cref="CanStopBusy"/>) and the status bar shows no Stop
    /// and no moving bar. Computed from <see cref="_busyState"/> (<see cref="BusyOperation.AwaitsAnswer"/>).
    /// </summary>
    /// <remarks>
    /// No legacy counterpart: s4pe has no busy bar and no Stop. It shows a wait cursor and blocks the UI thread
    /// (MainForm.cs lines 853-863), and its dialogs are modal.
    /// </remarks>
    public bool IsBusyAwaitingAnswer => _busyState.AwaitsAnswer;

    /// <summary>
    /// Whether the status bar shows the progress of the busy state (the bar and its count). While the holder waits
    /// for an answer (<see cref="IsBusyAwaitingAnswer"/>), a bar with no count is hidden: it moves, so it would say
    /// that work runs, and it costs processor time while the dialog is open. A count that the holder already showed
    /// (a question in the middle of a batch, "12 of 40 resources") stays: it does not move, and it says where the
    /// batch is.
    /// </summary>
    public bool IsBusyProgressShown => IsBusy && !(IsBusyAwaitingAnswer && IsProgressIndeterminate);

    /// <summary>
    /// Whether the status bar shows the Stop button: while the busy state is held, except while the holder waits for
    /// an answer (<see cref="IsBusyAwaitingAnswer"/>). Whether it is enabled is <see cref="CanStopBusy"/>.
    /// </summary>
    public bool IsStopBusyShown => IsBusy && !IsBusyAwaitingAnswer;

    private double _progressValue;
    private double _progressMaximum = 1;
    private bool _isProgressIndeterminate = true;
    private string _progressText = string.Empty;

    /// <summary>Progress bar value: items done, resources written, or bytes copied while a file is replaced.</summary>
    public double ProgressValue
    {
        get => _progressValue;
        private set => SetProperty(ref _progressValue, value);
    }

    /// <summary>Progress bar maximum (at least 1).</summary>
    public double ProgressMaximum
    {
        get => _progressMaximum;
        private set => SetProperty(ref _progressMaximum, value);
    }

    /// <summary>Whether the progress bar shows activity without a count (before the first report).</summary>
    public bool IsProgressIndeterminate
    {
        get => _isProgressIndeterminate;
        // IsBusyProgressShown depends on it. Each method that sets it calls NotifyBusyDisplayChanged after its last
        // assignment, so that a subscriber that throws cannot leave a part of the progress unset.
        private set => SetProperty(ref _isProgressIndeterminate, value);
    }

    /// <summary>The count next to the progress bar, such as "Duplicating: 12 of 40 resources".</summary>
    public string ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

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

    /// <summary>
    /// Every command of this view model, which <see cref="NotifyBusyStateChanged"/> tells to query CanExecute again.
    /// The commands are found by reflection, so a new command whose CanExecute is <see cref="IsIdle"/> is greyed out
    /// with no notification of its own.
    /// </summary>
    private IEnumerable<IRelayCommand> CommandsOfBusyChange()
    {
        foreach (var property in CommandProperties)
        {
            if (property.GetValue(this) is IRelayCommand command) yield return command;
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
    /// <param name="operation">The holder.</param>
    /// <param name="status">The status message.</param>
    /// <param name="save">The save that takes the state with its own holder (<see cref="TryBeginSave"/>), or null.</param>
    private BusyOperation BeginBusy(BusyOperation operation, string status, SaveSession? save = null)
    {
        Debug.Assert(save == null || ReferenceEquals(save.Busy, operation), "a save takes the state with its holder");
        _busyStarted++;

        // The count of package changes when the holder takes the state: a suspend tests that the holder did not
        // change the package since (BusyOperation.Suspend).
        operation.RecordTake(_packageChanges);

        // The code that runs from here in this flow is the holder's: a dialog that it shows marks the holder as
        // waiting for an answer (issue #319, MainWindowViewModel.AnswerWait.cs).
        _holderFlow.Value = operation;
        try
        {
            ResetProgress();
            SetBusyState(save == null ? BusyState.Running(operation) : BusyState.Saving(save));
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
    /// An operation that is suspended (<see cref="BusyOperation.Suspend"/>), or that is released for good (a resume
    /// that failed, <see cref="BusyOperation.Abandon"/>), does not hold the state: the state is released already, or
    /// another operation holds it now and keeps it. Its end is still the end of the operation, so the drop is reported
    /// here and not at the suspend.
    /// </remarks>
    private void EndBusy(BusyOperation operation)
    {
        if (ReferenceEquals(BusyHolder, operation)) ReleaseBusy();

        // Every operation passes here once, also when it is stopped or fails, so this is where a drop of uncommitted
        // edits is reported (SupersedeEntry).
        if (operation.ReplacedEditsDropped is { } drop) EndReplacedEditsDrop(drop);
    }

    /// <summary>Clears the busy state: no operation holds it, and the commands that wait for it can run.</summary>
    private void ReleaseBusy()
    {
        _closeRefusedWithNoStop = null;
        try
        {
            SetBusyState(BusyState.Idle);
        }
        finally
        {
            // A subscriber that throws at the change of the state must not leave the count of the holder on screen.
            // If the reset throws too, its exception replaces the one of the state change.
            ResetProgress();
        }
    }

    /// <summary>
    /// The suspend of <paramref name="operation"/> (<see cref="BusyOperation.Suspend"/>): releases the state as the end
    /// of an operation does, but reports nothing (<see cref="EndBusy"/> does that at the real end).
    /// </summary>
    private void SuspendBusy(BusyOperation operation)
    {
        Debug.Assert(ReferenceEquals(BusyHolder, operation) && ActiveSave == null, "BusyOperation.Suspend checked this");
        ReleaseBusy();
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
    /// The gate of the busy state for a command (no holder): if an operation holds the busy state, says so in the
    /// status bar and returns true; the caller then does nothing. A helper that a batch calls with its holder uses
    /// <see cref="ThrowIfNotHolder"/> instead.
    /// </summary>
    /// <returns>True if the caller must not continue.</returns>
    /// <remarks>
    /// Before issue #249 this method had a second contract under the same name: with an owner it returned false or
    /// threw, and never returned true, so each refusal value after a call with an owner could not be used.
    /// </remarks>
    private bool RefuseWhileBusy()
    {
        if (BusyHolder is not { } busy) return false;
        busy.ShowRefusal();
        return true;
    }

    /// <summary>
    /// Sets a status text that <paramref name="busy"/> causes while it holds the state (a refusal, a refusal of a
    /// close, its Stop text) and records it as <see cref="BusyOperation.LastOwnStatus"/>: at its end a command puts
    /// back the status from before only over such a text (<see cref="IsStatusOfHolder"/>).
    /// </summary>
    /// <param name="busy">The holder.</param>
    /// <param name="text">The text.</param>
    /// <param name="trueInEitherWaitState">
    /// True for a text that stays true when the holder starts or ends a wait for an answer (the Stop text: the
    /// operation still stops). Every other text of the holder is true only in the wait state in which it was written:
    /// a refusal while the holder waits says to answer the dialog, and a refusal while it works can say to press Stop.
    /// </param>
    /// <param name="namesStop">
    /// True for a text that tells the user to press Stop and that nothing else removes when Stop can no longer end the
    /// holder: a refusal or a refusal of a close, written while Stop can end the holder. The status from before such a
    /// text comes back then (<see cref="ForgetStopTextOfHolder"/>). The text of an offer of Stop once more
    /// (<see cref="BusyOperation.OfferStopAgain"/>) also says to press Stop, but it is written with false: the scope of
    /// the offer removes it at its Dispose.
    /// </param>
    /// <remarks>
    /// It also records the status that the text of the holder replaces (<see cref="BusyOperation.StatusBeforeOwn"/>):
    /// the status of the moment, unless that is a text of the holder already. A change of the wait state puts that
    /// status back over a text that is false then (<see cref="AnswerWaitChanged"/>). So does the end of Stop
    /// (<see cref="ForgetStopTextOfHolder"/>).
    /// </remarks>
    private void SetStatusOf(BusyOperation busy, string text, bool trueInEitherWaitState = false, bool namesStop = false)
    {
        var shown = StatusMessage;
        var shownIsOwn = shown == busy.LastOwnStatus;
        // A refusal after a refusal keeps the status from before the first one. A text that is true in either wait
        // state (the Stop text) is the status from before for the texts after it, so a restore shows it again.
        if (!shownIsOwn || busy.LastOwnStatusWhileWaiting is null)
        {
            busy.StatusBeforeOwn = shown;
            busy.StatusBeforeOwnIsOwn = shownIsOwn;
        }
        StatusMessage = text;
        busy.LastOwnStatus = StatusMessage;
        busy.LastOwnStatusWhileWaiting = trueInEitherWaitState ? null : busy.AwaitsAnswer;
        busy.LastOwnStatusNamesStop = namesStop;
    }

    /// <summary>
    /// Puts back the status from before a text of <paramref name="busy"/> that says to press Stop, when Stop can no
    /// longer end the holder and the holder goes on (GitHub issue 316). Called at each change of Stop
    /// (<see cref="NotifyBusyStateChanged"/>) and at the end of an offer of Stop once more
    /// (<see cref="BusyOperation.StopAgainScope"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A text names Stop only while Stop can still do something (issue #170, <see cref="CannotStop"/>). A refusal or a
    /// refusal of a close that the user caused while Stop was available says "or press Stop". When the holder then
    /// stops offering Stop (a step that must not be cut off, the end of the stage of a save before its temporary file
    /// is open, the end of an offer of Stop once more), that text is false, and the holder can go on for minutes (a
    /// write to a slow share). So the status from before the text comes back
    /// (<see cref="BusyOperation.StatusBeforeOwn"/>), as <see cref="AnswerWaitChanged"/> does for a text that the
    /// start or the end of a wait for an answer makes false. The bar then shows what it would show with no refusal.
    /// A status that something else wrote since stays. A Stop that the user pressed writes its own text, which names
    /// no Stop, so the outcome text of the caller after a Stop is not touched.
    /// </para>
    /// <para>
    /// The other way was to write the same refusal again in its form without Stop. It is not taken: that would say
    /// that a command was refused now, while the refusal was for a click in the past, and it would need each kind of
    /// refusal to be built again here. The restore is one rule for every kind of text, and it is the rule that
    /// AnswerWaitChanged already uses.
    /// </para>
    /// </remarks>
    private void ForgetStopTextOfHolder(BusyOperation busy)
    {
        if (!busy.HoldsBusyState || !busy.LastOwnStatusNamesStop || StatusMessage != busy.LastOwnStatus
            || !CannotStop(busy))
        {
            return;
        }
        var before = busy.StatusBeforeOwn ?? string.Empty;
        // The Stop text and the text of an offer of Stop once more stay texts of the holder. Any other status from
        // before is not one. Both are true in either wait state, and neither is a refusal that names Stop.
        busy.LastOwnStatus = busy.StatusBeforeOwnIsOwn ? before : null;
        busy.LastOwnStatusWhileWaiting = null;
        busy.LastOwnStatusNamesStop = false;
        StatusMessage = before;
    }

    /// <summary>
    /// The start (<paramref name="ended"/> false) or the end of a wait for an answer of <paramref name="busy"/>: the
    /// first mark that it sets, or the last mark that ends (<see cref="BusyOperation.BeginAnswerWait"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The quiet time of the exit question starts again at each such change (<see cref="_closeRefusedWithNoStop"/>):
    /// a quiet time in a dialog does not count for the work after it, and work before a dialog does not count for the
    /// wait in it. When Stop comes back with the answer, NotifyBusyStateChanged clears the record too.
    /// </para>
    /// <para>
    /// A status text of the holder is true only in the wait state in which it was written (<see cref="SetStatusOf"/>).
    /// A refusal while the holder waited says to answer the open dialog, and it is false after the answer. A refusal
    /// while the holder worked can say to press Stop, and Stop is hidden while a dialog is open. So when the status
    /// bar still shows such a text at a change of the wait state, the status from before that text comes back
    /// (<see cref="BusyOperation.StatusBeforeOwn"/>): the bar shows what it would show with no refusal. The restore
    /// gives the status from before the refusal. After a Cancel that is the status from before the command only for a
    /// command that put it back at its start (TryBeginImport). A command that shows its start text during its dialog
    /// (Export to Package) puts the status back itself when the user abandons. When the holder goes on, it is its
    /// start text ("Importing...") or that status from before. This guesses nothing about what comes after the dialog.
    /// A status that something else wrote since stays.
    /// </para>
    /// <para>
    /// After a restore the status is a text of the holder only when it is its start text, or the Stop text that the
    /// restore shows again. That is what a command needs at its end (<see cref="IsStatusOfHolder"/>): it puts back the
    /// status from before over a text of the holder, and the status from before is on the bar already otherwise. The
    /// commands that use that rule (FileExistsBeforeOpenAsync, ImportDroppedFilesAsync, the check of the target of
    /// ExportToPackageAsync) show no dialog under the state before the rule is applied. ExportToPackageAsync also
    /// applies it after a dialog, while it still holds the state: after the Abandon answer of its duplicates question.
    /// That works because the restore at the end of the wait leaves its start text ("Exporting...") on the bar, and
    /// the rule accepts the start text.
    /// </para>
    /// </remarks>
    private void AnswerWaitChanged(BusyOperation busy, bool ended)
    {
        if (ReferenceEquals(_closeRefusedWithNoStop?.Busy, busy)) _closeRefusedWithNoStop = null;
        if (busy.HoldsBusyState && StatusMessage == busy.LastOwnStatus
            && busy.LastOwnStatusWhileWaiting is { } written && written != busy.AwaitsAnswer)
        {
            Debug.Assert(written == ended, "a text written while waiting is false after the wait, and the reverse");
            var before = busy.StatusBeforeOwn ?? string.Empty;
            StatusMessage = before;
            // The Stop text stays a text of the holder. Any other status from before is not one.
            busy.LastOwnStatus = busy.StatusBeforeOwnIsOwn ? before : null;
            busy.LastOwnStatusWhileWaiting = null;
            busy.LastOwnStatusNamesStop = false;
        }
    }

    /// <summary>
    /// The check of a helper that a batch calls with its holder as <paramref name="owner"/>: the owner must hold the
    /// busy state of this view model. Each such helper calls it as its first step, before its tests of the package
    /// (EnsureWritable, the one add NewResourceResult.TryAdd, MergeNameMapAsync, SavePackageAsync,
    /// SavePackageAsWithResultAsync, <see cref="TryBeginSave"/>, the DBC clean up), so a defect of the caller fails in
    /// the same way in every state of the package (issue #249).
    /// </summary>
    /// <param name="owner">The holder that the caller passed.</param>
    /// <remarks>
    /// An owner that does not hold the state is suspended (<see cref="BusyOperation.Suspend"/>), released for good (a
    /// resume that failed, <see cref="BusyOperation.Abandon"/>), ended, or the holder of another view model. Before
    /// issue #245, the gate let such an owner pass when no operation held the state, and the caller could change the
    /// package with no busy state held: a save, a close or a commit prompt could run at the same time. No path passes
    /// such an owner on purpose: an import whose questions stopped it returns before it writes
    /// (ImportEnd.NotStarted). So it is a defect of the caller, and the throw ends the command as a failure before
    /// anything is changed, as <see cref="BusyOperation.Suspend"/> does for its rules. Before issue #249, the helpers
    /// tested the package first, so with no open package (and, for MergeNameMapAsync, a package open read-only) such
    /// an owner got a plain refusal and no throw.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><paramref name="owner"/> does not hold the busy state of this view
    /// model.</exception>
    private void ThrowIfNotHolder(BusyOperation owner) =>
        owner.ThrowIfNotHolding(this, "Only the operation that holds the busy state can change the package as its owner.");

    /// <summary>
    /// The first close of the window that was refused while Stop could not end the holder (<see cref="CannotStop"/>)
    /// and since which the holder reported no progress, or null. It is the state of the way out of an operation that
    /// hangs (<see cref="RefuseWindowCloseWhileBusyAsync"/>).
    /// </summary>
    /// <remarks>
    /// It is cleared when the busy state is released (<see cref="ReleaseBusy"/>), when Stop becomes available
    /// (NotifyBusyStateChanged), when its holder starts or ends a wait for an answer in a dialog
    /// (<see cref="AnswerWaitChanged"/>) and by a close request while Stop is available. A close request that
    /// finds another holder or other progress replaces it, so the quiet time starts again.
    /// </remarks>
    private CloseRefusal? _closeRefusedWithNoStop;

    /// <param name="Busy">The holder of the busy state at the refusal.</param>
    /// <param name="Mark">Its progress at the refusal.</param>
    /// <param name="Since">The time of the refusal (<see cref="TimeProvider.GetTimestamp"/> of <see cref="Clock"/>).</param>
    private sealed record CloseRefusal(BusyOperation Busy, ProgressMark Mark, long Since);

    /// <summary>The progress of the holder and of the progress bar (a save reports to the bar only).</summary>
    private readonly record struct ProgressMark(int Completed, int Total, double Value, double Maximum, string Text);

    private ProgressMark MarkOf(BusyOperation busy) =>
        new(busy.Completed, busy.Total, ProgressValue, ProgressMaximum, ProgressText);

    /// <summary>
    /// The time with no progress, from the first refused close, after which a close request offers the exit
    /// (<see cref="RefuseWindowCloseWhileBusyAsync"/>). Two fast close requests during a healthy write must not offer
    /// it: the exit can damage the file that a moment of waiting would complete.
    /// </summary>
    internal static readonly TimeSpan ExitOfferQuietTime = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The clock of <see cref="ExitOfferQuietTime"/> (its timestamp), and of the time in the names of the files
    /// of external edits (its time of day, <c>ExternalEditFile</c>). A test replaces it.
    /// </summary>
    internal TimeProvider Clock { get; init; } = TimeProvider.System;

    /// <summary>
    /// Ends the process after the user chose to exit while an operation does not end
    /// (<see cref="RefuseWindowCloseWhileBusyAsync"/>). It does not close the window: the close disposes the package,
    /// and that waits for the write that hangs. It does not return. A test replaces it with an action that returns,
    /// and only for that case the caller has a return statement after the call.
    /// </summary>
    internal Action ExitProcess { get; init; } = ExitNow;

    private static void ExitNow()
    {
        // Environment.Exit runs the shutdown of the runtime on this thread, and that can wait for something that the
        // hanging write holds. The exit is the one promise of this path, so a second thread ends the process if the
        // normal exit did not.
        var watchdog = new Thread(static () =>
        {
            Thread.Sleep(TimeSpan.FromSeconds(5));
            try
            {
                Process.GetCurrentProcess().Kill();
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
            {
                // The process ends in each case. FailFast is louder (a crash report), so it is the last way only.
                Environment.FailFast("TS4Tools did not end after the user chose to exit while an operation did not end.");
            }
        })
        { IsBackground = true, Name = "exit watchdog" };
        watchdog.Start();
        Environment.Exit(1);
    }

    /// <summary>The title of the question of <see cref="RefuseWindowCloseWhileBusyAsync"/>.</summary>
    internal const string ExitWhileBusyTitle = "Exit TS4Tools";

    /// <summary>The index of "Exit anyway" in <see cref="ExitWhileBusyOptions"/>.</summary>
    internal const int ExitAnywayAnswer = 0;

    /// <summary>The index of "Keep waiting" in <see cref="ExitWhileBusyOptions"/>: the default and the answer of Escape.</summary>
    internal const int KeepWaitingAnswer = 1;

    /// <summary>The answers of the question of <see cref="RefuseWindowCloseWhileBusyAsync"/>.</summary>
    internal static IReadOnlyList<string> ExitWhileBusyOptions { get; } = ["E_xit anyway", "_Keep waiting"];

    /// <summary>
    /// True if Stop cannot end <paramref name="busy"/> now: Stop is disabled (a single import after it read its file,
    /// a single export, the write of a target, a save that replaces the file), or the user pressed it and the
    /// operation did not reach its next safe point yet. A holder that offers Stop once more for a wait
    /// (<see cref="BusyOperation.OffersStopAgain"/>) can be stopped.
    /// </summary>
    private bool CannotStop(BusyOperation busy) => !CanStopBusy || (busy.IsStopRequested && !busy.OffersStopAgain);

    /// <summary>
    /// The file that the running save waits for to open while Stop can end that wait, or null: the open of the file
    /// that Save As wrote (<see cref="SaveSession.ReopenPath"/>, GitHub issue 316). The file is written already then,
    /// so a refusal that says that the save runs and names no Stop is false. A refusal and a refusal of a close name
    /// the wait and Stop in its place (<see cref="ReopenRefusalOf"/>).
    /// </summary>
    /// <remarks>
    /// It is the one place that lets a refusal inside a save session name Stop. A new wait inside a save session that
    /// Stop can end extends it: every other refusal during a save keeps the save text of issue #158.
    /// <para>
    /// The stage of a save before its temporary file is open keeps the refusal of issue #158 ("Wait for the save to
    /// finish."): the save has not written its file yet, and Stop there stops the save. That stage never runs under
    /// an offer of Stop once more inside a save: a save whose holder was stopped throws before it starts
    /// (SavePackageFileAsync), because its token is the token of the holder.
    /// </para>
    /// </remarks>
    private string? StoppableReopenWait(BusyOperation busy) =>
        ActiveSave is { ReopenPath: { } path } && !busy.AwaitsAnswer && !CannotStop(busy) ? path : null;

    /// <summary>
    /// The refusal of a command or of a close during the wait of <see cref="StoppableReopenWait"/>. For a plain Save As
    /// it names the wait and Stop (<see cref="ReopenRefusedStatus"/>, <see cref="ReopenCloseRefusedStatus"/>). For
    /// the Save As of a batch (the auto-save of an import, <see cref="SaveSession.OwnsBusy"/> false) the batch goes on
    /// after the open and Stop stops the batch, so the text also names the batch
    /// (<see cref="OwnerReopenRefusedStatus"/>, <see cref="OwnerReopenCloseRefusedStatus"/>). A batch whose Stop was
    /// pressed late in the write does not go on after the open, and Stop there ends only the wait (the offer of Stop
    /// once more), so it gets the texts of a plain Save As.
    /// </summary>
    /// <param name="busy">The holder.</param>
    /// <param name="path">The file that the save waits for (<see cref="StoppableReopenWait"/>).</param>
    /// <param name="close">True for a refusal of a close.</param>
    private string ReopenRefusalOf(BusyOperation busy, string path, bool close)
    {
        var save = ActiveSave!;
        if (save.OwnsBusy || busy.IsStopRequested)
        {
            return close ? ReopenCloseRefusedStatus(save.FileName, path) : ReopenRefusedStatus(save.FileName, path);
        }
        var progress = busy.DescribeProgress();
        return close
            ? OwnerReopenCloseRefusedStatus(progress, save.FileName, path)
            : OwnerReopenRefusedStatus(progress, save.FileName, path);
    }

    /// <summary>What holds the busy state, for a text about a close: the file of a save, or the operation with its count.</summary>
    private string DescribeBusyForClose(BusyOperation busy) =>
        ActiveSave is { } save ? $"Saving {save.FileName}" : busy.DescribeProgress();

    /// <summary>The status message when a close of the window is refused while the busy state is held.</summary>
    /// <param name="busy">The holder of the busy state.</param>
    /// <param name="exitOfferIn">
    /// Null while Stop can end the holder. Else (<see cref="CannotStop"/>) the time until a close request offers the
    /// exit: the text then does not say "press Stop" (issue #170), and it names that close request as the way out of
    /// an operation that hangs.
    /// </param>
    /// <remarks>
    /// While the holder waits for an answer in a dialog (<see cref="BusyOperation.AwaitsAnswer"/>, issue #319), Stop
    /// cannot end it, so the text has a time too. It says to answer the dialog first, and it names the later close
    /// request as the way out of a dialog that the user cannot find or answer (a portal file picker that never
    /// returns, for example). Every refusal of a close goes through this method, so each entry point says the same.
    /// </remarks>
    private string CloseRefusedMessage(BusyOperation busy, TimeSpan? exitOfferIn)
    {
        if (busy.AwaitsAnswer)
        {
            var answer = $"{DescribeBusyForClose(busy)}. {AnswerTheDialogFirst}";
            // CannotStop is always true while the holder waits, so the callers always give a time.
            if (exitOfferIn is not { } left) return answer;
            const string cannot = "If you cannot find or answer it, close the window again";
            if (left <= TimeSpan.Zero) return $"{answer} {cannot} to exit.";
            return $"{answer} {cannot} in {SecondsText(left)} to exit.";
        }

        // While Save As waits for the open of the file that it wrote, Stop ends that wait: the text names both.
        if (exitOfferIn == null && StoppableReopenWait(busy) is { } reopen)
        {
            return ReopenRefusalOf(busy, reopen, close: true);
        }

        var wait = $"{DescribeBusyForClose(busy)}. Close the window after {(ActiveSave != null ? "the save" : "it ends")}";
        if (exitOfferIn is { } time)
        {
            // After "Keep waiting" the next close request asks at once.
            if (time <= TimeSpan.Zero) return $"{wait}. If it hangs, close the window again to exit without it.";
            return $"{wait}. If it hangs, close the window again in {SecondsText(time)} to exit without it.";
        }
        // A save names no Stop, as before (issue #158).
        return ActiveSave != null ? $"{wait}." : $"{wait}, or press Stop.";
    }

    /// <summary>"10 seconds" or "1 second": a time that is left, rounded up to whole seconds.</summary>
    private static string SecondsText(TimeSpan time)
    {
        var seconds = (int)Math.Ceiling(time.TotalSeconds);
        return $"{seconds:N0} {(seconds == 1 ? "second" : "seconds")}";
    }

    /// <summary>
    /// Refuses the close for a holder that Stop cannot end, as its first refusal: the quiet time of the exit question
    /// starts here, as the text says.
    /// </summary>
    private void RefuseCloseWithNoStop(BusyOperation busy)
    {
        _closeRefusedWithNoStop = new CloseRefusal(busy, MarkOf(busy), Clock.GetTimestamp());
        SetStatusOf(busy, CloseRefusedMessage(busy, ExitOfferQuietTime));
    }

    /// <summary>
    /// Refuses the close for <paramref name="busy"/> with the text for its state, as a first refusal. A holder that
    /// waits for an answer in a dialog has no Stop (<see cref="CannotStop"/>), so it takes the route of
    /// <see cref="RefuseCloseWithNoStop"/>, and <see cref="CloseRefusedMessage"/> gives the text about the dialog.
    /// </summary>
    private void RefuseCloseFirstTime(BusyOperation busy)
    {
        if (CannotStop(busy))
        {
            RefuseCloseWithNoStop(busy);
            return;
        }
        _closeRefusedWithNoStop = null;
        // The text names Stop unless a save runs, or when Save As waits for the open of the file that it wrote
        // (CloseRefusedMessage). A holder that waits for an answer is not here.
        SetStatusOf(busy, CloseRefusedMessage(busy, exitOfferIn: null),
            namesStop: ActiveSave == null || StoppableReopenWait(busy) != null);
    }

    /// <summary>
    /// The question of <see cref="RefuseWindowCloseWhileBusyAsync"/>: what is known about the operation, and what the
    /// exit can leave behind.
    /// </summary>
    /// <remarks>
    /// The text says "reported no progress", not "made no progress": a single import or export and the write of an
    /// export target report nothing while they work, and a save reports the copy over the file in large steps. So the
    /// program cannot know that the operation hangs, and the text says that too.
    /// <para>
    /// Every write of a package goes through DbpfPackage.SaveAsync or SaveAsAsync: the save of the open package, and
    /// the write of the target of Export to Package, which holds the busy state with no <c>ActiveSave</c>. They
    /// write the complete new package to a temporary file (TemporaryFile.Beside, or Path.GetTempFileName when the
    /// folder refuses a new file) and then put it in place. After an exit in that last step, the temporary file can
    /// be the only complete copy, so the text never says that the user can delete it without a look.
    /// </para>
    /// </remarks>
    private string ExitWhileBusyQuestion(string what, TimeSpan quiet, bool awaitsAnswer)
    {
        if (awaitsAnswer)
        {
            // The holder waits in its own dialog (issue #319): it writes nothing while it waits, so the text does not
            // say that it can hang in a write. The risk of the exit is the same for the changes and the settings.
            return $"{what} waits for an answer in a dialog that is open. Answer that dialog to go on. If you cannot "
                + "find or answer it, you can exit without the operation."
                + "\n\nExit anyway? The operation ends where it is, and changes that are not saved are lost. The "
                + "window settings are not saved.";
        }

        var name = ActiveSave is { } save ? save.FileName : "<name of the package>";
        var seconds = Math.Floor(quiet.TotalSeconds).ToString("N0", CultureInfo.CurrentCulture);
        // "A file that it writes": an import of one resource holds the busy state too, and it writes no file.
        return $"{what} reported no progress in the last {seconds} seconds. It can still be at "
            + "work: a slow disk or share can report nothing for a long time."
            + "\n\nExit anyway? A file that it writes can be left incomplete or damaged, and changes that are not "
            + "saved are lost. The window settings are not saved."
            + "\n\nIf a package is damaged after the exit: the write of a package first writes the complete new "
            + $"package to a temporary file. That file is beside the package that is written, with a name like "
            + $"{name}.tmp-xxxxxxxx. When that folder accepts no new file, it is in {ErrorText.Redact(Path.GetTempPath())} "
            + "with a name that starts with tmp. It can hold the complete package, so look at it before you delete it.";
    }

    /// <summary>True while the question to exit is open. A close request does nothing then.</summary>
    private bool _exitQuestionOpen;

    /// <summary>
    /// The check of a close of the window while the busy state is held: refuses the close and says why. Closing the
    /// window would dispose the package halfway through a save or a batch.
    /// </summary>
    /// <remarks>
    /// <para>
    /// No legacy counterpart: the legacy save and the legacy batches block the UI thread
    /// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 841-865), so the window cannot be closed during them, and
    /// an operation that hangs leaves only the end of the process by the system.
    /// </para>
    /// <para>
    /// An operation that Stop cannot end (<see cref="CannotStop"/>) can hang, for example a write to a network share
    /// that does not answer. The first close request is refused as every other one, and it starts a quiet time. A
    /// close request after <see cref="ExitOfferQuietTime"/> with the same holder, still with no Stop and with no
    /// progress since then, asks whether to exit anyway and states the risk (issue #170). Progress in between starts
    /// the quiet time again: an operation that moves does not hang, and the exit would damage what a moment of
    /// waiting completes. After "Exit anyway" the process ends (<see cref="ExitProcess"/>). The settings are not
    /// saved, and unsaved changes are lost: the question says so.
    /// </para>
    /// <para>
    /// A holder that waits for an answer in its own dialog (issue #319) has no Stop either, and takes the same route.
    /// It does not hang, but a dialog can fail to return (a portal file picker) or be out of sight, and before issue
    /// #319 the user could press Stop there. The status says to answer the dialog first, and the question says that
    /// the operation waits in a dialog (<see cref="CloseRefusedMessage"/>, <see cref="ExitWhileBusyQuestion"/>).
    /// The quiet time starts again when the wait starts or ends (<see cref="AnswerWaitChanged"/>).
    /// </para>
    /// <para>
    /// The close of the window can itself wait for an operation: the user answers "Save" at its question, and that
    /// save hangs. The window sends each further close request to <see cref="RefuseCloseRequestDuringCloseAsync"/>,
    /// so the same rule applies there.
    /// </para>
    /// <para>
    /// Limits: while another question of the close is open (commit, save), a close request with no holder of the
    /// busy state does nothing. While the exit question is open, a close request does nothing
    /// (<see cref="_exitQuestionOpen"/>). A log-off of the system is a close request like any other.
    /// </para>
    /// </remarks>
    /// <returns>True if the window must stay open.</returns>
    private async Task<bool> RefuseWindowCloseWhileBusyAsync(BusyOperation busy)
    {
        // One question at a time, for every path that leads here: a close request that comes while the question is
        // open changes nothing. A second question on top of the first one would have its own "Exit anyway".
        if (_exitQuestionOpen) return true;

        // A holder that waits for an answer in a dialog has no Stop either (CannotStop), so it takes the same route:
        // a dialog that never returns, or that the user cannot find, must not leave only a kill of the process. The
        // texts say to answer the dialog first (CloseRefusedMessage, ExitWhileBusyQuestion).
        if (!CannotStop(busy))
        {
            RefuseCloseFirstTime(busy);
            return true;
        }

        var mark = MarkOf(busy);
        if (_closeRefusedWithNoStop is not { } first || !ReferenceEquals(first.Busy, busy) || first.Mark != mark)
        {
            // The first refusal, or the operation reported progress since the last one: the quiet time starts here.
            RefuseCloseWithNoStop(busy);
            return true;
        }

        var quiet = Clock.GetElapsedTime(first.Since);
        if (quiet < ExitOfferQuietTime)
        {
            SetStatusOf(busy, CloseRefusedMessage(busy, ExitOfferQuietTime - quiet));
            return true;
        }

        var what = DescribeBusyForClose(busy);
        int answer;
        _exitQuestionOpen = true;
        try
        {
            // Not through the decorator of ResourceOpsDialogs: the question is never one of the holder, so it does not
            // mark the holder as waiting for an answer (issue #319). A holder that works goes on while it is open.
            // A holder that waits in its own dialog keeps that mark, and only its answer ends the mark.
            answer = await UndecoratedResourceOpsDialogs.AskChoiceAsync(
                ExitWhileBusyQuestion(what, quiet, busy.AwaitsAnswer), ExitWhileBusyTitle, ExitWhileBusyOptions,
                defaultIndex: KeepWaitingAnswer, cancelIndex: KeepWaitingAnswer);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The question could not be shown. On each path the exception would leave the close handler of the
            // window (async void) and end the application in the middle of the write that the user waits for. So
            // it counts as "Keep waiting", and the next close request asks again.
            Debug.WriteLine($"Exit question failed: {ErrorText.Full(ex)}");
            SetStatusOf(busy, $"{CloseRefusedMessage(busy, TimeSpan.Zero)} (The question to exit failed: {ErrorText.Of(ex)})");
            return true;
        }
        finally
        {
            _exitQuestionOpen = false;
        }

        // Everything below reads the state again: it can change while the question is open.
        var recordStands = ReferenceEquals(_closeRefusedWithNoStop, first);
        if (!ReferenceEquals(BusyHolder, busy))
        {
            // The operation ended, or it gave up the busy state for a question of its own (Suspend). Nothing blocks
            // the close for it now. For "Exit anyway" with no holder of the busy state the result is false. The
            // close of the window then goes on with the normal close, which asks about unsaved changes.
            // RefuseCloseRequestDuringCloseAsync does nothing with it: see there.
            if (BusyHolder is { } other)
            {
                // Another operation holds the busy state now. The status names it, for each answer.
                RefuseCloseFirstTime(other);
                return true;
            }
            if (answer == ExitAnywayAnswer) return false;
            StatusMessage = $"{what} no longer blocks the close. The window stays open.";
            return true;
        }
        if (!recordStands || !CannotStop(busy) || MarkOf(busy) != mark)
        {
            // Stop works again (a save phase ended), or the operation reported progress while the question was open,
            // so it does not hang. The record is gone when one of these happened and was undone before the answer:
            // Stop came back and went away, or the holder gave up the busy state for a question of its own and took
            // it again (ReleaseBusy and NotifyBusyStateChanged clear the record), or the holder started or ended a
            // wait for an answer in a dialog (AnswerWaitChanged clears it). No exit, also for "Exit anyway": the
            // answer was for an operation in the state that the question described.
            RefuseCloseFirstTime(busy);
            return true;
        }
        if (answer == ExitAnywayAnswer)
        {
            ExitProcess();
            // Reached only with the action of a test: the real one does not return.
            return true;
        }

        // "Keep waiting": the refusal stays as it is, so the next close request asks again while nothing is reported.
        SetStatusOf(busy, CloseRefusedMessage(busy, TimeSpan.Zero));
        return true;
    }

    /// <summary>
    /// A close request of the window that comes while an earlier close request is still at work
    /// (<see cref="PrepareWindowCloseAsync"/> did not return yet). The window stays open in each case. When that
    /// earlier close waits for an operation that holds the busy state, this is the check of
    /// <see cref="RefuseWindowCloseWhileBusyAsync"/>: the status text, and after the quiet time the question to exit.
    /// </summary>
    /// <remarks>
    /// The usual case of issue #170: the user closes the window with unsaved changes and answers "Save", and the
    /// save hangs while it replaces the file, with no Stop. The window ignores a close request while its close is
    /// at work, so without this method the user could not reach the question and had to end the process. With no
    /// holder of the busy state (a question of the close about the package is open, or the settings are saved) the
    /// method does nothing. It also does nothing while the exit question is open, from this method or from the
    /// close itself, or while the question about open external programs is open
    /// (<see cref="RefuseWindowCloseWhileProgramRunsAsync"/>): there is one question at a time.
    /// <para>
    /// The result of the check is not used. It is false when the user answered "Exit anyway" after the operation
    /// ended and no other one holds the busy state. The close that was at work then went on by itself: it closes
    /// the window, or it stopped and its status text says why (a save that failed, for example). This method sets
    /// no text then, so that text stays.
    /// </para>
    /// </remarks>
    internal async Task RefuseCloseRequestDuringCloseAsync()
    {
        // The question about the open external programs is a question of the close too (issue #324): one question
        // at a time.
        if (_disposed || _programQuestionOpen || BusyHolder is not { } busy) return;
        await RefuseWindowCloseWhileBusyAsync(busy);
    }

    /// <summary>Stops the operation that holds the busy state, at its next safe point (button and Escape).</summary>
    [RelayCommand(CanExecute = nameof(CanStopBusy))]
    private void StopBusy()
    {
        // CanStopBusy, not the holder's CanStop: a save that runs as a phase of the holder disables Stop while it
        // replaces the file.
        if (!CanStopBusy || BusyHolder is not { } busy) return;

        // The text first: a command that waits for the token (WaitUnlessStoppedAsync) can end inside RequestStop,
        // because the continuation of its await runs inline on this thread, and its last status must stay.
        // While Save As waits for the open of the file that it wrote (SaveSession.ReopenPath), the save is done: Stop
        // ends that wait, and for the auto-save of a batch it stops the batch too.
        SetStatusOf(busy,
            busy.OffersStopAgain ? StoppingTheWaitStatus
            : ActiveSave is { ReopenPath: not null, OwnsBusy: true } ? StoppingTheWaitStatus
            : ActiveSave is { ReopenPath: not null } ? $"Stopping: {busy.Name.ToLowerInvariant()}..."
            : ActiveSave != null ? "Stopping the save..."
            : $"Stopping: {busy.Name.ToLowerInvariant()}...",
            trueInEitherWaitState: true);
        busy.RequestStop();
    }

    /// <summary>The status after a press of Stop that ends a wait of <see cref="BusyOperation.OfferStopAgain"/>.</summary>
    internal const string StoppingTheWaitStatus = "Stopping the wait...";

    private void ResetProgress()
    {
        IsProgressIndeterminate = true;
        ProgressValue = 0;
        ProgressMaximum = 1;
        ProgressText = string.Empty;
        NotifyBusyDisplayChanged();
    }

    /// <summary>Clears the count of <paramref name="operation"/>, unless a save of it shows its own progress.</summary>
    private void ResetBusyProgress(BusyOperation operation)
    {
        if (ReferenceEquals(BusyHolder, operation) && ActiveSave == null) ResetProgress();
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
        if (!ReferenceEquals(BusyHolder, operation) || ActiveSave != null || operation.Total <= 0) return;

        ProgressMaximum = operation.Total;
        ProgressValue = Math.Clamp(operation.Completed, 0, operation.Total);
        IsProgressIndeterminate = false;
        ProgressText = $"{operation.Name}: {operation.DescribeCount()}";
        NotifyBusyDisplayChanged();
    }

    /// <summary>
    /// Announces a change of Stop or of the wait for an answer, if <paramref name="operation"/> holds the state.
    /// </summary>
    private void ApplyCanStop(BusyOperation operation)
    {
        if (ReferenceEquals(BusyHolder, operation)) NotifyBusyStateChanged();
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

    /// <summary>How a batch of <see cref="BusyOperation.RunItemsAsync"/> ended.</summary>
    /// <param name="Stopped">Whether the user pressed Stop: the item of <paramref name="Index"/> did not start.</param>
    /// <param name="Index">The item that did not start (a stop), or the item that ended the batch; the count of items
    /// when every item ran.</param>
    internal readonly record struct BatchEnd(bool Stopped, int Index);

    /// <summary>
    /// One operation that holds the busy state: its name and count for the status bar, the token that Stop cancels,
    /// and the end of the state when it is disposed.
    /// </summary>
    /// <remarks>
    /// Reports and Stop are made on the UI thread. A report of <see cref="Report"/> is applied at once; the report of
    /// each item of <see cref="RunItemsAsync"/> is applied at the next yield or at the end (issue #173, see
    /// <see cref="ReportDeferred"/>). Before, a report from another thread
    /// was posted to the synchronization context of the holder, but no caller reports from another thread: the work
    /// that runs off the UI thread (Task.Run) reports nothing, and the progress of a save goes through
    /// <see cref="SaveSession.Report"/>, which posts itself (issue #172 point 6).
    /// </remarks>
    internal sealed class BusyOperation : IDisposable
    {
        private readonly MainWindowViewModel _owner;
        private readonly CancellationTokenSource _stop = new();
        // The context the holder was created on: only the yield between two items uses it, to find the dispatcher.
        private readonly SynchronizationContext? _context = SynchronizationContext.Current;
        private TaskCompletionSource _finished = NewFinished();
        private bool _canStop = true;
        private HolderState _state = HolderState.Holding;
        private int _packageChangesAtTake;
        private long _lastYield = Stopwatch.GetTimestamp();

        /// <summary>
        /// Where the holder is in its life. Each transition is in one method: <see cref="Suspend"/> (Holding to
        /// Suspended), <see cref="TryResume"/> (Suspended to Holding, or to Released if it fails),
        /// <see cref="Abandon"/> (Suspended to Released) and <see cref="Dispose"/> (any state to Ended).
        /// </summary>
        private enum HolderState
        {
            /// <summary>It was made to hold the busy state (<see cref="TryBeginBusy"/>), or it took it again.</summary>
            Holding,

            /// <summary>It released the state for a time (<see cref="Suspend"/>), and can take it again.</summary>
            Suspended,

            /// <summary>
            /// It released the state for good before its end: a resume failed, or it gave up the resume. It never takes
            /// the state again. <see cref="Dispose"/> still ends it.
            /// </summary>
            Released,

            /// <summary>It ended (<see cref="Dispose"/>).</summary>
            Ended,
        }

        /// <summary>
        /// The last status text that this holder caused while it held the state (see SetStatusOf), or null. A
        /// command compares the status with it, not with a text built again: the count and the name of a phase can
        /// change after the text was set.
        /// </summary>
        internal string? LastOwnStatus { get; set; }

        /// <summary>
        /// Whether <see cref="LastOwnStatus"/> was written while this holder waited for an answer (true) or while it
        /// worked (false), or null for a text that is true in either state (the Stop text). A text is false in the
        /// other state (see SetStatusOf and AnswerWaitChanged).
        /// </summary>
        internal bool? LastOwnStatusWhileWaiting { get; set; }

        /// <summary>
        /// Whether <see cref="LastOwnStatus"/> is a text that says to press Stop and that ForgetStopTextOfHolder removes
        /// when Stop can no longer end the holder: a refusal or a refusal of a close, written while Stop could end the
        /// holder. It is false for the text of an offer of Stop once more (<see cref="OfferStopAgain"/>), which its scope
        /// removes at its Dispose, and false after the text was removed (see SetStatusOf and ForgetStopTextOfHolder).
        /// </summary>
        internal bool LastOwnStatusNamesStop { get; set; }

        /// <summary>
        /// The status that the bar showed before the text of this holder replaced it (see SetStatusOf). A change of
        /// the wait state puts it back over a text of the holder that is false then (AnswerWaitChanged).
        /// </summary>
        internal string? StatusBeforeOwn { get; set; }

        /// <summary>Whether <see cref="StatusBeforeOwn"/> is a text of this holder too (the Stop text).</summary>
        internal bool StatusBeforeOwnIsOwn { get; set; }

        /// <summary>
        /// Whether this object holds the busy state now: it is not suspended, released or ended. The gate
        /// (<see cref="RefuseWhileBusy"/>) accepts an owner only then.
        /// </summary>
        internal bool HoldsBusyState => _state == HolderState.Holding && ReferenceEquals(_owner.BusyHolder, this);

        /// <summary>
        /// Throws unless this object holds the busy state (<see cref="HoldsBusyState"/>) of
        /// <paramref name="viewModel"/>. The one test of the gate for an owner (<see cref="ThrowIfNotHolder"/>) and of
        /// <see cref="Suspend"/>. It checks the view model too: the test of <see cref="HoldsBusyState"/> asks the view
        /// model of this object, and a holder of another view model must not pass the gate of this one.
        /// </summary>
        /// <param name="viewModel">The view model whose state the caller changes.</param>
        /// <param name="message">The message of the exception.</param>
        /// <exception cref="InvalidOperationException">This object does not hold the busy state of
        /// <paramref name="viewModel"/>.</exception>
        internal void ThrowIfNotHolding(MainWindowViewModel viewModel, string message)
        {
            if (!ReferenceEquals(_owner, viewModel) || !HoldsBusyState) throw new InvalidOperationException(message);
        }

        /// <summary>
        /// Records the count of package changes when the holder takes the busy state (<see cref="BeginBusy"/>), for the
        /// test in <see cref="Suspend"/>.
        /// </summary>
        internal void RecordTake(int packageChanges) => _packageChangesAtTake = packageChanges;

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
            _owner.ResetBusyProgress(this);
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
        /// package (today only the import of packages, at its start: AskBeforeAutoSaveAsNeededAsync, issue #245). After
        /// the resume it must look at the state again: anything can happen while the state is released. No legacy
        /// counterpart: the legacy import runs on the UI thread, and its questions block the window.
        /// <para>
        /// Each rule is checked with a throw, before anything is released, so a call that breaks one leaves the state
        /// as it was, held by this object, and its <c>finally</c> ends it. A <c>Debug.Assert</c> is not enough: a
        /// Release build drops it. A suspend while a save of the holder runs would clear <see cref="IsBusy"/> while
        /// <see cref="IsSaving"/> is set, and the commands that wait for the state would run during the save. A
        /// suspend after the holder changed the package (it counts the changes since it took the state:
        /// <see cref="_packageChanges"/>) would let a commit prompt and other commands run on a half-done batch, and
        /// the import could no longer say that it imports every source package or none. These are defects of the
        /// caller, not states that a user can reach, so the throw ends the command as a failure.
        /// </para>
        /// </remarks>
        /// <exception cref="InvalidOperationException">This object does not hold the busy state (it is suspended,
        /// released or ended, or another operation holds the state), a save runs, or the holder changed the package
        /// since it took the state.</exception>
        internal void Suspend()
        {
            ThrowIfNotHolding(_owner, "Only the operation that holds the busy state can be suspended.");
            if (_owner.ActiveSave != null)
            {
                throw new InvalidOperationException("The busy state cannot be suspended while a save runs.");
            }
            if (_owner._packageChanges != _packageChangesAtTake)
            {
                throw new InvalidOperationException(
                    "The busy state cannot be suspended after its holder changed the package.");
            }

            _state = HolderState.Suspended;
            _owner.SuspendBusy(this);
            _finished.TrySetResult();
        }

        /// <summary>
        /// Takes the busy state again after <see cref="Suspend"/>, as the same holder. Call it with no await after the
        /// last look at the state.
        /// </summary>
        /// <returns>False if another operation holds the state now (the status bar then says so). This object is then
        /// released for good: it never takes the state again, so a later call cannot take the state after its caller
        /// reported that it stopped. Its <see cref="Dispose"/> still reports dropped edits once, and it does not touch
        /// the state of the other operation.</returns>
        /// <exception cref="InvalidOperationException">This object is not suspended.</exception>
        internal bool TryResume()
        {
            if (_state != HolderState.Suspended)
            {
                throw new InvalidOperationException("Only a suspended operation can take the busy state again.");
            }

            // The waiters of the suspend were released: the next waiters wait for the next release.
            var finished = _finished;
            _finished = NewFinished();
            if (!_owner.TryResumeBusy(this))
            {
                // The task of the suspend is complete: the work that waits from now on does not wait for this object.
                _finished = finished;
                _state = HolderState.Released;
                return false;
            }

            _state = HolderState.Holding;
            return true;
        }

        /// <summary>
        /// Gives up the resume after <see cref="Suspend"/>: the holder is released for good and never takes the busy
        /// state again. A caller that stops after its questions calls it, so that no later call can take the state
        /// after the status said that the operation did not start. <see cref="Dispose"/> still ends the operation.
        /// </summary>
        /// <exception cref="InvalidOperationException">This object is not suspended.</exception>
        internal void Abandon()
        {
            if (_state != HolderState.Suspended)
            {
                throw new InvalidOperationException("Only a suspended operation can give up the busy state for good.");
            }
            _state = HolderState.Released;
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
                _owner.ApplyCanStop(this);
            }
        }

        /// <summary>
        /// Reports a count: <paramref name="completed"/> of <paramref name="total"/> items done. The count goes to the
        /// progress bar at once.
        /// </summary>
        public void Report(int completed, int total)
        {
            SetCount(completed, total);
            ApplyProgress();
        }

        /// <summary>
        /// Whether <see cref="Completed"/> and <see cref="Total"/> hold a count that the progress bar does not show yet
        /// (<see cref="ReportDeferred"/>).
        /// </summary>
        private bool _progressPending;

        private void SetCount(int completed, int total)
        {
            Total = Math.Max(total, 0);
            Completed = Math.Clamp(completed, 0, Total);
        }

        /// <summary>
        /// The report of an item done in <see cref="RunLoopAsync"/>: it sets <see cref="Completed"/> and
        /// <see cref="Total"/> at once, and the progress bar takes the count at the next point where the window can
        /// show it (<see cref="ApplyPendingProgress"/>).
        /// </summary>
        /// <remarks>
        /// Issue #173 point 1: before, each item set the four bound properties and built the text of the count. A
        /// batch of 10,000 small items raised about 20,000 notifications and built 10,000 texts, and the window
        /// showed only the count of each yield (each <see cref="BusyYieldInterval"/>). Core throttles the progress of
        /// a save for the same reason (SaveProgressThrottle). The count is applied before each point where the window
        /// can paint it or where code outside the loop can read it: before a yield to the window, before the test
        /// seam between two items, before an item that awaits (it can show a dialog), and when the loop ends (also
        /// with a stop or an exception). So no window and no reader of the properties sees a count older than the
        /// one of the last yield, and the last count of a batch is always shown. The text that names a count after a
        /// batch (<see cref="StoppedSummary"/>, the status) comes from the counts of the batch, not from the
        /// properties. No legacy counterpart: legacy batches show no progress.
        /// </remarks>
        private void ReportDeferred(int completed, int total)
        {
            SetCount(completed, total);
            _progressPending = true;
        }

        /// <summary>Shows the count in the progress bar (<see cref="ApplyBusyProgress"/>).</summary>
        private void ApplyProgress()
        {
            _progressPending = false;
            _owner.ApplyBusyProgress(this);
        }

        /// <summary>Shows a count of <see cref="ReportDeferred"/> that is not shown yet.</summary>
        private void ApplyPendingProgress()
        {
            if (_progressPending) ApplyProgress();
        }

        /// <summary>
        /// The entries whose rows a batch of <see cref="RunLoopAsync"/> changed and did not refresh yet; null outside
        /// such a batch. <see cref="SupersedeEntry"/> adds to it when an add of the batch replaces a resource
        /// (<see cref="NewResourceResult.TryAdd"/>), and the rows are refreshed at each point where the window can
        /// show them (<see cref="ApplyPendingRows"/>) and at the end of the batch.
        /// </summary>
        /// <remarks>
        /// Issue #173: before, each replaced resource of a paste or an import refreshed its rows at once, with a pass
        /// over all rows and an announcement of the selection state (five properties, each a pass over the selection
        /// when it is read). A Replace paste of 20,000 resources took 10 seconds of that. The rows and the selection
        /// state are brought up to date at each yield (<see cref="YieldIfDueAsync"/>), at the seam of the tests,
        /// before a save of this operation (an auto-save of an import) and at the end of the batch. Between those
        /// points the window can also paint during an await inside an item (the read of a source file, an error
        /// message), and it then shows the rows that the batch replaced so far as they were before.
        /// </remarks>
        internal HashSet<IResourceIndexEntry>? RowsToRefresh { get; private set; }

        /// <summary>The live entries by key for the adds of this operation (<see cref="LiveEntries"/>).</summary>
        private LiveEntryIndex? _liveEntries;

        /// <summary>
        /// The first live entry of a key in the open package, as <see cref="DbpfPackage.Find(ResourceKey)"/> gives it,
        /// with no pass over the index for each add of a batch (issue #173). Built at the first use. It follows the
        /// adds and the marks of deleted entries, and it is built again after the package read its index again (an
        /// auto-save of an import that holds the busy state; see <see cref="LiveEntryIndex"/>). It stops following the
        /// package at the end of the operation (<see cref="Dispose"/>).
        /// </summary>
        internal LiveEntryIndex LiveEntries(DbpfPackage package)
        {
            if (_liveEntries == null || !_liveEntries.IsFor(package))
            {
                _liveEntries?.Dispose();
                _liveEntries = new LiveEntryIndex(package);
            }
            return _liveEntries;
        }

        /// <summary>The index of <see cref="LiveEntries"/> if it was built, else null (for tests; it is disposed
        /// after the operation ended, and its counts stay readable).</summary>
        internal LiveEntryIndex? LiveEntriesIfBuilt => _liveEntries;

        /// <summary>Keeps <see cref="LiveEntries"/>, if it was built, in step with an add of this operation.</summary>
        internal void EntryAdded(DbpfPackage package, IResourceIndexEntry entry)
        {
            if (_liveEntries != null && _liveEntries.IsFor(package)) _liveEntries.Added(entry);
        }

        private IDisposable? _selectionStateDeferral;
        private int _batchDepth;

        /// <summary>Starts the deferred refresh of rows of a batch (<see cref="RowsToRefresh"/>); batches can nest.</summary>
        private void BeginBatchRows()
        {
            if (_batchDepth++ > 0) return;
            RowsToRefresh = new HashSet<IResourceIndexEntry>(ReferenceEqualityComparer.Instance);
            _selectionStateDeferral = _owner.DeferSelectionState();
        }

        /// <summary>
        /// Refreshes the rows of <see cref="RowsToRefresh"/> and announces a pending selection state: at a point where
        /// the window can show them.
        /// </summary>
        private void ApplyPendingRows()
        {
            if (RowsToRefresh is { Count: > 0 } rows)
            {
                try
                {
                    _owner.RefreshItemsFor(rows);
                }
                finally
                {
                    rows.Clear();
                }
            }

            if (_selectionStateDeferral != null) _owner.ApplyPendingSelectionState();
        }

        /// <summary>Ends the deferred refresh of <see cref="BeginBatchRows"/>, and applies what is pending.</summary>
        private void EndBatchRows()
        {
            if (--_batchDepth > 0) return;
            try
            {
                ApplyPendingRows();
            }
            finally
            {
                RowsToRefresh = null;
                var deferral = _selectionStateDeferral;
                _selectionStateDeferral = null;
                deferral?.Dispose();
            }
        }

        /// <summary>Shows the pending count and rows (<see cref="ApplyPendingProgress"/>, <see cref="ApplyPendingRows"/>).</summary>
        private void ApplyPending()
        {
            ApplyPendingProgress();
            ApplyPendingRows();
        }

        /// <summary>Shows the pending count, rows and selection state before a save of the package in this operation.</summary>
        internal void ApplyPendingBeforeSave() => ApplyPending();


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
                if (_owner.BetweenItemsForTesting is { } hook)
                {
                    // The seam stands for a turn of the window: the count and the rows are shown there, as at a yield.
                    ApplyPending();
                    await hook(this);
                }
                await YieldIfDueAsync();
            }

            return !IsStopRequested;
        }

        /// <summary>
        /// Runs the items of a batch: reports 0 of <paramref name="count"/>, then for each item checks Stop
        /// (<see cref="ContinueAsync"/>), runs it and reports it done.
        /// </summary>
        /// <param name="count">The items of the batch.</param>
        /// <param name="runItem">Runs the item of an index. It returns false to end the batch after this item, which
        /// is then not reported done (the item sets what the end means).</param>
        /// <returns>How the batch ended.</returns>
        /// <remarks>
        /// Before, each of the eight batch loops repeated these steps (issue #172 point 4). The loops still take and
        /// release the busy state, and report a stop, themselves: those steps differ from batch to batch.
        /// </remarks>
        public ValueTask<BatchEnd> RunItemsAsync(int count, Func<int, ValueTask<bool>> runItem)
        {
            Report(0, count);
            return RunLoopAsync(count, runItem);
        }

        /// <summary>
        /// <see cref="RunItemsAsync"/> as a new phase of the operation (<see cref="BeginPhase"/>), with its own name
        /// and unit.
        /// </summary>
        public ValueTask<BatchEnd> RunPhaseAsync(string name, string? unit, int count, Func<int, ValueTask<bool>> runItem)
        {
            BeginPhase(name, unit, count);
            return RunLoopAsync(count, runItem);
        }

        private async ValueTask<BatchEnd> RunLoopAsync(int count, Func<int, ValueTask<bool>> runItem)
        {
            BeginBatchRows();
            var failed = false;
            try
            {
                for (var i = 0; i < count; i++)
                {
                    if (!await ContinueAsync(i)) return new(Stopped: true, Index: i);
                    var item = runItem(i);

                    // An item that awaits gives the window a turn, and it can show a dialog: the window shows the
                    // count and the rows before the item, as it did when each item applied its report.
                    if (!item.IsCompleted) ApplyPending();
                    if (!await item) return new(Stopped: false, Index: i);
                    ReportDeferred(i + 1, count);
                }
                return new(Stopped: false, Index: count);
            }
            catch
            {
                failed = true;
                throw;
            }
            finally
            {
                // The last count and the rows of the batch are always shown, also after a stop or an exception. After
                // an exception, an exception of these steps does not replace it.
                if (failed)
                {
                    KeepFirstException(ApplyPendingProgress);
                    KeepFirstException(EndBatchRows);
                }
                else
                {
                    try
                    {
                        ApplyPendingProgress();
                    }
                    finally
                    {
                        EndBatchRows();
                    }
                }
            }
        }

        /// <summary>
        /// Lets the window handle input and repaint when <see cref="BusyYieldInterval"/> passed since the last yield,
        /// and shows the count and the pending rows of the batch first. It does not check Stop: a caller that may stop
        /// calls <see cref="ContinueAsync"/>. The import of packages calls it while it adds the resources of one source
        /// package, where a stop is not wanted (issue #173 point 2).
        /// </summary>
        /// <remarks>
        /// Call it only while this object holds the busy state, and only at a point where the package and the rows may
        /// be shown as they are: the user gets a turn there (paint, and input that the busy state does not refuse,
        /// such as Stop), so no change of the package may be half done.
        /// </remarks>
        internal async ValueTask YieldIfDueAsync()
        {
            Debug.Assert(HoldsBusyState, "only the holder of the busy state yields from its batch");
            if (Stopwatch.GetElapsedTime(_lastYield) < _owner.BusyYieldInterval) return;

            ApplyPending();

            if (_owner.YieldForTesting is { } yield)
            {
                await yield(this);
            }
            else if (_context is Avalonia.Threading.AvaloniaSynchronizationContext)
            {
                // Background is below Input and Render, so the pending key presses, clicks and repaints run first.
                // With no dispatcher (view model tests) nothing waits for a turn, and there is nothing to yield to.
                // Dispatcher.Yield says this directly; before, an empty InvokeAsync did the same (issue #172 point 7).
                await Avalonia.Threading.Dispatcher.Yield(Avalonia.Threading.DispatcherPriority.Background);
            }

            _lastYield = Stopwatch.GetTimestamp();
        }

        /// <summary>"12 of 40 resources" (or "12 of 40" with no unit).</summary>
        internal string DescribeCount() =>
            Unit == null ? $"{Completed:N0} of {Total:N0}" : $"{Completed:N0} of {Total:N0} {Unit}";

        /// <summary>"Duplicating 12 of 40", or "Duplicating" before the first report.</summary>
        internal string DescribeProgress() => Total > 0 ? $"{Name} {Completed:N0} of {Total:N0}" : Name;

        /// <summary>
        /// Shows in the status bar that a command is refused while this operation runs, and records the text as its
        /// own (<see cref="LastOwnStatus"/>). It is the only way a refusal text reaches the status: a command that ends
        /// a wait puts back the status from before only over a text of the holder, so a refusal that is not recorded
        /// would stay after the holder ended (review of GitHub issue 204).
        /// </summary>
        internal void ShowRefusal()
        {
            if (AwaitsAnswer)
            {
                var what = _owner.ActiveSave is { } saving ? $"Saving {saving.FileName}" : DescribeProgress();
                _owner.SetStatusOf(this, $"{what}. {AnswerTheDialogFirst}");
            }
            else if (_owner.StoppableReopenWait(this) is { } reopen)
            {
                // The file is written, and Stop ends the wait for its open: the text names both (GitHub issue 316).
                _owner.SetStatusOf(this, _owner.ReopenRefusalOf(this, reopen, close: false), namesStop: true);
            }
            else if (_owner.ActiveSave is { } save)
            {
                _owner.SetStatusOf(this, $"Saving {save.FileName}... Wait for the save to finish.");
            }
            else
            {
                _owner.SetStatusOf(this, DescribeForRefusal(), namesStop: RefusalNamesStop);
            }
        }

        /// <summary>The status message for a command that is refused while this operation runs.</summary>
        /// <remarks>
        /// It names Stop only while Stop can still do something: not after it was pressed (issue #170). When Stop
        /// stops being available later while the holder goes on, the text goes away (ForgetStopTextOfHolder).
        /// </remarks>
        private string DescribeForRefusal() =>
            RefusalNamesStop
                ? $"{DescribeProgress()}. Wait, or press Stop."
                : $"{DescribeProgress()}. Wait for it to finish.";

        /// <summary>Whether <see cref="DescribeForRefusal"/> names Stop: Stop can end the holder now.</summary>
        private bool RefusalNamesStop => (CanStop && !IsStopRequested) || OffersStopAgain;

        /// <summary>
        /// How many dialogs of this holder wait for an answer now (<see cref="BeginAnswerWait"/>). More than one when
        /// a dialog call shows another dialog.
        /// </summary>
        private int _answerWaits;

        /// <summary>
        /// Whether this holder waits for an answer of the user in a dialog or a file picker that it showed (issue
        /// #319). Set by the dialog services of the view model for each call from the flow of the holder
        /// (MainWindowViewModel.AnswerWait.cs). No legacy counterpart: s4pe shows a wait cursor and no Stop.
        /// </summary>
        internal bool AwaitsAnswer => _answerWaits > 0;

        /// <summary>
        /// Marks this holder as waiting for an answer until the result is disposed. The marks nest: the holder waits
        /// until the last one ends. Stop is not available meanwhile (<see cref="BusyState.CanStop"/>), and the status
        /// bar shows no Stop and no moving bar; the state and the count do not change.
        /// </summary>
        internal IDisposable BeginAnswerWait()
        {
            _answerWaits++;
            try
            {
                if (_answerWaits == 1) _owner.AnswerWaitChanged(this, ended: false);
                _owner.ApplyCanStop(this);
            }
            catch
            {
                // A subscriber threw: the caller gets no scope to end, so the mark must not stay.
                EndAnswerWait();
                throw;
            }
            return new AnswerWait(this);
        }

        private void EndAnswerWait()
        {
            Debug.Assert(_answerWaits > 0, "each wait for an answer ends once");
            if (_answerWaits == 0) return;
            _answerWaits--;
            try
            {
                if (_answerWaits == 0) _owner.AnswerWaitChanged(this, ended: true);
            }
            finally
            {
                _owner.ApplyCanStop(this);
            }
        }

        /// <summary>The scope of <see cref="BeginAnswerWait"/>. Its Dispose ends the mark once.</summary>
        private sealed class AnswerWait(BusyOperation holder) : IDisposable
        {
            private BusyOperation? _holder = holder;

            public void Dispose() => Interlocked.Exchange(ref _holder, null)?.EndAnswerWait();
        }

        /// <summary>
        /// Asks the operation to stop at its next safe point. While the holder offers Stop once more
        /// (<see cref="OffersStopAgain"/>), it ends that wait only: the token of the holder is cancelled already.
        /// </summary>
        internal void RequestStop()
        {
            if (_state == HolderState.Ended) return;
            if (OffersStopAgain)
            {
                // The wait can end inside Cancel (the continuation of its await runs inline on this thread) and
                // dispose the scope. The announcement after it then finds the state as the wait left it.
                _stopAgain!.Stop();
                _owner.ApplyCanStop(this);
                return;
            }
            _stop.Cancel();
        }

        /// <summary>The scope of <see cref="OfferStopAgain"/> that is open now, or null.</summary>
        private StopAgainScope? _stopAgain;

        /// <summary>
        /// Whether the holder offers Stop once more for one wait (<see cref="OfferStopAgain"/>), and the user did not
        /// press it yet. Stop is then available (<see cref="BusyState.CanStop"/>), whatever <see cref="CanStop"/> says.
        /// </summary>
        internal bool OffersStopAgain => _stopAgain is { IsStopped: false };

        /// <summary>
        /// Offers Stop once more, for one wait, after the user pressed Stop already (GitHub issue 316). A holder calls it
        /// when it handled that Stop, or when the Stop had no effect, and it must then wait for a file that may not
        /// answer: Export to Package writes the resources that it copied before the Stop, and Save As opens the file
        /// that it wrote in spite of a Stop late in the write. Without this, such a wait has no Stop, and a share that
        /// dropped holds the busy state until the window is closed by force.
        /// </summary>
        /// <remarks>
        /// The scope does not change <see cref="Token"/>, <see cref="IsStopRequested"/> or <see cref="CanStop"/>: the
        /// rest of the holder sees the first Stop as before. While the scope is open and its Stop was not pressed, Stop
        /// is available and <see cref="RequestStop"/> cancels <see cref="StopAgainScope.Token"/> in place of the token
        /// of the holder. The scope shows <paramref name="status"/>, which names what the wait is for and says that Stop
        /// ends it. Its Dispose puts back the status from before, unless something else wrote the status since. A
        /// refusal or a refusal of a close that the user caused during the offer says to press Stop, so the Dispose
        /// removes it first when no Stop came (ForgetStopTextOfHolder). Inside a save session that holds only for the
        /// wait whose caller sets <see cref="SaveSession.ReopenPath"/> (StoppableReopenWait). Every other refusal during
        /// a save keeps the save text of issue #158. A new wait inside a save session that Stop can end extends
        /// StoppableReopenWait. Only one
        /// scope at a time. Call it and dispose the scope on the UI thread. No legacy counterpart: s4pe has no Stop.
        /// </remarks>
        /// <param name="status">The status for the time of the wait.</param>
        /// <returns>The scope. Pass its token to the wait, and dispose it when the wait ends.</returns>
        /// <exception cref="InvalidOperationException">The user did not press Stop, or a scope is open already.</exception>
        internal StopAgainScope OfferStopAgain(string status)
        {
            if (!IsStopRequested) throw new InvalidOperationException("Stop is offered again only after it was pressed.");
            if (_stopAgain != null) throw new InvalidOperationException("Stop is offered again for one wait at a time.");
            var scope = new StopAgainScope(this, status, _owner.StatusMessage);
            _stopAgain = scope;
            try
            {
                _owner.SetStatusOf(this, status, trueInEitherWaitState: true);
                _owner.ApplyCanStop(this);
            }
            catch
            {
                // A subscriber threw: the caller gets no scope to end, so the offer must not stay.
                scope.Dispose();
                throw;
            }
            return scope;
        }

        /// <summary>
        /// One wait for which a holder offers Stop once more (<see cref="OfferStopAgain"/>). Its Dispose ends the offer
        /// once.
        /// </summary>
        internal sealed class StopAgainScope : IDisposable
        {
            private readonly BusyOperation _holder;
            private readonly string _status;
            private readonly string _statusBefore;
            private readonly CancellationTokenSource _stop = new();
            private bool _disposed;

            internal StopAgainScope(BusyOperation holder, string status, string statusBefore)
            {
                _holder = holder;
                _status = status;
                _statusBefore = statusBefore;
                Token = _stop.Token;
            }

            /// <summary>Cancelled when the user presses Stop while the scope is open.</summary>
            public CancellationToken Token { get; }

            /// <summary>Whether the user pressed Stop while the scope was open.</summary>
            public bool IsStopped => Token.IsCancellationRequested;

            /// <summary>Cancels <see cref="Token"/> (<see cref="RequestStop"/>).</summary>
            internal void Stop()
            {
                if (!_disposed) _stop.Cancel();
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                if (ReferenceEquals(_holder._stopAgain, this)) _holder._stopAgain = null;
                var owner = _holder._owner;
                try
                {
                    // A refusal that the user caused during the offer says to press Stop, and Stop ends nothing now:
                    // the status from before the refusal comes back. That is the text of the offer, unless something
                    // else wrote the status between the two. The check below then replaces the text of the offer.
                    if (_holder._state != HolderState.Ended) owner.ForgetStopTextOfHolder(_holder);

                    // The wait ended with no text of its own: the status from before the wait comes back.
                    if (owner.StatusMessage == _status && _holder._state != HolderState.Ended)
                    {
                        owner.SetStatusOf(_holder, _statusBefore, trueInEitherWaitState: true);
                    }
                }
                finally
                {
                    _stop.Dispose();
                    owner.ApplyCanStop(_holder);
                }
            }
        }

        /// <summary>
        /// Ends the operation (once): releases the busy state if this object holds it. A suspended or released holder
        /// does not hold it (another operation can hold it now and keeps it), so then only the end is reported.
        /// </summary>
        public void Dispose()
        {
            if (_state == HolderState.Ended) return;
            _state = HolderState.Ended;
            try
            {
                _owner.EndBusy(this);
            }
            finally
            {
                _liveEntries?.Dispose();
                _stop.Dispose();

                // Always release the work that waits for the state (WaitUntilIdleAsync).
                _finished.TrySetResult();
            }
        }
    }
}
