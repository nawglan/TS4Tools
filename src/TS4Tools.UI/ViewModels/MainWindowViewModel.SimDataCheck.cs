using CommunityToolkit.Mvvm.Input;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The check of the SimData after a commit of tuning, the notice that it shows, and the review and update of SimData
/// from tuning (GitHub issue 295, step 4).
/// </summary>
/// <remarks>
/// <para>No legacy counterpart: s4pe does not compare a tuning with its SimData, and it does not write a SimData value
/// (legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 80-82: UnParse returns the bytes that
/// it read). The nearest legacy code is the commit (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3060-3073) and
/// the replace of a resource (lines 1634-1690), after which this check runs. The rules of the pairing, the check and the
/// update are those of the library (<see cref="SimDataCheckInput"/>) and of <c>ts4tools simdata update</c>
/// (DECISIONS.md D-0007).</para>
/// <para>Which writes start the check (<see cref="NoteResourceDataWritten"/>): the commit of the built-in editor (the
/// Commit command and a commit through a commit prompt, <see cref="CommitCurrentResource"/>), and every change from
/// outside the built-in editor that writes data of the user: the external text editor, a helper, the hex editor,
/// Replace Resource and the save of the state machine editor. They write through <see cref="ReplaceInPlace"/> or
/// <see cref="NewResourceForOutsideChange"/>. Add Resource adds a new default resource and starts no check: it adds
/// an empty entry (the check skips empty data) and then writes the data of a new wrapper into the package directly. A
/// batch does not start it: an import, a paste, Duplicate, the DBC clean up and a merge of names (they write through
/// <see cref="NewResource"/> with their holder, or into the package directly). A commit of combined tuning does not
/// start it either (see <see cref="NoteResourceDataWritten"/>). Tools > Update SimData from Tuning covers them.</para>
/// <para>When the notice of a SimData goes: on Dismiss; when the package closes or another package opens; when a later
/// check after a commit finds no difference for it; when a review finds no difference for it
/// (<see cref="UpdateNoticesFromReview"/>); and after Update, for each SimData of the review except one whose write
/// failed or whose dry run gave an error (<see cref="WriteSimDataUpdatesAsync"/>). Cancel keeps every notice.</para>
/// <para>Identity: a package can hold two live SimData with one key. Each SimData of a check or a review is its index
/// entry, not its key: the input of the library gets a unique file token for each entry
/// (<see cref="SimDataReadScope.Register"/>), and each result gives back the token of its SimData and of its
/// tuning.</para>
/// <para>The check never writes, never holds the busy state and never creates a SimData. It reads the resources of the
/// package on the UI thread (<see cref="SimDataReadScope"/>) and compares them on the thread pool.</para>
/// </remarks>
public partial class MainWindowViewModel
{
    /// <summary>
    /// The SimData of each instance that differs from its tuning, by <see cref="SimDataId"/>: two live SimData with one
    /// key have a notice each, so the count of the notice is the count of SimData resources.
    /// </summary>
    private readonly Dictionary<SimDataId, SimDataNotice> _simDataNotices = [];

    /// <summary>The running check of each instance (<see cref="StartSimDataCheck"/>). Guarded by itself.</summary>
    private readonly Dictionary<ulong, SimDataCheckRun> _simDataChecks = [];

    /// <summary>Every check that was started and did not end, for <see cref="SimDataChecksForTesting"/>. Guarded by <see cref="_simDataChecks"/>.</summary>
    private readonly List<Task> _simDataCheckTasks = [];

    /// <summary>
    /// True while the update writes a SimData: the write must not start a new check of its instance
    /// (<see cref="NoteResourceDataWritten"/>). The write is synchronous, so a field is enough.
    /// </summary>
    private bool _writingSimDataUpdate;

    /// <summary>
    /// One SimData of the package: its key, and its place among the live SimData with that key, in index order (1 for
    /// the first). A save makes new entries and keeps their order, so the place still names the same SimData after a
    /// save, where the entry would not.
    /// </summary>
    /// <param name="Key">The key of the SimData.</param>
    /// <param name="Place">Its place among the live SimData with the key, from 1.</param>
    private readonly record struct SimDataId(ResourceKey Key, int Place);

    /// <summary>One SimData that differs from its tuning, as the notice counts it.</summary>
    /// <param name="Name">Its name in the notice.</param>
    /// <param name="Differ">The number of values that differ.</param>
    private sealed record SimDataNotice(string Name, int Differ);

    /// <summary>A check that runs after a commit (<see cref="StartSimDataCheck"/>).</summary>
    /// <param name="instance">The instance of the committed resource.</param>
    /// <param name="session">The package session of the commit.</param>
    private sealed class SimDataCheckRun(ulong instance, int session)
    {
        public ulong Instance { get; } = instance;

        public int Session { get; } = session;

        /// <summary>Cancelled by a new check of the same instance, or when the package goes. Disposed by the run at its end.</summary>
        public CancellationTokenSource Cts { get; } = new();
    }

    /// <summary>Whether the window shows the notice of SimData that differs from its tuning.</summary>
    public bool HasSimDataNotice => _simDataNotices.Count > 0;

    /// <summary>The text of the notice, or an empty text.</summary>
    public string SimDataNoticeText
    {
        get
        {
            if (_simDataNotices.Count == 0) return string.Empty;
            int values = _simDataNotices.Values.Sum(n => n.Differ);
            if (_simDataNotices.Count == 1)
            {
                var notice = _simDataNotices.Values.Single();
                return $"The SimData of {notice.Name} differs from its tuning in {SimDataUpdateReviewViewModel.Count(values, "value")}.";
            }
            return $"{_simDataNotices.Count:N0} SimData resources differ from their tuning in {SimDataUpdateReviewViewModel.Count(values, "value")}.";
        }
    }

