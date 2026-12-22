using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The wait for an answer of the user (issue #319): while a dialog or a picker of the operation that holds the busy
/// state is open, the state stays held (other commands and a close of the window are refused), but Stop is not
/// available and the status bar shows no Stop and no moving bar. When the answer comes, Stop and the bar come back.
/// </summary>
/// <remarks>
/// No legacy counterpart: s4pe has no busy bar and no Stop. It shows a wait cursor (MainForm.cs lines 853-863), and
/// its dialogs are modal.
/// </remarks>
public sealed class BusyAnswerWaitTests : IDisposable
{
    private const uint DataType = 0x00B2D882;

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-ui-answerwait-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly FakeClipboardService _clipboard;
    private readonly string? _savedExportPath = SettingsService.Instance.Settings.LastExportPath;

    /// <summary>The dialog calls that the guard (<see cref="Watch"/>) found under the busy state with no mark.</summary>
    private readonly List<string> _unmarked = [];

    public BusyAnswerWaitTests()
    {
        _clipboard = new FakeClipboardService(_ops.Calls);
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        SettingsService.Instance.Settings.LastExportPath = _savedExportPath;
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static ResourceKey KeyOf(int n) => new(DataType, 0, (ulong)(0x1000 + n));

    private async Task<string> CreatePackageAsync(int resources, string name = "test.package", int first = 0)
    {
        var path = Path.Combine(_tempDir, name);
        await using var package = DbpfPackage.CreateNew();
        for (var i = first; i < first + resources; i++) package.AddResource(KeyOf(i), new[] { (byte)i, (byte)(i + 1) });
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    private async Task<MainWindowViewModel> OpenAsync(string path)
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null) { ResourceOpsDialogs = _ops, Clipboard = _clipboard };
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        Watch(vm);
        return vm;
    }

    /// <summary>
    /// The guard: at each dialog or picker call while the busy state is held, the holder must wait for an answer, so
    /// that the status bar shows no Stop. A call with no mark is added to <see cref="_unmarked"/>.
    /// </summary>
    private void Watch(MainWindowViewModel vm)
    {
        void Check(string call)
        {
            if (vm.IsBusy && (!vm.IsBusyAwaitingAnswer || vm.CanStopBusy || vm.IsStopBusyShown)) _unmarked.Add(call);
        }

        _ops.OnEachCall = Check;
        _dialogs.OnEachCall = Check;
    }

    /// <summary>
    /// What a dialog of the holder must show and do: the state is held, Stop is not available and not shown, a bar
    /// with no count is not shown, and another command, Stop and a close of the window do nothing.
    /// </summary>
    private static async Task CheckWhileTheAnswerIsAwaitedAsync(MainWindowViewModel vm, string refusal, string otherPath)
    {
        var resources = vm.Resources.Count;
        vm.IsBusy.Should().BeTrue("the state stays held while the dialog is open");
        vm.IsBusyAwaitingAnswer.Should().BeTrue();
        vm.CanStopBusy.Should().BeFalse("no work runs while the dialog waits for an answer");
        vm.StopBusyCommand.CanExecute(null).Should().BeFalse("Stop and Escape do nothing");
        vm.IsStopBusyShown.Should().BeFalse("no Stop button shows");
        vm.IsProgressIndeterminate.Should().BeTrue("no count was reported before the dialog");
        vm.IsBusyProgressShown.Should().BeFalse("a bar with no count moves, so it is hidden");

        // Stop (the command and Escape) does nothing.
        vm.StopBusyCommand.Execute(null);

        // Other commands stay refused.
        vm.SaveCommand.CanExecute(null).Should().BeFalse();
        vm.ClosePackageCommand.CanExecute(null).Should().BeFalse();
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        vm.PackagePath.Should().NotBe(otherPath);
        await vm.ClosePackageCommand.ExecuteAsync(null);
        vm.HasOpenPackage.Should().BeTrue();
        vm.StatusMessage.Should().Be(refusal);

        // A close of the window stays refused, and it does not count as a wait for an operation that hangs.
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        vm.StatusMessage.Should().Be($"{refusal} Close the window after it ends.");
        vm.Resources.Should().HaveCount(resources);
    }

    [Fact]
    public async Task Paste_WhileTheDuplicatesDialogIsOpen_ShowsNoStopAndNoMovingBar_RefusesTheRest_ThenThePasteRuns()
    {
        var path = await CreatePackageAsync(2);
        var otherPath = await CreatePackageAsync(1, "other.package");
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        await vm.CopyResourceCommand.ExecuteAsync(null);
        var checkedDialog = false;
        _ops.WhileImportBatchIsShown = async () =>
        {
            await CheckWhileTheAnswerIsAwaitedAsync(vm, "Pasting. Answer the open dialog first.", otherPath);
            checkedDialog = true;
        };
        var checkedBatch = false;
        vm.BetweenItemsForTesting = _ =>
        {
            vm.IsBusyAwaitingAnswer.Should().BeFalse();
            vm.CanStopBusy.Should().BeTrue("Stop comes back when the work runs");
            vm.IsStopBusyShown.Should().BeTrue();
            vm.IsBusyProgressShown.Should().BeTrue();
            vm.ProgressText.Should().Be("Pasting: 1 of 2 resources");
            checkedBatch = true;
            return Task.CompletedTask;
        };

        await vm.PasteResourceCommand.ExecuteAsync(null);

        checkedDialog.Should().BeTrue();
        checkedBatch.Should().BeTrue();
        vm.Resources.Should().HaveCount(4, "the Stop pressed while the dialog was open did nothing");
        vm.IsBusy.Should().BeFalse();
        _unmarked.Should().BeEmpty();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportFromPackage_WhileTheAutoSaveQuestionIsOpen_ShowsNoStopAndNoMovingBar_RefusesTheRest_ThenTheImportRuns()
    {
        var path = await CreatePackageAsync(1);
        var source1 = await CreatePackageAsync(1, "source1.package", first: 10);
        var source2 = await CreatePackageAsync(1, "source2.package", first: 20);
        var otherPath = await CreatePackageAsync(1, "other.package");
        var vm = await OpenAsync(path);
        _ops.Packages.Enqueue([source1, source2]);
        _ops.YesNoCancelAnswer = YesNoCancelResult.No;
        var checkedQuestion = false;
        _ops.WhileYesNoCancelIsShown = async () =>
        {
            await CheckWhileTheAnswerIsAwaitedAsync(vm, "Importing. Answer the open dialog first.", otherPath);
            checkedQuestion = true;
        };
        var checkedBatch = false;
        vm.BetweenItemsForTesting = _ =>
        {
            vm.IsBusyAwaitingAnswer.Should().BeFalse();
            vm.CanStopBusy.Should().BeTrue("Stop comes back when the work runs");
            vm.IsStopBusyShown.Should().BeTrue();
            vm.IsBusyProgressShown.Should().BeTrue();
            checkedBatch = true;
            return Task.CompletedTask;
        };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        checkedQuestion.Should().BeTrue();
        checkedBatch.Should().BeTrue();
        vm.StatusMessage.Should().Be("Imported 2 resource(s)");
        vm.Resources.Select(r => r.Key).Should().Contain([KeyOf(10), KeyOf(20)]);
        _unmarked.Should().BeEmpty();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_OverwriteQuestionInTheMiddleOfTheBatch_KeepsTheCount_ShowsNoStop_ThenStopComesBack()
    {
        // A question in the middle of a batch: the count that the batch shows stays (it does not move, and it says
        // where the batch is), Stop goes away for the time of the question.
        var path = await CreatePackageAsync(3);
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        _ops.ExportFolders.Enqueue("/out");
        _fileSystem.SetupFile(Path.Combine("/out", Tgin.From(KeyOf(1)).ToFileName()), [7]);
        _ops.OverwriteAnswers.Enqueue(OverwritePromptResult.Yes);
        var checkedQuestion = false;
        _ops.WhileOverwriteIsShown = () =>
        {
            vm.IsBusy.Should().BeTrue();
            vm.IsBusyAwaitingAnswer.Should().BeTrue();
            vm.CanStopBusy.Should().BeFalse();
            vm.IsStopBusyShown.Should().BeFalse();
            vm.IsProgressIndeterminate.Should().BeFalse("the batch shows a count");
            vm.IsBusyProgressShown.Should().BeTrue("a count does not move, so it stays");
            vm.ProgressText.Should().StartWith("Exporting: ").And.EndWith(" of 3 files");
            checkedQuestion = true;
            return Task.CompletedTask;
        };
        var stopAfterTheQuestion = new List<bool>();
        vm.BetweenItemsForTesting = _ =>
        {
            stopAfterTheQuestion.Add(vm.CanStopBusy && vm.IsStopBusyShown && !vm.IsBusyAwaitingAnswer);
            return Task.CompletedTask;
        };

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        checkedQuestion.Should().BeTrue();
        stopAfterTheQuestion.Should().Equal(true, true);
        vm.IsBusy.Should().BeFalse();
        _unmarked.Should().BeEmpty();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task AnswerWait_TheDialogThrows_TheMarkEnds_AndStopComesBack()
    {
        var vm = await OpenAsync(await CreatePackageAsync(1));
        using var busy = vm.TryBeginBusy("Exporting", "resources")!;
        bool? awaitingInside = null;
        _ops.WhileChoiceIsShown = () =>
        {
            awaitingInside = vm.IsBusyAwaitingAnswer;
            return Task.CompletedTask;
        };
        _ops.ChoiceFailure = new InvalidOperationException("the dialog cannot be shown");

        var ask = () => vm.ResourceOpsDialogs.AskChoiceAsync("Question?", "Title", ["_Yes", "_No"], 0, 1);

        await ask.Should().ThrowAsync<InvalidOperationException>();
        awaitingInside.Should().BeTrue();
        vm.IsBusyAwaitingAnswer.Should().BeFalse("the mark ends when the dialog throws");
        vm.CanStopBusy.Should().BeTrue();
        vm.IsStopBusyShown.Should().BeTrue();
        vm.IsBusyProgressShown.Should().BeTrue();
        vm.IsBusy.Should().BeTrue("nothing else about the state changed");
    }

    [Fact]
    public async Task AnswerWait_ADialogInsideADialogCall_TheMarkEndsWithTheOuterCall()
    {
        var vm = await OpenAsync(await CreatePackageAsync(1));
        using var busy = vm.TryBeginBusy("Exporting", "resources")!;
        busy.Report(2, 5);
        var seen = new List<bool>();
        _ops.WhileMessageIsShown = () =>
        {
            seen.Add(vm.IsBusyAwaitingAnswer);
            return Task.CompletedTask;
        };
        _ops.WhileChoiceIsShown = async () =>
        {
            seen.Add(vm.IsBusyAwaitingAnswer);
            await vm.ResourceOpsDialogs.ShowMessageAsync("Inner", "Title");
            seen.Add(vm.IsBusyAwaitingAnswer);
        };

        await vm.ResourceOpsDialogs.AskChoiceAsync("Outer?", "Title", ["_Yes", "_No"], 0, 1);

        seen.Should().Equal([true, true, true], "the mark holds until the outer call ends");
        vm.IsBusyAwaitingAnswer.Should().BeFalse();
        vm.CanStopBusy.Should().BeTrue();
        vm.ProgressText.Should().Be("Exporting: 2 of 5 resources", "the count did not change");
    }

    [Fact]
    public async Task AnswerWait_ADialogThatIsNotOfTheHolder_KeepsStopAndTheBar()
    {
        // For example the message of the update check at startup during the open of the package of the command line:
        // the operation still works while it is open.
        var vm = await OpenAsync(await CreatePackageAsync(1));
        MainWindowViewModel.BusyOperation? busy = null;

        // The state is taken in a method of its own, as a command does: its flow is not the flow of the test.
        async Task TakeTheStateAsync()
        {
            busy = vm.TryBeginBusy("Importing", "files");
            await Task.Yield();
        }
        await TakeTheStateAsync();
        bool? awaiting = null;
        _ops.WhileMessageIsShown = () =>
        {
            awaiting = vm.IsBusyAwaitingAnswer;
            return Task.CompletedTask;
        };

        await vm.ResourceOpsDialogs.ShowMessageAsync("Not of the holder", "Title");

        awaiting.Should().BeFalse();
        vm.CanStopBusy.Should().BeTrue();
        busy!.Dispose();
    }

    /// <summary>
    /// The guard over more commands: each dialog or picker that a command shows while it holds the busy state (its
    /// options dialog, its questions, a picker of an auto-save) marks the holder. A new dialog call goes through the
    /// same services, so it is covered with no code of its own; this test fails if one is shown with no mark.
    /// </summary>
    [Fact]
    public async Task Guard_EveryDialogOfAHolder_IsShownWithNoStop()
    {
        var path = await CreatePackageAsync(2);
        var source = await CreatePackageAsync(2, "source.package");
        var vm = await OpenAsync(path);

        // Paste of one resource: the Resource Details dialog of the single import.
        vm.SelectedResources.Clear();
        vm.SelectedResources.Add(vm.Resources[0]);
        await vm.CopyResourceCommand.ExecuteAsync(null);
        await vm.PasteResourceCommand.ExecuteAsync(null);

        // Replace from Packages: its options dialog and the auto-save question.
        _ops.Packages.Enqueue([source]);
        _ops.YesNoCancelAnswer = YesNoCancelResult.No;
        await vm.ReplaceFromPackagesCommand.ExecuteAsync(null);

        // Export to Package into a target that has the keys: the duplicates question.
        var target = await CreatePackageAsync(1, "target.package");
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        _ops.ExportPackages.Enqueue(target);
        _ops.ExportDuplicatesAnswer = ExportDuplicatesPromptResult.Replace;
        await vm.ExportToPackageCommand.ExecuteAsync(null);

        _ops.Calls.Should().Contain([nameof(_ops.ShowResourceDetailsAsync), nameof(_ops.ShowImportBatchAsync),
            nameof(_ops.AskYesNoCancelAsync), nameof(_ops.AskExportDuplicatesAsync)]);
        _unmarked.Should().BeEmpty();
        vm.IsBusy.Should().BeFalse();
        await vm.DisposeAsync();
    }
}
