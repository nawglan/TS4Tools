using TS4Tools.Package;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The names of the Name column that come from the data of the resources: the name of a tuning, a clip or a state
/// machine (<see cref="ResourceNameReader"/>), for a package that has no name map or a name map without them
/// (GitHub issue 268).
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 227-234 (ResourceName) and 742-776
/// (CreateNameMap). Planned difference from legacy: legacy shows only the names of the name map resources, so its Name
/// column is empty for most mod packages. Here a name that the name map does not give is read from the resource. A
/// name from the name map still wins (<see cref="ResourceItemViewModel.NameText"/>).
/// <para>Threads. Everything here runs on the UI thread, also the read of the data of a resource: the package is read
/// only from the UI thread, as everywhere in the application (the I/O is asynchronous, and the stream lock of the
/// package serializes it). Only <see cref="ResourceNameReader.ReadName"/>, which does not touch the package, runs on
/// the thread pool. So no lock guards this state. A read starts only on a thread with a synchronization context (the
/// UI thread of the application); without one (a test with no context) no name is read.</para>
/// <para>Names. A name belongs to the instance, as in a name map. Each row has its own name (the result of the read
/// of its data, or none) and shows it; a row with no own name shows the name of the instance. The name of the instance
/// is the own name of the row that comes first in the list, of the rows of the instance that have one and are not
/// marked deleted. The list is in the order of the package index, and a row that is added later comes after the others;
/// a key change does not move a row in the list. Each instance keeps its name and the row that gives it
/// (<see cref="InstanceNames"/>), so a row gets the name in constant time. The rows of an instance are visited only
/// when its name changes, or when the row that gives it loses its name or is deleted, and then once for a batch of
/// changes. A read of new data overwrites the own name (also with none), and a delete, an undelete, a replace, a
/// commit and a key change move the row and update both instances.</para>
/// <para>The read. One <see cref="NameRead"/> object holds the state of a read: its cancellation, its queues, the data
/// read and the parse that run, and its phase. A request adds to the live object in every phase. A stop
/// cancels it and waits for its data read and its parse before the package is disposed.</para>
/// <list type="bullet">
/// <item>Only the types that can hold a name are read. Tuning, clip headers and state machines go first. A clip is
/// read only if no other row of its instance gives a name (its clip header gives the same name, and a clip is large).
/// A resource whose stored or decompressed size is larger than <see cref="MaxNameReadSize"/> is not read.</item>
/// <item>Two limits stop a crafted package whose index entries all point at the same bytes, so that a small file asks
/// for a large read again and again (review of issue 268). A compressed entry whose decompressed size is more than
/// <see cref="MaxExpansion"/> times its stored size plus <see cref="ExpansionSlack"/> is not read: no compression
/// that the package reader knows expands that much (ZLIB at most about 1,032 times, RefPack at most 257 times), and
/// the reader fills such an entry with zeros up to its size. And one read may read at most
/// <see cref="NameBudgetPerFileByte"/> times the length of the open package file plus
/// <see cref="NameBudgetFixedBytes"/> bytes (the larger of the stored and the decompressed size of each entry). The
/// length is the one of the file that the package has open (DbpfPackage.OpenFileStamp), taken again for each chunk,
/// so a save to the file gives the read the budget of the new length, less what it read so far. A row that goes back
/// into the queue gives its bytes back. Data that is held in memory (added or replaced, not saved) is not read from
/// the file and is not counted; an entry whose only change is its key is read from the file and is counted.</item>
/// <item>A row that does not fit in what is left of the budget gets no name, and the status line and the debug output
/// say so once for each read. Each row is held against the budget as it is now (the length of the file now, less what
/// the read took), so a row that goes back into the queue after a save is read again if it fits. A package of tuning
/// only compresses well: of the game install and a folder of 707 mod packages, the largest need is 32.5 times the
/// file length (a mod of 4.6 KB) and of the packages over 1 MiB 8.5 times (they also hold images and meshes). So
/// every real package keeps all its names; its read uses at most 12 percent of the limit. A row of a package past a limit has an empty Name cell. Peak memory does not depend on the budget (a chunk
/// holds at most <see cref="NameChunkBytes"/> plus one entry); the cost of a larger budget is background time. The
/// worst parse found takes about 56 ms for each MiB (a tuning root tag of 1 MiB of distinct attributes), so a crafted
/// file of 64 MB keeps one thread of the pool busy for about 4 minutes, while the window stays responsive and a close
/// waits for one resource. The walk over the queue stops at the end of each <see cref="NameReadSlice"/>, also with
/// rows that a limit refuses, so the rows that get no name are marked in slices and the window handles input
/// between them.</item>
/// <item>The read lets the window handle input every <see cref="NameReadSlice"/>. The continuations of an await run
/// at the priority of the synchronization context of Avalonia (Default), which is above Input, so the read yields at
/// Background priority, as the batches do (YieldIfDueAsync in MainWindowViewModel.Busy.cs).</item>
/// <item>The whole resource is decompressed for a name in its first bytes. A read of a prefix (an API of DbpfPackage
/// that does not exist yet) is a later step.</item>
/// <item>The read waits while an operation holds the busy state (a batch, a save). A read that a change of the package
/// overlapped (<see cref="PackageMarks"/> changed, as in ReadWithNoSaveAsync of MainWindowViewModel.Saving.cs) is
/// read again: a save gives the entries new places in the file.</item>
/// <item>A resource that cannot be read or parsed gives no name. It does not stop the others and shows no dialog. The
/// count of such resources goes to the debug output.</item>
/// <item>The rows are not sorted or filtered again for each name: rows that move under the pointer while the user
/// works would be worse than a late order. When the queues are empty and a name changed, the list is built again
/// once, if it is sorted by the Name column or filtered by it. A name that an edit changes when no read runs starts a
/// read with no work for that, so the list is built again once after the edit.</item>
/// <item>Save As builds the rows again, so it reads every name again.</item>
/// </list>
/// </remarks>
public partial class MainWindowViewModel
{
    /// <summary>The largest resource whose name is read. A larger resource is not a tuning file or a clip with a name.</summary>
    internal const long MaxNameReadSize = 64L * 1024 * 1024;

