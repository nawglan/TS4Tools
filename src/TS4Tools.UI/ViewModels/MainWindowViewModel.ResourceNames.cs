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
/// <para>How the read runs:</para>
/// <list type="bullet">
/// <item>It starts when the list is filled (<see cref="PopulateResourceList"/>) and reads in the background: the data
/// of a chunk of resources is read and parsed on the thread pool, and the names are put into the rows on the UI thread
/// between two chunks. It does not take the busy state, so the user can work with the package during the read.</item>
/// <item>Only the types that can hold a name are read (<see cref="ResourceNameReader.SourceOf"/>), one resource at a
/// time: no data is kept after its name is read. Tuning, clip headers and state machines go first. A clip is read only
/// if no resource with its instance (its clip header) gave a name, because a clip is large and its header holds the
/// same name. A resource larger than <see cref="MaxNameReadSize"/> is not read.</item>
/// <item>A name belongs to the instance, as in a name map: a resource that holds no name of its own (SimData, an
/// object definition) shows the name of a resource with the same instance.</item>
/// <item>The read stops when the package closes or another package opens (its token is cancelled, and each step
/// checks the package session). It waits while a save runs, and reads again the chunk that a save overlapped, because
/// a save gives the entries new places in the file.</item>
/// <item>A resource that cannot be read or parsed gives no name. It does not stop the read of the others, and it shows
/// no dialog.</item>
/// <item>The rows are not sorted or filtered again for each name: rows that move under the pointer while the user
/// works would be worse than a late order. When the read ends and it found a name, the list is built again once, if
/// it is sorted by the Name column or filtered by it.</item>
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

    /// <summary>Guards the queues, the names by instance and the state of the loop.</summary>
    private readonly Lock _nameLock = new();

    /// <summary>Rows of tuning, clip headers and state machines whose name is still to be read.</summary>
    private readonly Queue<ResourceItemViewModel> _nameQueue = new();

    /// <summary>Rows of clips whose name is still to be read (after <see cref="_nameQueue"/>).</summary>
    private readonly Queue<ResourceItemViewModel> _clipNameQueue = new();

    /// <summary>The names read from resources, by instance. The first name for an instance wins.</summary>
    private readonly Dictionary<ulong, string> _resourceNamesByInstance = [];

    private CancellationTokenSource? _nameReadCts;
    private bool _nameReadRunning;
    private int _nameReadLoop;
    private Task _resourceNamesTask = Task.CompletedTask;

    /// <summary>The read of a chunk on the thread pool that runs now, or the last one. It never faults.</summary>
    private Task _nameReadInFlight = Task.CompletedTask;

    /// <summary>
    /// The read of the names that runs now, or the last one. It never faults. A test awaits it.
    /// </summary>
    internal Task ResourceNamesTask
    {
        get
        {
            lock (_nameLock) return _resourceNamesTask;
        }
    }

    /// <summary>One resource of a chunk: its row, the entry and the type as they were when the chunk was taken.</summary>
    private readonly record struct NameJob(ResourceItemViewModel Row, IResourceIndexEntry Entry, uint ResourceType);

    /// <summary>
    /// Stops the read of the names that runs, forgets every name read from resources and starts a new read for
    /// <paramref name="rows"/>. Called when the list is filled for a package.
    /// </summary>
    private void RestartResourceNameRead(IEnumerable<ResourceItemViewModel> rows)
    {
        StopResourceNameRead();
        RequestResourceNames(rows);
    }

    /// <summary>Stops the read of the names and forgets every name read from resources.</summary>
    private void StopResourceNameRead()
    {
        lock (_nameLock)
        {
            _nameReadCts?.Cancel();
            _nameReadCts?.Dispose();
            _nameReadCts = null;
            _nameReadRunning = false;
            _nameQueue.Clear();
            _clipNameQueue.Clear();
            _resourceNamesByInstance.Clear();
        }
    }

    /// <summary>
    /// Stops the read of the names and waits until the read of its chunk on the thread pool ended, so that nothing
    /// reads the package any more. Called before the package is disposed. It does not wait for the loop on the UI
    /// thread: that loop can wait for the busy state, which the caller can hold (Save As), and it checks the package
    /// session after each step.
    /// </summary>
    private async Task StopResourceNameReadAsync()
    {
        Task inFlight;
        lock (_nameLock) inFlight = _nameReadInFlight;
        StopResourceNameRead();
        await inFlight;
    }

    /// <summary>
    /// Asks for the names of <paramref name="rows"/>: a row of a type that holds a name is read (again), and any other
    /// row takes the name already read for its instance. Starts the read if it does not run.
    /// </summary>
    private void RequestResourceNames(IEnumerable<ResourceItemViewModel> rows)
    {
        if (_package is not { } package) return;

        lock (_nameLock)
        {
            foreach (var row in rows)
            {
                switch (ResourceNameReader.SourceOf(row.Key.ResourceType))
                {
                    case ResourceNameSource.None:
                        if (row.ResourceName is null && _resourceNamesByInstance.TryGetValue(row.Key.Instance, out var name))
                            row.ResourceName = name;
                        break;
                    case ResourceNameSource.Clip:
                        _clipNameQueue.Enqueue(row);
                        break;
                    default:
                        _nameQueue.Enqueue(row);
                        break;
                }
            }

            if (_nameReadRunning || (_nameQueue.Count == 0 && _clipNameQueue.Count == 0)) return;
            _nameReadRunning = true;
            _nameReadCts ??= new CancellationTokenSource();
            _resourceNamesTask = ReadResourceNamesAsync(package, _packageSession, ++_nameReadLoop, _nameReadCts.Token);
        }
    }

    /// <summary>
    /// The loop of the read: takes a chunk on the UI thread, reads it on the thread pool, puts its names into the rows
    /// on the UI thread. Ends when the queues are empty, the token is cancelled or the package is gone. Never throws.
    /// </summary>
    private async Task ReadResourceNamesAsync(DbpfPackage package, int session, int loop, CancellationToken token)
    {
        // The first chunk is taken after a yield, so that the caller (which fills the list) ends first.
        await Task.Yield();
        var found = false;
        var saves = _savesStarted;
        try
        {
            while (true)
            {
                if (token.IsCancellationRequested || IsPackageGone(session) || !ReferenceEquals(_package, package)) return;

                // A save writes the entries to new places in the file. Wait until it ended, then drop the rows that
                // it removed: their entries point to places in the file that hold other data now.
                if (_activeSave != null)
                {
                    await WaitUntilIdleAsync();
                    continue;
                }
                if (saves != _savesStarted)
                {
                    saves = _savesStarted;
                    DropRowsNotListed();
                }

                var chunk = TakeNameChunk(loop, token);
                if (chunk is null) return;
                if (chunk.Count == 0) break;

                Task<string?[]> read;
                lock (_nameLock)
                {
                    read = Task.Run(() => ReadNamesAsync(package, chunk, token), token);
                    _nameReadInFlight = read.ContinueWith(static _ => { }, CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                }
                var names = await read;

                if (token.IsCancellationRequested || IsPackageGone(session) || !ReferenceEquals(_package, package)) return;
                if (saves != _savesStarted || _activeSave != null)
                {
                    // A save started during the read: what was read may come from the new places in the file.
                    RequeueNames(chunk, token);
                    continue;
                }
                found |= ApplyNames(chunk, names);
            }

            if (found && NamesOrderOrFilterTheList())
            {
                if (!await WaitUntilIdleInSamePackageAsync(session) || token.IsCancellationRequested
                    || !ReferenceEquals(_package, package)) return;
                if (NamesOrderOrFilterTheList()) RebuildBrowserList();
            }
        }
        catch (OperationCanceledException)
        {
            // The package closed or another one opened.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The names are a help, not a result: a failure leaves the names that were read and says nothing.
            Debug.WriteLine($"[ResourceNames] The read of the names stopped: {ErrorText.Of(ex)}");
        }
        finally
        {
            lock (_nameLock)
            {
                // A newer loop can run already (a new package, or a request after this loop found the queues
                // empty). Only the state of the newest loop is reset here.
                if (_nameReadLoop == loop) _nameReadRunning = false;
            }
        }
    }

    /// <summary>
    /// Takes the next chunk from the queues: empty when they are empty (the loop then ends), null when the token was
    /// cancelled. A clip whose instance has a name already is not read.
    /// </summary>
    private List<NameJob>? TakeNameChunk(int loop, CancellationToken token)
    {
        lock (_nameLock)
        {
            if (token.IsCancellationRequested) return null;
            var chunk = new List<NameJob>();
            long bytes = 0;
            var tookFirst = false;
            while (chunk.Count < NameChunkCount && bytes < NameChunkBytes)
            {
                ResourceItemViewModel row;
                if (_nameQueue.Count > 0)
                {
                    row = _nameQueue.Dequeue();
                    tookFirst = true;
                }
                else if (_clipNameQueue.Count > 0)
                {
                    // The clips start in a chunk of their own, after the names of their headers are in.
                    if (tookFirst && chunk.Count > 0) break;
                    row = _clipNameQueue.Dequeue();
                    if (_resourceNamesByInstance.TryGetValue(row.Key.Instance, out var known))
                    {
                        row.ResourceName ??= known;
                        continue;
                    }
                }
                else
                {
                    break;
                }

                if (row.Entry is not { } entry || entry.MemorySize > MaxNameReadSize) continue;
                chunk.Add(new NameJob(row, entry, entry.Key.ResourceType));
                bytes += entry.MemorySize;
            }

            if (chunk.Count == 0 && _nameReadLoop == loop) _nameReadRunning = false;
            return chunk;
        }
    }

    /// <summary>Puts the rows of a chunk back at the front of the work, to be read again.</summary>
    private void RequeueNames(List<NameJob> chunk, CancellationToken token)
    {
        lock (_nameLock)
        {
            if (token.IsCancellationRequested) return;
            var rest = _nameQueue.ToList();
            var clipRest = _clipNameQueue.ToList();
            _nameQueue.Clear();
            _clipNameQueue.Clear();
            foreach (var job in chunk)
            {
                (job.ResourceType == ResourceNameReader.ClipType ? _clipNameQueue : _nameQueue).Enqueue(job.Row);
            }
            foreach (var row in rest) _nameQueue.Enqueue(row);
            foreach (var row in clipRest) _clipNameQueue.Enqueue(row);
        }
    }

    /// <summary>Removes from the queues the rows that are no longer listed (a save removes the rows of deleted resources).</summary>
    private void DropRowsNotListed()
    {
        var listed = new HashSet<ResourceItemViewModel>(Resources, ReferenceEqualityComparer.Instance);
        lock (_nameLock)
        {
            foreach (var queue in new[] { _nameQueue, _clipNameQueue })
            {
                var keep = queue.Where(listed.Contains).ToList();
                queue.Clear();
                foreach (var row in keep) queue.Enqueue(row);
            }
        }
    }

    /// <summary>
    /// Reads the names of a chunk, on the thread pool. A resource that cannot be read or parsed gives null and does not
    /// stop the others. The data of each resource is dropped once its name is read.
    /// </summary>
    private static async Task<string?[]> ReadNamesAsync(DbpfPackage package, List<NameJob> chunk, CancellationToken token)
    {
        var names = new string?[chunk.Count];
        for (int i = 0; i < chunk.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var data = await package.GetResourceDataAsync(chunk[i].Entry, token).ConfigureAwait(false);
                names[i] = ResourceNameReader.ReadName(chunk[i].ResourceType, data);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // A damaged resource (or one that the package cannot give) has no name.
                names[i] = null;
            }
        }
        return names;
    }

    /// <summary>
    /// Puts the names of a chunk into the rows: each row gets its own name, and the rows with the same instance that
    /// have no name get it too. Returns whether a name was found.
    /// </summary>
    private bool ApplyNames(List<NameJob> chunk, string?[] names)
    {
        Dictionary<ulong, string>? added = null;
        lock (_nameLock)
        {
            for (int i = 0; i < chunk.Count; i++)
            {
                if (names[i] is not { } name) continue;
                var row = chunk[i].Row;
                row.ResourceName = name;
                if (_resourceNamesByInstance.TryAdd(row.Key.Instance, name))
                {
                    (added ??= [])[row.Key.Instance] = name;
                }
            }
        }

        if (added is null) return names.Any(n => n is not null);
        foreach (var row in Resources)
        {
            if (row.ResourceName is null && added.TryGetValue(row.Key.Instance, out var name))
                row.ResourceName = name;
        }
        return true;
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
