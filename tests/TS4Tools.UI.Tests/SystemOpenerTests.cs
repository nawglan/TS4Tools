using AwesomeAssertions;
using TS4Tools.UI.Services;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests of <see cref="SystemOpener"/> (issue #377): a start that throws, a start with no process, and an opener
/// program that ends with a code, ends with 0 or still runs after <see cref="SystemOpener.ExitWait"/>. The tests start
/// no program and wait no real time: the start and the wait are fakes.
/// </summary>
public sealed class SystemOpenerTests
{
    /// <summary>A started process whose end the test decides.</summary>
    private sealed class FakeProcess : SystemOpener.IStartedProcess
    {
        public TaskCompletionSource Exit { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Code { get; set; }

        public int Disposals { get; private set; }

        public bool WaitCancelled { get; private set; }

        public Task WaitForExitAsync(CancellationToken cancellationToken)
        {
            cancellationToken.Register(() => WaitCancelled = true);
            return Exit.Task.WaitAsync(cancellationToken);
        }

        public int ExitCode => Exit.Task.IsCompleted ? Code : throw new InvalidOperationException("not ended");

        public void Dispose() => Disposals++;
    }

    /// <summary>A wait whose end the test decides; it records the time that it was asked for.</summary>
    private sealed class FakeDelay
    {
        public TaskCompletionSource Elapsed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TimeSpan? Asked { get; private set; }

        public Task Wait(TimeSpan time, CancellationToken cancellationToken)
        {
            Asked = time;
            return Elapsed.Task.WaitAsync(cancellationToken);
        }
    }

    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public void ExitWait_IsTwoSeconds()
    {
        SystemOpener.ExitWait.Should().Be(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task OpenAsync_TheOpenerEndsWithACodeThatIsNot0_InTheTime_IsAFailureWithTheCode()
    {
        var process = new FakeProcess { Code = 3 };
        var delay = new FakeDelay();
        string? started = null;
        var opener = new SystemOpener(target =>
        {
            started = target;
            return process;
        }, delay.Wait, judgeExitCode: true);

        var open = opener.OpenAsync("/some/folder");
        process.Exit.SetResult();

        (await open.WaitAsync(TestTimeout, TestContext.Current.CancellationToken))
            .Should().Be("The program that opens it ended with code 3");
        started.Should().Be("/some/folder");
        delay.Asked.Should().Be(SystemOpener.ExitWait);
        process.Disposals.Should().Be(1);
    }

    [Fact]
    public async Task OpenAsync_TheOpenerEndsWith0_IsASuccess()
    {
        var process = new FakeProcess { Code = 0 };
        var opener = new SystemOpener(_ => process, new FakeDelay().Wait, judgeExitCode: true);

        var open = opener.OpenAsync("https://example.test");
        process.Exit.SetResult();

        (await open.WaitAsync(TestTimeout, TestContext.Current.CancellationToken)).Should().BeNull();
        process.Disposals.Should().Be(1);
    }

    [Fact]
    public async Task OpenAsync_TheOpenerStillRunsAfterTheTime_IsASuccess_AndTheWaitForItsEndStops()
    {
        var process = new FakeProcess { Code = 5 };
        var delay = new FakeDelay();
        var opener = new SystemOpener(_ => process, delay.Wait, judgeExitCode: true);

        var open = opener.OpenAsync("/some/folder");
        delay.Elapsed.SetResult();

        (await open.WaitAsync(TestTimeout, TestContext.Current.CancellationToken)).Should().BeNull();
        process.WaitCancelled.Should().BeTrue();
        process.Disposals.Should().Be(1);
    }

    [Fact]
    public async Task OpenAsync_AStartWithNoProcess_IsASuccess()
    {
        var delay = new FakeDelay();
        var opener = new SystemOpener(_ => null, delay.Wait, judgeExitCode: true);

        (await opener.OpenAsync("/some/folder").WaitAsync(TestTimeout, TestContext.Current.CancellationToken))
            .Should().BeNull();
        delay.Asked.Should().BeNull("there is nothing to wait for");
    }

    [Fact]
    public async Task OpenAsync_AStartThatThrows_IsAFailureWithTheMessage()
    {
        var opener = new SystemOpener(_ => throw new Win32Exception("No application is associated with the file."),
            new FakeDelay().Wait, judgeExitCode: true);

        (await opener.OpenAsync("/some/folder").WaitAsync(TestTimeout, TestContext.Current.CancellationToken))
            .Should().Be("No application is associated with the file.");
    }

    [Fact]
    public async Task OpenAsync_WhereTheExitCodeIsNotJudged_ACodeIsNoFailure_AndNothingWaits()
    {
        // Windows: the process is not an opener, and explorer.exe can end with 1 after a success.
        var process = new FakeProcess { Code = 1 };
        process.Exit.SetResult();
        var delay = new FakeDelay();
        var opener = new SystemOpener(_ => process, delay.Wait, judgeExitCode: false);

        (await opener.OpenAsync("C:\\folder").WaitAsync(TestTimeout, TestContext.Current.CancellationToken))
            .Should().BeNull();
        delay.Asked.Should().BeNull();
        process.Disposals.Should().Be(1);
    }
}