    /// <summary>
    /// The most that a compressed entry may claim to expand: its decompressed size may be at most this many times its
    /// stored size plus <see cref="ExpansionSlack"/>. ZLIB expands at most about 1,032 times and RefPack at most 257
    /// times (a command of 4 bytes copies at most 1,028 bytes); the largest ratio in the game install is 73.
    /// </summary>
    internal const long MaxExpansion = 2048;

    /// <summary>The fixed part of the expansion limit, for very small entries.</summary>
    internal const long ExpansionSlack = 4096;

    /// <summary>The bytes that one read may read for each byte of the package file (see the remarks of this class).</summary>
    internal const long NameBudgetPerFileByte = 64;

    /// <summary>The fixed part of the bytes that one read may read, for small packages.</summary>
    internal const long NameBudgetFixedBytes = 32L * 1024 * 1024;

    /// <summary>Test seam: the fixed part of the budget in place of <see cref="NameBudgetFixedBytes"/>.</summary>
    internal long? NameBudgetFixedBytesForTesting { get; set; }

    /// <summary>The text of the status line when the budget of a read is used up.</summary>
    internal const string NameBudgetMessage =
        "Some resource names were not read: the package holds more data than the name read takes.";

    /// <summary>The most resources in one chunk of the read.</summary>
    private const int NameChunkCount = 256;

    /// <summary>The most data, in bytes (stored or decompressed, the larger), in one chunk of the read (at least one resource).</summary>
    private const long NameChunkBytes = 16L * 1024 * 1024;

    /// <summary>
    /// The longest time the read keeps the UI thread before it lets the window handle input. Internal and settable for
    /// tests: a negative slice ends at every step (after each walked row and each read resource); zero does not do
    /// that reliably, because it ends only after a tick of the stopwatch; <see cref="TimeSpan.MaxValue"/> never ends
    /// a slice.
    /// </summary>
    internal TimeSpan NameReadSlice { get; set; } = TimeSpan.FromMilliseconds(15);

    /// <summary>The phase of a <see cref="NameRead"/>.</summary>
    internal enum NameReadPhase
    {
        /// <summary>The queues are read.</summary>
        Reading,

        /// <summary>The queues are empty, and the read waits until it can build the list again.</summary>
        WaitingToRebuild,

        /// <summary>The read ended. A new request starts a new read.</summary>
        Done,
    }

    /// <summary>The state of one read of the names.</summary>
    private sealed class NameRead(DbpfPackage package, int session)
    {
        public DbpfPackage Package { get; } = package;
        public int Session { get; } = session;

        /// <summary>The bytes that the read took from the package file so far (see the remarks of the class).</summary>
        public long BudgetUsed { get; set; }

        /// <summary>Whether the status line said that the budget ran out (once for each read).</summary>
        public bool BudgetMessageSaid { get; set; }

        /// <summary>Rows that were not read because their stored or decompressed size is over <see cref="MaxNameReadSize"/>.</summary>
        public int TooLarge { get; set; }

        /// <summary>Rows that were not read because they claim an impossible expansion.</summary>
        public int ImpossibleExpansion { get; set; }

        /// <summary>Rows that were not read because they did not fit in the budget.</summary>
        public int PastBudget { get; set; }

        /// <summary>The cancellation of the read. The loop disposes it when it ends (<see cref="Ended"/>).</summary>
        public CancellationTokenSource Cts { get; } = new();

        /// <summary>Rows of tuning, clip headers and state machines to read.</summary>
        public Queue<ResourceItemViewModel> First { get; } = new();

        /// <summary>Rows of clips to read, after <see cref="First"/>.</summary>
        public Queue<ResourceItemViewModel> Clips { get; } = new();

        public NameReadPhase Phase { get; set; } = NameReadPhase.Reading;

        /// <summary>Whether the loop ended. Its data read and parse are complete then, and <see cref="Cts"/> is disposed.</summary>
        public bool Ended { get; set; }

