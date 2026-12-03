namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// A stand-in for the UI thread: one dedicated thread that runs the callbacks posted to it, one at a time, with this
/// synchronization context installed. Code started with <see cref="RunAsync(Func{Task})"/> comes back to that thread after each
/// await, as it does on the Avalonia dispatcher, so a test can see which work runs on the "UI thread" and whether that
/// thread is free while other work blocks.
/// </summary>
/// <remarks>
/// Not an Avalonia headless session: the UI tests share one process-wide dispatcher (see TestAssembly.cs), and these
/// tests need no dispatcher, only a single-threaded context.
/// </remarks>
public sealed class SingleThreadSynchronizationContext : SynchronizationContext, IDisposable
{
    private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();
    private readonly Thread _thread;

    public SingleThreadSynchronizationContext()
    {
        _thread = new Thread(Pump) { IsBackground = true, Name = "Test UI thread" };
        _thread.Start();
    }

    /// <summary>The managed thread id of the "UI thread".</summary>
    public int ThreadId => _thread.ManagedThreadId;

    /// <summary>Whether the caller runs on the "UI thread".</summary>
    public bool IsCurrent => Environment.CurrentManagedThreadId == ThreadId;

    public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

    public override void Send(SendOrPostCallback d, object? state) =>
        throw new NotSupportedException("The tests post to the UI thread; a Send could deadlock them.");

    public override SynchronizationContext CreateCopy() => this;

    /// <summary>Starts <paramref name="work"/> on the "UI thread"; the task completes when the work does.</summary>
    public Task RunAsync(Func<Task> work)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(async _ =>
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
        return done.Task;
    }

    /// <summary>Runs <paramref name="work"/> on the "UI thread"; the task completes when it ran.</summary>
    public Task<T> RunAsync<T>(Func<Task<T>> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(async _ =>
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
        return done.Task;
    }

    /// <summary>Runs <paramref name="action"/> on the "UI thread"; the task completes when it ran.</summary>
    public Task InvokeAsync(Action action) => RunAsync(() =>
    {
        action();
        return Task.CompletedTask;
    });

    private void Pump()
    {
        SetSynchronizationContext(this);
        foreach (var (callback, state) in _queue.GetConsumingEnumerable())
        {
            callback(state);
        }
    }

    public void Dispose()
    {
        _queue.CompleteAdding();
        // A pump that is stuck in a blocked callback is a background thread and does not keep the process alive.
        _thread.Join(TimeSpan.FromSeconds(10));
        _queue.Dispose();
    }
}
