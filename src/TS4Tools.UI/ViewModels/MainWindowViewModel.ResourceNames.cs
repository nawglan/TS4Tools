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
/// is the own name of the first row of the instance, in list order, that has one and is not marked deleted. An index
/// from the instance to its rows (<see cref="_rowsByInstance"/>) keeps this current: a read of new data overwrites the
/// own name (also with none), and a delete, an undelete, a replace and a key change move the row and update both
/// instances.</para>
/// <para>The read. One <see cref="NameRead"/> object holds the state of a read: its cancellation, its queues, its loop,
/// the data read and the parse that run, and its phase. A request adds to the live object in every phase. A stop
/// cancels it and waits for its data read and its parse before the package is disposed.</para>
/// <list type="bullet">
/// <item>Only the types that can hold a name are read. Tuning, clip headers and state machines go first. A clip is
/// read only if its instance has no name yet (its clip header gives the same name, and a clip is large). A resource
/// larger than <see cref="MaxNameReadSize"/> is not read.</item>
/// <item>The whole resource is decompressed for a name in its first bytes. A read of a prefix (an API of DbpfPackage
/// that does not exist yet) is a later step.</item>
/// <item>The read waits while an operation holds the busy state (a batch, a save). A read that a change of the package
/// overlapped (<see cref="PackageMarks"/> changed, as in ReadWithNoSaveAsync of MainWindowViewModel.Saving.cs) is
/// read again: a save gives the entries new places in the file.</item>
/// <item>A resource that cannot be read or parsed gives no name. It does not stop the others and shows no dialog. The
/// count of such resources goes to the debug output.</item>
/// <item>The rows are not sorted or filtered again for each name: rows that move under the pointer while the user
/// works would be worse than a late order. When the queues are empty and a name changed, the list is built again
/// once, if it is sorted by the Name column or filtered by it.</item>
/// <item>Save As builds the rows again, so it reads every name again.</item>
/// </list>
/// </remarks>
public partial class MainWindowViewModel
{
    /// <summary>The largest resource whose name is read. A larger resource is not a tuning file or a clip with a name.</summary>
    internal const long MaxNameReadSize = 64L * 1024 * 1024;

    /// <summary>The most resources in one chunk of the read.</summary>
    private const int NameChunkCount = 256;

    /// <summary>The most data, in bytes after decompression, in one chunk of the read (at least one resource).</summary>
    private const long NameChunkBytes = 16L * 1024 * 1024;

    /// <summary>The longest time the read keeps the UI thread before it lets the window handle input.</summary>
    private static readonly TimeSpan NameReadSlice = TimeSpan.FromMilliseconds(15);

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
        public CancellationTokenSource Cts { get; } = new();

        /// <summary>Rows of tuning, clip headers and state machines to read.</summary>
        public Queue<ResourceItemViewModel> First { get; } = new();

        /// <summary>Rows of clips to read, after <see cref="First"/>.</summary>
        public Queue<ResourceItemViewModel> Clips { get; } = new();

        public NameReadPhase Phase { get; set; } = NameReadPhase.Reading;
        public Task Loop { get; set; } = Task.CompletedTask;

        /// <summary>The data read that runs or ran last. It never faults. The loop runs one at a time.</summary>
        public Task LastRead { get; set; } = Task.CompletedTask;

        /// <summary>The parse on the thread pool that runs or ran last. It never faults.</summary>
        public Task LastParse { get; set; } = Task.CompletedTask;

        /// <summary>Whether a name changed since the last build of the list.</summary>
        public bool Changed { get; set; }

        public int Reads { get; set; }
        public int Named { get; set; }
        public int Failures { get; set; }