        /// <summary>The data read that runs or ran last. The loop observes its result; a stop awaits it.</summary>
        public Task LastRead { get; set; } = Task.CompletedTask;

        /// <summary>The parse on the thread pool that runs or ran last. The loop observes its result; a stop awaits it.</summary>
        public Task LastParse { get; set; } = Task.CompletedTask;

        /// <summary>Whether a name that a row shows changed since the last build of the list.</summary>
        public bool Changed { get; set; }

        public int Reads { get; set; }
        public int Named { get; set; }
        public int Failures { get; set; }

        public bool HasWork => First.Count > 0 || Clips.Count > 0;
    }

    /// <summary>What the read knows about a row.</summary>
    private sealed class RowName(ResourceItemViewModel row, long order)
    {
        public ResourceItemViewModel Row { get; } = row;

        /// <summary>The place of the row in the list: rows are tracked in list order, and a later row comes after.</summary>
        public long Order { get; } = order;

        /// <summary>The instance whose rows hold this row.</summary>
        public InstanceNames Instance { get; set; } = null!;

        /// <summary>The name that the data of the row gave, or null.</summary>
        public string? Own { get; set; }

        /// <summary>
        /// Whether no read of the data of the row is pending or wanted: the data was read, or the row has no type with a
        /// name, or a limit (size, expansion, budget) refused it. A clip whose instance has a name from another row
        /// stays false, so that it is queued again if the instance loses that name.
        /// </summary>
        public bool Read { get; set; }

        /// <summary>The read in whose queue the row is, or null.</summary>
        public NameRead? QueuedIn { get; set; }

        /// <summary>Whether the row can give the name of its instance.</summary>
        public bool GivesName => Own is not null && !Row.IsDeleted;
    }

    /// <summary>The rows of one instance and the name that it gives to its rows with no name of their own.</summary>
    private sealed class InstanceNames(ulong instance)
    {
        public ulong Instance { get; } = instance;
        public HashSet<RowName> Rows { get; } = [];

        /// <summary>The row that gives the name. Valid unless <see cref="NeedsScan"/>.</summary>
        public RowName? Naming { get; set; }

        /// <summary>Whether <see cref="Naming"/> lost its name or left, so that the rows must be searched.</summary>
        public bool NeedsScan { get; set; }

        /// <summary>The name that the rows with no own name show.</summary>
        public string? Shown { get; set; }

        /// <summary>Whether the instance is in <see cref="_dirtyInstances"/>.</summary>
        public bool Dirty { get; set; }
    }

    /// <summary>One resource of a chunk, as it was when the chunk was taken.</summary>
    /// <param name="Charged">The bytes that the job took from the budget of the read; given back when it is queued again.</param>
    private readonly record struct NameJob(ResourceItemViewModel Row, IResourceIndexEntry Entry, ResourceKey Key, long Charged);

    private readonly Dictionary<ResourceItemViewModel, RowName> _rowNames = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ulong, InstanceNames> _instanceNames = [];
    private long _nextRowOrder;

    /// <summary>Instances whose name must be brought up to date by <see cref="FlushRowNames"/>.</summary>
    private readonly List<InstanceNames> _dirtyInstances = [];

    /// <summary>Rows whose shown name must be brought up to date by <see cref="FlushRowNames"/>.</summary>
    private readonly List<RowName> _touchedRows = [];

    /// <summary>The live read, or null.</summary>
    private NameRead? _nameRead;

    /// <summary>Reads that a stop cancelled and whose data read or parse can still run.</summary>
    private readonly List<NameRead> _stoppedNameReads = [];

    private Task _lastNameLoop = Task.CompletedTask;

    /// <summary>The loop of the newest read. It never faults. A test awaits it.</summary>
    internal Task ResourceNamesTask => _lastNameLoop;

    /// <summary>Called at the start of the loop of a read, with the holder of the flow of the loop (issue #319). A test sets it.</summary>
    internal Action<BusyOperation?>? NameReadStartingForTesting { get; set; }

    /// <summary>How often the read let the window handle input after a slice with no resource to read. For tests.</summary>
    internal int NameReadYieldsForTesting { get; private set; }

    /// <summary>The bytes that the live read took from its budget, or null. For tests.</summary>
    internal long? NameBudgetUsedForTesting => _nameRead?.BudgetUsed;

    /// <summary>The phase of the live read, or null. For tests.</summary>
    internal NameReadPhase? NameReadPhaseForTesting => _nameRead?.Phase;

    /// <summary>Test seam: awaited inside each data read, before the package is read. A test holds a read open here.</summary>
    internal Func<ResourceItemViewModel, Task>? NameDataReadHeldForTesting { get; set; }

    /// <summary>Test seam: awaited on the UI thread while the parse of a chunk runs, before its result is used.</summary>
    internal Func<Task>? NameParseHeldForTesting { get; set; }

