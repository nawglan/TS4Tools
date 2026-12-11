using AwesomeAssertions;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// <see cref="StopRequests"/>: what the tool does with Ctrl+C, Ctrl+\, SIGTERM and SIGHUP. No legacy counterpart: s4pe
/// is a GUI program. The rule is tested here, because a test cannot place a second signal in a run that the first one
/// ends within milliseconds.
/// </summary>
public class StopRequestsTests
{
    [Fact]
    public void Handle_FirstRequest_CancelsTheRunAndIsHandled()
    {
        using var source = new CancellationTokenSource();

        StopRequests.Handle(source, endOnSecond: true).Should().BeTrue("the process goes on to its cancelled end");

        source.IsCancellationRequested.Should().BeTrue();
    }

    [Fact]
    public void Handle_SecondRequest_IsLeftToTheRuntimeForACommandThatStartsAProcess()
    {
        using var source = new CancellationTokenSource();
        StopRequests.Handle(source, endOnSecond: true);

        StopRequests.Handle(source, endOnSecond: true).Should().BeFalse("the runtime ends the tool then");
    }

    [Fact]
    public void Handle_EveryRequest_IsHandledForTheOtherCommands()
    {
        // The released versions cancel on each Ctrl+C and never leave one to the runtime.
        using var source = new CancellationTokenSource();

        StopRequests.Handle(source, endOnSecond: false).Should().BeTrue();
        StopRequests.Handle(source, endOnSecond: false).Should().BeTrue();
        source.IsCancellationRequested.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Handle_SourceOfARunThatEnded_DoesNotThrow(bool endOnSecond)
    {
        var source = new CancellationTokenSource();
        source.Dispose();

        var act = () => StopRequests.Handle(source, endOnSecond);

        act.Should().NotThrow();
    }
}