        public bool HasWork => First.Count > 0 || Clips.Count > 0;
    }

    /// <summary>What the read knows about a row.</summary>
    private sealed class RowName(ulong instance)
    {
        /// <summary>The instance under which the row is in <see cref="_rowsByInstance"/>.</summary>
        public ulong Instance { get; set; } = instance;

        /// <summary>The name that the data of the row gave, or null.</summary>
        public string? Own { get; set; }

        /// <summary>Whether the data of the row was read (a clip whose instance has a name is not read).</summary>
        public bool Read { get; set; }

        /// <summary>Whether the row is in a queue of the live read.</summary>
        public bool Queued { get; set; }
    }

    /// <summary>One resource of a chunk, as it was when the chunk was taken.</summary>
    private readonly record struct NameJob(ResourceItemViewModel Row, IResourceIndexEntry Entry, ResourceKey Key);

    private readonly Dictionary<ResourceItemViewModel, RowName> _rowNames = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ulong, List<ResourceItemViewModel>> _rowsByInstance = [];

    /// <summary>The live read, or null.</summary>
    private NameRead? _nameRead;

    /// <summary>Reads that a stop cancelled and whose data read or parse can still run.</summary>
    private readonly List<NameRead> _stoppedNameReads = [];

    private Task _lastNameLoop = Task.CompletedTask;

    /// <summary>The loop of the newest read. It never faults. A test awaits it.</summary>
    internal Task ResourceNamesTask => _lastNameLoop;

    /// <summary>The phase of the live read, or null. For tests.</summary>
    internal NameReadPhase? NameReadPhaseForTesting => _nameRead?.Phase;

    /// <summary>Test seam: awaited inside each data read, before the package is read. A test holds a read open here.</summary>
    internal Func<ResourceItemViewModel, Task>? NameDataReadHeldForTesting { get; set; }

    /// <summary>Test seam: awaited when a read enters <see cref="NameReadPhase.WaitingToRebuild"/>.</summary>
    internal Func<Task>? BeforeNameRebuildForTesting { get; set; }

    /// <summary>The open package. For tests.</summary>
    internal DbpfPackage? CurrentPackageForTesting => _package;

    /// <summary>How often a read built the list again. For tests.</summary>
    internal int NameRebuildsForTesting { get; private set; }

    /// <summary>The resources whose read failed, over all reads. For tests.</summary>
    internal int NameReadFailuresForTesting { get; private set; }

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
            read.Cts.Cancel();
            read.Phase = NameReadPhase.Done;
            _stoppedNameReads.Add(read);
            _nameRead = null;
        }
        _stoppedNameReads.RemoveAll(r => r.LastRead.IsCompleted && r.LastParse.IsCompleted);
        _rowNames.Clear();
        _rowsByInstance.Clear();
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
        var running = _stoppedNameReads.SelectMany(r => new[] { r.LastRead, r.LastParse }).ToList();
        await Task.WhenAll(running);
        _stoppedNameReads.RemoveAll(r => r.LastRead.IsCompleted && r.LastParse.IsCompleted);
    }

    /// <summary>
    /// Asks for the names of <paramref name="rows"/>: a row of a type that holds a name is read (again), and any other
    /// row takes the name of its instance. Starts a read if none is live. Internal for tests.
    /// </summary>
    internal void RequestResourceNames(IEnumerable<ResourceItemViewModel> rows)
    {
        if (_package is null || SynchronizationContext.Current is null) return;

        foreach (var row in rows)
        {
            var info = TrackRow(row);
            if (ResourceNameReader.SourceOf(row.Key.ResourceType) == ResourceNameSource.None)
            {
                info.Own = null;
                info.Read = true;
                Recompute(info.Instance);
            }
            else
            {
                info.Read = false;
                Enqueue(row, info);
            }
        }
    }

    /// <summary>
    /// Brings the name of a row up to date after its entry changed: a new key moves it to another instance, a delete or
    /// an undelete changes which row gives the name of the instance, and new data (<paramref name="reread"/>) is read.
    /// </summary>
    private void UpdateRowName(ResourceItemViewModel row, bool reread)
    {
        if (!_rowNames.TryGetValue(row, out var info))
        {
            RequestResourceNames([row]);
            return;
        }

        var instance = row.Key.Instance;
        if (info.Instance != instance)
        {
            var old = info.Instance;
            RemoveFromInstance(row, old);
            info.Instance = instance;
            AddToInstance(row, instance);
            Recompute(old);
            reread = true;
        }

        if (reread)
        {
            RequestResourceNames([row]);
            return;
        }
        Recompute(instance);
    }

    /// <summary>Forgets a row that left the list (a save removes the rows of deleted resources).</summary>
    private void ForgetRowName(ResourceItemViewModel row)
    {
        if (!_rowNames.Remove(row, out var info)) return;
        RemoveFromInstance(row, info.Instance);
        Recompute(info.Instance);
    }

    private RowName TrackRow(ResourceItemViewModel row)
    {
        if (_rowNames.TryGetValue(row, out var info)) return info;
        info = new RowName(row.Key.Instance);
        _rowNames.Add(row, info);
        AddToInstance(row, info.Instance);
        return info;
    }

    private void AddToInstance(ResourceItemViewModel row, ulong instance)
    {
        if (!_rowsByInstance.TryGetValue(instance, out var rows)) _rowsByInstance[instance] = rows = [];
        rows.Add(row);
    }

    private void RemoveFromInstance(ResourceItemViewModel row, ulong instance)
    {
        if (!_rowsByInstance.TryGetValue(instance, out var rows)) return;
        rows.Remove(row);
        if (rows.Count == 0) _rowsByInstance.Remove(instance);
    }

    /// <summary>
    /// Shows the names of the rows of an instance: its own name for a row that has one, else the name of the instance.
    /// When the instance has no name, its clips that were not read are queued.
    /// </summary>
    private void Recompute(ulong instance)
    {
        if (!_rowsByInstance.TryGetValue(instance, out var rows)) return;

        string? name = null;
        foreach (var row in rows)
        {
            if (!row.IsDeleted && _rowNames[row].Own is { } own)
            {
                name = own;
                break;
            }
        }

        foreach (var row in rows)
        {
            var info = _rowNames[row];
            var shown = info.Own ?? name;
            if (row.ResourceName != shown)
            {
                row.ResourceName = shown;
                if (_nameRead is { } read) read.Changed = true;
            }
            if (name is null && !info.Read && ResourceNameReader.SourceOf(row.Key.ResourceType) == ResourceNameSource.Clip)
                Enqueue(row, info);
        }
    }

    /// <summary>Queues a row in the live read, and starts a read if none is live.</summary>
    private void Enqueue(ResourceItemViewModel row, RowName info)
    {
        if (_package is not { } package || SynchronizationContext.Current is null) return;

        var read = _nameRead;
        if (read is null || read.Phase == NameReadPhase.Done)
        {
            read = new NameRead(package, _packageSession);
            _nameRead = read;
            foreach (var other in _rowNames.Values) other.Queued = false;
            read.Loop = _lastNameLoop = RunNameReadAsync(read);
        }

        if (info.Queued) return;
        info.Queued = true;
        (ResourceNameReader.SourceOf(row.Key.ResourceType) == ResourceNameSource.Clip ? read.Clips : read.First).Enqueue(row);
    }

    private bool IsReadGone(NameRead read) =>
        read.Cts.IsCancellationRequested || !ReferenceEquals(_nameRead, read)
        || IsPackageGone(read.Session) || !ReferenceEquals(_package, read.Package);

    /// <summary>
    /// The loop of a read, on the UI thread: takes a chunk, reads its data, parses it on the thread pool and puts the
    /// names into the rows. Ends when the queues are empty, or when the read is stopped or its package is gone. Never
    /// throws.
    /// </summary>
    private async Task RunNameReadAsync(NameRead read)
    {
        var token = read.Cts.Token;
        var watch = Stopwatch.StartNew();
        try
        {
            // The caller (which fills the list) ends first.
            await Task.Yield();
            while (true)
            {
                if (IsReadGone(read)) return;
                if (_busy != null)
                {
                    await WaitUntilIdleAsync();
                    continue;
                }

                var chunk = TakeNameChunk(read);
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
                var parse = Task.Run(() =>
                {
                    var names = new string?[part.Count];
                    for (int i = 0; i < part.Count; i++)
                    {
                        if (!failed[i]) names[i] = ResourceNameReader.ReadName(part[i].Key.ResourceType, data[i]);
                    }
                    return names;
                }, token);
                read.LastParse = parse.ContinueWith(static _ => { }, CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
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
            read.Phase = NameReadPhase.Done;
            Debug.WriteLine($"[ResourceNames] {read.Reads} read, {read.Named} named, {read.Failures} failed, {watch.ElapsedMilliseconds} ms");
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
            if (IsReadGone(read) || _busy != null) return (i, data, failed);
            var job = chunk[i];
            if (!ReferenceEquals(job.Row.Entry, job.Entry) || job.Row.Key != job.Key) return (i, data, failed);

            var marks = PackageMarks();
            var task = ReadNameDataAsync(read.Package, job, token);
            read.LastRead = task.ContinueWith(static _ => { }, CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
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
                if (IsReadGone(read) || marks != PackageMarks() || _busy != null) return (i, data, failed);

                // A damaged resource (or one that the package cannot give) has no name.
                Debug.WriteLine($"[ResourceNames] {job.Key}: {ErrorText.Of(ex)}");
                failed[i] = true;
                read.Failures++;
                NameReadFailuresForTesting++;
            }

            if (IsReadGone(read)) return (i, data, failed);
            if (marks != PackageMarks() || _busy != null) return (i, data, failed);
            read.Reads++;

            if (slice.Elapsed > NameReadSlice)
            {
                await Task.Yield();
                slice.Restart();
            }
        }
        return (chunk.Count, data, failed);
    }

    /// <summary>The data read of one resource (with the test seam inside, so that a stop waits for a held read).</summary>
    private async Task<ReadOnlyMemory<byte>> ReadNameDataAsync(DbpfPackage package, NameJob job, CancellationToken token)
    {
        if (NameDataReadHeldForTesting is { } hold) await hold(job.Row);
        return await package.GetResourceDataAsync(job.Entry, token);
    }

    /// <summary>
    /// Takes the next chunk from the queues of the read; empty when they are empty. A clip whose instance has a name
    /// already is not read. The clips start in a chunk of their own, after the names of their headers are in.
    /// </summary>
    private List<NameJob> TakeNameChunk(NameRead read)
    {
        var chunk = new List<NameJob>();
        long bytes = 0;
        var tookFirst = false;
        while (chunk.Count < NameChunkCount && bytes < NameChunkBytes)
        {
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

            // A row that left the list, or that a stop forgot, is not read.
            if (!_rowNames.TryGetValue(row, out var info)) continue;
            info.Queued = false;
            if (ResourceNameReader.SourceOf(row.Key.ResourceType) == ResourceNameSource.Clip && row.ResourceName is not null)
                continue;   // the instance has a name (its clip header): the clip shows it

            if (row.Entry is not { } entry || entry.MemorySize > MaxNameReadSize)
            {
                info.Own = null;
                info.Read = true;
                Recompute(info.Instance);
                continue;
            }
            chunk.Add(new NameJob(row, entry, entry.Key));
            bytes += entry.MemorySize;
        }
        return chunk;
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
            if (!_rowNames.TryGetValue(job.Row, out var info) || info.Queued) continue;
            info.Queued = true;
            (ResourceNameReader.SourceOf(job.Row.Key.ResourceType) == ResourceNameSource.Clip ? read.Clips : read.First)
                .Enqueue(job.Row);
        }
        foreach (var row in first) read.First.Enqueue(row);
        foreach (var row in clips) read.Clips.Enqueue(row);
    }

    /// <summary>
    /// Puts the names of a chunk into the rows. A row whose entry or key changed since the chunk was taken is skipped:
    /// the change requested a new read.
    /// </summary>
    private void ApplyNames(NameRead read, List<NameJob> jobs, string?[] names)
    {
        var instances = new HashSet<ulong>();
        for (int i = 0; i < jobs.Count; i++)
        {
            var job = jobs[i];
            if (!_rowNames.TryGetValue(job.Row, out var info) || info.Queued) continue;
            if (!ReferenceEquals(job.Row.Entry, job.Entry) || job.Row.Key != job.Key) continue;
            info.Own = names[i];
            info.Read = true;
            if (names[i] is not null) read.Named++;
            instances.Add(info.Instance);
        }
        foreach (var instance in instances) Recompute(instance);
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