    /// <summary>
    /// Test seam: called on the thread pool before the parse of each resource of a chunk, with the index in the chunk
    /// and the token of the read.
    /// </summary>
    internal Action<int, CancellationToken>? NameParseItemForTesting { get; set; }

    /// <summary>Test seam: awaited when a read enters <see cref="NameReadPhase.WaitingToRebuild"/>.</summary>
    internal Func<Task>? BeforeNameRebuildForTesting { get; set; }

    /// <summary>The open package. For tests.</summary>
    internal DbpfPackage? CurrentPackageForTesting => _package;

    /// <summary>How often a read built the list again. For tests.</summary>
    internal int NameRebuildsForTesting { get; private set; }

    /// <summary>How often the read asked the package for the data of a resource. For tests.</summary>
    internal int NamePackageReadsForTesting { get; private set; }

    /// <summary>How many rows the bookkeeping of the names visited. For tests: it bounds the work for many rows.</summary>
    /// <remarks>Every walk over the rows of an instance, or over the changed rows, must add to it. A walk that does not
    /// count is invisible to the bound test, which then proves nothing.</remarks>
    internal long NameStepsForTesting { get; private set; }

    /// <summary>
    /// Stops the read of the names, forgets every name read from resources and starts a new read for
    /// <paramref name="rows"/>. Called when the list is filled for a package.
    /// </summary>
    private void RestartResourceNameRead(IEnumerable<ResourceItemViewModel> rows)
    {
        StopResourceNameRead();
        RequestResourceNames(rows);
    }

    /// <summary>Cancels the live read and forgets every name read from resources.</summary>
    private void StopResourceNameRead()
    {
        if (_nameRead is { } read)
        {
            if (!read.Ended)
            {
                read.Cts.Cancel();
                _stoppedNameReads.Add(read);
            }
            read.Phase = NameReadPhase.Done;
            _nameRead = null;
        }
        _stoppedNameReads.RemoveAll(r => r.Ended);
        _rowNames.Clear();
        _instanceNames.Clear();
        _dirtyInstances.Clear();
        _touchedRows.Clear();
    }

    /// <summary>
    /// Stops the read of the names and waits until the data read and the parse of every read that it cancelled ended,
    /// so that nothing reads the package any more. Called before the package is disposed. It does not wait for a loop:
    /// a loop can wait for the busy state, which the caller can hold (Save As), and it checks after each step that it
    /// is still the live read.
    /// </summary>
    private async Task StopResourceNameReadAsync()
    {
        StopResourceNameRead();
        foreach (var read in _stoppedNameReads.ToList())
        {
            // The loop observes the results; here only the end counts.
            await read.LastRead.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            await read.LastParse.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        }
        _stoppedNameReads.RemoveAll(r => r.Ended || (r.LastRead.IsCompleted && r.LastParse.IsCompleted));
    }

    /// <summary>
    /// Asks for the names of <paramref name="rows"/>: a row of a type that holds a name forgets its own name and is read
    /// (again), and any other row takes the name of its instance. Starts a read if none is live. Internal for tests.
    /// </summary>
    internal void RequestResourceNames(IEnumerable<ResourceItemViewModel> rows)
    {
        if (_package is null || SynchronizationContext.Current is null) return;

        foreach (var row in rows) RequestRowName(TrackRow(row));
        FlushRowNames();
    }

    private void RequestRowName(RowName info)
    {
        var row = info.Row;
        SetOwn(info, null);
        if (ResourceNameReader.SourceOf(row.Key.ResourceType) == ResourceNameSource.None)
        {
            info.Read = true;
        }
        else
        {
            info.Read = false;
            Enqueue(info);
        }
    }

    /// <summary>
    /// Brings the names of rows up to date after their entries changed: a new key moves a row to another instance and
    /// reads it again, a delete or an undelete changes which row gives the name of the instance, and new data
    /// (<paramref name="reread"/>) is read again.
    /// </summary>
    private void UpdateRowNames(IReadOnlyCollection<ResourceItemViewModel> rows, bool reread)
    {
        if (_package is null || SynchronizationContext.Current is null) return;

        foreach (var row in rows)
        {
            if (!_rowNames.TryGetValue(row, out var info))
            {
                RequestRowName(TrackRow(row));
                continue;
            }

            var moved = info.Instance.Instance != row.Key.Instance;
            if (moved)
            {
                LeaveInstance(info);
                JoinInstance(info, row.Key.Instance);
            }

            if (reread || moved) RequestRowName(info);
            else Touch(info);   // the deleted mark can have changed
        }
        FlushRowNames();
    }

    /// <summary>Forgets rows that left the list (a save removes the rows of deleted resources).</summary>
    private void ForgetRowNames(IEnumerable<ResourceItemViewModel> rows)
    {
        foreach (var row in rows)
        {
            if (_rowNames.Remove(row, out var info)) LeaveInstance(info);
        }
        FlushRowNames();
    }

    private RowName TrackRow(ResourceItemViewModel row)
    {
        if (_rowNames.TryGetValue(row, out var info)) return info;
        info = new RowName(row, _nextRowOrder++);
        _rowNames.Add(row, info);
        JoinInstance(info, row.Key.Instance);
        return info;
    }