    /// <summary>
    /// Test seam: a task that ends when every check after a commit that started so far has ended (also a check that
    /// was cancelled).
    /// </summary>
    internal Task SimDataChecksForTesting
    {
        get
        {
            lock (_simDataChecks) return Task.WhenAll(_simDataCheckTasks.ToArray());
        }
    }

    /// <summary>
    /// Test seam: awaited on the UI thread before each read of a check or a review, with the key of the resource. A
    /// test can hold a check there.
    /// </summary>
    internal Func<ResourceKey, Task>? SimDataReadForTesting { get; set; }

    /// <summary>Test seam: shows the notice of one SimData, as a check that found <paramref name="differ"/> values.</summary>
    internal void ShowSimDataNoticeForTesting(ResourceKey key, string name, int differ)
    {
        _simDataNotices[new SimDataId(key, 1)] = new SimDataNotice(name, differ);
        OnSimDataNoticesChanged();
    }

    /// <summary>
    /// The place of <paramref name="entry"/> among the live SimData of <paramref name="package"/> with its key, from 1,
    /// and the number of them. (1, 1) for an entry that is not live in the package.
    /// </summary>
    private static (int Place, int Count) PlaceOf(DbpfPackage package, IResourceIndexEntry entry)
    {
        int place = 0, count = 0;
        foreach (var current in package.Resources)
        {
            if (current.IsDeleted || current.Key != entry.Key) continue;
            count++;
            if (ReferenceEquals(current, entry)) place = count;
        }

        return place == 0 ? (1, Math.Max(count, 1)) : (place, count);
    }

    private static SimDataId IdOf(DbpfPackage package, IResourceIndexEntry entry) =>
        new(entry.Key, PlaceOf(package, entry).Place);

    private void OnSimDataNoticesChanged()
    {
        OnPropertyChanged(nameof(HasSimDataNotice));
        OnPropertyChanged(nameof(SimDataNoticeText));
    }

    /// <summary>Hides the notice. A later check after a commit can show it again.</summary>
    [RelayCommand]
    private void DismissSimDataNotice()
    {
        if (_simDataNotices.Count == 0) return;
        _simDataNotices.Clear();
        OnSimDataNoticesChanged();
    }

    /// <summary>Reviews the update of the SimData that the notice counts (Review and Update... of the notice).</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ReviewSimDataNoticeAsync()
    {
        if (_simDataNotices.Count == 0) return Task.CompletedTask;
        return ReviewSimDataAsync([.. _simDataNotices.Keys.Select(k => k.Key.Instance)], allOfPackage: false);
    }

    /// <summary>
    /// Tools > Update SimData from Tuning: reviews the update of the SimData of each selected tuning or SimData row.
    /// With no such row, it reviews every SimData of the package.
    /// </summary>
    /// <remarks>
    /// A row counts as tuning when the package holds a SimData of its instance: the pairing of the library then decides
    /// whether a tuning of that instance pairs with the SimData. The command does not read the rows to decide it, so
    /// it has no rule of its own for what is tuning. No legacy counterpart.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task UpdateSimDataFromTuningAsync()
    {
        if (_package is not { } package) return Task.CompletedTask;
        var withSimData = SimDataInstances(package);
        var selected = GetSelectedItems()
            .Where(r => !r.IsDeleted && withSimData.Contains(r.Key.Instance))
            .Select(r => r.Key.Instance)
            .ToHashSet();
        return selected.Count > 0
            ? ReviewSimDataAsync(selected, allOfPackage: false)
            : ReviewSimDataAsync(null, allOfPackage: true);
    }

    /// <summary>The instances of the SimData of the package that are not marked deleted.</summary>
    private static HashSet<ulong> SimDataInstances(DbpfPackage package) =>
        package.Resources
            .Where(e => !e.IsDeleted && e.Key.ResourceType == SimDataTuningCheck.SimDataTypeId)
            .Select(e => e.Key.Instance)
            .ToHashSet();

    // ---- the check after a commit ----

    /// <summary>
    /// Called after resource data from the user went into the open package (see the remarks of this file for the
    /// paths). For tuning XML or a SimData that has a SimData of the same instance in the package, it starts the check
    /// of that instance, if the setting is on. It only starts work, and it returns at once.
    /// </summary>
    /// <param name="key">The key of the written resource.</param>
    /// <param name="data">The data that was written.</param>
    /// <remarks>
    /// What is tuning is the rule of the library (<see cref="TuningXml.LooksLikeTuning"/> and
    /// <see cref="TuningXml.MaxTuningFileSize"/>, which <see cref="SimDataCheckInput"/> uses): no second rule. A
    /// combined tuning (0x62E94D38) holds many instances and does not start a check: Tools > Update SimData from
    /// Tuning covers it. When the package holds no SimData of the instance, nothing happens, and nothing is created.
    /// </remarks>
    private void NoteResourceDataWritten(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        if (_writingSimDataUpdate || _package is not { } package || data.IsEmpty) return;
        if (!SettingsService.Instance.Settings.CheckSimDataAfterCommit) return;
        if (key.ResourceType != SimDataTuningCheck.SimDataTypeId
            && (key.ResourceType == SimDataCheckInput.CombinedTuningTypeId
                || data.Length > TuningXml.MaxTuningFileSize || !TuningXml.LooksLikeTuning(data.Span)))
        {
            return;
        }

        if (!package.Resources.Any(e => !e.IsDeleted && e.Key.ResourceType == SimDataTuningCheck.SimDataTypeId
                && e.Key.Instance == key.Instance))
        {
            return;
        }

        StartSimDataCheck(key.Instance);
    }

