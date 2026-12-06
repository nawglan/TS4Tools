using AwesomeAssertions;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// <see cref="HeadlessSession.RunAsync{TApp}(Func{Task})"/> waits for the whole of an async test.
/// </summary>
/// <remarks>
/// An async lambda that bound to the overload for an <see cref="Action"/> would run as async void: the session would
/// end at its first real await, and the assertions after it would never count. No legacy counterpart: s4pe has no
/// tests.
/// </remarks>
public sealed class HeadlessSessionTests
{
    [Fact]
    public async Task RunAsync_WithAnAsyncLambda_WaitsForTheCodeAfterItsFirstAwait()
    {
        var finished = false;

        await HeadlessSession.RunAsync<HeadlessSession.PlainApp>(async () =>
        {
            await Task.Delay(50);
            finished = true;
        });

        finished.Should().BeTrue("the async lambda binds to the overload for a Func<Task>, which waits for it");
    }
}