    private void JoinInstance(RowName info, ulong instance)
    {
        if (!_instanceNames.TryGetValue(instance, out var names)) _instanceNames[instance] = names = new InstanceNames(instance);
        names.Rows.Add(info);
        info.Instance = names;
        Touch(info);
    }

    private void LeaveInstance(RowName info)
    {
        var names = info.Instance;
        names.Rows.Remove(info);
        if (ReferenceEquals(names.Naming, info)) names.NeedsScan = true;
        MarkDirty(names);
    }

    private void SetOwn(RowName info, string? own)
    {
        info.Own = own;
        Touch(info);
    }

    /// <summary>
    /// Records that the own name, the deleted mark or the instance of a row changed. The row that gives the name of the
    /// instance follows in constant time, unless that row lost its name: then the rows are searched at the flush.
    /// </summary>
    private void Touch(RowName info)
    {
        var names = info.Instance;
        if (info.GivesName)
        {
            if (!names.NeedsScan && (names.Naming is null || info.Order <= names.Naming.Order)) names.Naming = info;
        }
        else if (ReferenceEquals(names.Naming, info))
        {
            names.NeedsScan = true;
        }
        MarkDirty(names);
        _touchedRows.Add(info);
    }

    private void MarkDirty(InstanceNames names)
    {
        if (names.Dirty) return;
        names.Dirty = true;
        _dirtyInstances.Add(names);
    }

    /// <summary>The row that gives the name of an instance, after a search if that row lost its name.</summary>
    private RowName? NamingRow(InstanceNames names)
    {
        if (names.NeedsScan)
        {
            RowName? naming = null;
            foreach (var info in names.Rows)
            {
                NameStepsForTesting++;
                if (info.GivesName && (naming is null || info.Order < naming.Order)) naming = info;
            }
            names.Naming = naming;
            names.NeedsScan = false;
        }
        return names.Naming;
    }

    /// <summary>
    /// Shows the names that the changes since the last flush give: each instance whose name changed gives it to its
    /// rows with no own name (once for the batch), and each changed row shows its own name or that of its instance.
    /// When an instance loses its name, its clips that were not read are queued.
    /// </summary>
    private void FlushRowNames()
    {
        // The list must not change while it is walked (a foreach over a List throws then). Nothing in the walk adds to
        // it: Show and Enqueue change no own name, deleted mark or instance, so they never call Touch or MarkDirty.
        foreach (var names in _dirtyInstances)
        {
            names.Dirty = false;
            var name = NamingRow(names)?.Own;
            if (names.Rows.Count == 0)
            {
                if (_instanceNames.TryGetValue(names.Instance, out var known) && ReferenceEquals(known, names))
                    _instanceNames.Remove(names.Instance);
                continue;
            }
            if (name == names.Shown) continue;

            names.Shown = name;
            foreach (var info in names.Rows)
            {
                NameStepsForTesting++;
                Show(info);
                if (name is null && !info.Read
                    && ResourceNameReader.SourceOf(info.Row.Key.ResourceType) == ResourceNameSource.Clip)
                {
                    Enqueue(info);
                }
            }
        }
        _dirtyInstances.Clear();

        foreach (var info in _touchedRows)
        {
            NameStepsForTesting++;
            if (_rowNames.TryGetValue(info.Row, out var current) && ReferenceEquals(current, info)) Show(info);
        }
        _touchedRows.Clear();
    }

    private void Show(RowName info)
    {
        var shown = info.Own ?? info.Instance.Shown;
        if (info.Row.ResourceName == shown) return;
        info.Row.ResourceName = shown;
        NoteShownNameChanged();
    }

    /// <summary>
    /// Records that a shown name changed. A live read builds the list again when it ends. With no live read, a read
    /// with no work starts for that, if the names order or filter the list.
    /// </summary>
    private void NoteShownNameChanged()
    {
        if (_nameRead is { Phase: not NameReadPhase.Done } live)
        {
            live.Changed = true;
        }
        else if (NamesOrderOrFilterTheList() && LiveNameRead() is { } read)
        {
            read.Changed = true;
        }
    }

    /// <summary>The live read; a new one if none is live. Null when there is no package or no UI thread.</summary>
    private NameRead? LiveNameRead()
    {
        if (_package is not { } package || SynchronizationContext.Current is null) return null;

        var read = _nameRead;
        if (read is null || read.Phase == NameReadPhase.Done)
        {
            read = new NameRead(package, _packageSession);
            _nameRead = read;
            _lastNameLoop = RunNameReadAsync(read);
        }
        return read;
    }

    /// <summary>
    /// The bytes that one read may read from <paramref name="package"/>: <see cref="NameBudgetPerFileByte"/> times the
    /// length of the file that it has open plus <see cref="NameBudgetFixedBytes"/>. A package with no file holds its
    /// data in memory, which is not counted.
    /// </summary>
    private long NameReadBudget(DbpfPackage package) =>
        NameBudgetPerFileByte * (package.OpenFileStamp()?.Length ?? 0) + (NameBudgetFixedBytesForTesting ?? NameBudgetFixedBytes);

