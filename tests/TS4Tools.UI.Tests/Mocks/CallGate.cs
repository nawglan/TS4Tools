using Xunit;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// Blocks the calls that enter it until the test releases it, as a call to a dropped network share blocks. It records
/// the thread of the first call. A call that the test never releases fails after three times the timeout, so a test
/// cannot hang. The test awaits the entry of the first call without blocking a thread.
/// </summary>
/// <remarks>
/// For the hooks of <see cref="MockFileSystemService"/> (GitHub issues 202 and 204): with a
/// <see cref="SingleThreadSynchronizationContext"/> as the UI thread, a test blocks one call of the file system and
/// checks that the UI thread runs a posted callback meanwhile.
/// </remarks>
/// <param name="timeout">The longest wait for something that must happen.</param>
public sealed class CallGate(TimeSpan timeout) : IDisposable
{
    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ManualResetEventSlim _released = new();
    private int _thread;

    /// <summary>The managed thread id of the first call that entered the gate.</summary>
    public int Thread => Volatile.Read(ref _thread);

    public void Block()
    {
        Interlocked.CompareExchange(ref _thread, Environment.CurrentManagedThreadId, 0);
        _entered.TrySetResult();
        if (!_released.Wait(timeout * 3))
        {
            throw new TimeoutException("The test did not release the gate.");
        }
    }

    /// <summary>Completes when the first call entered the gate; fails the test with <paramref name="what"/> after the timeout.</summary>
    public async Task WaitEnteredAsync(string what)
    {
        if (await Task.WhenAny(_entered.Task, Task.Delay(timeout)) != _entered.Task)
        {
            Assert.Fail($"Timed out after {timeout.TotalSeconds:N0} s waiting until {what}.");
        }
    }

    public void Release() => _released.Set();

    /// <summary>
    /// Releases every call that waits, and the calls that enter later. The event is not disposed: a call of a test
    /// that timed out can still be on its way into <see cref="Block"/> on another thread, and a wait on a disposed
    /// event throws <see cref="ObjectDisposedException"/>. The slim event allocates no OS handle unless its WaitHandle
    /// is read (it never is here), so the garbage collector reclaims it.
    /// </summary>
    public void Dispose() => _released.Set();
}