    /// <summary>
    /// Starts the check of the SimData of <paramref name="instance"/>. A check of the same instance that still runs is
    /// cancelled: its result would describe older data.
    /// </summary>
    private void StartSimDataCheck(ulong instance)
    {
        var run = new SimDataCheckRun(instance, _packageSession);
        lock (_simDataChecks)
        {
            if (_simDataChecks.Remove(instance, out var old)) old.Cts.Cancel();
            _simDataChecks[instance] = run;
            _simDataCheckTasks.RemoveAll(t => t.IsCompleted);
            _simDataCheckTasks.Add(RunSimDataCheckAsync(run));
        }
    }

    /// <summary>
    /// Cancels every check and hides the notice: the package was closed, or another one was opened
    /// (<see cref="SetPackage"/>).
    /// </summary>
    private void ResetSimDataChecks()
    {
        lock (_simDataChecks)
        {
            foreach (var run in _simDataChecks.Values) run.Cts.Cancel();
            _simDataChecks.Clear();
        }

        if (_simDataNotices.Count == 0) return;
        _simDataNotices.Clear();
        OnSimDataNoticesChanged();
    }

    /// <summary>
    /// The check of the SimData of one instance after a commit. It waits until no operation holds the busy state, reads
    /// the resources on the UI thread and compares them on the thread pool, and then shows or hides the notice. A
    /// change of the package during the check starts it again; a close of the package, another package or a new check
    /// of the instance ends it with no result. Never throws.
    /// </summary>
    /// <remarks>
    /// A check that fails (the SimData or its tuning cannot be read, a limit of the comparison) shows no dialog: the
    /// user asked for nothing. It sets a status line that names the SimData and the reason, so that the user does not
    /// think that the check found no difference. A debug line alone would hide that. The next status replaces it, as any
    /// status.
    /// </remarks>
    private async Task RunSimDataCheckAsync(SimDataCheckRun run)
    {
        // Nobody waits for this task as a step of a holder (MainWindowViewModel.AnswerWait.cs).
        LeaveHolderFlow();
        var token = run.Cts.Token;
        try
        {
            // The commit ends first: it sets its status, and the check comes after it.
            await Task.Yield();
            while (true)
            {
                if (!await WaitUntilIdleInSamePackageAsync(run.Session) || _package is not { } package) return;
                token.ThrowIfCancellationRequested();

                var marks = PackageMarks();
                var scope = new SimDataReadScope(this, package, run.Session, marks, holder: null);
                var input = BuildSimDataInput(package, [run.Instance], scope, out int count);
                if (count == 0) return;

                List<SimDataPairResult> results;
                try
                {
                    // Task.Run with an async function gives a proxy of the inner task, and this method awaits it: also
                    // after a cancel, no task is left whose failure nobody observes.
                    results = await Task.Run(() => CollectCheckAsync(input, token), token);
                }
                catch (PackageChangedDuringReadException)
                {
                    continue;
                }

                token.ThrowIfCancellationRequested();
                if (IsPackageGone(run.Session)) return;
                if (!scope.IsValid()) continue;
                ApplySimDataCheck(package, run.Instance, results, scope);
                return;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A new check of the instance, or the package went.
        }
        catch (Exception ex)
        {
            // The check is a help, not a command: a failure must not crash the window. It tells the user, as a failed
            // check does (see the remarks).
            Debug.WriteLine($"[TS4Tools] The SimData check after a commit failed: {ErrorText.Full(ex)}");
            if (!IsPackageGone(run.Session))
            {
                StatusMessage = $"The SimData of instance 0x{run.Instance:X16} was not checked against its tuning: {ErrorText.Of(ex)}";
            }
        }
        finally
        {
            lock (_simDataChecks)
            {
                if (_simDataChecks.TryGetValue(run.Instance, out var current) && ReferenceEquals(current, run))
                    _simDataChecks.Remove(run.Instance);
            }

            // Removed from the table first: only code under its lock cancels a run, so nothing cancels it after this.
            run.Cts.Dispose();
        }
    }

    private static async Task<List<SimDataPairResult>> CollectCheckAsync(SimDataCheckInput input, CancellationToken token)
    {
        var results = new List<SimDataPairResult>();
        await foreach (var result in input.CheckAsync(null, token).ConfigureAwait(false))
            results.Add(result);
        return results;
    }

    private static async Task<List<SimDataUpdateResult>> CollectUpdateAsync(SimDataCheckInput input, CancellationToken token)
    {
        var results = new List<SimDataUpdateResult>();
        // Partial writes allowed: the review decides with its checkbox which new data it writes (see the remarks of
        // SimDataUpdateReviewViewModel).
        await foreach (var result in input.UpdateAsync(new SimDataUpdateOptions { AllowPartial = true }, token).ConfigureAwait(false))
            results.Add(result);
        return results;
    }

    /// <summary>
    /// Shows the result of a check of one instance: the notice of each SimData of the instance that differs, and no
    /// notice for one that agrees. A failure sets a status line (see <see cref="RunSimDataCheckAsync"/>).
    /// </summary>
    /// <remarks>Called on the UI thread while <paramref name="scope"/> is valid: the package did not change since the
    /// reads, so each entry of a result is a live entry of <paramref name="package"/>.</remarks>
    private void ApplySimDataCheck(DbpfPackage package, ulong instance, List<SimDataPairResult> results, SimDataReadScope scope)
    {
        foreach (var id in _simDataNotices.Keys.Where(k => k.Key.Instance == instance).ToList())
            _simDataNotices.Remove(id);

        SimDataPairResult? failure = null;
        IResourceIndexEntry? failedEntry = null;
        foreach (var result in results)
        {
            var entry = scope.EntryOf(result.SimDataFile);
            if (result.Outcome == SimDataPairOutcome.Error)
            {
                if (failure is null)
                {
                    failure = result;
                    failedEntry = entry;
                }
            }
            else if (result.Outcome == SimDataPairOutcome.Compared && entry is not null && result.Counts.Differ > 0)
            {
                _simDataNotices[IdOf(package, entry)] = new SimDataNotice(NameOfSimData(entry, result.TuningName), result.Counts.Differ);
            }
        }

        OnSimDataNoticesChanged();
        if (failure is not null)
        {
            // The error of a combined tuning that cannot be read has the entry of that combined tuning.
            var name = failedEntry is { Key.ResourceType: SimDataTuningCheck.SimDataTypeId }
                ? NameOfSimData(failedEntry, null)
                : string.Create(CultureInfo.InvariantCulture, $"instance 0x{instance:X16}");
            StatusMessage = $"The SimData of {name} was not checked against its tuning: {SimDataUpdateReviewViewModel.Printable(ErrorText.Redact(failure.Error))}";
        }
    }

    /// <summary>The name of a SimData in the notice and the review: its tuning, else its row, else its key.</summary>
    private string NameOfSimData(IResourceIndexEntry entry, string? tuningName)
    {
        if (!string.IsNullOrEmpty(tuningName)) return SimDataUpdateReviewViewModel.Printable(tuningName);
        var row = Resources.FirstOrDefault(r => ReferenceEquals(r.Entry, entry));
        return row?.ShownName is { Length: > 0 } shown ? SimDataUpdateReviewViewModel.Printable(shown) : SimDataUpdateReviewViewModel.KeyText(entry.Key);
    }

    /// <summary>
    /// The input of the library for the SimData of <paramref name="instances"/> (null: every SimData), with every other
    /// resource of the package that is not marked deleted: the library reads only what the pairing needs (the
    /// resources of the same instance, combined tuning, module tuning). Each read goes through
    /// <paramref name="scope"/>. Called on the UI thread, with no await.
    /// </summary>
    /// <remarks>
    /// The source of each resource (the name in the messages of the library) is its key. The file of each resource is
    /// a token of <paramref name="scope"/> that is unique for its entry: the results give it back as
    /// <see cref="SimDataPairResult.SimDataFile"/> and <see cref="SimDataUpdateResult.TuningFile"/>, so that a result
    /// maps to its entry also when two entries have one key. The library shows the file in no message.
    /// </remarks>
    private static SimDataCheckInput BuildSimDataInput(DbpfPackage package, HashSet<ulong>? instances,
        SimDataReadScope scope, out int simDataCount)
    {
        var input = new SimDataCheckInput();
        simDataCount = 0;
        foreach (var entry in package.Resources)
        {
            if (entry.IsDeleted) continue;
            var key = entry.Key;
            if (key.ResourceType == SimDataTuningCheck.SimDataTypeId)
            {
                if (instances is not null && !instances.Contains(key.Instance)) continue;
                simDataCount++;
            }

            var e = entry;
            input.Add(key, SimDataUpdateReviewViewModel.KeyText(key), scope.Register(e), e.MemorySize, ct => scope.ReadAsync(e, ct));
        }

        return input;
    }

    /// <summary>Thrown by a read of <see cref="SimDataReadScope"/> when the package changed: the caller reads again.</summary>
    private sealed class PackageChangedDuringReadException : Exception
    {
        public PackageChangedDuringReadException() : base("The package changed during the read of the SimData check.")
        {
        }
    }

    /// <summary>
    /// The reads of one check or review. Each read runs on the UI thread, while the package is the one of the start, no
    /// other operation holds the busy state, and the package did not change (<see cref="PackageMarks"/>): a change of
    /// the index of <see cref="DbpfPackage"/> is not safe against a read on another thread. A read that finds a change
    /// throws <see cref="PackageChangedDuringReadException"/>, and the caller starts again. The comparison itself runs
    /// on the thread pool, on the data that the reads gave. The scope keeps the length and the SHA-256 hash of that
    /// data, not the data itself: the update compares them with the package before it writes, and a review of every
    /// SimData of a large package does not keep all of its SimData and tuning in memory while the dialog is open.
    /// </summary>
    /// <remarks>No legacy counterpart: s4pe reads on the UI thread and blocks it. The same rule as the reads of the
    /// state machine editor (ReadAsmResourcesWithNoSaveAsync) and of the names (ReadChunkDataAsync).</remarks>
    private sealed class SimDataReadScope
    {
        private readonly MainWindowViewModel _vm;
        private readonly DbpfPackage _package;
        private readonly int _session;
        private readonly (int Saves, int Holders, int Changes) _marks;
        private readonly BusyOperation? _holder;
        private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
        private readonly List<SimDataRead> _reads = [];
        private readonly HashSet<IResourceIndexEntry> _readEntries = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<string, IResourceIndexEntry> _byToken = new(StringComparer.Ordinal);

        /// <param name="vm">The view model.</param>
        /// <param name="package">The open package.</param>
        /// <param name="session">Its session.</param>
        /// <param name="marks"><see cref="PackageMarks"/> at the start.</param>
        /// <param name="holder">The holder of the busy state that the reads run under (a review), or null (a check
        /// after a commit, which runs only when no operation holds it).</param>
        public SimDataReadScope(MainWindowViewModel vm, DbpfPackage package, int session,
            (int Saves, int Holders, int Changes) marks, BusyOperation? holder)
        {
            _vm = vm;
            _package = package;
            _session = session;
            _marks = marks;
            _holder = holder;
        }

        /// <summary>Each resource that was read, in the order of the first read of each.</summary>
        public IReadOnlyList<SimDataRead> Reads
        {
            get
            {
                lock (_reads) return _reads.ToArray();
            }
        }

        /// <summary>
        /// The file token of <paramref name="entry"/> for the input of the library (see
        /// <see cref="BuildSimDataInput"/>). Call it on the UI thread before the comparison starts.
        /// </summary>
        public string Register(IResourceIndexEntry entry)
        {
            var token = string.Create(CultureInfo.InvariantCulture, $"#{_byToken.Count}");
            _byToken.Add(token, entry);
            return token;
        }

        /// <summary>The entry of a file token of <see cref="Register"/>, or null for another text or null.</summary>
        public IResourceIndexEntry? EntryOf(string? token) =>
            token is not null && _byToken.TryGetValue(token, out var entry) ? entry : null;

        /// <summary>Whether the package is still as it was at the start. Call it on the UI thread.</summary>
        public bool IsValid() =>
            !_vm.IsPackageGone(_session) && ReferenceEquals(_vm._package, _package)
            && ReferenceEquals(_vm.BusyHolder, _holder) && _vm.PackageMarks() == _marks;

        /// <summary>Reads the data of <paramref name="entry"/> on the UI thread (see the summary of this class).</summary>
        public async ValueTask<ReadOnlyMemory<byte>> ReadAsync(IResourceIndexEntry entry, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_ui is null || SynchronizationContext.Current == _ui) return await ReadHereAsync(entry, cancellationToken);

            // This method awaits the task of `done` itself, also after a cancel, so that its outcome is always observed.
            // A wait with WaitAsync could end as cancelled while the posted read still runs: a later failure of that
            // read would then fault a task that nobody awaits, and the handler of unobserved task exceptions of the
            // application would report it at a random later time.
            var done = new TaskCompletionSource<ReadOnlyMemory<byte>>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = cancellationToken.Register(() => done.TrySetCanceled(cancellationToken));
            _ui.Post(_ => _ = CompleteAsync(), null);
            return await done.Task.ConfigureAwait(false);

            // Never throws: each outcome goes into `done`.
            async Task CompleteAsync()
            {
                try
                {
                    done.TrySetResult(await ReadHereAsync(entry, cancellationToken));
                }
                catch (Exception ex)
                {
                    // After a cancel, any failure of the read (also PackageChangedDuringReadException, when the holder
                    // is gone after Stop or the package closed) is a cancel: the caller no longer wants the data.
                    if (cancellationToken.IsCancellationRequested) done.TrySetCanceled(cancellationToken);
                    else done.TrySetException(ex);
                }
            }
        }

        private async Task<ReadOnlyMemory<byte>> ReadHereAsync(IResourceIndexEntry entry, CancellationToken cancellationToken)
        {
            if (_vm.SimDataReadForTesting is { } hold) await hold(entry.Key);
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsValid()) throw new PackageChangedDuringReadException();

            ReadOnlyMemory<byte> data;
            try
            {
                data = await _package.GetResourceDataAsync(entry, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !IsValid())
            {
                // The package changed under the read (a save, a close): read again. Other failures (damaged data) go to
                // the library, which reports them for the pair.
                throw new PackageChangedDuringReadException();
            }

            // A cancel during the read is a cancel, not a change of the package.
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsValid()) throw new PackageChangedDuringReadException();
            lock (_reads)
            {
                if (_readEntries.Add(entry)) _reads.Add(new SimDataRead(entry, data.Length, SHA256.HashData(data.Span)));
            }
            return data;
        }
    }

    /// <summary>One resource that a check or a review read: its entry, and the length and the SHA-256 hash of its data.</summary>
    /// <param name="Entry">The entry that was read.</param>
    /// <param name="Length">The length of its data in bytes.</param>
    /// <param name="Hash">The SHA-256 hash of its data.</param>
    private sealed record SimDataRead(IResourceIndexEntry Entry, int Length, byte[] Hash)
    {
        /// <summary>Whether <paramref name="data"/> is the data that was read.</summary>
        public bool IsSameData(ReadOnlySpan<byte> data) =>
            data.Length == Length && SHA256.HashData(data).AsSpan().SequenceEqual(Hash);
    }

    // ---- the review and the update ----

    /// <summary>
    /// Runs the update of the SimData of <paramref name="instances"/> as a dry run, shows the review, and writes what
    /// the user chose. The dry run holds the busy state, with Stop.
    /// </summary>
    /// <param name="instances">The instances whose SimData to review, or null for every SimData of the package.</param>
    /// <param name="allOfPackage">Whether the review is for every SimData of the package (the status says so).</param>
    private async Task ReviewSimDataAsync(HashSet<ulong>? instances, bool allOfPackage)
    {
        if (_package is not { } package) return;
        var session = _packageSession;
        if (TryBeginBusy(allOfPackage ? "Checking every SimData of the package" : "Checking SimData") is not { } busy) return;

        List<SimDataUpdateResult> results = [];
        SimDataReadScope? scope = null;
        int count = 0;
        bool stopped = false;
        try
        {
            while (true)
            {
                scope = new SimDataReadScope(this, package, session, PackageMarks(), busy);
                var input = BuildSimDataInput(package, instances, scope, out count);
                if (count == 0) break;
                try
                {
                    results = await Task.Run(() => CollectUpdateAsync(input, busy.Token), busy.Token);
                    break;
                }
                catch (PackageChangedDuringReadException) when (!IsPackageGone(session) && ReferenceEquals(_package, package))
                {
                    // Nothing else changes the package while the review holds the busy state, but read again if it did.
                }
            }
        }
        catch (OperationCanceledException) when (busy.IsStopRequested)
        {
            stopped = true;
        }
        catch (PackageChangedDuringReadException)
        {
            // The filter of the read above found that the package is gone.
            busy.Dispose();
            StatusMessage = SimDataNotUpdatedStatus + ": the package is no longer open";
            return;
        }
        finally
        {
            // A second call does nothing.
            busy.Dispose();
        }

        if (stopped || scope is null)
        {
            StatusMessage = "SimData check stopped. Nothing was written.";
            return;
        }

        if (count == 0)
        {
            StatusMessage = allOfPackage
                ? "The package has no SimData to check."
                : "No SimData to check: the package holds no SimData of the selected instances.";
            return;
        }

        // The dry run held the busy state until just above, with no await since: nothing changed the package after its
        // reads, so each entry of a result is a live entry of it.
        var items = new List<SimDataReviewItem>();
        var tuningErrors = new List<SimDataReviewLine>();
        var reviewed = new List<(SimDataId Id, SimDataUpdateResult Result)>();
        foreach (var result in results)
        {
            if (scope.EntryOf(result.SimDataFile) is not { } entry) continue;
            if (entry.Key.ResourceType != SimDataTuningCheck.SimDataTypeId)
            {
                // A combined tuning that cannot be read: an error of that resource, not of a SimData. It is no item of
                // the review, and the review shows it on its own line.
                tuningErrors.Add(SimDataUpdateReviewViewModel.CombinedTuningErrorLine(entry.Key, result.Error));
                continue;
            }

            var (place, sameKey) = PlaceOf(package, entry);
            reviewed.Add((new SimDataId(entry.Key, place), result));
            if (result.Updated.Count > 0 || result.Refused.Count > 0 || result.Outcome == SimDataUpdateOutcome.Error)
                items.Add(new SimDataReviewItem(result, entry, NameOfSimData(entry, result.TuningName), place, sameKey));
        }

        UpdateNoticesFromReview(reviewed);
        if (items.Count == 0)
        {
            string checkedText = $"{SimDataUpdateReviewViewModel.Count(count, "SimData resource")} checked{(allOfPackage ? ", every SimData of the package" : string.Empty)}";
            StatusMessage = tuningErrors.Count == 0
                ? $"No SimData differs from its tuning ({checkedText})."
                : $"{tuningErrors[0].Text}. No other SimData differs from its tuning ({checkedText}).";
            return;
        }

        // The check ended: the status must not say that it still runs while the dialog is open.
        StatusMessage = $"SimData checked: {SimDataUpdateReviewViewModel.Count(items.Count, "SimData resource")} to review";
        var review = new SimDataUpdateReviewViewModel(items, package.IsReadOnly, tuningErrors);
        if (!await ResourceOpsDialogs.ShowSimDataUpdateAsync(review) || !review.CanUpdate)
        {
            StatusMessage = SimDataNotUpdatedStatus;
            return;
        }

        if (IsPackageGone(session))
        {
            StatusMessage = SimDataNotUpdatedStatus + ": the package is no longer open";
            return;
        }

        if (!EnsureWritable())
        {
            StatusMessage = SimDataNotUpdatedStatus + ". " + StatusMessage;
            return;
        }

        await WriteSimDataUpdatesAsync(review, scope, session);
    }

    /// <summary>The status when the review wrote nothing.</summary>
    internal const string SimDataNotUpdatedStatus = "SimData not updated";

    /// <summary>The reason when a SimData or its tuning changed between the review and the write.</summary>
    internal const string SimDataChangedSinceReviewReason = "the SimData or its tuning changed since the review";

    /// <summary>
    /// Brings the notice up to date with a review: a SimData that the review found in agreement (or with no tuning)
    /// loses its notice, and the count of one that still differs is the new count. The review adds no notice: the
    /// user sees the list.
    /// </summary>
    private void UpdateNoticesFromReview(List<(SimDataId Id, SimDataUpdateResult Result)> results)
    {
        bool changed = false;
        foreach (var (key, result) in results)
        {
            if (!_simDataNotices.TryGetValue(key, out var notice)) continue;
            int differ = result.Check?.Counts.Differ ?? 0;
            if (result.Outcome is SimDataUpdateOutcome.NoDifference or SimDataUpdateOutcome.NoTuning or SimDataUpdateOutcome.Empty
                || (result.Outcome != SimDataUpdateOutcome.Error && differ == 0))
            {
                _simDataNotices.Remove(key);
                changed = true;
            }
            else if (differ > 0 && differ != notice.Differ)
            {
                _simDataNotices[key] = notice with { Differ = differ };
                changed = true;
            }
        }

        if (changed) OnSimDataNoticesChanged();
    }

    /// <summary>The result of the write of one SimData through <see cref="ChangeFromOutsideEditorAsync"/>.</summary>
    /// <param name="End">The end step from <see cref="ReplaceInPlace"/>; null if nothing was written.</param>
    /// <param name="Changed">True when the package changed after the check of the snapshot: check it again.</param>
    /// <param name="Reason">Why nothing was written, as the end of a status, or null.</param>
    private readonly record struct SimDataWrite(OutsideChangeEnd? End, bool Changed, string? Reason) : IOutsideChangeResult;

    /// <summary>
    /// Writes the SimData that the review chose, each on its own, through the path of a change from outside the
    /// built-in editor (<see cref="ChangeFromOutsideEditorAsync"/>): uncommitted edits of the SimData in the editor get
    /// the commit prompt, the write goes through <see cref="ReplaceInPlace"/>, and a deleted or superseded entry is
    /// refused as for Replace Resource. Before each write, the data that the dry run read (the SimData and the tuning
    /// resources that its pairing can use) must still be the data of the package; else that SimData is not written.
    /// Each SimData is the entry that the dry run read for it (<see cref="SimDataReviewItem.Entry"/>), so that two
    /// SimData with one key each get their own new data.
    /// </summary>
    /// <remarks>
    /// The notice of a SimData of the review goes after Update when the SimData was written (also with refused values
    /// left), and when the user saw that it is not written because a value is refused: the user saw the list and
    /// chose. It stays for a SimData whose write failed (it changed since the review, its entry is gone, the write was
    /// refused, the package is gone) and for one whose dry run gave an error: those still differ, as far as anyone
    /// knows.
    /// </remarks>
    private async Task WriteSimDataUpdatesAsync(SimDataUpdateReviewViewModel review, SimDataReadScope scope, int session)
    {
        var toWrite = review.ItemsToWrite.ToList();
        int refused = review.Items.Count(i => !i.IsWritten(review.WriteOtherValues) && i.Result.Outcome != SimDataUpdateOutcome.Error);
        int failed = review.Items.Count(i => !i.IsWritten(review.WriteOtherValues) && i.Result.Outcome == SimDataUpdateOutcome.Error);
        string? firstFailure = review.Items
            .Where(i => !i.IsWritten(review.WriteOtherValues) && i.Result.Outcome == SimDataUpdateOutcome.Error)
            .Select(i => $"{i.Name}: {SimDataUpdateReviewViewModel.Printable(ErrorText.Redact(i.Result.Error))}")
            .FirstOrDefault();
        int written = 0;

        // The refused values of the SimData that were written with the option for the other values.
        int refusedValuesLeft = 0;

        var reads = scope.Reads;
        var pending = new Queue<SimDataReviewItem>(toWrite);
        var failedItems = new HashSet<SimDataReviewItem>(ReferenceEqualityComparer.Instance);
        (int Saves, int Holders, int Changes)? trusted = null;
        int attempts = 0;

        void Fail(SimDataReviewItem item, string reason)
        {
            failed++;
            failedItems.Add(item);
            firstFailure ??= $"{item.Name}: {reason}";
        }

        while (pending.Count > 0)
        {
            if (trusted != PackageMarks() || BusyHolder != null)
            {
                var verify = await VerifySimDataSnapshotsAsync(pending.ToList(), reads, scope, session);
                if (verify is null)
                {
                    foreach (var gone in pending) Fail(gone, "the package is no longer open");
                    pending.Clear();
                    break;
                }

                var still = new Queue<SimDataReviewItem>();
                foreach (var item in pending)
                {
                    if (verify.Value.Failed.TryGetValue(item, out var reason)) Fail(item, reason);
                    else still.Enqueue(item);
                }
                pending = still;
                trusted = verify.Value.Marks;
                continue;
            }

            var next = pending.Peek();
            // No await since the check of the snapshot: the entry is the one that it read.
            var entry = _package is { } open ? FindLiveEntry(open, next.Entry) : null;
            var row = entry is null ? null : Resources.FirstOrDefault(r => ReferenceEquals(r.Entry, entry));
            if (entry is null || row is null)
            {
                pending.Dequeue();
                Fail(next, SimDataChangedSinceReviewReason);
                continue;
            }

            var data = next.Result.NewData!;
            var result = await ChangeFromOutsideEditorAsync(row, entry, session,
                stop => new SimDataWrite(null, false, "not written" + stop.StopReason(ReplaceLookupFailureReasons)),
                (package, current) =>
                {
                    // The commit prompt can have committed edits of the SimData, or another command changed the
                    // package meanwhile: check the snapshot again.
                    if (PackageMarks() != trusted || !ReferenceEquals(current, entry)) return new SimDataWrite(null, true, null);
                    OutsideChangeEnd? end;
                    _writingSimDataUpdate = true;
                    try
                    {
                        end = ReplaceInPlace(package, row, current, data,
                            $"Updated the SimData of {next.Name} from its tuning");
                    }
                    finally
                    {
                        _writingSimDataUpdate = false;
                    }

                    // Only this write changed the package since the check of the snapshot: the other SimData and the
                    // tuning are still the ones that it read.
                    if (end != null) trusted = PackageMarks();
                    return new SimDataWrite(end, false, end == null ? "not written. " + StatusMessage.TrimEnd('.') : null);
                });

            if (result.Changed)
            {
                trusted = null;
                if (++attempts < 3) continue;
                pending.Dequeue();
                attempts = 0;
                Fail(next, SimDataChangedSinceReviewReason);
                continue;
            }

            pending.Dequeue();
            attempts = 0;
            if (result.End != null)
            {
                written++;
                refusedValuesLeft += next.Result.Refused.Count;
            }
            else
            {
                Fail(next, result.Reason ?? "not written");
            }
        }

        // See the remarks: the notice goes for each SimData of the review, except one whose write failed or whose dry
        // run gave an error.
        bool noticesChanged = false;
        foreach (var item in review.Items)
        {
            if (failedItems.Contains(item) || item.Result.Outcome == SimDataUpdateOutcome.Error) continue;
            noticesChanged |= _simDataNotices.Remove(new SimDataId(item.Key, item.Place));
        }
        if (noticesChanged) OnSimDataNoticesChanged();

        var status = $"SimData update: {written:N0} written, {refused:N0} not written because a value is refused, {failed:N0} failed";
        if (refusedValuesLeft > 0)
            status += $". {SimDataUpdateReviewViewModel.Count(refusedValuesLeft, "refused value")} of the written SimData {(refusedValuesLeft == 1 ? "stays as it is" : "stay as they are")}";
        StatusMessage = firstFailure is null ? status : $"{status}. {firstFailure}";
    }

    /// <summary>
    /// The live entry of <paramref name="package"/> that stands for <paramref name="entry"/>: the entry itself, else the
    /// only live entry with its key (a save makes new entries). Null when there is none, or more than one.
    /// </summary>
    private static IResourceIndexEntry? FindLiveEntry(DbpfPackage package, IResourceIndexEntry entry)
    {
        IResourceIndexEntry? byKey = null;
        int same = 0;
        foreach (var current in package.Resources)
        {
            if (current.IsDeleted) continue;
            if (ReferenceEquals(current, entry)) return current;
            if (current.Key != entry.Key) continue;
            byKey = current;
            same++;
        }

        return same == 1 ? byKey : null;
    }

    /// <summary>The status while the update makes sure that the data of the review did not change.</summary>
    internal const string SimDataVerifyStatus = "Making sure that the SimData and its tuning did not change since the review...";

    /// <summary>
    /// Whether the read <paramref name="read"/> of the dry run matters for the SimData of <paramref name="item"/>: the
    /// SimData itself, a resource of its instance (that is not SimData), combined tuning, module tuning, and the
    /// resource of its tuning.
    /// </summary>
    private static bool MattersFor(SimDataReviewItem item, SimDataRead read, SimDataReadScope scope)
    {
        var key = read.Entry.Key;
        if (key.ResourceType == SimDataTuningCheck.SimDataTypeId) return ReferenceEquals(read.Entry, item.Entry);
        return key.Instance == item.Key.Instance
            || key.ResourceType is SimDataCheckInput.CombinedTuningTypeId or SimDataCheckInput.ModuleTuningTypeId
            || ReferenceEquals(read.Entry, scope.EntryOf(item.Result.TuningFile))
            || key == item.Result.TuningKey;
    }

    /// <summary>
    /// Makes sure that the data that the dry run read is still the data of the package, for the SimData of
    /// <paramref name="items"/>: only the reads that matter for them (<see cref="MattersFor"/>), by length and SHA-256.
    /// Reads on the UI thread, again after a change of the package during the reads. Sets a status first: the reads
    /// can take a moment on a large package.
    /// </summary>
    /// <returns>The marks of the package at the check and, for each item that must not be written, the reason; null
    /// when the package is gone.</returns>
    private async Task<(Dictionary<SimDataReviewItem, string> Failed, (int Saves, int Holders, int Changes) Marks)?> VerifySimDataSnapshotsAsync(
        List<SimDataReviewItem> items, IReadOnlyList<SimDataRead> reads, SimDataReadScope scope, int session)
    {
        StatusMessage = SimDataVerifyStatus;
        var relevant = reads.Where(r => items.Any(i => MattersFor(i, r, scope))).ToList();
        while (true)
        {
            if (!await WaitUntilIdleInSamePackageAsync(session) || _package is not { } package) return null;
            var marks = PackageMarks();

            // For each read whose data is not the data of the review: null when it changed, else the reason why it
            // cannot be read now.
            var notSame = new Dictionary<SimDataRead, string?>(ReferenceEqualityComparer.Instance);
            bool again = false;
            foreach (var read in relevant)
            {
                bool same;
                string? error = null;
                if (FindLiveEntry(package, read.Entry) is not { } current)
                {
                    same = false;
                }
                else
                {
                    try
                    {
                        if (SimDataReadForTesting is { } hold) await hold(read.Entry.Key);
                        var now = await package.GetResourceDataAsync(current);
                        same = read.IsSameData(now.Span);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException)
                    {
                        // A change of the package under the read is checked below; else data that cannot be read now
                        // is not the data of the review, and the reason names the cause.
                        same = false;
                        error = $"{SimDataUpdateReviewViewModel.KeyText(read.Entry.Key)} cannot be read: {SimDataUpdateReviewViewModel.Printable(ErrorText.Of(ex))}";
                    }
                }

                if (IsPackageGone(session)) return null;
                if (BusyHolder != null || PackageMarks() != marks || !ReferenceEquals(_package, package))
                {
                    again = true;
                    break;
                }

                if (!same) notSame[read] = error;
            }

            if (again) continue;
            var failed = new Dictionary<SimDataReviewItem, string>(ReferenceEqualityComparer.Instance);
            foreach (var item in items)
            {
                string? reason = null;
                foreach (var (read, error) in notSame)
                {
                    if (!MattersFor(item, read, scope)) continue;
                    reason = error ?? SimDataChangedSinceReviewReason;
                    if (error is not null) break;
                }

                if (reason is not null) failed[item] = reason;
            }
            return (failed, marks);
        }
    }
}