    /// <summary>Queues a row in the live read, and starts a read if none is live.</summary>
    private void Enqueue(RowName info)
    {
        if (LiveNameRead() is not { } read || ReferenceEquals(info.QueuedIn, read)) return;
        info.QueuedIn = read;
        (ResourceNameReader.SourceOf(info.Row.Key.ResourceType) == ResourceNameSource.Clip ? read.Clips : read.First)
            .Enqueue(info.Row);
    }

    private bool IsReadGone(NameRead read) =>
        read.Cts.IsCancellationRequested || !ReferenceEquals(_nameRead, read)
        || IsPackageGone(read.Session) || !ReferenceEquals(_package, read.Package);

    /// <summary>
    /// Lets the window handle the input and the repaints that wait. The continuation of an await runs at the priority
    /// of the synchronization context of Avalonia (Default), above Input, so a plain yield lets no input run; a job at
    /// Background priority runs after them (as YieldIfDueAsync in MainWindowViewModel.Busy.cs). With no dispatcher
    /// (view model tests) a plain yield lets the other work of the context run.
    /// </summary>
    private static async Task YieldToInputAsync()
    {
        if (SynchronizationContext.Current is Avalonia.Threading.AvaloniaSynchronizationContext)
        {
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(static () => { },
                Avalonia.Threading.DispatcherPriority.Background);
        }
        else
        {
            await Task.Yield();
        }
    }

