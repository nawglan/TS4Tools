using Avalonia.Controls;
using Avalonia.Input;
using AwesomeAssertions;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.Extensions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.Views;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the busy state of the main window (issue #159) and the Stop of a save (issue #158).
/// </summary>
/// <remarks>
/// Legacy s4pe runs its batches and its saves on the UI thread (legacy_references/Sims4Tools/s4pe/MainForm.cs lines
/// 841-928, Import/Import.cs lines 314-503), so nothing else can run during them and they cannot be stopped.
/// TS4Tools runs them asynchronously; these tests check that the same exclusion holds while an operation holds the
/// busy state, and that Stop ends the operation at a safe point.
/// </remarks>
public sealed class BusyStateTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-ui-busy-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();

    /// <summary>
    /// The commands that can still run while the busy state is held, each with the reason. Every other command of
    /// the main view model must be greyed out (CanExecute false).
    /// </summary>
    private static readonly Dictionary<string, string> AllowedWhileBusy = new()
    {
        ["StopBusyCommand"] = "it stops the operation that holds the state",
        ["AboutCommand"] = "shows a dialog and does not touch the package",
        ["CheckForUpdatesCommand"] = "reads a web page and does not touch the package",
        ["HelpContentsCommand"] = "opens the help and does not touch the package",
        ["OpenKeptEditsFolderCommand"] = "opens the folder of kept edits in the file manager and does not touch the package",
        ["HelpWarrantyCommand"] = "shows a text and does not touch the package",
        ["HelpLicenceCommand"] = "shows a text and does not touch the package",
        ["HashCalculatorCommand"] = "computes hashes of typed text and does not touch the package",
        ["ToggleResourceListCommand"] = "shows or hides a pane; the package is not touched",
        ["TogglePreviewPanelCommand"] = "shows or hides a pane; the package is not touched",
        ["ToggleBottomPanelCommand"] = "shows or hides a pane; the package is not touched",
        ["CopyStatusCommand"] = "puts the status text on the clipboard and does not touch the package",
        ["DismissSimDataNoticeCommand"] = "hides the notice of SimData that differs and does not touch the package",
    };

    public BusyStateTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        // A test that failed can leave a helper process that waits: its file ends it.
        foreach (var gate in _gates)
        {
            try { File.WriteAllText(gate, ""); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private async Task<string> CreatePackageFileAsync(int resources, string name = "test.package")
    {
        var path = Path.Combine(_tempDir, name);
        await using var package = DbpfPackage.CreateNew();
        for (var i = 0; i < resources; i++)
        {
            package.AddResource(new ResourceKey(0x00B2D882, 0, (ulong)(0x1000 + i)), new[] { (byte)i, (byte)(i + 1) });
        }
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    private async Task<MainWindowViewModel> OpenAsync(string path)
    {
        // A window close saves the settings. Without this, a test whose close is accepted writes the defaults of
        // the test process over the user's real settings file.
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null)
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            Clock = _clock
        };
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        return vm;
    }

    private readonly ManualClock _clock = new();

    /// <summary>
    /// Opens a package in a view model that counts the calls of <see cref="MainWindowViewModel.ExitProcess"/> and
    /// reads the time from <see cref="_clock"/>.
    /// </summary>
    private async Task<(MainWindowViewModel Vm, Func<int> Exits)> OpenWithExitCounterAsync(string path)
    {
        var exits = 0;
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null)
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ExitProcess = () => exits++,
            Clock = _clock,
        };
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        return (vm, () => exits);
    }

    private const string NoStopHint = "If it hangs, close the window again in 10 seconds to exit without it.";
    private const string AskAgainHint = "If it hangs, close the window again to exit without it.";

    /// <summary>
    /// A close that is refused while Stop is disabled must not say "press Stop" (issue #170). It names a later
    /// close request as the way out of an operation that hangs.
    /// </summary>
    [Fact]
    public async Task CloseWindow_WhileStopIsDisabled_DoesNotSayPressStop()
    {
        var (vm, exits) = await OpenWithExitCounterAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Exporting", "resources")!;
        busy.CanStop = false;

        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();

        vm.StatusMessage.Should().Be($"Exporting. Close the window after it ends. {NoStopHint}");
        _ops.Choices.Should().BeEmpty("the first close request only refuses");
        exits().Should().Be(0);
        busy.Dispose();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// Two fast close requests (a double click on the close button) during a write that is healthy must not offer
    /// the exit: it can damage the file that a moment of waiting completes. The question needs the quiet time.
    /// </summary>
    [Fact]
    public async Task CloseWindow_AgainBeforeTheQuietTime_OnlyRefuses()
    {
        var (vm, exits) = await OpenWithExitCounterAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Exporting", "resources")!;
        busy.CanStop = false;

        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        _clock.Advance(MainWindowViewModel.ExitOfferQuietTime - TimeSpan.FromMilliseconds(1));
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();

        _ops.Choices.Should().BeEmpty();
        vm.StatusMessage.Should().EndWith("If it hangs, close the window again in 1 second to exit without it.",
            "the text gives the time that is left");

        // The time counts from the first refusal, not from the last one.
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        _ops.ChoiceAnswers.Enqueue(MainWindowViewModel.KeepWaitingAnswer);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        _ops.Choices.Should().ContainSingle();
        exits().Should().Be(0);
        busy.Dispose();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// An operation that made progress since the refusal does not hang, however long it takes: the quiet time
    /// starts again at each close request that finds new progress.
    /// </summary>
    [Fact]
    public async Task CloseWindow_AfterTheQuietTimeWithProgress_OnlyRefuses()
    {
        var (vm, exits) = await OpenWithExitCounterAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Exporting", "resources")!;
        busy.CanStop = false;
        busy.Report(1, 4);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();

        _clock.PassQuietTime();
        busy.Report(2, 4);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        _ops.Choices.Should().BeEmpty("the operation moved");

        // Then it stops moving for the quiet time.
        _clock.PassQuietTime();
        _ops.ChoiceAnswers.Enqueue(MainWindowViewModel.KeepWaitingAnswer);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        _ops.Choices.Should().ContainSingle();
        exits().Should().Be(0);
        busy.Dispose();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// A close request after the quiet time, for an operation that Stop cannot end and that did not move, asks
    /// whether to exit anyway and states the risk. "Keep waiting" (the default) leaves the window open, and "Exit
    /// anyway" ends the process (issue #170).
    /// </summary>
    [Fact]
    public async Task CloseWindow_AfterTheQuietTimeWithNoProgress_AsksToExit_AndExitsOnlyOnExitAnyway()
    {
        var (vm, exits) = await OpenWithExitCounterAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Exporting", "resources")!;
        busy.CanStop = false;
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        _clock.Advance(TimeSpan.FromSeconds(12.5));

        _ops.ChoiceAnswers.Enqueue(MainWindowViewModel.KeepWaitingAnswer);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();

        var question = _ops.Choices.Should().ContainSingle().Subject;
        question.Title.Should().Be(MainWindowViewModel.ExitWhileBusyTitle);
        question.Options.Should().Equal("E_xit anyway", "_Keep waiting");
        MainWindowViewModel.ExitWhileBusyOptions[MainWindowViewModel.ExitAnywayAnswer].Should().Be("E_xit anyway");
        MainWindowViewModel.ExitWhileBusyOptions[MainWindowViewModel.KeepWaitingAnswer].Should().Be("_Keep waiting");
        // "reported", not "made": a single export reports nothing while it works.
        question.Message.Should().StartWith("Exporting reported no progress in the last 12 seconds. It can still be at work: a slow disk")
            .And.Contain("Exit anyway?")
            .And.Contain("incomplete or damaged").And.Contain("changes that are not saved are lost")
            .And.Contain("The window settings are not saved.")
            // The write of an export target is a package save with no active save of the window: its temporary
            // file can be the only complete copy, so no text says that it can be deleted without a look.
            .And.Contain("<name of the package>.tmp-xxxxxxxx")
            .And.Contain($"it is in {ErrorText.Redact(Path.GetTempPath())} with a name that starts with tmp")
            .And.EndWith("It can hold the complete package, so look at it before you delete it.")
            .And.NotContain("You can delete it");
        exits().Should().Be(0, "the answer was Keep waiting");
        vm.StatusMessage.Should().EndWith(AskAgainHint);

        // The next request asks again at once: nothing moved.
        _ops.ChoiceAnswers.Enqueue(MainWindowViewModel.ExitAnywayAnswer);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse("the process ends; the window does not close first");
        _ops.Choices.Should().HaveCount(2);
        exits().Should().Be(1);

        // The next operation starts with a plain refusal again.
        busy.Dispose();
        var next = vm.TryBeginBusy("Exporting", "resources")!;
        next.CanStop = false;
        _clock.PassQuietTime();
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        _ops.Choices.Should().HaveCount(2);
        next.Dispose();
        await vm.DisposeAsync();
    }

    /// <summary>An operation that Stop can end never gets the question, however often and late the window is closed.</summary>
    [Fact]
    public async Task CloseWindow_RepeatedWhileStopIsEnabled_NeverAsksToExit()
    {
        var (vm, exits) = await OpenWithExitCounterAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Importing", "files")!;

        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        _clock.PassQuietTime();
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        _clock.PassQuietTime();
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();

        vm.StatusMessage.Should().Be("Importing. Close the window after it ends, or press Stop.");
        _ops.Choices.Should().BeEmpty();
        exits().Should().Be(0);
        busy.Dispose();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// A phase with no Stop that ended does not count for a later phase with no Stop: when Stop came back in
    /// between, the first close request of the later phase only refuses.
    /// </summary>
    [Fact]
    public async Task CloseWindow_StopCameBackSinceTheRefusal_TheNextPhaseStartsWithAPlainRefusal()
    {
        var (vm, exits) = await OpenWithExitCounterAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Importing", "files")!;
        busy.CanStop = false;
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();

        busy.CanStop = true;
        busy.CanStop = false;
        _clock.PassQuietTime();
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();

        _ops.Choices.Should().BeEmpty();
        exits().Should().Be(0);
        busy.Dispose();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// After Stop was pressed, the operation ends only at its next safe point. If it hangs before that point, Stop
    /// is no way out any more, so the close requests behave as with Stop disabled, and no text says "press Stop".
    /// </summary>
    [Fact]
    public async Task CloseWindow_AfterStopWasPressed_AsksToExitAfterTheQuietTime()
    {
        var (vm, exits) = await OpenWithExitCounterAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Exporting", "files")!;
        vm.StopBusyCommand.Execute(null);

        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        vm.StatusMessage.Should().NotContain("press Stop");
        _ops.Choices.Should().BeEmpty();

        // Another command that is refused does not name Stop either.
        await vm.ClosePackageCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Exporting. Wait for it to finish.");

        _clock.PassQuietTime();
        _ops.ChoiceAnswers.Enqueue(MainWindowViewModel.KeepWaitingAnswer);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        _ops.Choices.Should().ContainSingle();
        exits().Should().Be(0);
        busy.Dispose();
        await vm.DisposeAsync();
    }

    /// <summary>Opens the exit question for <paramref name="busy"/> and runs <paramref name="meanwhile"/> while it is open.</summary>
    private async Task<bool> CloseWithQuestionAsync(MainWindowViewModel vm, int answer, Action meanwhile)
    {
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        _clock.PassQuietTime();
        _ops.ChoiceAnswers.Enqueue(answer);
        _ops.WhileChoiceIsShown = () =>
        {
            meanwhile();
            return Task.CompletedTask;
        };
        var closes = await vm.PrepareWindowCloseAsync();
        _ops.Choices.Should().ContainSingle();
        return closes;
    }

    /// <summary>
    /// The operation can end while the question is open. Then nothing hangs: "Exit anyway" goes on with the normal
    /// close of the window, and the process is not ended. "Keep waiting" leaves the window open.
    /// </summary>
    [Theory]
    [InlineData(MainWindowViewModel.ExitAnywayAnswer, true)]
    [InlineData(MainWindowViewModel.KeepWaitingAnswer, false)]
    public async Task CloseWindow_OperationEndsWhileTheExitQuestionIsOpen_NeverEndsTheProcess(int answer, bool closes)
    {
        var (vm, exits) = await OpenWithExitCounterAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Exporting", "resources")!;
        busy.CanStop = false;

        (await CloseWithQuestionAsync(vm, answer, busy.Dispose)).Should().Be(closes);

        exits().Should().Be(0);
        if (!closes) vm.StatusMessage.Should().Be("Exporting no longer blocks the close. The window stays open.");
        await vm.DisposeAsync();
    }

    /// <summary>
    /// Another operation can take the busy state while the question is open. It blocks the close with a plain
    /// refusal, for both answers, and its text is in the status line.
    /// </summary>
    [Theory]
    [InlineData(MainWindowViewModel.ExitAnywayAnswer)]
    [InlineData(MainWindowViewModel.KeepWaitingAnswer)]
    public async Task CloseWindow_AnotherOperationStartsWhileTheExitQuestionIsOpen_RefusesForThatOne(int answer)
    {
        var (vm, exits) = await OpenWithExitCounterAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Exporting", "resources")!;
        busy.CanStop = false;
        MainWindowViewModel.BusyOperation? other = null;

        var closes = await CloseWithQuestionAsync(vm, answer, () =>
        {
            busy.Dispose();
            other = vm.TryBeginBusy("Importing", "files")!;
        });

        closes.Should().BeFalse();
        exits().Should().Be(0);
        vm.StatusMessage.Should().Be("Importing. Close the window after it ends, or press Stop.");
        other!.Dispose();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// The operation that takes the busy state while the question is open can have no Stop too. Its refusal names
    /// the 10 seconds, and they count from that refusal: the next close request after them asks.
    /// </summary>
    [Theory]
    [InlineData(MainWindowViewModel.ExitAnywayAnswer)]
    [InlineData(MainWindowViewModel.KeepWaitingAnswer)]
    public async Task CloseWindow_AnotherOperationWithNoStopStartsWhileTheExitQuestionIsOpen_ItsQuietTimeStarts(int answer)
    {
        var (vm, exits) = await OpenWithExitCounterAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Exporting", "resources")!;
        busy.CanStop = false;
        MainWindowViewModel.BusyOperation? other = null;

        var closes = await CloseWithQuestionAsync(vm, answer, () =>
        {
            busy.Dispose();
            other = vm.TryBeginBusy("Importing", "files")!;
            other.CanStop = false;
        });

        closes.Should().BeFalse();
        exits().Should().Be(0, "the answer was for the operation that ended");
        vm.StatusMessage.Should().Be($"Importing. Close the window after it ends. {NoStopHint}");

        _clock.PassQuietTime();
        _ops.ChoiceAnswers.Enqueue(MainWindowViewModel.KeepWaitingAnswer);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        _ops.Choices.Should().HaveCount(2, "the text of the refusal promised the question after 10 seconds");
        other!.Dispose();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// The answer "Exit anyway" is for an operation that does not move and that Stop cannot end. When Stop came back
    /// or the operation moved while the question was open, the process is not ended.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CloseWindow_OperationRecoversWhileTheExitQuestionIsOpen_DoesNotExit(bool stopComesBack)
    {
        var (vm, exits) = await OpenWithExitCounterAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Exporting", "resources")!;
        busy.CanStop = false;
        busy.Report(1, 4);

        var closes = await CloseWithQuestionAsync(vm, MainWindowViewModel.ExitAnywayAnswer, () =>
        {
            if (stopComesBack) busy.CanStop = true;
            else busy.Report(2, 4);
        });

        closes.Should().BeFalse();
        exits().Should().Be(0);
        vm.StatusMessage.Should().Be(stopComesBack
            ? "Exporting 1 of 4. Close the window after it ends, or press Stop."
            : $"Exporting 2 of 4. Close the window after it ends. {NoStopHint}");
        busy.Dispose();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// A change that was undone before the answer counts too: the holder gave up the busy state for a question of
    /// its own and took it again, or Stop came back and went away. The program saw the operation move, so "Exit
    /// anyway" does not end the process.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CloseWindow_OperationMovedAndCameBackWhileTheExitQuestionIsOpen_DoesNotExit(bool suspend)
    {
        var (vm, exits) = await OpenWithExitCounterAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Exporting", "resources")!;
        busy.CanStop = false;

        var closes = await CloseWithQuestionAsync(vm, MainWindowViewModel.ExitAnywayAnswer, () =>
        {
            if (suspend)
            {
                busy.Suspend();
                busy.TryResume().Should().BeTrue();
            }
            else
            {
                busy.CanStop = true;
                busy.CanStop = false;
            }
        });

        closes.Should().BeFalse();
        exits().Should().Be(0);
        vm.StatusMessage.Should().Be($"Exporting. Close the window after it ends. {NoStopHint}");
        busy.Dispose();
        await vm.DisposeAsync();
    }

    private static List<(string Name, IRelayCommand Command)> AllCommands(MainWindowViewModel vm) =>
        [.. typeof(MainWindowViewModel)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(p => typeof(IRelayCommand).IsAssignableFrom(p.PropertyType))
            .Select(p => (p.Name, (IRelayCommand)p.GetValue(vm)!))];

    // BusyOperation.Suspend and TryResume (issue #245 review): the import releases the state for its questions and
    // takes it again as the same holder.

    [Fact]
    public async Task Suspend_ReleasesTheState_TryResume_TakesItAgainAsTheSameHolder_TheEndReportsOnce()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Importing", "files")!;
        busy.Report(1, 4);
        vm.StopBusyCommand.Execute(null);
        busy.RecordReplacedEditsDropped(new("Some resource", null, vm.PackageSessionForTesting, 0));
        var finishedAtSuspend = busy.Finished;

        busy.Suspend();

        vm.IsBusy.Should().BeFalse("a commit prompt and a commit can run while the holder is suspended");
        vm.CanStopBusy.Should().BeFalse();
        finishedAtSuspend.IsCompleted.Should().BeTrue("the work that waits for the state wakes");
        _ops.Messages.Should().BeEmpty("the drop is reported at the end of the operation, not at the suspend");

        busy.TryResume().Should().BeTrue();

        vm.IsBusy.Should().BeTrue();
        busy.IsStopRequested.Should().BeTrue("the Stop that the user pressed before the suspend stays");
        vm.CanStopBusy.Should().BeTrue();
        vm.ProgressText.Should().Be("Importing: 1 of 4 files", "the count of the holder comes back");
        busy.Finished.IsCompleted.Should().BeFalse("the next waiters wait for the next release");

        busy.Dispose();

        vm.IsBusy.Should().BeFalse();
        busy.Finished.IsCompleted.Should().BeTrue();
        _ops.Messages.Should().ContainSingle("the end reports the drop once");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task TryResume_AnotherOperationHoldsTheState_StaysReleased_AndItsDisposeKeepsTheOtherState()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Importing", "files")!;
        busy.Suspend();
        var other = vm.TryBeginBusy("Duplicating", "resources")!;

        busy.TryResume().Should().BeFalse();
        vm.StatusMessage.Should().Be("Duplicating. Wait, or press Stop.");

        busy.Dispose();
        vm.IsBusy.Should().BeTrue("the state of the other operation stays");
        busy.Finished.IsCompleted.Should().BeTrue();

        other.Dispose();
        vm.IsBusy.Should().BeFalse();
        await vm.DisposeAsync();
    }

    // The rules of Suspend, TryResume and Abandon (issue #245, second review): each illegal call throws, before it
    // changes anything, also in a Release build.

    [Fact]
    public async Task Suspend_OfAnObjectThatDoesNotHoldTheState_Throws_AndChangesNothing()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Importing", "files")!;
        busy.Suspend();

        busy.Invoking(b => b.Suspend()).Should().Throw<InvalidOperationException>("it is suspended already");
        vm.IsBusy.Should().BeFalse();

        var other = vm.TryBeginBusy("Duplicating", "resources")!;
        busy.Invoking(b => b.Suspend()).Should().Throw<InvalidOperationException>("another operation holds the state");
        vm.IsBusy.Should().BeTrue("the state of the other operation stays");

        busy.Dispose();
        busy.Invoking(b => b.Suspend()).Should().Throw<InvalidOperationException>("it ended");
        vm.IsBusy.Should().BeTrue();
        other.Finished.IsCompleted.Should().BeFalse("the other operation still holds the state");

        other.Dispose();
        vm.IsBusy.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Suspend_AfterTheHolderChangedThePackage_Throws_AndTheHolderKeepsTheState()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync(1));
        using (var busy = vm.TryBeginBusy("Importing", "packages")!)
        {
            vm.NewResource(new ResourceKey(0x03B33DDF, 0, 0x9999), new byte[] { 1 }, ImportDuplicateHandling.Allow,
                compress: false, busy).Should().NotBeNull();

            busy.Invoking(b => b.Suspend()).Should().Throw<InvalidOperationException>()
                .WithMessage("*changed the package*");
            vm.IsBusy.Should().BeTrue("the throw comes before anything is released");
            busy.Finished.IsCompleted.Should().BeFalse("the work that waits for the state does not wake");
        }

        vm.IsBusy.Should().BeFalse("the end of the holder releases the state");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Suspend_AfterAResume_ChangesOfOtherCommandsWhileSuspendedDoNotCount()
    {
        // The count is taken again when the holder takes the state again: a commit or an add of another command while
        // the holder was suspended is not a change of the holder.
        var vm = await OpenAsync(await CreatePackageFileAsync(1));
        using var busy = vm.TryBeginBusy("Importing", "packages")!;
        busy.Suspend();
        vm.NewResourceForOutsideChange(new ResourceKey(0x03B33DDF, 0, 0x9999), new byte[] { 1 },
            ImportDuplicateHandling.Allow, compress: false, replacing: null).Should().NotBeNull();
        busy.TryResume().Should().BeTrue();

        busy.Suspend();

        vm.IsBusy.Should().BeFalse();
        busy.TryResume().Should().BeTrue();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Suspend_WhileTheSaveOfTheHolderRuns_Throws_AndTheSaveEnds()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync(1));
        using var busy = vm.TryBeginBusy("Importing", "packages")!;
        Exception? thrown = null;
        var busyDuringTheSave = false;
        vm.SaveStartingForTesting = _ =>
        {
            thrown = Record.Exception(busy.Suspend);
            busyDuringTheSave = vm.IsBusy && vm.IsSaving;
            return Task.CompletedTask;
        };

        (await vm.SaveCurrentPackageAsync(busy)).Should().BeTrue("the save goes on");

        thrown.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("save");
        busyDuringTheSave.Should().BeTrue("the state was not released while the save ran");
        vm.IsBusy.Should().BeTrue("the holder still holds the state after its save");
        vm.IsSaving.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task TryResume_OfAHolderThatIsNotSuspended_Throws()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Importing", "files")!;

        busy.Invoking(b => b.TryResume()).Should().Throw<InvalidOperationException>("it holds the state");
        busy.Invoking(b => b.Abandon()).Should().Throw<InvalidOperationException>("it holds the state");
        vm.IsBusy.Should().BeTrue();

        busy.Dispose();
        busy.Invoking(b => b.TryResume()).Should().Throw<InvalidOperationException>("it ended");
        busy.Invoking(b => b.Abandon()).Should().Throw<InvalidOperationException>("it ended");
        vm.IsBusy.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task TryResume_AfterAResumeThatFailed_Throws_TheHolderNeverTakesTheStateAgain_ItsEndReportsOnce()
    {
        // Before, a second TryResume was legal: it took the state after the import had said that it did not start.
        var vm = await OpenAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Importing", "files")!;
        busy.RecordReplacedEditsDropped(new("Some resource", null, vm.PackageSessionForTesting, 0));
        busy.Suspend();
        var other = vm.TryBeginBusy("Duplicating", "resources")!;
        busy.TryResume().Should().BeFalse();
        other.Dispose();
        vm.IsBusy.Should().BeFalse();

        busy.Invoking(b => b.TryResume()).Should().Throw<InvalidOperationException>(
            "a resume that failed ends the holder for good");
        busy.Invoking(b => b.Suspend()).Should().Throw<InvalidOperationException>();
        busy.Invoking(b => b.Abandon()).Should().Throw<InvalidOperationException>();
        vm.IsBusy.Should().BeFalse("the holder did not take the free state");

        var next = vm.TryBeginBusy("Exporting")!;
        busy.Dispose();
        vm.IsBusy.Should().BeTrue("the end of the released holder does not touch the state of the next operation");
        _ops.Messages.Should().ContainSingle("the end reports the drop once");
        busy.Dispose();
        _ops.Messages.Should().ContainSingle();

        next.Dispose();
        vm.IsBusy.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Abandon_OfASuspendedHolder_ReleasesItForGood()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Importing", "files")!;
        busy.Suspend();

        busy.Abandon();

        busy.Invoking(b => b.TryResume()).Should().Throw<InvalidOperationException>();
        vm.IsBusy.Should().BeFalse();
        busy.Dispose();
        vm.IsBusy.Should().BeFalse();
        busy.Finished.IsCompleted.Should().BeTrue();
        await vm.DisposeAsync();
    }

    /// <summary>The states of a holder that does not hold the busy state.</summary>
    public enum HolderThatDoesNotHold
    {
        Suspended,
        Abandoned,
        ResumeFailed,
        Ended,
    }

    [Theory]
    [InlineData(HolderThatDoesNotHold.Suspended, false)]
    [InlineData(HolderThatDoesNotHold.Suspended, true)]
    [InlineData(HolderThatDoesNotHold.Abandoned, false)]
    [InlineData(HolderThatDoesNotHold.Abandoned, true)]
    [InlineData(HolderThatDoesNotHold.ResumeFailed, false)]
    [InlineData(HolderThatDoesNotHold.ResumeFailed, true)]
    [InlineData(HolderThatDoesNotHold.Ended, false)]
    [InlineData(HolderThatDoesNotHold.Ended, true)]
    public async Task Gate_AnOwnerThatDoesNotHoldTheBusyState_Throws_AndNothingChanges(HolderThatDoesNotHold state,
        bool anotherOperationHolds)
    {
        // Before, the gate (RefuseWhileBusy) let such an owner pass when no operation held the state, and the add or
        // the save ran with no busy state held. With another holder it refused with the status of that holder.
        var path = await CreatePackageFileAsync(1);
        var before = await File.ReadAllBytesAsync(path);
        var vm = await OpenAsync(path);
        var busy = vm.TryBeginBusy("Importing", "packages")!;
        MainWindowViewModel.BusyOperation? other = null;
        switch (state)
        {
            case HolderThatDoesNotHold.Suspended:
                busy.Suspend();
                break;
            case HolderThatDoesNotHold.Abandoned:
                busy.Suspend();
                busy.Abandon();
                break;
            case HolderThatDoesNotHold.ResumeFailed:
                busy.Suspend();
                other = vm.TryBeginBusy("Duplicating", "resources")!;
                busy.TryResume().Should().BeFalse();
                if (!anotherOperationHolds)
                {
                    other.Dispose();
                    other = null;
                }
                break;
            case HolderThatDoesNotHold.Ended:
                busy.Dispose();
                break;
        }
        if (anotherOperationHolds) other ??= vm.TryBeginBusy("Duplicating", "resources")!;
        vm.IsBusy.Should().Be(anotherOperationHolds);
        busy.HoldsBusyState.Should().BeFalse();

        vm.Invoking(v => v.NewResource(new ResourceKey(0x03B33DDF, 0, 0x9999), new byte[] { 1 },
                ImportDuplicateHandling.Allow, compress: false, busy))
            .Should().Throw<InvalidOperationException>().WithMessage("*holds the busy state*");
        await vm.Awaiting(v => v.MergeNameMapAsync([new(0x9999, "name")], create: true, replace: false, busy))
            .Should().ThrowAsync<InvalidOperationException>();
        await vm.Awaiting(v => v.SaveCurrentPackageAsync(busy)).Should().ThrowAsync<InvalidOperationException>();

        vm.IsPackageDirty.Should().BeFalse("nothing was added");
        vm.IsSaving.Should().BeFalse();
        vm.IsBusy.Should().Be(anotherOperationHolds, "the gate does not touch the state");
        (await ReadOpenFileAsync(path)).Should().Equal(before, "nothing was saved");

        other?.Dispose();
        busy.Dispose();
        vm.IsBusy.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData(HolderThatDoesNotHold.Suspended)]
    [InlineData(HolderThatDoesNotHold.Abandoned)]
    [InlineData(HolderThatDoesNotHold.ResumeFailed)]
    [InlineData(HolderThatDoesNotHold.Ended)]
    public async Task Gate_DbcCleanUp_WithAnOwnerThatDoesNotHoldTheBusyState_Throws_AndTheManifestStays(
        HolderThatDoesNotHold state)
    {
        // The package has a Sims3Pack manifest and no duplicate string tables, so the first change of the clean up is
        // the delete of the manifest, which does not pass through NewResource. Only the call of the gate at the start
        // of CleanUpDbcImportAsync stops it; without that call this test fails.
        var path = Path.Combine(_tempDir, "manifest.package");
        await using (var source = DbpfPackage.CreateNew())
        {
            source.AddResource(new ResourceKey(0x73E93EEB, 0, 0x1), new byte[] { 1 });
            await source.SaveAsAsync(path);
        }
        _fileSystem.SetupFile(path, []);
        var before = await File.ReadAllBytesAsync(path);
        var vm = await OpenAsync(path);
        var manifest = vm.Resources.Should().ContainSingle(r => r.Key.ResourceType == 0x73E93EEB).Subject.Entry!;
        var busy = vm.TryBeginBusy("Importing", "packages")!;
        switch (state)
        {
            case HolderThatDoesNotHold.Suspended:
                busy.Suspend();
                break;
            case HolderThatDoesNotHold.Abandoned:
                busy.Suspend();
                busy.Abandon();
                break;
            case HolderThatDoesNotHold.ResumeFailed:
                busy.Suspend();
                var other = vm.TryBeginBusy("Duplicating", "resources")!;
                busy.TryResume().Should().BeFalse();
                other.Dispose();
                break;
            case HolderThatDoesNotHold.Ended:
                busy.Dispose();
                break;
        }
        vm.IsBusy.Should().BeFalse();
        busy.HoldsBusyState.Should().BeFalse();

        await vm.Awaiting(v => v.CleanUpDbcImportAsync(busy, "Import DBC"))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*holds the busy state*");

        manifest.IsDeleted.Should().BeFalse("the clean up did not delete the manifest");
        vm.Resources.Should().Contain(r => r.Key.ResourceType == 0x73E93EEB);
        vm.IsPackageDirty.Should().BeFalse("nothing was changed");
        vm.IsBusy.Should().BeFalse("the gate does not touch the state");
        (await ReadOpenFileAsync(path)).Should().Equal(before, "nothing was saved");

        busy.Dispose();
        await vm.DisposeAsync();
    }

    /// <summary>The states of the package in <see cref="Gate_AnOwnerThatDoesNotHoldTheBusyState_ThrowsInEveryStateOfThePackage"/>.</summary>
    public enum PackageAtTheGate
    {
        ReadOnly,
        NoPackage,
    }

    /// <summary>
    /// Issue #249: each helper with an owner checks the owner first, before its tests of the package. Before, the
    /// merge of names (and the add, the saves and the DBC clean up with no package) refused with no throw, so the same
    /// defect of a caller was a throw in one state of the package and a quiet refusal in another.
    /// </summary>
    [Theory]
    [InlineData(PackageAtTheGate.ReadOnly)]
    [InlineData(PackageAtTheGate.NoPackage)]
    public async Task Gate_AnOwnerThatDoesNotHoldTheBusyState_ThrowsInEveryStateOfThePackage(PackageAtTheGate state)
    {
        var path = await CreatePackageFileAsync(1);
        var before = await File.ReadAllBytesAsync(path);
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null)
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            Clock = _clock
        };
        if (state == PackageAtTheGate.ReadOnly)
        {
            await vm.OpenBookmarkCommand.ExecuteAsync("0:" + path);
            vm.IsReadOnly.Should().BeTrue();
        }
        else
        {
            vm.HasOpenPackage.Should().BeFalse();
        }
        var busy = vm.TryBeginBusy("Importing", "packages")!;
        busy.Dispose();
        busy.HoldsBusyState.Should().BeFalse();

        vm.Invoking(v => v.NewResource(new ResourceKey(0x03B33DDF, 0, 0x9999), new byte[] { 1 },
                ImportDuplicateHandling.Allow, compress: false, busy))
            .Should().Throw<InvalidOperationException>().WithMessage("*holds the busy state*");
        await vm.Awaiting(v => v.MergeNameMapAsync([new(0x9999, "name")], create: true, replace: false, busy))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*holds the busy state*");
        await vm.Awaiting(v => v.SaveCurrentPackageAsync(busy))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*holds the busy state*");
        await vm.Awaiting(v => v.CleanUpDbcImportAsync(busy, "Import DBC"))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*holds the busy state*");

        vm.IsPackageDirty.Should().BeFalse("nothing was changed");
        vm.IsSaving.Should().BeFalse();
        vm.IsBusy.Should().BeFalse("the check does not touch the state");
        _dialogs.SavePathRequests.Should().BeEmpty("no Save As started");
        (await ReadOpenFileAsync(path)).Should().Equal(before, "nothing was saved");
        await vm.DisposeAsync();
    }

    /// <summary>
    /// Issue #249 point 3: the holder of another view model does not hold the busy state of this one, also while it
    /// holds its own. Before, the gate asked the view model of the holder, and such a holder passed.
    /// </summary>
    [Fact]
    public async Task Gate_TheHolderOfAnotherViewModel_Throws_AndNothingChanges()
    {
        var path = await CreatePackageFileAsync(1);
        var before = await File.ReadAllBytesAsync(path);
        var vm = await OpenAsync(path);
        var other = await OpenAsync(await CreatePackageFileAsync(1, "other.package"));
        using (var foreign = other.TryBeginBusy("Importing", "packages")!)
        {
            foreign.HoldsBusyState.Should().BeTrue("it holds the state of its own view model");

            vm.Invoking(v => v.NewResource(new ResourceKey(0x03B33DDF, 0, 0x9999), new byte[] { 1 },
                    ImportDuplicateHandling.Allow, compress: false, foreign))
                .Should().Throw<InvalidOperationException>().WithMessage("*holds the busy state*");
            await vm.Awaiting(v => v.MergeNameMapAsync([new(0x9999, "name")], create: true, replace: false, foreign))
                .Should().ThrowAsync<InvalidOperationException>().WithMessage("*holds the busy state*");
            await vm.Awaiting(v => v.SaveCurrentPackageAsync(foreign))
                .Should().ThrowAsync<InvalidOperationException>().WithMessage("*holds the busy state*");
            await vm.Awaiting(v => v.CleanUpDbcImportAsync(foreign, "Import DBC"))
                .Should().ThrowAsync<InvalidOperationException>().WithMessage("*holds the busy state*");
            foreign.Invoking(f => f.Suspend()).Should().NotThrow("it holds the state of its own view model");
            foreign.TryResume().Should().BeTrue();
        }

        vm.IsPackageDirty.Should().BeFalse("nothing was changed");
        vm.IsBusy.Should().BeFalse();
        other.IsBusy.Should().BeFalse();
        (await ReadOpenFileAsync(path)).Should().Equal(before, "nothing was saved");
        await other.DisposeAsync();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Gate_AnOwnerThatHoldsTheBusyState_Passes()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync(1));
        using (var busy = vm.TryBeginBusy("Importing", "packages")!)
        {
            busy.HoldsBusyState.Should().BeTrue();
            busy.Suspend();
            busy.HoldsBusyState.Should().BeFalse();
            busy.TryResume().Should().BeTrue();
            busy.HoldsBusyState.Should().BeTrue("the resume takes the state again");

            vm.NewResource(new ResourceKey(0x03B33DDF, 0, 0x9999), new byte[] { 1 }, ImportDuplicateHandling.Allow,
                compress: false, busy).Should().NotBeNull();
        }

        vm.IsPackageDirty.Should().BeTrue();
        vm.IsBusy.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task WhileBusy_EveryCommandIsDisabled_ExceptTheReadOnlyAllowlist()
    {
        // This is how "a new command is protected with no call of its own" is enforced: a new [RelayCommand] needs
        // CanExecute = nameof(IsIdle), or an entry in the allowlist with its reason.
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null) { ResourceOpsDialogs = _ops };
        var commands = AllCommands(vm);
        commands.Should().HaveCountGreaterThan(50);
        AllowedWhileBusy.Keys.Should().BeSubsetOf(commands.Select(c => c.Name), "the allowlist names existing commands");

        var notified = new HashSet<string>();
        var handlers = new List<(IRelayCommand Command, EventHandler Handler)>();
        foreach (var (name, command) in commands)
        {
            EventHandler handler = (_, _) => notified.Add(name);
            command.CanExecuteChanged += handler;
            handlers.Add((command, handler));
        }

        using (var busy = vm.TryBeginBusy("Testing"))
        {
            busy.Should().NotBeNull();
            vm.IsBusy.Should().BeTrue();
            vm.IsIdle.Should().BeFalse();

            var runnable = commands
                .Where(c => !AllowedWhileBusy.ContainsKey(c.Name) && c.Command.CanExecute(null))
                .Select(c => c.Name)
                .ToList();
            runnable.Should().BeEmpty("these commands can run while the busy state is held");

            foreach (var name in AllowedWhileBusy.Keys)
            {
                commands.Single(c => c.Name == name).Command.CanExecute(null).Should().BeTrue($"{name} is allowed while busy");
            }

            notified.Should().Contain(commands.Where(c => !AllowedWhileBusy.ContainsKey(c.Name)).Select(c => c.Name),
                "every command is told to query CanExecute again when the state changes");
        }

        vm.IsBusy.Should().BeFalse();
        vm.StopBusyCommand.CanExecute(null).Should().BeFalse("nothing can be stopped");
        commands.Where(c => c.Name is not "StopBusyCommand" and not "CommitCommand")
            .Should().AllSatisfy(c => c.Command.CanExecute(null).Should().BeTrue($"{c.Name} runs again when idle"));

        foreach (var (command, handler) in handlers) command.CanExecuteChanged -= handler;
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task WhileBusy_CommandsReachedAnotherWay_RefuseAndSayWhy()
    {
        var path = await CreatePackageFileAsync(2);
        var otherPath = await CreatePackageFileAsync(2, "other.package");
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        vm.SaveStartingForTesting = _ => throw new InvalidOperationException("no save may start");

        var busy = vm.TryBeginBusy("Importing", "packages");
        busy.Should().NotBeNull();
        busy!.Report(12, 40);
        vm.ProgressText.Should().Be("Importing: 12 of 40 packages");
        vm.IsProgressIndeterminate.Should().BeFalse();
        const string refused = "Importing 12 of 40. Wait, or press Stop.";

        // A second holder is refused.
        vm.TryBeginBusy("Duplicating").Should().BeNull();
        vm.StatusMessage.Should().Be(refused);

        // The commands that change, save, close or replace the package do nothing (Execute does not check
        // CanExecute, so this is the second line of defense).
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.SaveAsCommand.ExecuteAsync(null);
        await vm.SaveCopyAsCommand.ExecuteAsync(null);
        (await vm.SaveCurrentPackageAsync()).Should().BeFalse("a save without the holder is refused");
        await vm.NewPackageCommand.ExecuteAsync(null);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        await vm.OpenBookmarkCommand.ExecuteAsync("1:" + otherPath);
        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.RefreshCommand.ExecuteAsync(null);
        await vm.DuplicateResourceCommand.ExecuteAsync(null);
        await vm.PasteResourceCommand.ExecuteAsync(null);
        await vm.ImportFromPackageCommand.ExecuteAsync(null);
        await vm.MergePackagesCommand.ExecuteAsync(null);
        await vm.ImportResourceCommand.ExecuteAsync(null);
        await vm.ImportDbcCommand.ExecuteAsync(null);
        await vm.ReplaceFromPackagesCommand.ExecuteAsync(null);
        await vm.ExportToFolderCommand.ExecuteAsync(null);
        await vm.ExportToPackageCommand.ExecuteAsync(null);
        await vm.ImportDroppedFilesAsync([otherPath]);
        vm.ToggleDeletedCommand.Execute(null);
        vm.ToggleCompressedCommand.Execute(null);
        await vm.AddResourceCommand.ExecuteAsync(null);
        (await vm.ConfirmClosePackageAsync()).Should().BeFalse();

        vm.StatusMessage.Should().Be(refused);
        _dialogs.SavePathRequests.Should().BeEmpty();
        _ops.DbcWarningsShown.Should().Be(0);
        _ops.DetailsShown.Should().BeEmpty();
        _ops.BatchesShown.Should().BeEmpty();
        vm.PackagePath.Should().Be(path);
        vm.Resources.Should().HaveCount(2);
        vm.Resources.Should().AllSatisfy(r => r.IsDeleted.Should().BeFalse());
        vm.IsPackageDirty.Should().BeFalse();

        // A close of the window is refused and says what runs.
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        vm.StatusMessage.Should().Be("Importing 12 of 40. Close the window after it ends, or press Stop.");

        busy.Dispose();
        vm.IsBusy.Should().BeFalse();
        vm.ProgressText.Should().BeEmpty();
        vm.SaveStartingForTesting = null;
        await vm.SaveCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Package saved", "the state is free again");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task WhileBusy_OnlyEscapeResolves_AndItStops()
    {
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        MainWindowShortcuts.Resolve(Key.Escape, KeyModifiers.None, vm, null).Should().BeNull("Escape is free when idle");

        using var busy = vm.TryBeginBusy("Duplicating")!;
        MainWindowShortcuts.Resolve(Key.S, KeyModifiers.Control, vm, null).Should().BeNull();
        MainWindowShortcuts.Resolve(Key.D, KeyModifiers.Control, vm, null).Should().BeNull();
        MainWindowShortcuts.Resolve(Key.F, KeyModifiers.Control, vm, null).Should().BeNull();
        MainWindowShortcuts.Resolve(Key.Escape, KeyModifiers.None, vm, null).Should().BeSameAs(vm.StopBusyCommand);

        vm.CanStopBusy.Should().BeTrue();
        (await MainWindowShortcuts.TryExecuteAsync(Key.Escape, KeyModifiers.None, vm, null)).Should().BeTrue();
        busy.IsStopRequested.Should().BeTrue();
        busy.Token.IsCancellationRequested.Should().BeTrue();
        vm.StatusMessage.Should().Be("Stopping: duplicating...");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Duplicate_HoldsTheState_ReportsProgress_AndDisabledCommandsDoNothing()
    {
        var path = await CreatePackageFileAsync(3);
        var otherPath = await CreatePackageFileAsync(1, "other.package");
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        vm.SaveStartingForTesting = _ => throw new InvalidOperationException("no save may start");

        var checkedOnce = false;
        vm.BetweenItemsForTesting = async busy =>
        {
            if (checkedOnce) return;
            checkedOnce = true;

            vm.IsBusy.Should().BeTrue();
            vm.IsSaving.Should().BeFalse();
            vm.CanStopBusy.Should().BeTrue();
            busy.Completed.Should().Be(1);
            vm.ProgressText.Should().Be("Duplicating: 1 of 3 resources");
            vm.ProgressValue.Should().Be(1);
            vm.ProgressMaximum.Should().Be(3);

            vm.DuplicateResourceCommand.CanExecute(null).Should().BeFalse();
            vm.PasteResourceCommand.CanExecute(null).Should().BeFalse();
            vm.SaveCommand.CanExecute(null).Should().BeFalse();
            vm.ClosePackageCommand.CanExecute(null).Should().BeFalse();

            await vm.DuplicateResourceCommand.ExecuteAsync(null);
            await vm.PasteResourceCommand.ExecuteAsync(null);
            await vm.SaveCommand.ExecuteAsync(null);
            await vm.ClosePackageCommand.ExecuteAsync(null);
            await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
            vm.ToggleDeletedCommand.Execute(null);
            (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
            vm.StatusMessage.Should().Be("Duplicating 1 of 3. Close the window after it ends, or press Stop.");

            vm.PackagePath.Should().Be(path);
            vm.Resources.Should().HaveCount(4, "the first copy only");
            vm.Resources.Should().AllSatisfy(r => r.IsDeleted.Should().BeFalse());
        };

        await vm.DuplicateResourceCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        vm.Resources.Should().HaveCount(6);
        vm.StatusMessage.Should().Be("Duplicated 3 resources");
        _ops.Messages.Should().BeEmpty("a batch that was not stopped shows no dialog");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Duplicate_StopBetweenTwoItems_KeepsTheItemsBefore_AndTheMessageStatesTheCounts()
    {
        var path = await CreatePackageFileAsync(4);
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);

        // Stop after the second copy, before the third resource is read.
        vm.BetweenItemsForTesting = busy =>
        {
            if (busy.Completed == 2) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.DuplicateResourceCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        vm.Resources.Should().HaveCount(6, "the two copies made before the stop are kept");
        vm.Resources.Skip(4).Select(r => r.Key.Instance).Should().Equal(0x1000UL, 0x1001UL);
        vm.IsPackageDirty.Should().BeTrue();
        vm.StatusMessage.Should().Be("Stopped. 2 of 4 resources duplicated.");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 2 of 4 resources duplicated.\n\nThe package has unsaved changes. Nothing was written to the file.");

        // Nothing was written to the file.
        await using (var onDisk = await DbpfPackage.OpenAsync(path))
        {
            onDisk.Resources.Should().HaveCount(4);
        }

        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        await using var saved = await DbpfPackage.OpenAsync(path);
        saved.Resources.Should().HaveCount(6);
    }

    [Fact]
    public async Task Duplicate_StopPressedDuringAnItem_FinishesItAndStopsBeforeTheNext()
    {
        var path = await CreatePackageFileAsync(2);
        var vm = await OpenAsync(path);
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        vm.SelectedResources.Add(vm.Resources[0]);
        vm.SelectedResources.Add(vm.Resources[1]);

        // A stop pressed during the first item takes effect before the second: the first copy is finished.
        var stopDuringFirst = true;
        PropertyChangedEventHandler handler = (_, e) =>
        {
            if (e.PropertyName == "Count" && stopDuringFirst)
            {
                stopDuringFirst = false;
                vm.StopBusyCommand.Execute(null);
            }
        };
        var list = (INotifyPropertyChanged)vm.Resources;
        list.PropertyChanged += handler;
        try
        {
            await vm.DuplicateResourceCommand.ExecuteAsync(null);
        }
        finally
        {
            list.PropertyChanged -= handler;
        }

        vm.Resources.Should().HaveCount(3, "the item in work when Stop was pressed is finished");
        vm.ShouldShowStopReport(_ops, new StopReport(1, 2, StopUnit.ResourcesDuplicated, new StopPackageState.Unsaved()));
        _ops.Messages.Should().ContainSingle();
        await vm.DisposeAsync();
    }

    /// <summary>A selected row whose resource the package does not have: Duplicate skips it.</summary>
    private static ResourceItemViewModel RowNotInThePackage(ulong instance) =>
        new(new ResourceKey(0x00B2D882, 0, instance), 0);

    [Theory]
    [InlineData(1, "Duplicated 2 of 3 resources: 1 is no longer in the open package")]
    [InlineData(2, "Duplicated 2 of 4 resources: 2 are no longer in the open package")]
    public async Task Duplicate_ARowIsNotFound_ReportsTheCopiesMade(int missing, string expected)
    {
        // Issue #163: before the fix the message gave the number of selected rows ("Duplicated 3 resources").
        var path = await CreatePackageFileAsync(2);
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        for (var i = 0; i < missing; i++) vm.SelectedResources.Add(RowNotInThePackage(0x9999UL + (ulong)i));

        await vm.DuplicateResourceCommand.ExecuteAsync(null);

        vm.Resources.Should().HaveCount(4);
        vm.StatusMessage.Should().Be(expected);
        vm.IsPackageDirty.Should().BeTrue();
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData(1, "Resource not duplicated: it is no longer in the open package")]
    [InlineData(2, "No resources duplicated: they are no longer in the open package")]
    public async Task Duplicate_NoRowIsFound_SaysSo(int rows, string expected)
    {
        // Issue #163: before the fix nothing was said, and the status bar kept "Duplicating...".
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        for (var i = 0; i < rows; i++) vm.SelectedResources.Add(RowNotInThePackage(0x9990UL + (ulong)i));

        await vm.DuplicateResourceCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be(expected);
        vm.Resources.Should().ContainSingle();
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Save_StopInTheFirstPhase_LeavesTheFileUnchanged_AndClearsTheState()
    {
        // Issue #158: a save that hangs in its first phase (writing the resources) can be stopped.
        var path = await CreatePackageFileAsync(2);
        var before = await File.ReadAllBytesAsync(path);
        var vm = await OpenAsync(path);
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        vm.ToggleDeletedCommand.Execute(null);
        vm.IsPackageDirty.Should().BeTrue();

        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<IProgress<PackageSaveProgress>>(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.SaveStartingForTesting = progress =>
        {
            started.TrySetResult(progress);
            return release.Task;
        };

        var save = vm.SaveCommand.ExecuteAsync(null);
        var report = await started.Task;
        report.Report(new PackageSaveProgress(PackageSavePhase.WritingResources, 1, 2));
        vm.IsSaving.Should().BeTrue();
        vm.IsBusy.Should().BeTrue();
        vm.CanStopBusy.Should().BeTrue("Stop is available while the resources are written");
        vm.StopBusyCommand.CanExecute(null).Should().BeTrue();

        vm.StopBusyCommand.Execute(null);
        vm.StatusMessage.Should().Be("Stopping the save...");
        release.SetResult();
        await save;

        vm.IsSaving.Should().BeFalse();
        vm.IsBusy.Should().BeFalse();
        vm.CanStopBusy.Should().BeFalse();
        vm.ProgressText.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Save stopped. test.package was not changed.");
        vm.IsPackageDirty.Should().BeTrue("the changes were not saved");
        (await ReadOpenFileAsync(path)).Should().Equal(before);
        Directory.GetFiles(_tempDir).Should().HaveCount(1, "no temporary file is left");

        // The package is still usable: the next save works.
        vm.SaveStartingForTesting = null;
        await vm.SaveCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Package saved");
        await vm.DisposeAsync();
        await using var saved = await DbpfPackage.OpenAsync(path);
        saved.Resources.Should().ContainSingle();
    }

    [Fact]
    public async Task Save_WhileTheFileIsReplaced_StopIsDisabled()
    {
        var path = await CreatePackageFileAsync(2);
        var vm = await OpenAsync(path);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<IProgress<PackageSaveProgress>>(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.SaveStartingForTesting = progress =>
        {
            started.TrySetResult(progress);
            return release.Task;
        };

        var save = vm.SaveCommand.ExecuteAsync(null);
        var report = await started.Task;
        report.Report(new PackageSaveProgress(PackageSavePhase.ReplacingFile, 10, 100));

        vm.CanStopBusy.Should().BeFalse();
        vm.StopBusyCommand.CanExecute(null).Should().BeFalse();
        MainWindowShortcuts.Resolve(Key.Escape, KeyModifiers.None, vm, null)!.CanExecute(null).Should().BeFalse();
        vm.StopBusyCommand.Execute(null);

        release.SetResult();
        await save;
        vm.StatusMessage.Should().Be("Package saved", "a Stop pressed while the file is replaced does nothing");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task SaveAs_Stopped_KeepsTheOldPackageOpenAndUsable()
    {
        var path = await CreatePackageFileAsync(2);
        var newPath = Path.Combine(_tempDir, "new.package");
        var vm = await OpenAsync(path);
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        vm.ToggleDeletedCommand.Execute(null);
        _dialogs.SavePaths.Enqueue(newPath);
        vm.SaveStartingForTesting = _ =>
        {
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.SaveAsCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Save stopped. new.package was not changed.");
        File.Exists(newPath).Should().BeFalse();
        Directory.GetFiles(_tempDir).Should().HaveCount(1, "no temporary file is left");
        vm.HasOpenPackage.Should().BeTrue();
        vm.PackagePath.Should().Be(path);
        vm.Resources.Should().HaveCount(2);
        vm.IsPackageDirty.Should().BeTrue();

        vm.SaveStartingForTesting = null;
        await vm.SaveCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Package saved");
        vm.Resources.Should().ContainSingle();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task SaveCopyAs_OnTheOpenPackage_IsRefusedAndWritesNothing()
    {
        var path = await CreatePackageFileAsync(2);
        var bytes = await File.ReadAllBytesAsync(path);
        await using (var vm = await OpenAsync(path))
        {
            // This spelling has the same full path as the open file, so the test holds the text for Same. The tests
            // of FileIdentity cover how Compare decides.
            _dialogs.SavePaths.Enqueue(Path.Combine(_tempDir, ".", Path.GetFileName(path)));

            await vm.SaveCopyAsCommand.ExecuteAsync(null);

            vm.StatusMessage.Should().Be("A copy cannot replace the open package; use Save to save it in place.");
        }

        // Read the file after the package is closed: Windows does not share a file that the package holds open.
        (await File.ReadAllBytesAsync(path)).Should().Equal(bytes);
        Directory.GetFiles(_tempDir).Should().HaveCount(1, "no temporary file is left");
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task SaveCopyAs_CannotTellIfOpenPackage_RefusesWithItsOwnText()
    {
        // GitHub issue 212: Unknown is not Same, so the text must not claim that the copy replaces the package.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "folder permissions are set with Unix file modes");
        var folder = Path.Combine(_tempDir, "locked");
        Directory.CreateDirectory(folder);
        var upper = await CreatePackageFileAsync(2, Path.Combine("locked", "A.package"));
        var lower = Path.Combine(folder, "a.package");
        await File.WriteAllBytesAsync(lower, [1, 2, 3]);
        var upperBytes = await File.ReadAllBytesAsync(upper);
        Assert.SkipWhen(upperBytes.Length == 3, "temp directory is on a case-insensitive file system");
        // Disposed at the end of the method, after the finally block below gives the folder its mode back.
        await using var vm = await OpenAsync(upper);
        _dialogs.SavePaths.Enqueue(lower);

        // Search (execute) but no read permission: the folder that decides the two spellings cannot be listed.
        File.SetUnixFileMode(folder, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            FileSystemTestSetups.SkipUnlessUnlistable(folder);

            await vm.SaveCopyAsCommand.ExecuteAsync(null);

            vm.StatusMessage.Should().Be("Cannot tell whether a.package is the open package; choose another file.");
            (await File.ReadAllBytesAsync(upper)).Should().Equal(upperBytes);
            (await File.ReadAllBytesAsync(lower)).Should().Equal(1, 2, 3);
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        // No temporary file is left in the folder.
        Directory.GetFiles(folder).Should().BeEquivalentTo([upper, lower]);
    }

    [Fact]
    public async Task SaveCopyAs_PathOverTheLinkLimit_RefusesWithItsOwnText()
    {
        // GitHub issue 212: this cause of Unknown does not depend on the operating system, so the branch also runs on
        // Windows and macOS.
        var path = await CreatePackageFileAsync(2);
        var bytes = await File.ReadAllBytesAsync(path);
        FileSystemTestSetups.CreateFolderLinkOrSkip(Path.Combine(_tempDir, "L"), _tempDir);

        var over = FileSystemTestSetups.PathOverLinkLimit(_tempDir, "L", "copy.package");
        await using (var vm = await OpenAsync(path))
        {
            _dialogs.SavePaths.Enqueue(over);

            await vm.SaveCopyAsCommand.ExecuteAsync(null);

            vm.StatusMessage.Should().Be("Cannot tell whether copy.package is the open package; choose another file.");
        }

        // Read after the package is closed: Windows does not share a file that the package holds open.
        (await File.ReadAllBytesAsync(path)).Should().Equal(bytes);
        // "L" is a folder link, so it is not in GetFiles.
        Directory.GetFiles(_tempDir).Should().BeEquivalentTo([path]);
        File.Exists(Path.Combine(_tempDir, "copy.package")).Should().BeFalse();
    }

    [Fact]
    public async Task SaveCopyAs_Stopped_WritesNothing()
    {
        var path = await CreatePackageFileAsync(2);
        var copyPath = Path.Combine(_tempDir, "copy.package");
        var vm = await OpenAsync(path);
        _dialogs.SavePaths.Enqueue(copyPath);
        vm.SaveStartingForTesting = _ =>
        {
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.SaveCopyAsCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Save stopped. copy.package was not changed.");
        File.Exists(copyPath).Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task NestedSave_RunsAsAPhaseOfTheHolder_ThenTheBatchProgressComesBack()
    {
        // An import with auto-save holds the busy state and saves inside it. This checks the API it uses.
        var path = await CreatePackageFileAsync(2);
        var vm = await OpenAsync(path);
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        vm.ToggleDeletedCommand.Execute(null);

        using var busy = vm.TryBeginBusy("Importing", "packages")!;
        busy.Report(1, 3);

        var sawSaving = false;
        vm.SaveStartingForTesting = async progress =>
        {
            sawSaving = true;
            vm.IsSaving.Should().BeTrue();
            vm.IsBusy.Should().BeTrue();
            vm.StatusMessage.Should().Be("Saving test.package...");
            progress.Report(new PackageSaveProgress(PackageSavePhase.WritingResources, 1, 2));
            vm.ProgressText.Should().Be("1 / 2 resources");

            // A report of the batch while its save runs does not replace the save's progress.
            busy.Report(1, 3);
            vm.ProgressText.Should().Be("1 / 2 resources");

            // Another save, without the holder, is refused.
            await vm.SaveCommand.ExecuteAsync(null);
            vm.StatusMessage.Should().Be("Saving test.package... Wait for the save to finish.");
        };

        (await vm.SaveCurrentPackageAsync(busy)).Should().BeTrue();

        sawSaving.Should().BeTrue();
        vm.IsSaving.Should().BeFalse();
        vm.IsBusy.Should().BeTrue("the batch still holds the state");
        vm.CanStopBusy.Should().BeTrue();
        vm.ProgressText.Should().Be("Importing: 1 of 3 packages");
        vm.StatusMessage.Should().Be("Package saved");
        vm.IsPackageDirty.Should().BeFalse();
        busy.IsStopRequested.Should().BeFalse();

        busy.Dispose();
        vm.IsBusy.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task NestedSave_Stopped_CancelsTheSaveAndTheBatch()
    {
        var path = await CreatePackageFileAsync(2);
        var before = await File.ReadAllBytesAsync(path);
        var vm = await OpenAsync(path);
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        vm.ToggleDeletedCommand.Execute(null);

        using var busy = vm.TryBeginBusy("Importing", "packages")!;
        busy.Report(1, 3);
        vm.SaveStartingForTesting = _ =>
        {
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        (await vm.SaveCurrentPackageAsync(busy)).Should().BeFalse();

        busy.IsStopRequested.Should().BeTrue("the batch sees the stop and ends after its save");
        vm.IsSaving.Should().BeFalse();
        vm.IsBusy.Should().BeTrue();
        vm.StatusMessage.Should().Be("Save stopped. test.package was not changed.");
        (await ReadOpenFileAsync(path)).Should().Equal(before);
        (await busy.ContinueAsync(1)).Should().BeFalse();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// Waits until the helper asks for its result. A helper that ended before that (it could not start, or the read
    /// of the resource failed) fails the test at once with its status message, not after the timeout.
    /// </summary>
    private static Task WaitUntilTheHelperRunsAsync(MainWindowViewModel vm, GatedHelperClipboard clipboard,
        Task helper) => clipboard.WaitUntilTheHelperRunsAsync(helper, () => vm.StatusMessage);

    [Fact]
    public async Task HelperCommit_ResourceReKeyedAndSavedWhileTheHelperRan_CommitsToTheNewKey()
    {
        // A save replaces every entry of the package, so the entry captured before the helper ran is then no longer
        // part of it and keeps the old key. A re-key after the save changes the new entry only. Before the fix the
        // commit used the key of the captured entry: the changed data went in as a new resource with the old key,
        // and the re-keyed resource kept its old data. (A re-key before the save changes the captured entry itself,
        // so that order never showed the defect.)
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clipboard = new GatedHelperClipboard(result.Task);
        vm.Clipboard = clipboard;
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        var oldKey = vm.Resources[0].Key;
        var newKey = new ResourceKey(oldKey.ResourceType, 0, 0x9999);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var helper = vm.ExecuteHelperAsync(new HelperInstance(
            new HelperDefinition { Id = "test", Label = "Test helper", Command = "sh", Arguments = "-c \"exit 0\"" },
            oldKey.ResourceType, 0, 1));
        await WaitUntilTheHelperRunsAsync(vm, clipboard, helper);

        _ops.OnResourceDetails = d =>
        {
            d.SetKey(newKey);
            return true;
        };
        vm.ToggleCompressedCommand.Execute(null); // a change, so that the save writes the file and reads the index again
        var entryBeforeSave = vm.Resources[0].Entry;
        await vm.SaveCommand.ExecuteAsync(null);
        vm.Resources[0].Entry.Should().NotBeSameAs(entryBeforeSave, "the save replaced the entry that the helper captured");
        await vm.ResourceDetailsCommand.ExecuteAsync(null);
        vm.Resources.Should().ContainSingle().Which.Key.Should().Be(newKey);
        result.SetResult([9, 9]);
        await helper.WaitAsync(TimeSpan.FromSeconds(30));
        await vm.PendingSelectionTask;

        vm.StatusMessage.Should().Be("Resource updated by Test helper");
        vm.Resources.Should().OnlyContain(r => r.Key == newKey, "no resource with the old key was added");
        vm.Resources.Count(r => !r.IsDeleted).Should().Be(1);
        await vm.SaveCommand.ExecuteAsync(null);
        await using var saved = await DbpfPackage.OpenAsync(path);
        var entry = saved.Resources.Should().ContainSingle().Subject;
        entry.Key.Should().Be(newKey);
        (await saved.GetResourceDataAsync(entry)).ToArray().Should().Equal(9, 9);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task HelperCommit_ResourceMarkedDeletedWhileTheHelperRan_ReplacesTheDataOfTheMarkedEntry()
    {
        // Issue #168: the mark is a toggle, and the row and the entry stay until the next save. The commit changes
        // the marked entry in place, the entry keeps its mark, and the status says so. Before the fix the commit
        // was refused as if the resource were gone.
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clipboard = new GatedHelperClipboard(result.Task);
        vm.Clipboard = clipboard;
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        var key = vm.Resources[0].Key;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var helper = vm.ExecuteHelperAsync(new HelperInstance(
            new HelperDefinition { Id = "test", Label = "Test helper", Command = "sh", Arguments = "-c \"exit 0\"" },
            key.ResourceType, 0, 1));
        await WaitUntilTheHelperRunsAsync(vm, clipboard, helper);

        vm.ToggleDeletedCommand.Execute(null);
        vm.Resources.Should().ContainSingle().Which.IsDeleted.Should().BeTrue();
        result.SetResult([9, 9]);
        await helper.WaitAsync(TimeSpan.FromSeconds(30));

        vm.StatusMessage.Should().Be("Resource updated by Test helper. The resource is marked deleted: restore it, "
            + "or the next save drops the change");
        vm.Resources.Should().ContainSingle("the deleted resource was not added again").Which.IsDeleted.Should().BeTrue();
        _fileSystem.WrittenFiles.Values.Where(f => f.AsSpan().SequenceEqual(new byte[] { 9, 9 }))
            .Should().BeEmpty("the edit was applied, so no copy is kept");
        vm.IsPackageDirty.Should().BeTrue();

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        await using var saved = await DbpfPackage.OpenAsync(path);
        var entry = saved.Resources.Should().ContainSingle().Subject;
        entry.Key.Should().Be(key);
        (await saved.GetResourceDataAsync(entry)).ToArray().Should().Equal(9, 9);
    }

    [Fact]
    public async Task HelperCommit_WhileABatchHoldsTheState_WaitsUntilTheBatchEnds_ThenCommits()
    {
        // An external helper or editor runs for minutes and does not hold the busy state. Before the fix its commit
        // waited only for a save, so it changed the package while a batch held the state.
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.Clipboard = new GatedHelperClipboard(result.Task);
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        var key = vm.Resources[0].Key;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.WaitingForBusyForTesting = () => waiting.TrySetResult();
        var helper = vm.ExecuteHelperAsync(new HelperInstance(
            new HelperDefinition { Id = "test", Label = "Test helper", Command = "sh", Arguments = "-c \"exit 0\"" },
            key.ResourceType, 0, 1));

        var busy = vm.TryBeginBusy("Importing", "packages")!;
        busy.Report(1, 3);
        result.SetResult([9, 9]);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.CommitPrompts.Should().ContainSingle("the user answered Commit");
        helper.IsCompleted.Should().BeFalse("the commit waits for the batch");
        vm.Resources.Should().ContainSingle("the package is not changed while the batch holds the state");
        vm.IsPackageDirty.Should().BeFalse();

        busy.Dispose();
        await helper.WaitAsync(TimeSpan.FromSeconds(30));

        vm.Resources.Should().HaveCount(2, "the commit replaced the resource after the batch (legacy NewResource Replace)");
        vm.Resources.Count(r => r.IsDeleted).Should().Be(1);
        vm.StatusMessage.Should().Be("Resource updated by Test helper");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task HelperCommit_AnotherPackageWasOpenedWhileTheHelperRan_DoesNotAskAndDoesNotCommit()
    {
        // The helper runs outside the busy state, so the user can open another package before it ends. Before the
        // fix the commit only checked that a package was open, and the data of the first package replaced the
        // resource with the same key in the second one.
        var path = await CreatePackageFileAsync(1);
        var otherPath = await CreatePackageFileAsync(1, "other.package");
        _clock.UtcNow = new DateTimeOffset(2031, 2, 3, 4, 5, 6, 7, TimeSpan.Zero);
        var vm = await OpenAsync(path);
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clipboard = new GatedHelperClipboard(result.Task);
        vm.Clipboard = clipboard;
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        var key = vm.Resources[0].Key;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var helper = vm.ExecuteHelperAsync(new HelperInstance(
            new HelperDefinition { Id = "test", Label = "Test helper", Command = "sh", Arguments = "-c \"exit 0\"" },
            key.ResourceType, 0, 1));

        // The helper first reads the resource from the package. Wait until that read is done and the helper "runs",
        // so that the open below does not race with it.
        await WaitUntilTheHelperRunsAsync(vm, clipboard, helper);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        vm.PackagePath.Should().Be(otherPath);
        vm.Resources.Should().ContainSingle().Which.Key.Should().Be(key, "both packages hold the same key");
        result.SetResult([9, 9]);
        await helper.WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.CommitPrompts.Should().BeEmpty("there is nothing to commit to");
        vm.Resources.Should().ContainSingle("the other package is not changed");
        vm.IsPackageDirty.Should().BeFalse();
        var kept = _fileSystem.SingleFileWith([9, 9]);
        kept.Should().EndWith(ExtList.GetExtension(key.ResourceType),
            "the copy has the extension of the type, as the file of a helper, so that the same program opens it");
        Path.GetFileName(kept).Should().StartWith($"{ExternalEditFile.Stem(key)}_20310203-040506-007Z_",
            "the time in the name is that of the clock of the view model");
        vm.StatusMessage.Should().Be(
            $"Test helper changes not committed: the package is no longer open. The edited data was kept: {kept}. {ExternalEditFolder.KeptFileHint}");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Helper_ReturnedTheDataThatItReceived_EndsWithNoChanges_AndKeepsNoCopy()
    {
        // Issue #179: a clipboard helper, or a file helper that ignores the write time, returns data also when it
        // changed nothing. Such data is no edit: the run ends as one with no changes, and no copy is kept. Before
        // the fix this run kept a file and said "The edited data was kept".
        var path = await CreatePackageFileAsync(1);
        var otherPath = await CreatePackageFileAsync(1, "other.package");
        var vm = await OpenAsync(path);
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clipboard = new GatedHelperClipboard(result.Task);
        vm.Clipboard = clipboard;
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        var key = vm.Resources[0].Key;
        var helper = vm.ExecuteHelperAsync(new HelperInstance(
            new HelperDefinition { Id = "test", Label = "Test helper", Command = "sh", Arguments = "-c \"exit 0\"" },
            key.ResourceType, 0, 1));
        await WaitUntilTheHelperRunsAsync(vm, clipboard, helper);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        var filesBefore = _fileSystem.WrittenFiles.Keys.ToList();

        // The data of the resource, as CreatePackageFileAsync writes it.
        result.SetResult([0, 1]);
        await helper.WaitAsync(TimeSpan.FromSeconds(30));

        _fileSystem.WrittenFiles.Keys.Should().BeEquivalentTo(filesBefore, "no copy is written");
        vm.StatusMessage.Should().Be("Test helper completed (no changes)");
        await vm.DisposeAsync();
    }

    /// <summary>
    /// A clipboard for a helper whose process really stays open until the test completes <paramref name="result"/>
    /// (issue #358: a helper that is being started is not open, and the close of the window refuses it with no
    /// question). <paramref name="arguments"/> are the arguments of the helper for the command <c>sh</c>. The files
    /// of the gate are in the folder of the test, which the end of the test removes.
    /// </summary>
    private GatedHelperClipboard OpenProgramClipboard(TaskCompletionSource<byte[]?> result, out string arguments)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var gate = Path.Combine(_tempDir, "gate-" + Guid.NewGuid().ToString("N"));
        _gates.Add(gate);
        arguments = GatedHelperClipboard.WaitForGateArguments(gate);
        return GatedHelperClipboard.ForOpenProgram(result.Task, gate);
    }

    /// <summary>The files that open helper programs wait for; <see cref="Dispose"/> makes them, so that no process stays.</summary>
    private readonly List<string> _gates = [];

    /// <summary>Waits until the helper program is open (it is no longer being started).</summary>
    private static async Task WaitForOpenProgramAsync(MainWindowViewModel vm)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (vm.ExternalProgramsRunningForTesting != 1)
        {
            if (DateTime.UtcNow > until) throw new TimeoutException($"The helper program is not open; status: {vm.StatusMessage}");
            await Task.Delay(10);
        }
    }

    /// <summary>
    /// Opens a package, makes an unsaved change and starts a helper on its resource that waits for
    /// <paramref name="result"/>.
    /// </summary>
    private async Task<(MainWindowViewModel Vm, string Path, Task Helper)> StartHelperOnDirtyPackageAsync(
        TaskCompletionSource<byte[]?> result, bool programStaysOpen = false)
    {
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        var arguments = "-c \"exit 0\"";
        var clipboard = programStaysOpen ? OpenProgramClipboard(result, out arguments) : new GatedHelperClipboard(result.Task);
        vm.Clipboard = clipboard;
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        vm.ToggleCompressedCommand.Execute(null); // an unsaved change: the close asks to save
        vm.IsPackageDirty.Should().BeTrue();
        var helper = vm.ExecuteHelperAsync(new HelperInstance(
            new HelperDefinition
            {
                Id = "test",
                Label = "Test helper",
                Command = "sh",
                Arguments = arguments
            },
            vm.Resources[0].Key.ResourceType, 0, 1));
        await WaitUntilTheHelperRunsAsync(vm, clipboard, helper);
        if (programStaysOpen) await WaitForOpenProgramAsync(vm);
        return (vm, path, helper);
    }

    /// <summary>The name of the first resource as the close and its question give it.</summary>
    private static string ResourceName(MainWindowViewModel vm)
    {
        var item = vm.Resources[0];
        return !string.IsNullOrEmpty(item.ShownName)
            ? item.ShownName
            : $"TGI {item.Key.ResourceType:X8}-{item.Key.ResourceGroup:X8}-{item.Key.Instance:X16}";
    }

    [Fact]
    public async Task CloseWindow_HelperIsBeingStarted_TheCloseIsRefusedWithNoQuestion_AndTheCloseAfterTheHelperEndsWorks()
    {
        // Issue #358: the helper waits at the clipboard before its program starts, which is the start phase. The
        // program is not open then, so the question would name a program that is not open.
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clipboard = new GatedHelperClipboard(result.Task);
        vm.Clipboard = clipboard;
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        var helper = vm.ExecuteHelperAsync(new HelperInstance(
            new HelperDefinition { Id = "test", Label = "Test helper", Command = "sh", Arguments = "-c \"exit 0\"" },
            vm.Resources[0].Key.ResourceType, 0, 1));
        await WaitUntilTheHelperRunsAsync(vm, clipboard, helper);
        vm.ExternalProgramsStartingForTesting.Should().Be(1);
        vm.ExternalProgramsRunningForTesting.Should().Be(0);

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse("the helper is being started");
        _ops.Choices.Should().BeEmpty();
        vm.StatusMessage.Should().Be(
            $"The window stays open. An external program is being started: Test helper for {ResourceName(vm)}. Try again.");

        result.SetResult([0, 1]);
        await helper.WaitAsync(TimeSpan.FromSeconds(30));
        vm.ExternalProgramsStartingForTesting.Should().Be(0);
        (await vm.PrepareWindowCloseAsync()).Should().BeTrue("the helper ended and nothing else is open");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task CloseWindow_ReadOnlyHelperIsBeingStarted_TheCloseIsNotRefused()
    {
        // Issue #358: a read-only helper cannot return an edit, so its start does not stop the close, as the close
        // asks nothing about its open program.
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clipboard = new GatedHelperClipboard(result.Task);
        vm.Clipboard = clipboard;
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        var helper = vm.ExecuteHelperAsync(new HelperInstance(
            new HelperDefinition
            {
                Id = "test",
                Label = "Test helper",
                Command = "sh",
                Arguments = "-c \"exit 0\"",
                IsReadOnly = true
            },
            vm.Resources[0].Key.ResourceType, 0, 1));
        await WaitUntilTheHelperRunsAsync(vm, clipboard, helper);
        vm.ExternalProgramsStartingForTesting.Should().Be(0, "a read-only helper is not counted");

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeTrue("nothing is open that can return an edit");
        _ops.Choices.Should().BeEmpty();

        result.SetResult([0, 1]);
        await helper.WaitAsync(TimeSpan.FromSeconds(30));
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task CloseWindow_HelperCommitsAfterTheSaveOfTheClose_TheWindowStaysOpen_AndTheNextCloseSavesTheCommit()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        // Issue #160, case 2: the user closes the window and answers Save. The helper ends during that save and the
        // user commits; the commit waits for the save and is applied after it. Before the fix the window then
        // closed with no second prompt: the status bar said the resource was updated, but the file did not have it.
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (vm, path, helper) = await StartHelperOnDirtyPackageAsync(result, programStaysOpen: true);
        // The helper program is open, so the close asks first (issue #324).
        _ops.ChoiceAnswer = MainWindowViewModel.CloseAnywayAnswer;
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.WaitingForBusyForTesting = () => waiting.TrySetResult();
        vm.SaveStartingForTesting = async _ =>
        {
            result.SetResult([9, 9]);
            await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30)); // the user committed; the commit waits
        };

        // The commit is applied after the save, at the latest while the settings are saved (the last await).
        vm.SaveSettingsAsync = () => helper;
        var canClose = await vm.PrepareWindowCloseAsync();
        await helper.WaitAsync(TimeSpan.FromSeconds(30));
        vm.SaveStartingForTesting = null;
        vm.WaitingForBusyForTesting = null;
        vm.SaveSettingsAsync = MainWindowViewModel.NoSettingsSave;

        canClose.Should().BeFalse("the commit came after the save of the close, and closing now would lose it");
        vm.IsPackageDirty.Should().BeTrue("the commit is not saved yet");

        // The close refuses either because the commit is still pending at its end, or because it was applied
        // during its awaits; which one depends on when the commit runs. The next close asks again.
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        (await vm.PrepareWindowCloseAsync()).Should().BeTrue();
        _dialogs.SavePromptCount.Should().Be(2, "the second close asks again");
        await using (var saved = await DbpfPackage.OpenAsync(path))
        {
            var entry = saved.Resources.Should().ContainSingle().Subject;
            (await saved.GetResourceDataAsync(entry)).ToArray().Should().Equal(9, 9);
        }
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task CloseWindow_HelperCommitsWhileTheSettingsAreSaved_TheWindowStaysOpen()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        // The package has no unsaved changes, so the close does not ask. The helper ends and its commit is applied
        // during the last await of the close (the save of the settings). Before the fix the window then closed with
        // the commit unsaved and no prompt.
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clipboard = OpenProgramClipboard(result, out var arguments);
        vm.Clipboard = clipboard;
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        var helper = vm.ExecuteHelperAsync(new HelperInstance(
            new HelperDefinition { Id = "test", Label = "Test helper", Command = "sh", Arguments = arguments },
            vm.Resources[0].Key.ResourceType, 0, 1));
        await WaitUntilTheHelperRunsAsync(vm, clipboard, helper);
        await WaitForOpenProgramAsync(vm);
        // The helper program is open, so the close asks first (issue #324).
        _ops.ChoiceAnswer = MainWindowViewModel.CloseAnywayAnswer;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        vm.SaveSettingsAsync = async () =>
        {
            result.SetResult([9, 9]);
            await helper.WaitAsync(TimeSpan.FromSeconds(30));
        };

        var canClose = await vm.PrepareWindowCloseAsync();
        vm.SaveSettingsAsync = MainWindowViewModel.NoSettingsSave;

        canClose.Should().BeFalse("the commit is not saved");
        _dialogs.SavePromptCount.Should().Be(0);
        vm.IsPackageDirty.Should().BeTrue();
        vm.StatusMessage.Should().Be(
            "The package changed while it was being closed. Try again: the new changes are not saved.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task CloseWindow_CommitPromptStillOpenAfterTheSaveOfTheClose_TheWindowStaysOpen()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        // Issue #160, case 2 with the commit prompt still open when the close has saved: before the fix the window
        // closed under the prompt, and the answer then went to a package that was already gone.
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (vm, _, helper) = await StartHelperOnDirtyPackageAsync(result, programStaysOpen: true);
        // The helper program is open, so the close asks first (issue #324).
        _ops.ChoiceAnswer = MainWindowViewModel.CloseAnywayAnswer;
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            shown.TrySetResult();
            await answer.Task;
        };
        vm.SaveStartingForTesting = async _ =>
        {
            result.SetResult([9, 9]);
            await shown.Task.WaitAsync(TimeSpan.FromSeconds(30));
        };

        var canClose = await vm.PrepareWindowCloseAsync();
        vm.SaveStartingForTesting = null;

        canClose.Should().BeFalse("a commit prompt is open");
        vm.StatusMessage.Should().Be(
            "Changes from an external program are not applied yet. Answer the commit prompt or wait, then try again.");
        helper.IsCompleted.Should().BeFalse();

        answer.SetResult();
        await helper.WaitAsync(TimeSpan.FromSeconds(30));
        vm.StatusMessage.Should().Be("Resource updated by Test helper");
        vm.IsPackageDirty.Should().BeTrue("the next close asks to save the commit");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ClosePackage_DontSaveWhileACommitPromptIsOpen_TheUnsavedChangesKeepTheirPrompt()
    {
        // The helper ends while the save prompt of the close is open, and its commit prompt opens. The user answers
        // "Don't save". The close is refused because the commit is pending, so the package stays open: its unsaved
        // changes must still be marked, or the next close loses them with no prompt.
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (vm, _, helper) = await StartHelperOnDirtyPackageAsync(result);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);
        var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            shown.TrySetResult();
            await answer.Task;
        };
        _dialogs.WhileSavePromptIsShown = async () =>
        {
            result.SetResult([9, 9]);
            await shown.Task.WaitAsync(TimeSpan.FromSeconds(30));
        };

        var canClose = await vm.ConfirmClosePackageAsync();

        canClose.Should().BeFalse("a commit prompt is open");
        vm.IsPackageDirty.Should().BeTrue("the package stays open with the changes that were not saved");

        answer.SetResult();
        await helper.WaitAsync(TimeSpan.FromSeconds(30));
        vm.IsPackageDirty.Should().BeTrue("the user did not commit, and the earlier changes are still not saved");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ClosePackage_HelperCommitsWhileTheSavePromptIsOpen_DontSave_ThePackageStaysOpen()
    {
        // The save prompt of the close is open for the changes the package has then. The helper ends and the user
        // commits; nothing holds the busy state, so the commit is applied at once. "Don't save" was not asked for
        // that commit: before the fix the package closed and the commit was lost with no prompt (only the window
        // close refused).
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (vm, path, helper) = await StartHelperOnDirtyPackageAsync(result);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.WhileSavePromptIsShown = async () =>
        {
            result.SetResult([9, 9]);
            await helper.WaitAsync(TimeSpan.FromSeconds(30));
        };

        await vm.ClosePackageCommand.ExecuteAsync(null);
        _dialogs.WhileSavePromptIsShown = null;

        vm.PackagePath.Should().Be(path, "the close is refused: the answer did not cover the commit");
        vm.IsPackageDirty.Should().BeTrue();
        vm.StatusMessage.Should().Be(
            "The package changed while it was being closed. Try again: the new changes are not saved.");

        // The next close asks again, and the user now answers for the commit too.
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        await vm.ClosePackageCommand.ExecuteAsync(null);
        _dialogs.SavePromptCount.Should().Be(2);
        vm.PackagePath.Should().BeNullOrEmpty("the user declined to save with the commit in the package");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ClosePackage_Save_HelperCommitsAfterTheSave_ThePackageStaysOpen_AndTheNextCloseSavesTheCommit()
    {
        // The user closes the package and answers Save. The helper ends during the save and the user commits; the
        // commit waits for the save and is applied after it, before the close continues (the test hook holds the
        // close until then; in the app the close continues first and refuses for the pending commit). The save
        // does not have the commit, so the package must stay open.
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (vm, path, helper) = await StartHelperOnDirtyPackageAsync(result);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.WaitingForBusyForTesting = () => waiting.TrySetResult();
        vm.SaveStartingForTesting = async _ =>
        {
            result.SetResult([9, 9]);
            await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30)); // the user committed; the commit waits
        };
        vm.PackageSavedByCloseForTesting = () => helper.WaitAsync(TimeSpan.FromSeconds(30));

        await vm.ClosePackageCommand.ExecuteAsync(null);
        vm.SaveStartingForTesting = null;
        vm.WaitingForBusyForTesting = null;
        vm.PackageSavedByCloseForTesting = null;

        vm.PackagePath.Should().Be(path, "the save of the close does not have the commit");
        vm.IsPackageDirty.Should().BeTrue();
        vm.StatusMessage.Should().Be(
            "The package changed while it was being closed. Try again: the new changes are not saved.");

        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        await vm.ClosePackageCommand.ExecuteAsync(null);
        _dialogs.SavePromptCount.Should().Be(2, "the second close asks again");
        vm.PackagePath.Should().BeNullOrEmpty();
        await using (var saved = await DbpfPackage.OpenAsync(path))
        {
            var entry = saved.Resources.Should().ContainSingle().Subject;
            (await saved.GetResourceDataAsync(entry)).ToArray().Should().Equal(9, 9);
        }
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task CloseWindow_HelperCommitsWhileTheSavePromptIsOpen_Save_TheWindowClosesWithTheCommitSaved()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        // A commit that is applied before the save of the close starts is in that save: the close is not refused.
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (vm, path, helper) = await StartHelperOnDirtyPackageAsync(result, programStaysOpen: true);
        // The helper program is open, so the close asks first (issue #324).
        _ops.ChoiceAnswer = MainWindowViewModel.CloseAnywayAnswer;
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.WhileSavePromptIsShown = async () =>
        {
            result.SetResult([9, 9]);
            await helper.WaitAsync(TimeSpan.FromSeconds(30));
        };

        var canClose = await vm.PrepareWindowCloseAsync();
        _dialogs.WhileSavePromptIsShown = null;

        canClose.Should().BeTrue("the save of the close has the commit");
        _dialogs.SavePromptCount.Should().Be(1);
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
        await using var saved = await DbpfPackage.OpenAsync(path);
        var entry = saved.Resources.Should().ContainSingle().Subject;
        (await saved.GetResourceDataAsync(entry)).ToArray().Should().Equal(9, 9);
    }

    [Fact]
    public async Task CloseWindow_WhileTheResultOfAHelperThatEndedIsRead_TheCloseIsRefused()
    {
        // The helper program ended, and its result is read from the clipboard. From the exit of the program the
        // changes are only in memory: a window close during the read must be refused, or they are lost.
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        bool? canClose = null;
        vm.Clipboard = new FakeClipboardService
        {
            OnGetHelperData = async () =>
            {
                canClose = await vm.PrepareWindowCloseAsync();
                return [9, 9];
            }
        };
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await vm.ExecuteHelperAsync(new HelperInstance(
            new HelperDefinition { Id = "test", Label = "Test helper", Command = "sh", Arguments = "-c \"exit 0\"" },
            vm.Resources[0].Key.ResourceType, 0, 1));

        canClose.Should().BeFalse("the helper ended and its changes are not applied yet");
        vm.StatusMessage.Should().Be("Resource updated by Test helper");
        vm.IsPackageDirty.Should().BeTrue("the commit went into the package, which is still open");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Helper_ReadOfItsChangedFileFails_TheStatusGivesTheKeptFile()
    {
        ShellHelperTests.SkipUnlessReadCanBeBlocked();

        // The helper changed its file and ended, and the read of the file fails. The file is the only copy of the
        // changes: it is kept, and the status says where (as for the text and the hex editor).
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;

        try
        {
            await vm.ExecuteHelperAsync(UnreadableFileHelper(vm, ShellHelperTests.ChangeAndBlockRead, ignoreTs: false));

            const string Marker = ". The edited data was kept: ";
            vm.StatusMessage.Should().StartWith("Helper error: ").And.Contain(Marker);
            vm.StatusMessage.Should().EndWith($". {ExternalEditFolder.KeptFileHint}");
            var kept = vm.StatusMessage[(vm.StatusMessage.IndexOf(Marker, StringComparison.Ordinal) + Marker.Length)..^(ExternalEditFolder.KeptFileHint.Length + 2)];
            File.Exists(kept).Should().BeTrue("the status must give a file that exists");
            vm.IsPackageDirty.Should().BeFalse("nothing was applied");
            (await vm.PrepareWindowCloseAsync()).Should().BeTrue("the edit is not pending any more");
        }
        finally
        {
            DeleteUnreadableHelperFiles(vm);
            await vm.DisposeAsync();
        }
    }

    [Fact]
    public async Task Helper_IgnoresWriteTime_ReadOfItsFileFails_TheStatusSaysThatTheFileCanHoldChanges()
    {
        ShellHelperTests.SkipUnlessReadCanBeBlocked();

        // The write time did not change, so the file is not known to hold an edit: the status does not call it one.
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;

        try
        {
            await vm.ExecuteHelperAsync(UnreadableFileHelper(vm, ShellHelperTests.BlockRead, ignoreTs: true));

            const string Marker = ". The file of the helper was kept, because it can hold changes: ";
            vm.StatusMessage.Should().StartWith("Helper error: ").And.Contain(Marker);
            vm.StatusMessage.Should().EndWith($". {ExternalEditFolder.KeptFileHint}");
            var kept = vm.StatusMessage[(vm.StatusMessage.IndexOf(Marker, StringComparison.Ordinal) + Marker.Length)..^(ExternalEditFolder.KeptFileHint.Length + 2)];
            File.Exists(kept).Should().BeTrue("the status must give a file that exists");
        }
        finally
        {
            DeleteUnreadableHelperFiles(vm);
            await vm.DisposeAsync();
        }
    }

    /// <summary>
    /// Deletes the files that runs of <see cref="UnreadableFileHelper"/> left in the folder of kept edits, also after
    /// a failed assertion: such a file has no read permission, and nothing else removes it. Only these tests use
    /// the group and the instance of that helper, and the tests of one class do not run at the same time.
    /// </summary>
    private static void DeleteUnreadableHelperFiles(MainWindowViewModel vm)
    {
        var stem = ExternalEditFile.Stem(
            new ResourceKey(vm.Resources[0].Key.ResourceType, UnreadableHelperGroup, UnreadableHelperInstance));
        if (!Directory.Exists(TestAssemblySetup.EditsFolder)) return;
        foreach (var file in Directory.GetFiles(TestAssemblySetup.EditsFolder, stem + "_*")) File.Delete(file);
    }

    private const uint UnreadableHelperGroup = 0x7E57;
    private const ulong UnreadableHelperInstance = 0x160;

    private static HelperInstance UnreadableFileHelper(MainWindowViewModel vm, string arguments, bool ignoreTs) => new(
        new HelperDefinition
        {
            Id = "test",
            Label = "Test helper",
            Command = "sh",
            Arguments = arguments,
            IgnoreWriteTimestamp = ignoreTs
        },
        vm.Resources[0].Key.ResourceType, UnreadableHelperGroup, UnreadableHelperInstance);

    [Fact]
    public async Task OpenPackage_CommitPromptStillOpenAfterTheSaveOfTheClose_TheOpenIsRefused_AndTheCommitIsApplied()
    {
        // The open of another package closes the open one through the same prompt and save as the window close.
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (vm, path, helper) = await StartHelperOnDirtyPackageAsync(result);
        var otherPath = await CreatePackageFileAsync(1, "other.package");
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            shown.TrySetResult();
            await answer.Task;
        };
        vm.SaveStartingForTesting = async _ =>
        {
            result.SetResult([9, 9]);
            await shown.Task.WaitAsync(TimeSpan.FromSeconds(30));
        };

        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        vm.SaveStartingForTesting = null;

        vm.PackagePath.Should().Be(path, "the open is refused while a commit is pending");
        answer.SetResult();
        await helper.WaitAsync(TimeSpan.FromSeconds(30));
        vm.StatusMessage.Should().Be("Resource updated by Test helper");
        vm.IsPackageDirty.Should().BeTrue();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task HelperCommit_SaveAsWhileTheHelperRan_CommitsToTheSavedPackage_AndThePromptNamesTheEditedResource()
    {
        // Save As keeps the package session and clears the selection. Before the fix the commit read the selection
        // after the helper ended: the null selection threw, and the changes of the helper were lost.
        var path = await CreatePackageFileAsync(1);
        var saved = Path.Combine(_tempDir, "saved.package");
        var vm = await OpenAsync(path);
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clipboard = new GatedHelperClipboard(result.Task);
        vm.Clipboard = clipboard;
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        var key = vm.Resources[0].Key;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var helper = vm.ExecuteHelperAsync(new HelperInstance(
            new HelperDefinition { Id = "test", Label = "Test helper", Command = "sh", Arguments = "-c \"exit 0\"" },
            key.ResourceType, 0, 1));
        await WaitUntilTheHelperRunsAsync(vm, clipboard, helper);

        _dialogs.SavePaths.Enqueue(saved);
        await vm.SaveAsCommand.ExecuteAsync(null);
        vm.PackagePath.Should().Be(saved);
        vm.SelectedResource.Should().BeNull("Save As opens the saved package again and clears the selection");
        result.SetResult([9, 9]);
        await helper.WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.CommitPrompts.Should().ContainSingle().Which.Should().Be(
            $"TGI {key.ResourceType:X8}-{key.ResourceGroup:X8}-{key.Instance:X16}", "the prompt names the resource that was edited");
        vm.StatusMessage.Should().Be("Resource updated by Test helper");
        vm.Resources.Should().HaveCount(2, "the commit replaced the resource in the saved package");
        vm.Resources.Count(r => r.IsDeleted).Should().Be(1);
        vm.IsPackageDirty.Should().BeTrue();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ReplaceResource_PickerClosedWhileABatchHoldsTheState_WaitsUntilTheBatchEnds_ThenReplaces()
    {
        // The file picker does not block the window on every platform. After it, the replace finds its entry again
        // (ResolveEntryAfterAwaitAsync, also used by the hex editor commit), which now waits for any holder.
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;
        _fileSystem.SetupFile("/new.bin", [7, 7, 7]);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.ReplaceFileGate = gate.Task;
        _ops.ReplaceFiles.Enqueue("/new.bin");
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.WaitingForBusyForTesting = () => waiting.TrySetResult();
        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);

        var busy = vm.TryBeginBusy("Importing", "packages")!;
        gate.SetResult();
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30));

        replace.IsCompleted.Should().BeFalse("the replace waits for the batch");
        vm.IsPackageDirty.Should().BeFalse();

        busy.Dispose();
        await replace.WaitAsync(TimeSpan.FromSeconds(30));

        vm.IsPackageDirty.Should().BeTrue();
        vm.StatusMessage.Should().Be("Replaced with 3 bytes");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task WhileABatchHoldsTheState_NewResourceRefuses_AndASelectionChangeFromOutsideIsUndone()
    {
        var path = await CreatePackageFileAsync(2);
        var vm = await OpenAsync(path);
        vm.SelectedResource = vm.Resources[0];
        await vm.PendingSelectionTask;

        using (var busy = vm.TryBeginBusy("Importing", "packages")!)
        {
            busy.Report(1, 3);
            vm.NewResourceForOutsideChange(new ResourceKey(0x03B33DDF, 0, 0x9999), new byte[] { 1 }, ImportDuplicateHandling.Allow, compress: false, replacing: null)
                .Should().BeNull("only the holder may add resources");
            vm.StatusMessage.Should().Be("Importing 1 of 3. Wait, or press Stop.");

            vm.SelectedResource = vm.Resources[1];
            await vm.PendingSelectionTask;
            vm.SelectedResource.Should().BeSameAs(vm.Resources[0], "no resource is loaded from outside the holder");
        }

        vm.Resources.Should().HaveCount(2);
        vm.SelectedResource = vm.Resources[1];
        await vm.PendingSelectionTask;
        vm.SelectedResource.Should().BeSameAs(vm.Resources[1]);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task BeginPhase_WithNoCount_ClearsTheCountOfThePhaseBefore()
    {
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);

        using (var busy = vm.TryBeginBusy("Importing", "packages")!)
        {
            busy.Report(2, 3);
            vm.ProgressText.Should().Be("Importing: 2 of 3 packages");

            busy.BeginPhase("Cleaning up", "string tables", 0);

            vm.ProgressText.Should().BeEmpty();
            vm.IsProgressIndeterminate.Should().BeTrue();
            vm.ProgressValue.Should().Be(0);
        }
        await vm.DisposeAsync();
    }

    [Fact]
    public Task ContinueAsync_OnTheUiThread_YieldsToInputBeforeTheNextItem() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
    {
        // The real yield, with the dispatcher of the window: a key press or click that waits in the queue (here a
        // Stop posted with the priority of input) runs before the batch starts its next item.
        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => null)
        {
            ShellSettings = new AppSettings { AutoCheckForUpdates = false },
            ResourceOpsDialogs = new FakeResourceOpsDialogService(),
            BusyYieldInterval = TimeSpan.Zero
        };
        using var busy = vm.TryBeginBusy("Pasting", "resources")!;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => vm.StopBusyCommand.Execute(null),
            Avalonia.Threading.DispatcherPriority.Input);

        busy.ContinueAsync(0).AsTask().Result.Should().BeTrue("before the first item there is no yield, and Stop was not pressed yet");
        var next = busy.ContinueAsync(1).AsTask();
        next.IsCompleted.Should().BeFalse("the batch waits for its turn after the input");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        next.IsCompleted.Should().BeTrue();
        next.Result.Should().BeFalse("the Stop that waited in the queue ran during the yield");
    });

    /// <summary>
    /// The window sends a close request that comes while its close is at work to the view model (issue #170): the
    /// request is not dropped, it leads to the exit question after the quiet time, and a request while that question
    /// is open opens no second one. Here the close waits at its save question while an operation with no Stop holds
    /// the busy state.
    /// </summary>
    [Fact]
    public Task Window_CloseRequestWhileItsCloseIsAtWork_ReachesTheExitQuestionOneTime() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(async () =>
    {
        var dialogs = new FakeDialogService();
        var ops = new FakeResourceOpsDialogService();
        var clock = new ManualClock();
        var exits = 0;
        var vm = new MainWindowViewModel(new MockFileSystemService(), dialogs, _ => null)
        {
            ShellSettings = new AppSettings { AutoCheckForUpdates = false },
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ResourceOpsDialogs = ops,
            ExitProcess = () => exits++,
            Clock = clock,
        };
        await vm.NewPackageCommand.ExecuteAsync(null);
        vm.IsPackageDirty.Should().BeTrue("a new package has no file");
        var window = new MainWindow(vm);
        window.Show();
        MainWindowViewModel.BusyOperation? busy = null;
        try
        {
            dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);
            dialogs.WhileSavePromptIsShown = () =>
            {
                busy = vm.TryBeginBusy("Exporting", "resources")!;
                busy.CanStop = false;

                window.Close();
                vm.StatusMessage.Should().Be($"Exporting. Close the window after it ends. {NoStopHint}");
                ops.Choices.Should().BeEmpty();

                clock.PassQuietTime();
                ops.ChoiceAnswers.Enqueue(MainWindowViewModel.ExitAnywayAnswer);
                ops.WhileChoiceIsShown = () =>
                {
                    window.Close();
                    return Task.CompletedTask;
                };
                window.Close();
                return Task.CompletedTask;
            };

            window.Close();

            ops.Choices.Should().ContainSingle().Which.Title.Should().Be(MainWindowViewModel.ExitWhileBusyTitle);
            exits.Should().Be(1);
            window.IsVisible.Should().BeTrue("the save question was cancelled");
        }
        finally
        {
            busy?.Dispose();
            dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
            window.Close();
            await vm.DisposeAsync();
        }
    });

    /// <summary>
    /// The close of the window itself opens the exit question, and a further close request comes while it is open:
    /// it opens no second question (the defect of review round 4). The window stays open after "Keep waiting".
    /// </summary>
    [Fact]
    public Task Window_CloseRequestWhileTheExitQuestionOfTheCloseIsOpen_OpensNoSecondQuestion() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(async () =>
    {
        var ops = new FakeResourceOpsDialogService();
        var clock = new ManualClock();
        var exits = 0;
        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => null)
        {
            ShellSettings = new AppSettings { AutoCheckForUpdates = false },
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ResourceOpsDialogs = ops,
            ExitProcess = () => exits++,
            Clock = clock,
        };
        var window = new MainWindow(vm);
        window.Show();
        var busy = vm.TryBeginBusy("Exporting", "resources")!;
        busy.CanStop = false;
        try
        {
            window.Close();
            vm.StatusMessage.Should().Be($"Exporting. Close the window after it ends. {NoStopHint}");

            clock.PassQuietTime();
            ops.ChoiceAnswers.Enqueue(MainWindowViewModel.KeepWaitingAnswer);
            ops.WhileChoiceIsShown = () =>
            {
                window.Close();
                return Task.CompletedTask;
            };
            window.Close();

            ops.Choices.Should().ContainSingle();
            exits.Should().Be(0);
            window.IsVisible.Should().BeTrue();
            vm.StatusMessage.Should().Be($"Exporting. Close the window after it ends. {AskAgainHint}");
        }
        finally
        {
            busy.Dispose();
            window.Close();
            await vm.DisposeAsync();
        }
    });

    /// <summary>A question to exit that cannot be shown counts as "Keep waiting": no exception, no exit.</summary>
    [Fact]
    public async Task CloseWindow_TheExitQuestionFails_KeepsTheWindowOpenAndSaysWhy()
    {
        var (vm, exits) = await OpenWithExitCounterAsync(await CreatePackageFileAsync(1));
        var busy = vm.TryBeginBusy("Exporting", "resources")!;
        busy.CanStop = false;
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        _clock.PassQuietTime();
        _ops.ChoiceFailure = new InvalidOperationException("no owner window");

        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();

        exits().Should().Be(0);
        vm.StatusMessage.Should().Be(
            $"Exporting. Close the window after it ends. {AskAgainHint} (The question to exit failed: no owner window)");

        // The next request asks again.
        _ops.ChoiceAnswers.Enqueue(MainWindowViewModel.ExitAnywayAnswer);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        exits().Should().Be(1);
        busy.Dispose();
        await vm.DisposeAsync();
    }

    [Fact]
    public Task Window_WhileABatchIsBusy_ShowsProgressAndStop_AndDisablesTheContent() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
    {
        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => null)
        {
            // Its own settings: closing the window then does not write the user's settings file
            ShellSettings = new AppSettings { AutoCheckForUpdates = false },
            ResourceOpsDialogs = new FakeResourceOpsDialogService()
        };
        var window = new MainWindow(vm);
        window.Show();
        window.UpdateLayout();
        MainWindowViewModel.BusyOperation? busy = null;
        try
        {
            var panel = window.FindControl<StackPanel>("BusyProgressPanel")!;
            var stop = window.FindControl<Button>("StopBusyButton")!;
            var menu = window.FindControl<Menu>("MainMenu")!;
            var content = window.FindControl<Grid>("OuterLayoutGrid")!;
            panel.IsVisible.Should().BeFalse();
            content.IsEnabled.Should().BeTrue();

            busy = vm.TryBeginBusy("Duplicating", "resources")!;
            busy.Report(12, 40);
            window.UpdateLayout();

            panel.IsVisible.Should().BeTrue();
            stop.IsEffectivelyEnabled.Should().BeTrue();
            menu.IsEnabled.Should().BeTrue("the menu stays open during a batch; its commands are greyed out");
            content.IsEnabled.Should().BeFalse("the resource list and the editor are disabled as during a save");
            window.FindControl<Control>("ControlPanel")!.IsEnabled.Should().BeFalse();

            busy.CanStop = false;
            window.UpdateLayout();
            stop.IsEffectivelyEnabled.Should().BeFalse();

            busy.Dispose();
            window.UpdateLayout();
            panel.IsVisible.Should().BeFalse();
            content.IsEnabled.Should().BeTrue();
        }
        finally
        {
            // A failed assertion must not leave the state held: the window refuses to close while it is.
            busy?.Dispose();
            window.Close();
        }
    });

    /// <summary>
    /// Reads a file that the view model holds open. On Windows the open package denies a plain read, so the read
    /// shares the file for reading and writing.
    /// </summary>
    private static async Task<byte[]> ReadOpenFileAsync(string path)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var data = new byte[stream.Length];
        await stream.ReadExactlyAsync(data);
        return data;
    }
}
