using AwesomeAssertions;
using TS4Tools.UI.Tests.Mocks;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests of the test double <see cref="SingleThreadSynchronizationContext"/>, the stand-in for the UI thread in
/// <see cref="ExportOffUiThreadTests"/>.
/// </summary>
/// <remarks>
/// Not in legacy: a test double for GitHub issue 202. A post after Dispose must not throw: it would be thrown on a
/// thread-pool thread by the await continuation of an export that a timed-out test left running, and end the test host.
/// </remarks>
public sealed class SingleThreadSynchronizationContextTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static async Task<T> Within<T>(Task<T> task, string what)
    {
        if (await Task.WhenAny(task, Task.Delay(Timeout)) != task)
        {
            Assert.Fail($"Timed out after {Timeout.TotalSeconds:N0} s waiting until {what}.");
        }
        return await task;
    }

    [Fact]
    public void Post_AfterDispose_DoesNotThrow_AndDoesNotRunTheCallback()
    {
        var context = new SingleThreadSynchronizationContext();
        context.Dispose();
        var ran = false;

        var post = () => context.Post(_ => ran = true, null);

        post.Should().NotThrow();
        ran.Should().BeFalse();
    }

    [Fact]
    public void Dispose_Twice_DoesNotThrow()
    {
        var context = new SingleThreadSynchronizationContext();
        context.Dispose();

        var again = context.Dispose;

        again.Should().NotThrow();
    }

    [Fact]
    public async Task RunAsync_RunsOnTheContextThread_AndComesBackToItAfterAnAwait()
    {
        using var context = new SingleThreadSynchronizationContext();

        var (before, pool, after) = await Within(context.RunAsync(async () =>
        {
            var before = Environment.CurrentManagedThreadId;
            var pool = await Task.Run(() => Environment.CurrentManagedThreadId);
            return (before, pool, Environment.CurrentManagedThreadId);
        }), "the work on the context ends");

        before.Should().Be(context.ThreadId, "the work starts on the context's thread");
        pool.Should().NotBe(context.ThreadId, "Task.Run runs on a thread-pool thread");
        after.Should().Be(context.ThreadId, "the await comes back to the context's thread");
    }
}
