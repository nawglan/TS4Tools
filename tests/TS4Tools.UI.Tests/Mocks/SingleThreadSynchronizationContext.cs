namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// A stand-in for the UI thread: one dedicated thread that runs the callbacks posted to it, one at a time, with this
/// synchronization context installed. Code started with <see cref="RunAsync(Func{Task})"/> comes back to that thread after each
/// await, as it does on the Avalonia dispatcher, so a test can see which work runs on the "UI thread" and whether that
/// thread is free while other work blocks.
/// </summary>
/// <remarks>
/// <para>
/// Not an Avalonia headless session: the UI tests share one process-wide dispatcher (see TestAssembly.cs), and these
/// tests need no dispatcher, only a single-threaded context.
/// </para>
/// <para>
/// After <see cref="Dispose"/>, <see cref="Post"/> drops a callback and does not throw, because await continuations
/// call it on thread-pool threads. <see cref="RunAsync(Func{Task})"/>, <see cref="RunAsync{T}"/> and
/// <see cref="InvokeAsync"/> then return a task that is faulted with <see cref="ObjectDisposedException"/>: a test
/// that uses a disposed context fails at once, and does not wait for a task that never completes.
/// </para>
/// </remarks>
public sealed class SingleThreadSynchronizationContext : SynchronizationContext, IDisposable
{
    private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();
    private readonly Thread _thread;
    private readonly TimeSpan _joinTimeout;
    private readonly TaskCompletionSource _pumpEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _disposed;

    /// <param name="joinTimeout">
    /// How long <see cref="Dispose"/> waits for the "UI thread" to end; 10 s when null. A test of a pump that is
    /// stuck in a callback passes a short one.
    /// </param>
    public SingleThreadSynchronizationContext(TimeSpan? joinTimeout = null)
    {
        _joinTimeout = joinTimeout ?? TimeSpan.FromSeconds(10);
        _thread = new Thread(Pump) { IsBackground = true, Name = "Test UI thread" };
        _thread.Start();
    }

    private int _posts;

    /// <summary>
    /// The number of callbacks queued so far. A test that blocks the "UI thread" in a callback can wait until work on
    /// another thread posted its continuation, with no fixed wait.
    /// </summary>
    public int PostCount => Volatile.Read(ref _posts);

    /// <summary>The managed thread id of the "UI thread".</summary>
    public int ThreadId => _thread.ManagedThreadId;

    /// <summary>Whether the caller runs on the "UI thread".</summary>
    public bool IsCurrent => Environment.CurrentManagedThreadId == ThreadId;

    /// <summary>
    /// Completes when the "UI thread" has ended: faulted with the exception if the read of its queue threw, which it
    /// must not.
    /// </summary>
    public Task PumpEnded => _pumpEnded.Task;

    /// <summary>
    /// Queues <paramref name="d"/> for the "UI thread". After <see cref="Dispose"/> it drops the callback and does not
    /// throw: a test that timed out leaves its export running, and the next await continuation of that export posts
    /// here from a thread-pool thread, where an exception would end the test host and hide the failed test.
    /// </summary>
    public override void Post(SendOrPostCallback d, object? state) => TryPost(d, state);

    /// <summary>Queues <paramref name="d"/>; false when it was dropped because the context is disposed.</summary>
    private bool TryPost(SendOrPostCallback d, object? state)
    {
        if (Volatile.Read(ref _disposed) != 0) return false;
        try
        {
            _queue.Add((d, state));
            Interlocked.Increment(ref _posts);
            return true;
        }
        // A Dispose between the check and the add: InvalidOperationException after CompleteAdding, and its subclass
        // ObjectDisposedException after the queue was disposed.
        catch (InvalidOperationException)
        {
            // Dropped, as after Dispose.
            return false;
        }
    }

    public override void Send(SendOrPostCallback d, object? state) =>
        throw new NotSupportedException("The tests post to the UI thread; a Send could deadlock them.");

    public override SynchronizationContext CreateCopy() => this;

    /// <summary>
    /// Starts <paramref name="work"/> on the "UI thread"; the task completes when the work does. After
    /// <see cref="Dispose"/> the task is faulted with <see cref="ObjectDisposedException"/>.
    /// </summary>
    public Task RunAsync(Func<Task> work)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var posted = TryPost(async _ =>
        {
            try
            {
                await work();
                done.SetResult();
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        }, null);
        if (!posted) done.SetException(new ObjectDisposedException(nameof(SingleThreadSynchronizationContext)));
        return done.Task;
    }

    /// <summary>
    /// Runs <paramref name="work"/> on the "UI thread"; the task completes when it ran. After <see cref="Dispose"/>
    /// the task is faulted with <see cref="ObjectDisposedException"/>.
    /// </summary>
    public Task<T> RunAsync<T>(Func<Task<T>> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var posted = TryPost(async _ =>
        {
            try
            {
                done.SetResult(await work());
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        }, null);
        if (!posted) done.SetException(new ObjectDisposedException(nameof(SingleThreadSynchronizationContext)));
        return done.Task;
    }

    /// <summary>
    /// Runs <paramref name="action"/> on the "UI thread"; the task completes when it ran. After <see cref="Dispose"/>
    /// the task is faulted with <see cref="ObjectDisposedException"/>.
    /// </summary>
    public Task InvokeAsync(Action action) => RunAsync(() =>
    {
        action();
        return Task.CompletedTask;
    });

    private void Pump()
    {
        SetSynchronizationContext(this);
        using var queued = _queue.GetConsumingEnumerable().GetEnumerator();
        while (true)
        {
            // A failure to read the queue is reported through PumpEnded, not thrown: on this thread it would end the
            // test host. An exception of a callback is thrown as before.
            try
            {
                if (!queued.MoveNext()) break;
            }
            catch (Exception ex)
            {
                _pumpEnded.SetException(ex);
                return;
            }
            var (callback, state) = queued.Current;
            callback(state);
        }
        _pumpEnded.SetResult();
    }

    /// <summary>
    /// Stops the "UI thread" after the callbacks already queued, and waits up to the join timeout of the constructor
    /// for it to end. A second call does nothing.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _queue.CompleteAdding();
        // A pump that is stuck in a blocked callback is a background thread and does not keep the process alive.
        // The queue is disposed only when the pump ended: a pump that is still stuck enumerates it when its callback
        // returns, and a disposed queue would throw on that thread. Its queue is then left to the garbage collector.
        if (_thread.Join(_joinTimeout))
        {
            _queue.Dispose();
        }
    }
}
