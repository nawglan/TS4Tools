using Avalonia.Platform.Storage;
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
    private readonly FakeStorageService _storage = new();
    private readonly ManualClock _clock = new();
    private int _exits;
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

    /// <summary>
    /// A view model with the fakes, the clock of the quiet time, and an exit that counts its calls. A window close
    /// saves the settings, so the save of the settings is off: a test whose close is accepted must not write the
    /// defaults of the test process over the real settings file.
    /// </summary>
    private MainWindowViewModel CreateViewModel() =>
        new(_fileSystem, _dialogs, _ => null)
        {
            ResourceOpsDialogs = _ops,
            Clipboard = _clipboard,
            Storage = _storage,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            Clock = _clock,
            ExitProcess = () => _exits++,
        };

    private async Task<MainWindowViewModel> OpenAsync(string path)
    {
        var vm = CreateViewModel();
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        Watch(vm);
        return vm;
    }

    /// <summary>The end of a refused close while the holder waits for an answer: the way out after the quiet time.</summary>
    private const string CloseAgainHint = "If you cannot find or answer it, close the window again in 10 seconds to exit.";

    /// <summary>The end of a refused close after "Keep waiting": the next close request asks at once.</summary>
    private const string AskAgainHint = "If you cannot find or answer it, close the window again to exit.";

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
        _storage.OnEachCall = Check;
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

        // A close of the window stays refused. It starts the quiet time of the way out, as for an operation with no
        // Stop, and the text says to answer the dialog first.
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        vm.StatusMessage.Should().Be($"{refusal} {CloseAgainHint}");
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
        // For example the commit prompt of the selection change that an import causes when it selects the resource it
        // added: the import does not wait for it and goes on while it is open.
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
    /// options dialog, its questions, a picker of an auto-save) marks the holder. A new call of one of the three
    /// services of the view model is covered with no code of its own; this test fails if one is shown with no mark.
    /// A dialog shown with Window.ShowDialog directly, or by a helper outside the view models, is not covered: see
    /// <see cref="Guard_DialogsWithNoMark_AreShownOnlyByMenuCommands"/>.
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

    /// <summary>
    /// Takes the busy state in a method of its own, as a command does, and shows a message that stays open until
    /// <paramref name="answer"/> completes. The flow of the test is not the flow of the holder, as for a close of the
    /// window, which comes from the window.
    /// </summary>
    private static async Task HoldWithAnOpenDialogAsync(MainWindowViewModel vm, Action<MainWindowViewModel.BusyOperation> took,
        bool canStop = true, int completed = 0, int total = 0)
    {
        var busy = vm.TryBeginBusy("Importing", "files")!;
        busy.CanStop = canStop;
        if (total > 0) busy.Report(completed, total);
        took(busy);
        await vm.ResourceOpsDialogs.ShowMessageAsync("A question of the holder", "Title");
    }

    /// <summary>
    /// A dialog of the holder that never returns, or that the user cannot find, must not leave only a kill of the
    /// process. A close of the window takes the route of an operation with no Stop: the first close starts the quiet
    /// time, and a close after it asks to exit. The texts say that the operation waits for an answer in a dialog.
    /// </summary>
    [Fact]
    public async Task CloseWindow_WhileTheHolderWaitsForAnAnswer_AfterTheQuietTime_AsksToExit()
    {
        var vm = await OpenAsync(await CreatePackageAsync(1));
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.WhileMessageIsShown = () => answer.Task;
        MainWindowViewModel.BusyOperation? busy = null;
        var holder = HoldWithAnOpenDialogAsync(vm, b => busy = b);
        vm.IsBusyAwaitingAnswer.Should().BeTrue();

        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        vm.StatusMessage.Should().Be($"Importing. Answer the open dialog first. {CloseAgainHint}");
        _ops.Choices.Should().BeEmpty("the first close request only refuses");

        _clock.Advance(MainWindowViewModel.ExitOfferQuietTime - TimeSpan.FromSeconds(3.5));
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        vm.StatusMessage.Should().Be("Importing. Answer the open dialog first. If you cannot find or answer it, close "
            + "the window again in 4 seconds to exit.");
        _ops.Choices.Should().BeEmpty("the quiet time did not pass");

        _clock.Advance(TimeSpan.FromSeconds(3.5));
        _ops.ChoiceAnswers.Enqueue(MainWindowViewModel.KeepWaitingAnswer);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        var question = _ops.Choices.Should().ContainSingle().Subject;
        question.Title.Should().Be(MainWindowViewModel.ExitWhileBusyTitle);
        question.Message.Should().Be("Importing waits for an answer in a dialog that is open. Answer that dialog to go "
            + "on. If you cannot find or answer it, you can exit without the operation.\n\nExit anyway? The operation "
            + "ends where it is, and changes that are not saved are lost. The window settings are not saved.");
        vm.StatusMessage.Should().Be($"Importing. Answer the open dialog first. {AskAgainHint}");
        _exits.Should().Be(0, "the answer was Keep waiting");

        _ops.ChoiceAnswers.Enqueue(MainWindowViewModel.ExitAnywayAnswer);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse("the process ends; the window does not close first");
        _ops.Choices.Should().HaveCount(2);
        _exits.Should().Be(1);

        answer.SetResult();
        await holder;
        busy!.Dispose();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// The quiet time of a close in a dialog does not count for the work after the answer: the record of the refusal
    /// ends with the answer. When Stop comes back, the announce of the state clears it. A holder with no Stop after the
    /// answer (a single import after its read) gets it cleared by the end of the wait.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CloseWindow_RefusedInADialog_TheAnswerEndsTheRecord_TheNextCloseOnlyRefuses(bool canStop)
    {
        var vm = await OpenAsync(await CreatePackageAsync(1));
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.WhileMessageIsShown = () => answer.Task;
        MainWindowViewModel.BusyOperation? busy = null;
        var holder = HoldWithAnOpenDialogAsync(vm, b => busy = b, canStop);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        _clock.PassQuietTime();

        answer.SetResult();
        await holder;
        vm.IsBusyAwaitingAnswer.Should().BeFalse();
        vm.CanStopBusy.Should().Be(canStop);

        // The work after the answer goes on with no Stop and no progress.
        busy!.CanStop = false;
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        _ops.Choices.Should().BeEmpty("the quiet time starts again with the work after the answer");
        vm.StatusMessage.Should().Be(
            "Importing. Close the window after it ends. If it hangs, close the window again in 10 seconds to exit without it.");
        _exits.Should().Be(0);
        busy.Dispose();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// A refusal is true only in the wait state in which it was written. A refusal that says "Answer the open dialog
    /// first." is false after the answer, so the answer puts back the status from before the refusal: the start text
    /// of the holder, or the status from before the command that a holder put back at its start (TryBeginImport). It
    /// guesses nothing about what comes after the dialog. A status that something else wrote meanwhile stays.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("Ready for the import")]
    public async Task Refusal_InADialog_TheAnswerPutsBackTheStatusFromBeforeTheRefusal(string? putBack)
    {
        var otherPath = await CreatePackageAsync(1, "other.package");
        var vm = await OpenAsync(await CreatePackageAsync(1));
        void Took(MainWindowViewModel.BusyOperation b)
        {
            if (putBack != null) vm.StatusMessage = putBack;
        }

        // A refused command.
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.WhileMessageIsShown = () => answer.Task;
        MainWindowViewModel.BusyOperation? busy = null;
        var holder = HoldWithAnOpenDialogAsync(vm, b => { busy = b; Took(b); }, completed: 2, total: 5);
        var before = vm.StatusMessage;
        before.Should().Be(putBack ?? "Importing...");
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        vm.StatusMessage.Should().Be("Importing 2 of 5. Answer the open dialog first.");
        answer.SetResult();
        await holder;
        vm.StatusMessage.Should().Be(before);
        busy!.Dispose();

        // A refused close, then a refused command: the status from before the first refusal comes back.
        answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.WhileMessageIsShown = () => answer.Task;
        holder = HoldWithAnOpenDialogAsync(vm, b => { busy = b; Took(b); }, completed: 2, total: 5);
        before = vm.StatusMessage;
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        vm.StatusMessage.Should().EndWith(CloseAgainHint);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        answer.SetResult();
        await holder;
        vm.StatusMessage.Should().Be(before);
        busy.Dispose();

        // A status that something else wrote after the refusal.
        answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.WhileMessageIsShown = () => answer.Task;
        holder = HoldWithAnOpenDialogAsync(vm, b => { busy = b; Took(b); }, completed: 2, total: 5);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        vm.StatusMessage = "Something else";
        answer.SetResult();
        await holder;
        vm.StatusMessage.Should().Be("Something else");
        busy.Dispose();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// Issue #319, review: a refusal in the dialog of a command, then Cancel. Before the fix the end of the wait wrote
    /// "Pasting..." or "Importing..." (the text of a holder that works), the command then ended, and that false text
    /// stayed while nothing ran. Now the status from before the command comes back.
    /// </summary>
    [Fact]
    public async Task Refusal_InTheDialogOfACommand_ThenCancel_LeavesTheStatusFromBeforeTheCommand()
    {
        var path = await CreatePackageAsync(2);
        var otherPath = await CreatePackageAsync(1, "other.package");
        var vm = await OpenAsync(path);

        // Paste of two resources: the Import Batch dialog, then Cancel.
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        await vm.CopyResourceCommand.ExecuteAsync(null);
        vm.StatusMessage = "Status before the paste";
        _ops.WhileImportBatchIsShown = async () =>
        {
            await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
            vm.StatusMessage.Should().Be("Pasting. Answer the open dialog first.");
        };
        _ops.OnImportBatch = _ => false;
        await vm.PasteResourceCommand.ExecuteAsync(null);
        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Status before the paste");

        // Paste of one resource: the Resource Details dialog of a single import, a refused close, then Cancel.
        vm.SelectedResources.Clear();
        vm.SelectedResources.Add(vm.Resources[0]);
        await vm.CopyResourceCommand.ExecuteAsync(null);
        vm.StatusMessage = "Status before the single import";
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.DetailsGate = gate.Task;
        _ops.OnResourceDetails = _ => false;
        var paste = vm.PasteResourceCommand.ExecuteAsync(null);
        vm.IsBusyAwaitingAnswer.Should().BeTrue();
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        vm.StatusMessage.Should().Be($"Importing. Answer the open dialog first. {CloseAgainHint}");
        gate.SetResult();
        await paste;
        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Status before the single import");
        vm.Resources.Should().HaveCount(2);
        _unmarked.Should().BeEmpty();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// Export to Package into an existing target shows "Exporting..." during its duplicates question. Abandon ends the
    /// command with nothing running, so the status from before the command must come back, with or without a refusal
    /// while the question was open.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExportToPackage_AbandonAtTheDuplicatesQuestion_LeavesTheStatusFromBeforeTheCommand(bool withRefusal)
    {
        var path = await CreatePackageAsync(2);
        var otherPath = await CreatePackageAsync(1, "other.package");
        var target = await CreatePackageAsync(1, "target.package");
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        _ops.ExportPackages.Enqueue(target);
        _ops.ExportDuplicatesAnswer = ExportDuplicatesPromptResult.Abandon;
        vm.StatusMessage = "Status before the export";
        _ops.WhileExportDuplicatesIsShown = async () =>
        {
            if (!withRefusal) return;
            await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
            vm.StatusMessage.Should().Be("Exporting. Answer the open dialog first.");
        };

        await vm.ExportToPackageCommand.ExecuteAsync(null);

        _ops.Calls.Should().Contain(nameof(_ops.AskExportDuplicatesAsync));
        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Status before the export");
        _unmarked.Should().BeEmpty();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// Export to Package into a target that is no package: after the message, nothing runs, so the status bar must
    /// not keep "Exporting...". The status from before the command comes back, as after Abandon.
    /// </summary>
    [Fact]
    public async Task ExportToPackage_TheTargetCannotBeOpened_LeavesTheStatusFromBeforeTheCommand()
    {
        var path = await CreatePackageAsync(2);
        var target = await CreatePackageAsync(1, "target.package");
        await File.WriteAllBytesAsync(target, [1, 2, 3, 4, 5, 6, 7, 8], TestContext.Current.CancellationToken);
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        _ops.ExportPackages.Enqueue(target);
        vm.StatusMessage = "Status before the export";

        await vm.ExportToPackageCommand.ExecuteAsync(null);

        _ops.Calls.Should().Contain(nameof(_ops.ShowMessageAsync));
        _ops.Calls.Should().NotContain(nameof(_ops.AskExportDuplicatesAsync));
        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Status before the export");
        _unmarked.Should().BeEmpty();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// A refusal in the dialog of a command, then OK: the batch goes on, and the status no longer names the dialog.
    /// It shows what it showed before the refusal (here the status from before the command, which the paste put back
    /// at its start), not a text that claims what comes next.
    /// </summary>
    [Fact]
    public async Task Refusal_InTheDialogOfACommand_ThenOk_TheBatchGoesOnWithTheStatusFromBefore()
    {
        var path = await CreatePackageAsync(2);
        var otherPath = await CreatePackageAsync(1, "other.package");
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        await vm.CopyResourceCommand.ExecuteAsync(null);
        vm.StatusMessage = "Status before the paste";
        _ops.WhileImportBatchIsShown = () => vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        var during = new List<string>();
        vm.BetweenItemsForTesting = _ =>
        {
            during.Add(vm.StatusMessage);
            return Task.CompletedTask;
        };

        await vm.PasteResourceCommand.ExecuteAsync(null);

        during.Should().NotBeEmpty().And.OnlyContain(s => s == "Status before the paste");
        vm.Resources.Should().HaveCount(4);
        vm.IsBusy.Should().BeFalse();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// The reverse: a refusal while the holder works can say to press Stop. When the holder then opens a dialog, Stop
    /// is hidden, so that text is false: the status from before the refusal comes back. A status that something else
    /// wrote after the refusal stays.
    /// </summary>
    [Fact]
    public async Task Refusal_WhileTheHolderWorks_ThenItsDialogOpens_NoLongerSaysPressStop()
    {
        var otherPath = await CreatePackageAsync(1, "other.package");
        var vm = await OpenAsync(await CreatePackageAsync(1));
        var inTheDialog = new List<string>();

        // The holder works, a command and a close are refused, then the holder shows a dialog.
        async Task HolderAsync(Func<Task> whileItWorks)
        {
            using var busy = vm.TryBeginBusy("Importing", "files")!;
            busy.Report(3, 10);
            await whileItWorks();
            _ops.WhileMessageIsShown = () =>
            {
                inTheDialog.Add(vm.StatusMessage);
                return Task.CompletedTask;
            };
            await vm.ResourceOpsDialogs.ShowMessageAsync("A question of the holder", "Title");
        }

        await HolderAsync(async () =>
        {
            await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
            vm.StatusMessage.Should().Be("Importing 3 of 10. Wait, or press Stop.");
        });
        await HolderAsync(async () =>
        {
            (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
            vm.StatusMessage.Should().Be("Importing 3 of 10. Close the window after it ends, or press Stop.");
        });
        await HolderAsync(async () =>
        {
            await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
            vm.StatusMessage = "Something else";
        });

        inTheDialog.Should().Equal("Importing...", "Importing...", "Something else");
        await vm.DisposeAsync();
    }

    /// <summary>
    /// The Stop text stays true when the holder then shows a dialog (it still stops), so the start of the wait keeps
    /// it, and the answer after a refusal in that dialog shows it again.
    /// </summary>
    [Fact]
    public async Task StopText_StaysWhenTheHolderShowsADialog_AndComesBackAfterARefusalInIt()
    {
        var otherPath = await CreatePackageAsync(1, "other.package");
        var vm = await OpenAsync(await CreatePackageAsync(1));
        var inTheDialog = new List<string>();
        _ops.WhileMessageIsShown = async () =>
        {
            inTheDialog.Add(vm.StatusMessage);
            await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
            inTheDialog.Add(vm.StatusMessage);
        };

        using var busy = vm.TryBeginBusy("Importing", "files")!;
        vm.StopBusyCommand.Execute(null);
        vm.StatusMessage.Should().Be("Stopping: importing...");
        await vm.ResourceOpsDialogs.ShowMessageAsync("Stopped", "Title");

        inTheDialog.Should().Equal("Stopping: importing...", "Importing. Answer the open dialog first.");
        vm.StatusMessage.Should().Be("Stopping: importing...");
        await vm.DisposeAsync();
    }

    /// <summary>
    /// The decorator of <see cref="IStorageService"/>: each picker that the holder shows marks it, and the display
    /// comes back after the picker.
    /// </summary>
    [Fact]
    public async Task Storage_EachPickerOfTheHolder_IsShownWithNoStop()
    {
        var vm = await OpenAsync(await CreatePackageAsync(1));
        using var busy = vm.TryBeginBusy("Exporting", "resources")!;
        var seen = new List<(string Call, bool Awaiting, bool StopShown, bool CanStop)>();
        _storage.OnEachCall = call => seen.Add((call, vm.IsBusyAwaitingAnswer, vm.IsStopBusyShown, vm.CanStopBusy));

        await vm.Storage.PickOpenFilesAsync(new FilePickerOpenOptions { Title = "Open" });
        await vm.Storage.PickSaveFileAsync(new FilePickerSaveOptions { Title = "Save" });
        await vm.Storage.PickFolderAsync(new FolderPickerOpenOptions { Title = "Folder" });

        seen.Should().Equal(
            (nameof(IStorageService.PickOpenFilesAsync), true, false, false),
            (nameof(IStorageService.PickSaveFileAsync), true, false, false),
            (nameof(IStorageService.PickFolderAsync), true, false, false));
        vm.IsBusyAwaitingAnswer.Should().BeFalse();
        vm.IsStopBusyShown.Should().BeTrue();
        vm.CanStopBusy.Should().BeTrue();
        vm.IsBusyProgressShown.Should().BeTrue();
    }

    /// <summary>
    /// The decorator of <see cref="IDialogService"/>, through a real command: the auto-save of an import into a
    /// package with no file asks for a file (Save As) while the import holds the busy state.
    /// </summary>
    [Fact]
    public async Task Dialogs_TheSaveAsPickerOfAnAutoSave_IsShownWithNoStop()
    {
        var source = await CreatePackageAsync(1, "source.package", first: 10);
        var saved = Path.Combine(_tempDir, "saved.package");
        var vm = CreateViewModel();
        await vm.NewPackageCommand.ExecuteAsync(null);
        Watch(vm);
        _ops.Packages.Enqueue([source]);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        _dialogs.SavePaths.Enqueue(saved);
        (bool Busy, bool Awaiting, bool StopShown, bool CanStop)? inPicker = null;
        _dialogs.WhileSavePathPickerIsShown = () =>
        {
            inPicker = (vm.IsBusy, vm.IsBusyAwaitingAnswer, vm.IsStopBusyShown, vm.CanStopBusy);
            return Task.CompletedTask;
        };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        _dialogs.SavePathRequests.Should().ContainSingle();
        inPicker.Should().Be((true, true, false, false), "the import holds the state and waits in the picker");
        _unmarked.Should().BeEmpty();
        vm.IsBusy.Should().BeFalse();
        vm.PackagePath.Should().Be(saved);
        await vm.DisposeAsync();
    }

    /// <summary>
    /// The guard of the dialogs that get no mark of the wait for an answer (MainWindowViewModel.AnswerWait.cs): those
    /// that do not go through one of the three services of the view model. It reads the source.
    /// </summary>
    /// <remarks>
    /// <para>
    /// What it checks. It builds the list of the dialog helpers from the source: each type under
    /// <c>src/TS4Tools.UI</c>, outside the view models, that calls <c>ShowDialog</c>, a picker of a
    /// <c>StorageProvider</c> or a static method of such a type, other than the implementations of the three services.
    /// It finds each method of the view models that calls <c>ShowDialog</c> or a picker directly, or names a helper
    /// type. Each such method must be in the list below, and only its allowed callers may call it (by its name, or
    /// through its generated command, <c>SettingsCommand.Execute</c>). None of these methods and callers may take the
    /// busy state.
    /// </para>
    /// <para>
    /// What it does not check. It checks one level of callers: a caller of an allowed caller is not checked. It does
    /// not see a call through a delegate or an event, a property whose getter shows a dialog, or a dialog that code
    /// outside <c>src/TS4Tools.UI</c> shows. It does not see a call through a dialog interface other than the three
    /// services either (the third kind of dialog with no mark): <c>IAsmEditorDialogs</c> of the state machine editor is
    /// implemented by a helper (<c>AsmEditorDialogs</c>), but the test matches the names of helper types, not the
    /// interfaces that they implement. <c>MainWindowViewModel.AsmEditor.cs</c> and the <c>AsmViewerViewModel</c> files
    /// use it, and none runs under a holder today. The test was not extended to it: nearly every method of the editor
    /// would need an entry in the list, which would make the list long and fragile. A new use of that interface (or of
    /// a new one like it) in code that a holder runs needs a mark of its own (<c>AwaitAnswerAsync</c>). It reads lines
    /// with regular expressions, not the syntax of C#.
    /// </para>
    /// </remarks>
    [Fact]
    public void Guard_DialogsWithNoMark_AreShownOnlyByMenuCommands()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TS4Tools.sln"))) dir = dir.Parent;
        dir.Should().NotBeNull("the tests run below the checkout");
        var ui = Path.Combine(dir!.FullName, "src", "TS4Tools.UI");
        var viewModels = Path.Combine(ui, "ViewModels");
        var sep = Path.DirectorySeparatorChar;
        var sources = Directory.EnumerateFiles(ui, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}", StringComparison.Ordinal) && !f.Contains($"{sep}bin{sep}", StringComparison.Ordinal))
            .ToList();
        static IEnumerable<string> CodeLines(string file) =>
            File.ReadLines(file).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal));
        var opens = new Regex(@"\bShowDialog\s*[<(]|\bStorageProvider\s*\.\s*(?:OpenFilePickerAsync|SaveFilePickerAsync|OpenFolderPickerAsync)\b");
        var typeDeclaration = new Regex(@"\b(?:class|record|struct)\s+(\w+)");

        // The dialog helpers: the types outside the view models that open a dialog or a picker, or that call a static
        // method of such a type (a helper of a helper, as ButtonsDialog for another helper). The three services are
        // behind the decorators of the view model, which mark. A type that only creates a helper is no helper: a
        // window that gives its editor a helper object (AsmViewerWindow) shows the dialogs at the actions of the user
        // in that window, not when it is created.
        string[] services = ["DialogService", "ResourceOpsDialogService", "AvaloniaStorageService"];
        var helperFiles = sources.Where(f => !f.StartsWith(viewModels + sep, StringComparison.Ordinal))
            .Select(f => (Types: CodeLines(f).SelectMany(l => typeDeclaration.Matches(l)).Select(m => m.Groups[1].Value)
                .Where(t => !services.Contains(t)).ToList(), Lines: CodeLines(f).ToList()))
            .Where(f => f.Types.Count > 0)
            .ToList();
        var helpers = new SortedSet<string>(StringComparer.Ordinal);
        string HelperNames() => string.Join("|", helpers.Select(Regex.Escape));
        Regex CallsAHelper() => new($@"(?<![\w.])(?:{HelperNames()})\s*\.\s*\w+\s*[<(]");
        bool added;
        do
        {
            added = false;
            var names = helpers.Count > 0 ? CallsAHelper() : null;
            foreach (var (types, lines) in helperFiles)
            {
                if (types.All(helpers.Contains)) continue;
                if (lines.Any(l => opens.IsMatch(l) || (names?.IsMatch(l) ?? false)))
                {
                    foreach (var t in types) added |= helpers.Add(t);
                }
            }
        }
        while (added);
        helpers.Should().Contain(["ButtonsDialog", "AsmInputDialog", "AsmClipPickerDialog"],
            "the guard must find the helpers that show a dialog; if this fails, the search of the helpers is broken");
        // In a view model, any use of a helper counts: a static member, or a new object (a dialog window that the
        // view model creates is shown by a call on it).
        var namesAHelper = new Regex($@"(?<![\w.])(?:{HelperNames()})\s*\.\s*\w+|\bnew\s+(?:[\w.]+\.)?(?:{HelperNames()})\s*[({{]");

        // The methods of the view models, with the lines of their bodies. A declaration is a member of the view model
        // (4 spaces, with or without an access modifier) or of a type nested in it (8 spaces, with an access modifier).
        // A local function (8 spaces or more, no access modifier) belongs to the method around it.
        var declaration = new Regex(@"^(?<indent> *)(?!(?:return|await|throw|new|if|while|for|foreach|using|lock|switch|case|else|yield|var|catch|when|get|set|init|base|this)\b)"
            + @"(?<mods>(?:(?:public|private|internal|protected|static|async|override|virtual|sealed|partial|extern|unsafe|readonly|abstract)\s+)*)"
            + @"(?:(?<type>[\w.]+(?:<[^=;]*?>)?(?:\[\])?\??)\s+)?(?<name>\w+)\s*(?:<[^<>()]*>)?\(");
        var access = new Regex(@"\b(?:public|private|internal|protected)\b");
        var methods = new List<(string Name, List<string> Body)>();
        var direct = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in sources.Where(f => f.StartsWith(viewModels + sep, StringComparison.Ordinal)))
        {
            (string Name, List<string> Body)? current = null;
            foreach (var line in CodeLines(file))
            {
                if (declaration.Match(line) is { Success: true } m)
                {
                    var indent = m.Groups["indent"].Length;
                    var mods = m.Groups["mods"].Value;
                    var member = indent == 4 ? mods.Length > 0 || m.Groups["type"].Success : indent == 8 && access.IsMatch(mods);
                    if (member)
                    {
                        current = (m.Groups["name"].Value, []);
                        methods.Add(current.Value);
                    }
                }
                current?.Body.Add(line);
                if (current is { } c && (opens.IsMatch(line) || namesAHelper.IsMatch(line))) direct.Add(c.Name);
            }
        }
        methods.Select(m => m.Name).Should().Contain(["RunGuardedAsync", "ShowUpdateCheckFailedAsync", "SettingsAsync"],
            "the guard must find the methods; if this fails, the search of the declarations is broken");

        direct.Should().BeEquivalentTo(
            ["AboutAsync", "CheckForUpdatesAsync", "ShowUpdateCheckFailedAsync", "SettingsAsync", "HashCalculatorAsync",
                "PackageStatsAsync", "SearchAsync", "OrganiseBookmarksAsync", "CustomPlacesAsync", "SetMaxRecentFilesAsync",
                "SetMaxBookmarksAsync", "ShowTextAsync", "ManageWrappersAsync"],
            "a dialog with no mark is shown by these methods only. A dialog that a holder of the busy state shows must "
            + "go through IDialogService, IResourceOpsDialogService or IStorageService of the view model, or take the "
            + "mark with AwaitAnswerAsync (MainWindowViewModel.AnswerWait.cs). Add a method here only if no holder can "
            + "run it, and list its callers below");

        // Who calls each of them. A command method is named only at its declaration: the [RelayCommand] generator
        // calls it, and other code calls it through its command. ShowTextAsync is called by the two help commands and
        // by the command line before its open. ShowUpdateCheckFailedAsync is called by the command Check for Updates.
        var allowedCallers = new Dictionary<string, string[]>
        {
            ["ShowTextAsync"] = ["HelpWarrantyAsync", "HelpLicenceAsync", "OpenFromCommandLineAsync"],
            ["ShowUpdateCheckFailedAsync"] = ["CheckForUpdatesAsync"],
        };
        Regex CallOf(string name)
        {
            var command = name.EndsWith("Async", StringComparison.Ordinal) ? name[..^"Async".Length] : name;
            // "(?<!\.)": a member of another object with the same name (UpdateCheckerService.CheckForUpdatesAsync) is
            // no call.
            return new Regex($@"(?:(?<!\.)|(?<=\bthis\.))\b{name}\b|\b{command}Command\s*\.\s*Execute(?:Async)?\s*\(");
        }
        List<string> CallersOf(string name)
        {
            var call = CallOf(name);
            return methods.Where(m => m.Name != name && m.Body.Skip(1).Any(call.IsMatch)).Select(m => m.Name).Distinct().ToList();
        }
        foreach (var name in direct)
        {
            var callers = CallersOf(name);
            callers.Should().BeSubsetOf(allowedCallers.GetValueOrDefault(name, []),
                $"{name} shows a dialog with no mark, so only a command of the menus may run it. A caller that can run "
                + "under the busy state needs the dialog through a service of the view model (MainWindowViewModel.AnswerWait.cs)");
            foreach (var body in methods.Where(m => m.Name == name || callers.Contains(m.Name)).Select(m => m.Body))
            {
                body.Should().NotContain(l => l.Contains("BeginBusy(", StringComparison.Ordinal)
                    || l.Contains("TryBeginSave(", StringComparison.Ordinal), $"{name} shows a dialog with no mark, so "
                    + "it and its callers must not take the busy state");
            }
        }
        foreach (var caller in new[] { "HelpWarrantyAsync", "HelpLicenceAsync" })
        {
            CallersOf(caller).Should().BeEmpty($"{caller} is a command of the menus, and it shows a dialog with no mark");
        }
    }
}