    /// <summary>
    /// The loop of a read, on the UI thread: takes a chunk, reads its data, parses it on the thread pool and puts the
    /// names into the rows. Ends when the queues are empty, or when the read is stopped or its package is gone. Never
    /// throws.
    /// </summary>
    private async Task RunNameReadAsync(NameRead read)
    {
        // Nobody waits for this task. An import that adds rows starts it in the flow of the import, and it is no step of
        // that holder (MainWindowViewModel.AnswerWait.cs).
        LeaveHolderFlow();
        NameReadStartingForTesting?.Invoke(_holderFlow.Value);
        var token = read.Cts.Token;
        var watch = Stopwatch.StartNew();
        try
        {
            // The caller (which fills the list, or makes a batch of edits) ends first.
            await YieldToInputAsync();
            while (true)
            {
                if (IsReadGone(read)) return;
                if (BusyHolder != null)
                {
                    await WaitUntilIdleAsync();
                    continue;
                }

                var chunk = TakeNameChunk(read);
                if (chunk.Count == 0 && read.HasWork)
                {
                    // TakeNameChunk stopped at the end of a slice with no resource to read (rows that get no name):
                    // let the window handle input before the next slice.
                    NameReadYieldsForTesting++;
                    await YieldToInputAsync();
                    continue;
                }
                if (chunk.Count == 0)
                {
                    if (read.Changed && NamesOrderOrFilterTheList())
                    {
                        read.Phase = NameReadPhase.WaitingToRebuild;
                        if (BeforeNameRebuildForTesting is { } hook) await hook();
                        await WaitUntilIdleAsync();
                        if (IsReadGone(read)) return;
                        if (read.HasWork)
                        {
                            // A request came in meanwhile: read it first, and build the list once at the end.
                            read.Phase = NameReadPhase.Reading;
                            continue;
                        }
                        read.Changed = false;
                        NameRebuildsForTesting++;
                        RebuildBrowserList();
                    }
                    if (read.HasWork)
                    {
                        read.Phase = NameReadPhase.Reading;
                        continue;
                    }
                    read.Phase = NameReadPhase.Done;
                    return;
                }

                var (done, data, failed) = await ReadChunkDataAsync(read, chunk, token);
                if (IsReadGone(read)) return;
                if (done < chunk.Count) Requeue(read, chunk.Skip(done));
                if (done == 0) continue;

                var part = chunk.Take(done).ToList();
                var itemSeam = NameParseItemForTesting;
                var parse = Task.Run(() =>
                {
                    var names = new string?[part.Count];
                    for (int i = 0; i < part.Count; i++)
                    {
                        // A stop waits for this parse before the package goes: it waits for one resource, not for
                        // the whole chunk.
                        token.ThrowIfCancellationRequested();
                        itemSeam?.Invoke(i, token);
                        if (!failed[i]) names[i] = ResourceNameReader.ReadName(part[i].Key.ResourceType, data[i]);
                    }
                    return names;
                }, token);
                read.LastParse = parse;
                if (NameParseHeldForTesting is { } hold) await hold();
                var found = await parse;
                if (IsReadGone(read)) return;
                ApplyNames(read, part, found);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The read was stopped.
        }
        catch (Exception ex)
        {
            // The names are a help, not a result: any failure, also out of memory, ends the read cleanly with the
            // names that were read, and tells only the debug output.
            Debug.WriteLine($"[ResourceNames] The read of the names stopped: {ErrorText.Of(ex)}");
        }
        finally
        {
            // Every data read and parse of the loop was awaited, so none runs: the cancellation can go. The queues go
            // too, so that an ended read keeps no rows or entries of a list that was replaced.
            read.Phase = NameReadPhase.Done;
            read.Ended = true;
            read.Cts.Dispose();
            read.First.Clear();
            read.Clips.Clear();
            _stoppedNameReads.Remove(read);
            Debug.WriteLine($"[ResourceNames] {read.Reads} read, {read.Named} named, {read.Failures} failed, {read.TooLarge} not read over the size limit, {read.ImpossibleExpansion} not read for an impossible expansion, {read.PastBudget} not read past the budget, {watch.ElapsedMilliseconds} ms");
        }
    }

    /// <summary>
    /// Reads the data of a chunk on the UI thread, one resource at a time. Stops at a resource whose read a change of
    /// the package overlapped, or when an operation took the busy state: that resource and the rest are read again.
    /// </summary>
    /// <returns>How many resources were read, their data, and which of them failed.</returns>
    private async Task<(int Done, ReadOnlyMemory<byte>[] Data, bool[] Failed)> ReadChunkDataAsync(
        NameRead read, List<NameJob> chunk, CancellationToken token)
    {
        var data = new ReadOnlyMemory<byte>[chunk.Count];
        var failed = new bool[chunk.Count];
        var slice = Stopwatch.StartNew();
        for (int i = 0; i < chunk.Count; i++)
        {
            if (IsReadGone(read) || BusyHolder != null) return (i, data, failed);
            var job = chunk[i];
            if (!ReferenceEquals(job.Row.Entry, job.Entry) || job.Row.Key != job.Key) return (i, data, failed);

            var marks = PackageMarks();
            var task = ReadNameDataAsync(read.Package, job, token);
            read.LastRead = task;
            try
            {
                data[i] = await task;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // The read is stopped, or the package changed during the read: the caller reads the resource again
                // or ends.
                if (IsReadGone(read) || marks != PackageMarks() || BusyHolder != null) return (i, data, failed);

                // A damaged resource (or one that the package cannot give) has no name.
                Debug.WriteLine($"[ResourceNames] {job.Key}: {ErrorText.Of(ex)}");
                failed[i] = true;
                read.Failures++;
            }

            if (IsReadGone(read)) return (i, data, failed);
            if (marks != PackageMarks() || BusyHolder != null) return (i, data, failed);
            read.Reads++;

            if (slice.Elapsed > NameReadSlice)
            {
                await YieldToInputAsync();
                slice.Restart();
            }
        }
        return (chunk.Count, data, failed);
    }

    /// <summary>The data read of one resource (with the test seam inside, so that a stop waits for a held read).</summary>
    private async Task<ReadOnlyMemory<byte>> ReadNameDataAsync(DbpfPackage package, NameJob job, CancellationToken token)
    {
        if (NameDataReadHeldForTesting is { } hold) await hold(job.Row);

        // A stop can come while this read waits (in the seam, or for the stream lock of the package): a stopped read
        // does not go on to read the package.
        token.ThrowIfCancellationRequested();
        NamePackageReadsForTesting++;
        return await package.GetResourceDataAsync(job.Entry, token);
    }

    /// <summary>
    /// Walks the queues of the read for at most one <see cref="NameReadSlice"/> and gives the rows to read. On the way
    /// it marks the rows that a limit refuses (they get no name), charges the budget for the rows that it gives, and
    /// sets the status line when a row does not fit in the budget. The result is empty when the queues are empty, or
    /// when the slice ended before a row to read came (the caller lets the window handle input and calls again). A clip
    /// whose instance has a name from another row is not read. The clips start in a chunk of their own, after the
    /// names of their headers are in.
    /// </summary>
    private List<NameJob> TakeNameChunk(NameRead read)
    {
        var chunk = new List<NameJob>();
        long bytes = 0;
        var tookFirst = false;
        long budget = NameReadBudget(read.Package);
        var slice = Stopwatch.StartNew();
        var walked = 0;
        while (chunk.Count < NameChunkCount && bytes < NameChunkBytes)
        {
            // Rows that get no name cost no read and do not fill the chunk, so many of them can come in a row (a
            // package past its budget): the walk stops at the end of a slice whatever the chunk holds. The caller
            // reads a chunk that is not empty, or lets the window handle input, and calls again. At least one row is
            // walked in each call.
            if (walked > 0 && slice.Elapsed > NameReadSlice) break;
            walked++;

            ResourceItemViewModel row;
            if (read.First.Count > 0)
            {
                row = read.First.Dequeue();
                tookFirst = true;
            }
            else if (read.Clips.Count > 0 && !(tookFirst && chunk.Count > 0))
            {
                row = read.Clips.Dequeue();
            }
            else
            {
                break;
            }

            // A row that left the list, that a stop forgot, or that is queued again elsewhere is not read here.
            if (!_rowNames.TryGetValue(row, out var info) || !ReferenceEquals(info.QueuedIn, read)) continue;
            info.QueuedIn = null;

            var source = ResourceNameReader.SourceOf(row.Key.ResourceType);
            if (source == ResourceNameSource.None) continue;   // the type changed after the request: nothing to read

            // The clip header (or another row) of the instance gives the name: the clip shows it and is not read. It
            // stays unread, so that it is queued again if the instance loses that name.
            if (source == ResourceNameSource.Clip && NamingRow(info.Instance) is { } naming && !ReferenceEquals(naming, info))
                continue;

            // An entry that is gone, or that claims more data than a name needs (stored or decompressed), is not read.
            // The stored size counts too: a large stored blob can really be in the file, and its read would cost that
            // much memory and time for no name.
            if (row.Entry is not { } entry || entry.FileSize > MaxNameReadSize || entry.MemorySize > MaxNameReadSize)
            {
                SetOwn(info, null);
                info.Read = true;
                if (row.Entry is not null) read.TooLarge++;
                continue;
            }

            // The limits against entries that share their bytes (see the remarks of the class). Data held in memory is
            // not read from the file and costs nothing here.
            long cost = Math.Max(entry.FileSize, entry.MemorySize);
            long charged = 0;
            if (!read.Package.HasDataInMemory(entry))
            {
                bool impossible = entry.IsCompressed && entry.MemorySize > MaxExpansion * entry.FileSize + ExpansionSlack;
                if (impossible || !TakeFromBudget(read, cost, budget))
                {
                    SetOwn(info, null);
                    info.Read = true;
                    if (impossible) read.ImpossibleExpansion++;
                    else read.PastBudget++;
                    continue;
                }
                charged = cost;
            }
            chunk.Add(new NameJob(row, entry, entry.Key, charged));
            bytes += cost;
        }
        FlushRowNames();
        return chunk;
    }

    /// <summary>
    /// Takes <paramref name="cost"/> bytes from the budget of the read (<paramref name="budget"/> bytes in all, for the
    /// length of the file now). When they are not there, the row is not read, and the status line says so once for
    /// each read. The bytes can come back (a row that goes back into the queue, a save that makes the file longer), so
    /// each row is held against the budget as it is when the row is taken.
    /// </summary>
    private bool TakeFromBudget(NameRead read, long cost, long budget)
    {
        if (read.BudgetUsed + cost <= budget)
        {
            read.BudgetUsed += cost;
            return true;
        }
        if (!read.BudgetMessageSaid)
        {
            read.BudgetMessageSaid = true;
            Debug.WriteLine($"[ResourceNames] {NameBudgetMessage} ({read.BudgetUsed} of {budget} bytes read)");
            StatusMessage = NameBudgetMessage;
        }
        return false;
    }

    /// <summary>Puts rows back at the front of the queues of the read, to be read again.</summary>
    private void Requeue(NameRead read, IEnumerable<NameJob> jobs)
    {
        var first = read.First.ToList();
        var clips = read.Clips.ToList();
        read.First.Clear();
        read.Clips.Clear();
        foreach (var job in jobs)
        {
            // The job gives its bytes back: the row is charged again when it is taken again.
            read.BudgetUsed -= job.Charged;
            if (!_rowNames.TryGetValue(job.Row, out var info) || ReferenceEquals(info.QueuedIn, read)) continue;
            info.QueuedIn = read;
            (ResourceNameReader.SourceOf(job.Row.Key.ResourceType) == ResourceNameSource.Clip ? read.Clips : read.First)
                .Enqueue(job.Row);
        }
        foreach (var row in first) read.First.Enqueue(row);
        foreach (var row in clips) read.Clips.Enqueue(row);
    }

    /// <summary>
    /// Puts the names of a chunk into the rows. A row that was queued again since the chunk was taken is skipped: the
    /// new read gives its name. A row whose entry or key changed without a new request (a save gives every row a new
    /// entry) is queued again: its data is read again from the new entry.
    /// </summary>
    private void ApplyNames(NameRead read, List<NameJob> jobs, string?[] names)
    {
        var changed = new List<NameJob>();
        for (int i = 0; i < jobs.Count; i++)
        {
            var job = jobs[i];
            if (!_rowNames.TryGetValue(job.Row, out var info) || ReferenceEquals(info.QueuedIn, read)) continue;
            if (!ReferenceEquals(job.Row.Entry, job.Entry) || job.Row.Key != job.Key)
            {
                changed.Add(job);
                continue;
            }
            SetOwn(info, names[i]);
            info.Read = true;
            if (names[i] is not null) read.Named++;
        }
        if (changed.Count > 0) Requeue(read, changed);
        FlushRowNames();
    }

    /// <summary>Whether the list is sorted by the Name column or filtered by it, so that new names change it.</summary>
    private bool NamesOrderOrFilterTheList()
    {
        var sortedByName = SortEnabled && SortOrder != BrowserSortOrder.None
            && BrowserColumns.All[SortColumn] == BrowserColumns.Name;
        var filteredByName = Filter.IsEnabled && Filter[BrowserColumns.Name].Filter.ToString() != ".*";
        return sortedByName || filteredByName;
    }
}
