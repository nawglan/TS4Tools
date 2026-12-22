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
    /// options dialog, its questions, a picker of an auto-save) marks the holder. A new call of one of the three
    /// services of the view model is covered with no code of its own; this test fails if one is shown with no mark.
    /// A dialog shown with Window.ShowDialog directly is not covered: see
    /// <see cref="Guard_DialogsShownWithShowDialog_AreShownOnlyByMenuCommands"/>.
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
    /// A refusal that says "Answer the open dialog first." is false after the answer. It is replaced with the text of
    /// a holder that works, with its count. A status that something else wrote meanwhile stays.
    /// </summary>
    [Theory]
    [InlineData(0, 0, "Importing...")]
    [InlineData(2, 5, "Importing 2 of 5...")]
    public async Task Refusal_InADialog_IsReplacedWhenTheAnswerComes(int completed, int total, string working)
    {
        var otherPath = await CreatePackageAsync(1, "other.package");
        var vm = await OpenAsync(await CreatePackageAsync(1));

        // A refused command.
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.WhileMessageIsShown = () => answer.Task;
        MainWindowViewModel.BusyOperation? busy = null;
        var holder = HoldWithAnOpenDialogAsync(vm, b => busy = b, completed: completed, total: total);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        vm.StatusMessage.Should().EndWith(". Answer the open dialog first.");
        answer.SetResult();
        await holder;
        vm.StatusMessage.Should().Be(working);
        busy!.Dispose();

        // A refused close.
        answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.WhileMessageIsShown = () => answer.Task;
        holder = HoldWithAnOpenDialogAsync(vm, b => busy = b, completed: completed, total: total);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        vm.StatusMessage.Should().EndWith(CloseAgainHint);
        answer.SetResult();
        await holder;
        vm.StatusMessage.Should().Be(working);
        busy.Dispose();

        // A status that something else wrote after the refusal.
        answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.WhileMessageIsShown = () => answer.Task;
        holder = HoldWithAnOpenDialogAsync(vm, b => busy = b, completed: completed, total: total);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        vm.StatusMessage = "Something else";
        answer.SetResult();
        await holder;
        vm.StatusMessage.Should().Be("Something else");
        busy.Dispose();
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
    /// The guard of the dialogs that do not go through a service of the view model: they are shown with
    /// <c>Window.ShowDialog</c> directly, so they get no mark of the wait for an answer (MainWindowViewModel.AnswerWait.cs).
    /// Each one is shown only by a command of the menus (or, for the text of the command line, before the open of
    /// the package), never by code of a holder, and none of those methods takes the busy state. A new direct call, or
    /// a call of one of these methods from other code, fails here: route the dialog through a service, or mark it.
    /// </summary>
    [Fact]
    public void Guard_DialogsShownWithShowDialog_AreShownOnlyByMenuCommands()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TS4Tools.sln"))) dir = dir.Parent;
        dir.Should().NotBeNull("the tests run below the checkout");
        var files = Directory.GetFiles(Path.Combine(dir!.FullName, "src", "TS4Tools.UI", "ViewModels"), "MainWindowViewModel*.cs");
        var declaration = new Regex(@"^\s*(?:public|private|internal|protected)\b[^=(]*?\b(\w+)\s*(?:<[^>]*>)?\(");

        // Each method with a direct ShowDialog, with the lines of its body.
        var methods = new List<(string Name, List<string> Body)>();
        var direct = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            (string Name, List<string> Body)? current = null;
            foreach (var line in File.ReadLines(file))
            {
                if (line.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                if (declaration.Match(line) is { Success: true } m)
                {
                    current = (m.Groups[1].Value, []);
                    methods.Add(current.Value);
                }
                current?.Body.Add(line);
                if (current is { } c && (line.Contains(".ShowDialog(", StringComparison.Ordinal)
                    || line.Contains(".ShowDialog<", StringComparison.Ordinal)))
                {
                    direct.Add(c.Name);
                }
            }
        }

        direct.Should().BeEquivalentTo(
            ["AboutAsync", "CheckForUpdatesAsync", "SettingsAsync", "HashCalculatorAsync", "PackageStatsAsync",
                "SearchAsync", "OrganiseBookmarksAsync", "CustomPlacesAsync", "SetMaxRecentFilesAsync",
                "SetMaxBookmarksAsync", "ShowTextAsync", "ManageWrappersAsync"],
            "a dialog of a holder must go through a service of the view model (MainWindowViewModel.AnswerWait.cs)");

        // Who calls each of them: a command method is named only at its declaration (the [RelayCommand] generator
        // calls it). ShowTextAsync is called by the two help commands and by the command line before its open.
        var allowedCallers = new Dictionary<string, string[]>
        {
            ["ShowTextAsync"] = ["HelpWarrantyAsync", "HelpLicenceAsync", "OpenFromCommandLineAsync"],
        };
        foreach (var name in direct)
        {
            // "(?<!\.)": a member of another object with the same name (UpdateCheckerService.CheckForUpdatesAsync) is no call.
            var callers = methods.Where(m => m.Body.Skip(1).Any(l => Regex.IsMatch(l, $@"(?<!\.)\b{name}\b")))
                .Select(m => m.Name).Distinct().ToList();
            callers.Should().BeSubsetOf(allowedCallers.GetValueOrDefault(name, []), $"{name} shows a dialog with no mark");
            foreach (var body in methods.Where(m => m.Name == name || callers.Contains(m.Name)).Select(m => m.Body))
            {
                body.Should().NotContain(l => l.Contains("BeginBusy(", StringComparison.Ordinal)
                    || l.Contains("TryBeginSave(", StringComparison.Ordinal), $"{name} must not take the busy state");
            }
        }
        foreach (var caller in new[] { "HelpWarrantyAsync", "HelpLicenceAsync" })
        {
            methods.Where(m => m.Body.Skip(1).Any(l => Regex.IsMatch(l, $@"\b{caller}\b"))).Should().BeEmpty(
                $"{caller} is a command of the menus");
        }
    }
}
