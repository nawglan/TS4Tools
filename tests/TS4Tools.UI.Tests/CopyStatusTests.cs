using Avalonia.Controls;
using Avalonia.Input;
using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Edit > Copy Status Line (issue #253): the status bar cuts a long status, and its tooltip needs the mouse and cannot
/// be copied. The command puts the full status on the clipboard and leaves the status as it is.
/// </summary>
/// <remarks>
/// No legacy counterpart: s4pe has no status bar for these texts (its only status text is the progress label
/// lbProgress, legacy_references/Sims4Tools/s4pe/MainForm.cs lines 107, 1985, 2056, 2064).
/// </remarks>
public sealed class CopyStatusTests
{
    // Longer than any window: the status bar cuts it.
    private const string LongStatus =
        "Hex editor changes not applied. Package is read-only. The edited data was kept: " +
        "/home/user/.local/share/TS4Tools/kept/0333406C_00000000_0123456789ABCDEF.bin and some more text after the path " +
        "so that the status is longer than a window of 1920 pixels can show on one line of the status bar at the bottom.";

    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly FakeClipboardService _clipboard = new();

    private MainWindowViewModel CreateViewModel() =>
        new(new MockFileSystemService(), new FakeDialogService(), _ => null) { ResourceOpsDialogs = _ops, Clipboard = _clipboard };

    [Fact]
    public async Task CopyStatus_PutsTheFullStatusOnTheClipboard_AndLeavesTheStatusAsItWas()
    {
        var vm = CreateViewModel();
        vm.StatusMessage = LongStatus;

        vm.CopyStatusCommand.CanExecute(null).Should().BeTrue();
        await vm.CopyStatusCommand.ExecuteAsync(null);

        _clipboard.Text.Should().Be(LongStatus, "the whole text, not the part that the status bar shows");
        vm.StatusMessage.Should().Be(LongStatus, "the user may still want to read what was copied");
        _ops.Messages.Should().BeEmpty();
    }

    [Fact]
    public void CopyStatus_IsDisabledForAnEmptyStatus_AndEnabledAgainWhenAStatusComes()
    {
        var vm = CreateViewModel();
        var changes = 0;
        EventHandler handler = (_, _) => changes++;
        vm.CopyStatusCommand.CanExecuteChanged += handler;
        try
        {
            vm.StatusMessage = "";
            vm.CopyStatusCommand.CanExecute(null).Should().BeFalse();
            changes.Should().BeGreaterThan(0, "the menu item is told to grey out");

            changes = 0;
            vm.StatusMessage = "Ready";
            vm.CopyStatusCommand.CanExecute(null).Should().BeTrue();
            changes.Should().BeGreaterThan(0, "the menu item is told to show again");
        }
        finally
        {
            vm.CopyStatusCommand.CanExecuteChanged -= handler;
        }
    }

    [Fact]
    public async Task CopyStatus_WhenTheClipboardFails_ShowsTheStatusInAMessage_AndLeavesTheStatusAsItWas()
    {
        var vm = CreateViewModel();
        vm.StatusMessage = LongStatus;
        _clipboard.FailNext(nameof(IClipboardService.SetTextAsync), new TimeoutException("The clipboard is held by another program."));

        await vm.CopyStatusCommand.ExecuteAsync(null);

        _clipboard.Text.Should().BeNull();
        _ops.Messages.Should().ContainSingle().Which.Should()
            .Contain("could not be copied").And.Contain("held by another program").And.EndWith(LongStatus);
        vm.StatusMessage.Should().Be(LongStatus);
    }

    [Fact]
    public async Task CopyStatus_CanRunWhileBusy_AndCopiesWhatIsRunning()
    {
        var vm = CreateViewModel();
        using (var busy = vm.TryBeginBusy("Duplicating"))
        {
            busy.Should().NotBeNull();
            vm.CopyStatusCommand.CanExecute(null).Should().BeTrue("it writes nothing to the package");

            await vm.CopyStatusCommand.ExecuteAsync(null);

            _clipboard.Text.Should().Be("Duplicating...");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Gesture_CtrlShiftL_ResolvesToCopyStatus_AlsoInATextInput(bool inTextBox)
    {
        var vm = CreateViewModel();

        MainWindowShortcuts.Resolve(Key.L, KeyModifiers.Control | KeyModifiers.Shift, vm, inTextBox ? new TextBox() : null)
            .Should().BeSameAs(vm.CopyStatusCommand);
    }

    [Fact]
    public async Task Gesture_CtrlShiftL_DoesNothingForAnEmptyStatus()
    {
        var vm = CreateViewModel();
        vm.StatusMessage = "";

        (await MainWindowShortcuts.TryExecuteAsync(Key.L, KeyModifiers.Control | KeyModifiers.Shift, vm, null))
            .Should().BeFalse();
        _clipboard.Calls.Should().BeEmpty();
    }
}
