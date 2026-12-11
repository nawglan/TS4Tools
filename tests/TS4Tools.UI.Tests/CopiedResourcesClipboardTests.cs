using Avalonia.Input;
using AwesomeAssertions;
using TS4Tools.UI.Services;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The rule for the read of copied resources (<see cref="CopiedResourcesClipboard"/>, issue #261): the system
/// clipboard first, and then the copy that this application made itself, while the clipboard still holds it.
/// </summary>
/// <remarks>
/// Planned difference from legacy: ResourcePaste (legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 512-559)
/// reads the system clipboard only. The clipboard interface of Avalonia cannot be implemented in a test, so each test
/// plays the platform itself: <c>setData</c> is the write to the clipboard, <c>readSystem</c> is the read of the
/// system clipboard, and <c>readOwn</c> is what Avalonia gives as the data of the application.
/// </remarks>
public sealed class CopiedResourcesClipboardTests
{
    private readonly CopiedResourcesClipboard _copied = new();

    private static Task<byte[]?> NoSystemResources() => Task.FromResult<byte[]?>(null);

    private static Func<Task<IAsyncDataTransfer?>> Own(IAsyncDataTransfer? data) => () => Task.FromResult(data);

    /// <summary>A Copy Resource that works. Returns the data that the clipboard got.</summary>
    private async Task<IAsyncDataTransfer> CopyAsync(params byte[] payload)
    {
        IAsyncDataTransfer? onClipboard = null;
        await _copied.WriteAsync(payload, "the keys", data =>
        {
            onClipboard = data;
            return Task.CompletedTask;
        });
        return onClipboard!;
    }

    /// <summary>A Copy Resource that fails. Returns the data that Avalonia recorded before the platform refused it.</summary>
    private async Task<IAsyncDataTransfer> CopyThatFailsAsync(params byte[] payload)
    {
        IAsyncDataTransfer? recorded = null;
        Func<Task> copy = () => _copied.WriteAsync(payload, "the keys of the failed copy", data =>
        {
            recorded = data;
            return Task.FromException(new TimeoutException("busy"));
        });
        (await copy.Should().ThrowAsync<TimeoutException>()).WithMessage("busy");
        return recorded!;
    }

    [Fact]
    public async Task Write_PutsTheResourcesAndTheirKeysOnTheClipboard()
    {
        var onClipboard = await CopyAsync(1, 2, 3);

        (await onClipboard.TryGetValueAsync(CopiedResourcesClipboard.Format)).Should().Equal(1, 2, 3);
        (await onClipboard.TryGetTextAsync()).Should().Be("the keys");
        _copied.HoldsACopy.Should().BeTrue();
    }

    [Fact]
    public async Task Read_TheSystemGivesTheResources_TheCopyOfTheApplicationIsNotRead()
    {
        var onClipboard = await CopyAsync(1, 2, 3);
        var ownWasRead = false;

        var resources = await _copied.ReadAsync(() => Task.FromResult<byte[]?>([7, 8]), () =>
        {
            ownWasRead = true;
            return Task.FromResult<IAsyncDataTransfer?>(onClipboard);
        });

        resources.Should().Equal(7, 8);
        ownWasRead.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Read_TheSystemGivesNone_GivesTheCopyOfTheApplication_WhileTheClipboardHoldsIt(bool notSupported)
    {
        // The clipboard of a platform can keep the keys (text) and not the resources.
        var onClipboard = await CopyAsync(1, 2, 3);

        var resources = await _copied.ReadAsync(
            () => notSupported ? throw new NotSupportedException("no such format") : NoSystemResources(),
            Own(onClipboard));

        resources.Should().Equal(1, 2, 3);
        _copied.HoldsACopy.Should().BeTrue("a second paste gives the same resources");
    }

    [Fact]
    public async Task Read_WithNoCopyResourceBefore_DoesNotReadTheDataOfTheApplication()
    {
        var ownWasRead = false;

        var resources = await _copied.ReadAsync(NoSystemResources, () =>
        {
            ownWasRead = true;
            return Task.FromResult<IAsyncDataTransfer?>(null);
        });

        resources.Should().BeNull();
        ownWasRead.Should().BeFalse();
    }

    [Fact]
    public async Task Read_AnotherProgramTookTheClipboard_GivesNothing_AndLetsGoOfTheCopy()
    {
        // Avalonia then gives no data of the application.
        await CopyAsync(1, 2, 3);

        (await _copied.ReadAsync(NoSystemResources, Own(null))).Should().BeNull();

        _copied.HoldsACopy.Should().BeFalse("the copy cannot come back, and its data can be large");
    }

    [Fact]
    public async Task Read_TheLastWriteOfTheApplicationDidNotGoThroughTheService_GivesNothing()
    {
        // Copy Resource, then Ctrl+C in a text box: the data of the application is that text, with the same keys or
        // not.
        await CopyAsync(1, 2, 3);
        var text = new DataTransfer();
        text.Add(DataTransferItem.CreateText("the keys"));

        (await _copied.ReadAsync(NoSystemResources, Own(text))).Should().BeNull();
    }

    [Fact]
    public async Task Read_AfterAnotherWriteOfTheService_GivesNothing()
    {
        // Copy Resource, then Copy Resource Key of the same resource: the same text, and no resources. Also when the
        // write of the key failed: Avalonia then gives the data of that write, or of the copy before it.
        var onClipboard = await CopyAsync(1, 2, 3);

        _copied.OtherWriteBegins();

        (await _copied.ReadAsync(NoSystemResources, Own(onClipboard))).Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Read_AfterACopyResourceThatFailed_DoesNotGiveItsData_NorTheCopyBeforeIt(bool anEarlierCopyWorked)
    {
        // Avalonia records the data of a write before the platform takes it. On Windows, a Copy Resource that fails
        // while an earlier copy of the application (a key, as text) is still on the clipboard leaves the data of the
        // failed write as "the data of the application". The user read that this copy failed.
        var earlier = anEarlierCopyWorked ? await CopyAsync(1, 2, 3) : null;

        var failed = await CopyThatFailsAsync(9, 9);

        _copied.HoldsACopy.Should().BeFalse();
        (await _copied.ReadAsync(NoSystemResources, Own(failed))).Should().BeNull();
        (await _copied.ReadAsync(NoSystemResources, Own(earlier))).Should().BeNull();
    }

    [Fact]
    public async Task Read_TheSystemReadFails_PassesTheFailureOn_AndKeepsTheCopy()
    {
        var onClipboard = await CopyAsync(1, 2, 3);
        Func<Task> read = () => _copied.ReadAsync(() => throw new TimeoutException("busy"), Own(onClipboard));

        (await read.Should().ThrowAsync<TimeoutException>()).WithMessage("busy");

        // The clipboard was busy, not changed: the next paste still gets the copy.
        (await _copied.ReadAsync(NoSystemResources, Own(onClipboard))).Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task Read_ThatGivesNothing_DoesNotLetGoOfACopyResourceThatEndedDuringTheRead()
    {
        await CopyAsync(1, 2, 3);
        IAsyncDataTransfer? newer = null;

        var resources = await _copied.ReadAsync(NoSystemResources, async () =>
        {
            // While the read waits for the platform, a new Copy Resource runs to its end.
            newer = await CopyAsync(4, 5);
            return null;
        });

        resources.Should().BeNull();
        (await _copied.ReadAsync(NoSystemResources, Own(newer))).Should().Equal(4, 5);
    }
}
