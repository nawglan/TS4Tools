using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests that Export to Package, the import of a list of files (a drop, Batch Import), Open Recent and Open Bookmark
/// ask the file system about the path that the user chose off the UI thread, and that what the user can do while the
/// call waits is safe (GitHub issue 204).
/// </summary>
/// <remarks>
/// Legacy s4pe makes these calls on the UI thread (legacy_references/Sims4Tools/s4pe/MainForm.cs line 1902,
/// Import/Import.cs lines 654-709; the recent files and bookmarks open with no check); this behaviour is new in
/// TS4Tools. A <see cref="SingleThreadSynchronizationContext"/> stands in for the UI thread. A <see cref="CallGate"/>
/// in a hook of the mock file system blocks one call, as a dropped network share does; the test then runs a callback
/// on the "UI thread" and expects it to run while the call is still blocked. Without the change, the call blocks the
/// "UI thread" and the callback times out.
/// </remarks>
public sealed class FileSystemOffUiThreadTests : IDisposable
{
    private const uint ResourceType = 0x00B2D882;

    /// <summary>The longest wait for something that must happen. A test that waits longer fails with a message.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-ui-fsoffui-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly SingleThreadSynchronizationContext _ui = new();

    public FileSystemOffUiThreadTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        _ui.Dispose();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static ResourceKey KeyOf(int index) => new(ResourceType, 0, (ulong)(0x1000 + index));

    /// <summary>A package file of <paramref name="resources"/> resources, known to the mock file system.</summary>
    private async Task<string> CreatePackageFileAsync(string name, int resources)
    {
        var path = Path.Combine(_tempDir, name);
        await using (var package = DbpfPackage.CreateNew())
        {
            for (var i = 0; i < resources; i++)
            {
                package.AddResource(KeyOf(i), Enumerable.Repeat((byte)i, 40).ToArray());
            }
            await package.SaveAsAsync(path);
        }
        _fileSystem.SetupFile(path, []); // the existence check of Open Recent and Open Bookmark
        return path;
    }

    private MainWindowViewModel CreateViewModel() =>
        new(_fileSystem, _dialogs, _ => null)
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ShellSettings = new AppSettings(),
        };

    /// <summary>Opens <paramref name="path"/> on the "UI thread" with no gate set, and selects every resource.</summary>
    private async Task<MainWindowViewModel> OpenAsync(string path)
    {
        return await Within(_ui.RunAsync(async () =>
        {
            var vm = CreateViewModel();
            await vm.OpenRecentFileCommand.ExecuteAsync(path);
            vm.HasOpenPackage.Should().BeTrue();
            foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
            return vm;
        }), "the package opens");
    }

    private async Task DisposeOnUiAsync(MainWindowViewModel vm) =>
        await Within(_ui.RunAsync(async () => await vm.DisposeAsync()), "the view model is disposed");

    /// <summary>Awaits <paramref name="task"/>; fails the test with <paramref name="what"/> after <see cref="Timeout"/>.</summary>
    private static async Task Within(Task task, string what)
    {
        if (await Task.WhenAny(task, Task.Delay(Timeout)) != task)
        {
            Assert.Fail($"Timed out after {Timeout.TotalSeconds:N0} s waiting until {what}.");
        }
        await task;
    }

    private static async Task<T> Within<T>(Task<T> task, string what)
    {
        await Within((Task)task, what);
        return await task;
    }

    /// <summary>
    /// Starts <paramref name="command"/> on the "UI thread", waits until <paramref name="gate"/> blocks a call, checks
    /// that the "UI thread" runs <paramref name="whileBlocked"/> meanwhile (it is free) and that the blocked call is not
    /// on it, then releases the gate and waits for the command.
    /// </summary>
    private async Task RunWithBlockedCallAsync(CallGate gate, string call, Func<Task> command, Func<Task>? whileBlocked = null)
    {
        var run = _ui.RunAsync(command);
        try
        {
            await gate.WaitEnteredAsync($"the command calls {call}");

            var ranOnUi = false;
            await Within(_ui.RunAsync(async () =>
            {
                ranOnUi = _ui.IsCurrent;
                if (whileBlocked != null) await whileBlocked();
            }), $"the UI thread runs a posted callback while {call} is blocked (it must not block the UI thread)");
            ranOnUi.Should().BeTrue();
            gate.Thread.Should().NotBe(_ui.ThreadId, $"{call} must not be called on the UI thread");
        }
        finally
        {
            gate.Release();
        }
        await Within(run, "the command ends after the gate was released");
    }

    /// <summary>Blocks the next <see cref="IFileSystemService.FileExistsAsync"/> (and FileExists) of <paramref name="path"/>.</summary>
    private void BlockFileExists(CallGate gate, string path) =>
        _fileSystem.OnFileExists = p =>
        {
            if (p == path) gate.Block();
        };

    /// <summary>Makes the check of <paramref name="path"/> fail with an <see cref="IOException"/>, as a share can.</summary>
    private void FailFileExists(string path) =>
        _fileSystem.OnFileExists = p =>
        {
            if (p == path) throw new IOException("the network share went away");
        };

    /// <summary>Blocks the open of the package file <paramref name="path"/> (the seam of OpenPackageFileAsync).</summary>
    private static void BlockPackageOpen(MainWindowViewModel vm, CallGate gate, string path) =>
        vm.BeforePackageOpenForTesting = p =>
        {
            if (p == path) gate.Block();
        };

    /// <summary>
    /// Starts <paramref name="command"/> on the "UI thread", waits until <paramref name="gate"/> blocks a call, presses
    /// Stop on the "UI thread", and waits for the command to end while the call is still blocked: Stop must abandon
    /// the wait. Returns a task that completes with the late result of the abandoned work, once the test releases the
    /// gate (see AbandonedWorkEndedForTesting).
    /// </summary>
    private async Task<Task<object?>> StopWhileBlockedAsync(MainWindowViewModel vm, CallGate gate, string call, Func<Task> command)
    {
        var late = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.AbandonedWorkEndedForTesting = outcome => late.TrySetResult(outcome);
        var run = _ui.RunAsync(command);
        await gate.WaitEnteredAsync($"the command calls {call}");
        await Within(_ui.RunAsync(() =>
        {
            vm.CanStopBusy.Should().BeTrue($"Stop is offered while {call} waits");
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        }), "Stop is pressed");
        await Within(run, $"the command ends after Stop, while {call} is still blocked");
        return late.Task;
    }

    /// <summary>Releases <paramref name="gate"/>, and waits until the abandoned work ended and the "UI thread" is idle.</summary>
    private async Task<object?> ReleaseLateAsync(CallGate gate, Task<object?> late)
    {
        gate.Release();
        var outcome = await Within(late, "the abandoned work ends");
        await Within(_ui.RunAsync(() => Task.CompletedTask), "the UI thread runs what the late result posted");
        return outcome;
    }

    /// <summary>
    /// After a Stop or a failure: the busy state is free, and another command runs (a new package is made).
    /// </summary>
    private async Task CheckAnotherCommandRunsAsync(MainWindowViewModel vm)
    {
        vm.IsBusy.Should().BeFalse();
        await Within(_ui.RunAsync(async () =>
        {
            vm.NewPackageCommand.CanExecute(null).Should().BeTrue();
            await vm.NewPackageCommand.ExecuteAsync(null);
        }), "a new package is made");
        vm.HasOpenPackage.Should().BeTrue();
        vm.PackagePath.Should().BeEmpty("the new package has no file");
    }

    // ---- The file of an external edit (issue #179) ---------------------------------------------------------------

    /// <summary>
    /// A view model, made on the "UI thread", with a package that holds one text resource, selected, and a text
    /// editor command that ends at once.
    /// </summary>
    private async Task<MainWindowViewModel> CreateWithTextResourceAsync()
    {
        var key = new ResourceKey(0x03B33DDF, 0, 0x3333);
        return await Within(_ui.RunAsync(async () =>
        {
            var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null)
            {
                ResourceOpsDialogs = _ops,
                SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
                ShellSettings = new AppSettings { TextEditorCommand = "ed" },
                ProcessLauncher = new FakeLauncher(),
            };
            var package = DbpfPackage.CreateNew();
            package.AddResource(key, "line one"u8.ToArray());
            await vm.AttachPackageAsync(package, "");
            vm.SelectedResource = vm.Resources.Single(r => r.Key == key);
            await vm.PendingSelectionTask;
            return vm;
        }), "the package is attached");
    }

    [Fact]
    public async Task EditInTextEditor_TheCreateOfTheEditsFolderBlocks_TheUiThreadIsFree_ThenTheEditorRuns()
    {
        // The folder of kept edits is below Documents, which can be a network share (Windows folder redirection).
        var vm = await CreateWithTextResourceAsync();
        using var gate = new CallGate(Timeout);
        _fileSystem.OnCreateDirectory = _ => gate.Block();

        await RunWithBlockedCallAsync(gate, "CreateDirectory", () => vm.EditInTextEditorCommand.ExecuteAsync(null));

        _fileSystem.OnCreateDirectory = null;
        _fileSystem.CreatedDirectories.Should().ContainSingle(d => d.EndsWith(Path.Combine("TS4Tools", "Edits"), StringComparison.Ordinal));
        ((FakeLauncher)vm.ProcessLauncher).Runs.Should().ContainSingle("the editor runs after the create");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task WriteNewFile_TheDeleteOfAFailedWriteInTheEditsFolderBlocks_TheUiThreadIsFree_ThenTheFileGoesToTemp()
    {
        var edits = ExternalEditFolder.Of(_fileSystem)!;
        _fileSystem.WriteBytesError = file => file.StartsWith(edits, StringComparison.Ordinal)
            ? new IOException("the drive is full")
            : null;
        using var gate = new CallGate(Timeout);
        _fileSystem.OnDeleteFile = file =>
        {
            if (file.StartsWith(edits, StringComparison.Ordinal)) gate.Block();
        };
        string? path = null;

        await RunWithBlockedCallAsync(gate, "DeleteFile",
            async () => path = await ExternalEditFolder.WriteNewFileAsync(_fileSystem, "S4_x.txt", new byte[] { 1 }));

        path.Should().Be(Path.Combine(_fileSystem.GetTempPath(), "S4_x.txt"));
    }

    /// <summary>
    /// <see cref="CreateWithTextResourceAsync"/> with a text editor that runs <paramref name="onRun"/> on the path of
    /// its file.
    /// </summary>
    private async Task<MainWindowViewModel> CreateWithTextEditorAsync(Func<string, Task> onRun)
    {
        var vm = await CreateWithTextResourceAsync();
        await Within(_ui.RunAsync(() =>
        {
            vm.ProcessLauncher = new FakeLauncher(onRun);
            return Task.CompletedTask;
        }), "the editor is set");
        return vm;
    }

    /// <summary>An editor that saves <paramref name="edited"/> to its file, with a later write time.</summary>
    private Func<string, Task> SaveInEditor(byte[] edited) => async file =>
    {
        await _fileSystem.WriteAllBytesAsync(file, edited);
        _fileSystem.SetupLastWriteTime(file, _fileSystem.GetLastWriteTimeUtc(file).AddSeconds(5));
    };

    /// <summary>The paths below the folder of kept edits that the mock holds a file for.</summary>
    private List<string> FilesOfEdits()
    {
        var edits = ExternalEditFolder.Of(_fileSystem)!;
        return _fileSystem.WrittenFiles.Keys.Where(f => f.StartsWith(edits, StringComparison.Ordinal)).ToList();
    }

    [Fact]
    public async Task EditInTextEditor_TheReadOfTheWriteTimeAfterTheWriteBlocks_TheUiThreadIsFree_ThenTheEditorRuns()
    {
        // Issue #374: each call on the file of the editor leaves the UI thread, as the create of its folder does.
        var vm = await CreateWithTextResourceAsync();
        using var gate = new CallGate(Timeout);
        _fileSystem.OnGetLastWriteTime = _ => gate.Block();

        await RunWithBlockedCallAsync(gate, "GetLastWriteTimeUtc", () => vm.EditInTextEditorCommand.ExecuteAsync(null),
            () =>
            {
                ((FakeLauncher)vm.ProcessLauncher).Runs.Should().BeEmpty("the editor starts after the read of the time");
                return Task.CompletedTask;
            });

        ((FakeLauncher)vm.ProcessLauncher).Runs.Should().ContainSingle();
        vm.StatusMessage.Should().Be("Text editor closed (no changes)");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task EditInTextEditor_TheLookForTheFileAfterTheEditorBlocks_TheUiThreadIsFree_AndTheEditIsPending()
    {
        var vm = await CreateWithTextEditorAsync(_ =>
        {
            // The first look for the file after the exit of the editor blocks.
            _fileSystem.OnFileExists = _ => Gate.Block();
            return Task.CompletedTask;
        });
        using var gate = Gate = new CallGate(Timeout);

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.EditInTextEditorCommand.ExecuteAsync(null),
            async () => (await vm.ConfirmClosePackageAsync()).Should().BeFalse("the edit is pending during the look"));

        vm.StatusMessage.Should().Be("Text editor closed (no changes)");
        FilesOfEdits().Should().BeEmpty("the file of a run with no edit is deleted");
        await DisposeOnUiAsync(vm);
    }

    /// <summary>
    /// Makes the read of the file of the editor fail, as for a file that the editor still holds, and blocks the next
    /// look for a file in <paramref name="gate"/>.
    /// </summary>
    private void FailTheReadThenBlockFileExists(CallGate gate) =>
        _fileSystem.BeforeReadBytes = _ =>
        {
            _fileSystem.OnFileExists = _ => gate.Block();
            throw new IOException("the file is in use");
        };

    /// <summary>The gate of a test whose editor callback sets a hook that blocks.</summary>
    private CallGate Gate { get; set; } = null!;

    [Fact]
    public async Task EditInTextEditor_TheReadOfTheWriteTimeAfterTheEditorBlocks_TheUiThreadIsFree_ThenTheEditIsRead()
    {
        byte[] edited = [.. "line two"u8];
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        var vm = await CreateWithTextEditorAsync(async file =>
        {
            await SaveInEditor(edited)(file);
            _fileSystem.OnGetLastWriteTime = _ => Gate.Block();
        });
        using var gate = Gate = new CallGate(Timeout);

        await RunWithBlockedCallAsync(gate, "GetLastWriteTimeUtc", () => vm.EditInTextEditorCommand.ExecuteAsync(null),
            async () => (await vm.ConfirmClosePackageAsync()).Should().BeFalse("the edit is pending during the read"));

        _dialogs.CommitPrompts.Should().ContainSingle("the changed time makes the file an edit, which is read");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task EditInTextEditor_TheDeleteOfTheFileAfterTheRunBlocks_TheUiThreadIsFree_ThenTheFileIsGone()
    {
        var vm = await CreateWithTextResourceAsync();
        using var gate = new CallGate(Timeout);
        _fileSystem.OnDeleteFile = _ => gate.Block();

        await RunWithBlockedCallAsync(gate, "DeleteFile", () => vm.EditInTextEditorCommand.ExecuteAsync(null),
            async () =>
            {
                FilesOfEdits().Should().ContainSingle("the delete has not ended");
                // Nothing is left to apply or keep, so the package can be closed while the delete waits.
                vm.StatusMessage.Should().Be("Text editor closed (no changes)");
                (await vm.ConfirmClosePackageAsync()).Should().BeTrue("the edit is not pending during the delete");
            });

        FilesOfEdits().Should().BeEmpty();
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task EditInTextEditor_TheChecksAfterAFailedDeleteBlock_TheUiThreadIsFree_AndDisposeDeletesTheFile()
    {
        // The editor still holds its file, so the delete does nothing. The look for the file and the read of its
        // time come after the delete, and each one leaves the UI thread too.
        var vm = await CreateWithTextResourceAsync();
        using var exists = new CallGate(Timeout);
        using var time = new CallGate(Timeout);
        _fileSystem.FailDelete = _ =>
        {
            _fileSystem.OnFileExists = _ => exists.Block();
            _fileSystem.OnGetLastWriteTime = _ => time.Block();
            return true;
        };

        var run = _ui.RunAsync(() => vm.EditInTextEditorCommand.ExecuteAsync(null));
        foreach (var (gate, call) in new[] { (exists, "FileExists"), (time, "GetLastWriteTimeUtc") })
        {
            await gate.WaitEnteredAsync($"the last step calls {call}");
            await Within(_ui.RunAsync(() => Task.CompletedTask), $"the UI thread is free while {call} is blocked");
            gate.Thread.Should().NotBe(_ui.ThreadId, $"{call} must not be called on the UI thread");
            gate.Release();
        }

        await Within(run, "the command ends");
        FilesOfEdits().Should().ContainSingle("the delete failed");
        _fileSystem.FailDelete = null;
        _fileSystem.OnFileExists = null;
        _fileSystem.OnGetLastWriteTime = null;

        await DisposeOnUiAsync(vm);

        FilesOfEdits().Should().BeEmpty("dispose deletes a file whose delete failed and whose time did not change");
    }

    [Fact]
    public async Task EditInTextEditor_TheViewModelIsDisposedWhileTheLookAfterAFailedDeleteBlocks_TheFileStays()
    {
        // The editor still holds its file, so the delete did nothing, and it can save an edit while the look for the
        // file waits for the share. No write time is recorded yet, so a dispose in that moment must not delete the
        // file: it can hold that edit (issue #179).
        var vm = await CreateWithTextResourceAsync();
        using var gate = new CallGate(Timeout);
        _fileSystem.FailDelete = _ =>
        {
            _fileSystem.OnFileExists = _ => gate.Block();
            return true;
        };

        var run = _ui.RunAsync(() => vm.EditInTextEditorCommand.ExecuteAsync(null));
        try
        {
            await gate.WaitEnteredAsync("the last step looks for the file after the delete");
            var file = FilesOfEdits().Should().ContainSingle("the delete failed").Subject;
            byte[] savedLater = [4, 2];
            _fileSystem.SetupFile(file, savedLater);
            _fileSystem.FailDelete = null;

            await DisposeOnUiAsync(vm);

            _fileSystem.SingleFileWith(savedLater).Should().Be(file, "dispose deletes no file whose delete can have failed");
        }
        finally
        {
            gate.Release();
        }

        await Within(run, "the command ends after the gate was released");
    }

    [Fact]
    public async Task EditInTextEditor_TheEditorDidNotStart_TheWindowCanCloseWhileTheDeleteBlocks_AndNoQuestionIsAsked()
    {
        // The editor is recorded as open right before its start. After a failed start, a close of the window during
        // the delete must not ask about a program that never opened: the fake dialogs fail the test for a question.
        var vm = await CreateWithTextEditorAsync(_ => throw new InvalidOperationException("no such editor"));
        using var gate = new CallGate(Timeout);
        _fileSystem.OnDeleteFile = _ => gate.Block();

        await RunWithBlockedCallAsync(gate, "DeleteFile", () => vm.EditInTextEditorCommand.ExecuteAsync(null),
            async () =>
            {
                vm.StatusMessage.Should().Be("Text editor error: no such editor");
                (await vm.PrepareWindowCloseAsync()).Should().BeTrue("no program is open and no edit is pending");
                vm.StatusMessage.Should().Be("Text editor error: no such editor");
            });

        _ops.Messages.Should().BeEmpty();
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task EditInTextEditor_TheViewModelIsDisposedWhileTheDeleteBlocks_DisposeDeletesTheFile()
    {
        // The editor did not start, so the window can close during the last step. The process can end before a
        // delete on the thread pool ran: dispose deletes the file itself.
        var vm = await CreateWithTextEditorAsync(_ => throw new InvalidOperationException("no such editor"));
        using var gate = new CallGate(Timeout);
        var deletes = 0;
        _fileSystem.OnDeleteFile = _ =>
        {
            if (Interlocked.Increment(ref deletes) == 1) gate.Block();
        };

        var run = _ui.RunAsync(() => vm.EditInTextEditorCommand.ExecuteAsync(null));
        try
        {
            await gate.WaitEnteredAsync("the last step deletes the file");
            FilesOfEdits().Should().ContainSingle("the first delete is blocked");

            await DisposeOnUiAsync(vm);

            FilesOfEdits().Should().BeEmpty("dispose deleted the file while the first delete was blocked");
        }
        finally
        {
            gate.Release();
        }

        await Within(run, "the command ends after the gate was released");
    }

    [Fact]
    public async Task EditInTextEditor_TheLookForAKeptFileBlocks_TheUiThreadIsFree_AndTheStatusNamesTheFile()
    {
        byte[] edited = [.. "line two"u8];
        string? editorFile = null;
        var vm = await CreateWithTextEditorAsync(async file =>
        {
            editorFile = file;
            await SaveInEditor(edited)(file);
        });
        // The read of the edit fails, so the edit is not applied and its file is kept. The look for the file in the
        // last step is the first one after the read.
        using var gate = new CallGate(Timeout);
        FailTheReadThenBlockFileExists(gate);

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.EditInTextEditorCommand.ExecuteAsync(null));

        vm.StatusMessage.Should().Be(
            $"Text editor error: the file is in use. The edited data was kept: {ErrorText.Redact(editorFile!)}. {ExternalEditFolder.KeptFileHint}");
        _fileSystem.SingleFileWith(edited).Should().Be(editorFile);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task EditInTextEditor_AStatusSetWhileTheLookForAKeptFileBlocks_IsReplacedByAMessageThatNamesTheFile()
    {
        byte[] edited = [.. "line two"u8];
        string? editorFile = null;
        var vm = await CreateWithTextEditorAsync(async file =>
        {
            editorFile = file;
            await SaveInEditor(edited)(file);
        });
        using var gate = new CallGate(Timeout);
        FailTheReadThenBlockFileExists(gate);

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.EditInTextEditorCommand.ExecuteAsync(null),
            () =>
            {
                vm.StatusMessage = "Another operation ended";
                return Task.CompletedTask;
            });

        vm.StatusMessage.Should().Be(
            $"Changes from an external program were not applied. The edited data was kept: {ErrorText.Redact(editorFile!)}. {ExternalEditFolder.KeptFileHint}",
            "the note about the file does not go onto the end of the status of another operation");
        await DisposeOnUiAsync(vm);
    }

    // ---- Export to Package -------------------------------------------------------------------------------------

    [Fact]
    public async Task ExportToPackage_TheCheckOfTheTargetBlocks_TheUiThreadIsFree_AndTheBusyStateIsHeld()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("source.package", 2));
        var target = Path.Combine(_tempDir, "target.package");
        _ops.ExportPackages.Enqueue(target);
        using var gate = new CallGate(Timeout);
        BlockFileExists(gate, target);

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.ExportToPackageCommand.ExecuteAsync(null),
            whileBlocked: async () =>
            {
                // The decision: the busy state is held from before the check, so nothing can change the package and no
                // command starts, this one included.
                vm.IsBusy.Should().BeTrue();
                vm.StatusMessage.Should().Be("Exporting...");
                vm.ExportToPackageCommand.CanExecute(null).Should().BeFalse();
                vm.ClosePackageCommand.CanExecute(null).Should().BeFalse();
                await vm.ClosePackageCommand.ExecuteAsync(null);
                vm.HasOpenPackage.Should().BeTrue("a close is refused while the check waits");
            });

        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Exported 2 resources");
        await using (var written = await DbpfPackage.OpenAsync(target))
        {
            written.Resources.Should().HaveCount(2);
        }
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ExportToPackage_StopWhileTheCheckOfTheTargetBlocks_OpensNoTarget_AsksNothing_AndWritesNothing()
    {
        // The target is there, so without the stop after the check the export would open it and ask about duplicates.
        var vm = await OpenAsync(await CreatePackageFileAsync("source.package", 2));
        var target = await CreatePackageFileAsync("target.package", 1);
        var before = await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken);
        var opened = 0;
        vm.ExportTargetOpenedForTesting = _ => opened++;
        _ops.ExportPackages.Enqueue(target);
        using var gate = new CallGate(Timeout);
        BlockFileExists(gate, target);

        // The decision: Stop abandons the wait at once (the check may never return), and the late answer is ignored.
        var late = await StopWhileBlockedAsync(vm, gate, "FileExists", () => vm.ExportToPackageCommand.ExecuteAsync(null));

        vm.ShouldShowStopReport(_ops, new StopReport(0, 2, StopUnit.ResourcesWrittenToPackage, new StopPackageState.NotChanged()) { Target = "target.package" });
        await CheckAnotherCommandRunsAsync(vm);
        var status = vm.StatusMessage;
        (await ReleaseLateAsync(gate, late)).Should().Be(true, "the late answer: the target is there");
        opened.Should().Be(0, "the target is not opened after the stop, also when the check answers later");
        _ops.Calls.Should().NotContain(nameof(FakeResourceOpsDialogService.AskExportDuplicatesAsync));
        vm.StatusMessage.Should().Be(status);
        (await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken)).Should().Equal(before);
        await DisposeOnUiAsync(vm);
    }

    // ---- Import of a list of files -----------------------------------------------------------------------------

    /// <summary>A resource file named with the key of resource <paramref name="index"/>, known to the mock.</summary>
    private string ImportFile(string folder, int index)
    {
        var file = Path.Combine(folder, Tgin.From(KeyOf(index)).ToFileName());
        _fileSystem.SetupFile(file, Enumerable.Repeat((byte)0xEE, 16).ToArray());
        return file;
    }

    [Fact]
    public async Task ImportBatchFiles_TheChecksOfThePathsBlock_TheUiThreadIsFree_InOneCallForTheWholeList()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        // A folder of the mock with one file (the mock answers the walk of the folder), and a loose file.
        var folder = "/drop";
        var inFolder = ImportFile(folder, 5);
        _fileSystem.SetupDirectory(folder);
        var loose = ImportFile("/loose", 6);
        var missing = "/loose/missing.bin";
        var calls = new ConcurrentQueue<IReadOnlyList<string>>();
        using var gate = new CallGate(Timeout);
        _fileSystem.OnGetPathKinds = paths =>
        {
            calls.Enqueue(paths);
            gate.Block();
        };

        await RunWithBlockedCallAsync(gate, "GetPathKindsAsync",
            () => vm.ImportBatchFilesAsync([folder, loose, missing], "File(s)->Drop"),
            whileBlocked: async () =>
            {
                // The decision: the busy state is held from before the checks, so nothing can change the package and
                // no command starts.
                vm.IsBusy.Should().BeTrue();
                vm.ClosePackageCommand.CanExecute(null).Should().BeFalse();
                await vm.ClosePackageCommand.ExecuteAsync(null);
                vm.HasOpenPackage.Should().BeTrue("a close is refused while the checks wait");
                _ops.BatchesShown.Should().BeEmpty("the dialog opens after the checks");
            });

        calls.Should().ContainSingle("the paths are checked in one hop").Which.Should().Equal(folder, loose, missing);
        _ops.BatchesShown.Should().ContainSingle().Which.Items.Should().Equal(inFolder, loose);
        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Imported 2 of 2 file(s)");
        vm.Resources.Select(r => r.Key).Should().Contain([KeyOf(5), KeyOf(6)]);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportBatchFiles_StopWhileTheChecksOfThePathsBlock_ImportsNoFile()
    {
        // The decision: Stop ends the checks at once, also while a query waits; nothing is imported, no dialog opens,
        // and the late answer is ignored.
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var files = new[] { ImportFile("/loose", 5), ImportFile("/loose", 6) };
        using var gate = new CallGate(Timeout);
        _fileSystem.OnGetPathKinds = _ => gate.Block();

        var late = await StopWhileBlockedAsync(vm, gate, "GetPathKindsAsync", () => vm.ImportBatchFilesAsync(files, "Batch Import"));

        vm.StatusMessage.Should().Be(MainWindowViewModel.ImportCheckStoppedStatus);
        vm.IsBusy.Should().BeFalse();
        var rows = vm.Resources.Select(r => r.Key).ToList();
        await ReleaseLateAsync(gate, late);
        _ops.BatchesShown.Should().BeEmpty("the dialog does not open after the stop, also when the check answers later");
        vm.Resources.Select(r => r.Key).Should().Equal(rows);
        vm.StatusMessage.Should().Be(MainWindowViewModel.ImportCheckStoppedStatus);
        _fileSystem.OperationLog.Should().NotContain(o => o.StartsWith("ReadAllBytesAsync: /loose", StringComparison.Ordinal));
        await CheckAnotherCommandRunsAsync(vm);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportDroppedFiles_TheCheckOfADroppedFileBlocks_TheUiThreadIsFree_AndTheFileGoesToResourceDetails()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var file = ImportFile("/loose", 5);
        using var gate = new CallGate(Timeout);
        _fileSystem.OnGetPathKinds = _ => gate.Block();

        await RunWithBlockedCallAsync(gate, "GetPathKindsAsync", () => vm.ImportDroppedFilesAsync([file]));

        vm.IsBusy.Should().BeFalse();
        _ops.DetailsShown.Should().ContainSingle("one dropped file goes to Resource Details, as before")
            .Which.Filename.Should().Be(file);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportDroppedFiles_WhileTheCheckOfADroppedFolderBlocks_NothingElseRuns_AndTheImportChecksItOnce()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var folder = "/drop";
        var inFolder = ImportFile(folder, 5);
        _fileSystem.SetupDirectory(folder);
        var other = ImportFile("/loose", 6);
        var calls = new ConcurrentQueue<IReadOnlyList<string>>();
        using var gate = new CallGate(Timeout);
        _fileSystem.OnGetPathKinds = paths =>
        {
            calls.Enqueue(paths);
            if (paths.Contains(folder)) gate.Block();
        };
        var before = vm.StatusMessage;
        string? statusAtDialog = null;
        _ops.WhileImportBatchIsShown = () =>
        {
            statusAtDialog = vm.StatusMessage;
            return Task.CompletedTask;
        };

        await RunWithBlockedCallAsync(gate, "GetPathKindsAsync", () => vm.ImportDroppedFilesAsync([folder]),
            whileBlocked: async () =>
            {
                // The decision: the busy state is held for the check, with Stop; no other command starts.
                vm.IsBusy.Should().BeTrue();
                vm.CanStopBusy.Should().BeTrue("Stop abandons a check that waits");
                vm.StatusMessage.Should().Be("Importing...");
                await vm.ImportDroppedFilesAsync([other]);
                await vm.ClosePackageCommand.ExecuteAsync(null);
                vm.HasOpenPackage.Should().BeTrue("a close is refused while the check waits");
            });

        calls.Should().ContainSingle("one check serves the drop and the Import Batch after it, and the second drop was refused")
            .Which.Should().Equal(folder);
        statusAtDialog.Should().Be(before, "the status of the wait goes with it");
        _ops.BatchesShown.Should().ContainSingle().Which.Items.Should().Equal(inFolder);
        _ops.DetailsShown.Should().BeEmpty("the refused drop of the other file did not start");
        vm.StatusMessage.Should().Be("Imported 1 of 1 file(s)");
        await DisposeOnUiAsync(vm);
    }

    // ---- The walk of a dropped or listed folder (GitHub issue 335) ----------------------------------------------

    [Fact]
    public async Task ImportDroppedFiles_TheWalkOfAFolderBlocks_TheUiThreadIsFree_AndTheDialogListsTheFilesInTheOrderOfTheWalk()
    {
        // The decision: the walk goes through the file system service (the walk that the dialog uses too), off the UI
        // thread, and the files of each folder come after the files of its folders.
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var folder = "/drop";
        var own = ImportFile(folder, 5);
        var inSub = ImportFile(Path.Combine(folder, "sub"), 6);
        _fileSystem.SetupDirectory(folder);
        using var gate = new CallGate(Timeout);
        _fileSystem.OnGetFilesRecursive = _ => gate.Block();

        await RunWithBlockedCallAsync(gate, "GetFilesRecursiveAsync", () => vm.ImportDroppedFilesAsync([folder]),
            whileBlocked: async () =>
            {
                vm.IsBusy.Should().BeTrue();
                vm.CanStopBusy.Should().BeTrue("Stop abandons a walk that waits");
                await vm.ClosePackageCommand.ExecuteAsync(null);
                vm.HasOpenPackage.Should().BeTrue("a close is refused while the walk waits");
                _ops.BatchesShown.Should().BeEmpty("the dialog opens after the walk");
            });

        _fileSystem.OperationLog.Should().ContainSingle(o => o.StartsWith("GetFilesRecursiveAsync:", StringComparison.Ordinal))
            .Which.Should().Be($"GetFilesRecursiveAsync: {folder}");
        _ops.BatchesShown.Should().ContainSingle().Which.Items.Should().Equal(inSub, own);
        vm.StatusMessage.Should().Be("Imported 2 of 2 file(s)");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportBatchFiles_StopWhileTheWalkOfAFolderBlocks_ImportsNoFile_AndTheStatusSaysSo()
    {
        // The decision: Stop ends the walk at once, also while a listing waits; nothing is imported, no dialog opens,
        // and the late answer is ignored.
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var folder = "/drop";
        ImportFile(folder, 5);
        var loose = ImportFile("/loose", 6);
        _fileSystem.SetupDirectory(folder);
        using var gate = new CallGate(Timeout);
        // The listing of the folder blocks after the check of the token, so that the walk gives its list later.
        _fileSystem.OnGetFilesRecursiveFolder = _ => gate.Block();

        var late = await StopWhileBlockedAsync(vm, gate, "GetFilesRecursiveAsync",
            () => vm.ImportBatchFilesAsync([loose, folder], "Batch Import"));

        vm.StatusMessage.Should().Be(MainWindowViewModel.ImportWalkStoppedStatus);
        var rows = vm.Resources.Select(r => r.Key).ToList();
        (await ReleaseLateAsync(gate, late)).Should().BeAssignableTo<IReadOnlyList<string>>("the walk answers later");
        _ops.BatchesShown.Should().BeEmpty("the dialog does not open after the stop, also when the walk answers later");
        _ops.Messages.Should().BeEmpty();
        vm.Resources.Select(r => r.Key).Should().Equal(rows);
        vm.StatusMessage.Should().Be(MainWindowViewModel.ImportWalkStoppedStatus);
        _fileSystem.OperationLog.Should().NotContain(o => o.StartsWith("ReadAllBytesAsync:", StringComparison.Ordinal));
        await CheckAnotherCommandRunsAsync(vm);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportBatchFiles_TheWalkOfAFolderFails_ImportsNoFile_AndAMessageShowsTheErrorAfterTheStateIsFree()
    {
        // The decision: a folder that cannot be listed ends the command with nothing imported (the walk is all or
        // nothing, so a loose file of the same list is not imported either), and a message gives the reason.
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var folder = "/drop";
        ImportFile(folder, 5);
        var loose = ImportFile("/loose", 6);
        _fileSystem.SetupDirectory(folder);
        var before = vm.StatusMessage;
        _fileSystem.OnGetFilesRecursive = _ => throw new UnauthorizedAccessException("access to /drop/private is denied");
        var busyAtMessage = true;
        _ops.WhileMessageIsShown = () =>
        {
            busyAtMessage = vm.IsBusy;
            return Task.CompletedTask;
        };

        await Within(_ui.RunAsync(() => vm.ImportBatchFilesAsync([loose, folder], "Batch Import")), "the command ends");

        vm.StatusMessage.Should().Be(before);
        _ops.Messages.Should().ContainSingle().Which.Should()
            .Be($"Could not read the folder {folder}. Nothing was imported.\n\naccess to /drop/private is denied");
        _ops.MessageTitles.Should().Equal("Batch Import");
        busyAtMessage.Should().BeFalse("the message shows after the state is released");
        _ops.BatchesShown.Should().BeEmpty();
        _fileSystem.OperationLog.Should().NotContain(o => o.StartsWith("ReadAllBytesAsync:", StringComparison.Ordinal));
        await CheckAnotherCommandRunsAsync(vm);
        await DisposeOnUiAsync(vm);
    }

    // ---- Open Recent and Open Bookmark -------------------------------------------------------------------------

    /// <summary>
    /// The decision for Open Recent and Open Bookmark, checked while the check of <paramref name="path"/> blocks: the
    /// busy state is held for the check, the status names the file, Stop is offered, and the commands that open,
    /// close or replace a package are refused, so the package that was open before the check is still open after it.
    /// </summary>
    private static async Task CheckWhileTheOpenWaitsAsync(MainWindowViewModel vm, string openBefore, string other)
    {
        vm.IsBusy.Should().BeTrue();
        vm.StatusMessage.Should().Be($"Opening {Path.GetFileName(other)}...");
        vm.CanStopBusy.Should().BeTrue("Stop abandons a check that waits");
        vm.OpenRecentFileCommand.CanExecute(openBefore).Should().BeFalse();
        vm.OpenBookmarkCommand.CanExecute(openBefore).Should().BeFalse();
        vm.ClosePackageCommand.CanExecute(null).Should().BeFalse();

        // A command that runs anyway (from code, with no check of CanExecute) is refused by the busy state.
        await vm.OpenRecentFileCommand.ExecuteAsync(openBefore);
        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.NewPackageCommand.ExecuteAsync(null);
        vm.PackagePath.Should().Be(openBefore, "nothing replaces or closes the open package while the check waits");
        vm.IsBusy.Should().BeTrue("the refused commands do not end the busy state of the check");
    }

    [Fact]
    public async Task OpenRecentFile_TheCheckOfTheFileBlocks_TheUiThreadIsFree_AndTheFileOpens()
    {
        var first = await CreatePackageFileAsync("first.package", 1);
        var other = await CreatePackageFileAsync("other.package", 3);
        var vm = await OpenAsync(first);
        using var gate = new CallGate(Timeout);
        BlockFileExists(gate, other);

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.OpenRecentFileCommand.ExecuteAsync(other));

        vm.IsBusy.Should().BeFalse();
        vm.PackagePath.Should().Be(other);
        vm.StatusMessage.Should().Be("Loaded 3 resources");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task OpenRecentFile_WhileTheCheckBlocks_NoOtherCommandChangesThePackage_AndTheOpenReplacesTheSameOne()
    {
        var first = await CreatePackageFileAsync("first.package", 1);
        var other = await CreatePackageFileAsync("other.package", 3);
        var vm = await OpenAsync(first);
        using var gate = new CallGate(Timeout);
        BlockFileExists(gate, other);

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.OpenRecentFileCommand.ExecuteAsync(other),
            whileBlocked: () => CheckWhileTheOpenWaitsAsync(vm, first, other));

        vm.PackagePath.Should().Be(other, "the open goes on after the check");
        vm.RecentFiles.Select(r => r.Path).Should().StartWith([other]);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task OpenRecentFile_TheFileIsGoneAfterTheCheck_TheStatusSaysSo_AndTheOpenPackageStays()
    {
        var first = await CreatePackageFileAsync("first.package", 1);
        var gone = Path.Combine(_tempDir, "gone.package");
        var vm = await OpenAsync(first);
        using var gate = new CallGate(Timeout);
        BlockFileExists(gate, gone);

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.OpenRecentFileCommand.ExecuteAsync(gone));

        vm.IsBusy.Should().BeFalse();
        vm.PackagePath.Should().Be(first);
        vm.StatusMessage.Should().Be($"File not found: {gone}");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task OpenRecentFile_CancelAtTheQuestionAfterTheCheck_TheStatusIsTheOneFromBefore()
    {
        // The status of the wait ("Opening ...") must not stay when the open stops at its question about unsaved
        // changes.
        var other = await CreatePackageFileAsync("other.package", 3);
        var vm = await Within(_ui.RunAsync(async () =>
        {
            var model = CreateViewModel();
            await model.NewPackageCommand.ExecuteAsync(null);
            return model;
        }), "a new package is made");
        vm.IsPackageDirty.Should().BeTrue("a new package is unsaved");
        var before = vm.StatusMessage;
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);
        string? statusAtQuestion = null;
        _dialogs.WhileSavePromptIsShown = () =>
        {
            statusAtQuestion = vm.StatusMessage;
            return Task.CompletedTask;
        };
        using var gate = new CallGate(Timeout);
        BlockFileExists(gate, other);

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.OpenRecentFileCommand.ExecuteAsync(other));

        statusAtQuestion.Should().Be(before);
        vm.StatusMessage.Should().Be(before);
        vm.PackagePath.Should().BeEmpty("Cancel stops the open");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task OpenBookmark_TheCheckOfTheFileBlocks_TheUiThreadIsFree_AndTheFileOpensReadOnly()
    {
        var first = await CreatePackageFileAsync("first.package", 1);
        var other = await CreatePackageFileAsync("other.package", 3);
        var vm = await OpenAsync(first);
        using var gate = new CallGate(Timeout);
        BlockFileExists(gate, other);

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.OpenBookmarkCommand.ExecuteAsync("0:" + other));

        vm.IsBusy.Should().BeFalse();
        vm.PackagePath.Should().Be(other);
        vm.IsReadOnly.Should().BeTrue();
        vm.StatusMessage.Should().Be("Opened (read-only): other.package");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task OpenBookmark_WhileTheCheckBlocks_NoOtherCommandChangesThePackage_AndTheOpenReplacesTheSameOne()
    {
        var first = await CreatePackageFileAsync("first.package", 1);
        var other = await CreatePackageFileAsync("other.package", 3);
        var vm = await OpenAsync(first);
        using var gate = new CallGate(Timeout);
        BlockFileExists(gate, other);

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.OpenBookmarkCommand.ExecuteAsync("1:" + other),
            whileBlocked: () => CheckWhileTheOpenWaitsAsync(vm, first, other));

        vm.PackagePath.Should().Be(other, "the open goes on after the check");
        vm.IsReadOnly.Should().BeFalse();
        await DisposeOnUiAsync(vm);
    }

    // ---- Stop during a check that waits, and a check that fails ------------------------------------------------

    [Fact]
    public async Task OpenRecentFile_StopWhileTheCheckBlocks_EndsAtOnce_OpensNothing_AndTheLateAnswerDoesNothing()
    {
        var first = await CreatePackageFileAsync("first.package", 1);
        var other = await CreatePackageFileAsync("other.package", 3);
        var vm = await OpenAsync(first);
        using var gate = new CallGate(Timeout);
        BlockFileExists(gate, other);

        var late = await StopWhileBlockedAsync(vm, gate, "FileExists", () => vm.OpenRecentFileCommand.ExecuteAsync(other));

        vm.StatusMessage.Should().Be(MainWindowViewModel.OpenNoAnswerStatus(other));
        vm.PackagePath.Should().Be(first, "nothing was opened, and the open package stays");
        (await ReleaseLateAsync(gate, late)).Should().Be(true, "the late answer: the file is there");
        vm.PackagePath.Should().Be(first, "the late answer opens nothing");
        vm.StatusMessage.Should().Be(MainWindowViewModel.OpenNoAnswerStatus(other));
        vm.RecentFiles.Select(r => r.Path).Should().Equal([first], "the list does not change");
        await CheckAnotherCommandRunsAsync(vm);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task OpenBookmark_StopWhileTheCheckBlocks_EndsAtOnce_OpensNothing_AndTheLateAnswerDoesNothing()
    {
        var first = await CreatePackageFileAsync("first.package", 1);
        var other = await CreatePackageFileAsync("other.package", 3);
        var vm = await OpenAsync(first);
        using var gate = new CallGate(Timeout);
        BlockFileExists(gate, other);

        var late = await StopWhileBlockedAsync(vm, gate, "FileExists", () => vm.OpenBookmarkCommand.ExecuteAsync("0:" + other));

        vm.StatusMessage.Should().Be(MainWindowViewModel.OpenNoAnswerStatus(other));
        vm.PackagePath.Should().Be(first);
        await ReleaseLateAsync(gate, late);
        vm.PackagePath.Should().Be(first, "the late answer opens nothing");
        vm.StatusMessage.Should().Be(MainWindowViewModel.OpenNoAnswerStatus(other));
        await CheckAnotherCommandRunsAsync(vm);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportDroppedFiles_StopWhileTheCheckBlocks_EndsAtOnce_ImportsNothing_AndTheLateAnswerDoesNothing()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var file = ImportFile("/loose", 5);
        using var gate = new CallGate(Timeout);
        _fileSystem.OnGetPathKinds = _ => gate.Block();

        var late = await StopWhileBlockedAsync(vm, gate, "GetPathKindsAsync", () => vm.ImportDroppedFilesAsync([file]));

        vm.StatusMessage.Should().Be(MainWindowViewModel.ImportCheckStoppedStatus);
        await ReleaseLateAsync(gate, late);
        _ops.DetailsShown.Should().BeEmpty("no import starts after the stop, also when the check answers later");
        _ops.BatchesShown.Should().BeEmpty();
        vm.StatusMessage.Should().Be(MainWindowViewModel.ImportCheckStoppedStatus);
        await CheckAnotherCommandRunsAsync(vm);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task OpenRecentFile_TheCheckFails_TheStateIsFree_TheStatusIsTheOneFromBefore_AndAMessageShowsTheError()
    {
        var first = await CreatePackageFileAsync("first.package", 1);
        var other = await CreatePackageFileAsync("other.package", 3);
        var vm = await OpenAsync(first);
        var before = vm.StatusMessage;
        FailFileExists(other);

        await Within(_ui.RunAsync(() => vm.OpenRecentFileCommand.ExecuteAsync(other)), "the command ends");

        vm.StatusMessage.Should().Be(before);
        vm.PackagePath.Should().Be(first);
        _ops.Messages.Should().ContainSingle().Which.Should().Contain("the network share went away").And.Contain(other);
        _ops.MessageTitles.Should().Equal("Open Recent");
        await CheckAnotherCommandRunsAsync(vm);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task OpenBookmark_TheCheckFails_TheStateIsFree_TheStatusIsTheOneFromBefore_AndAMessageShowsTheError()
    {
        var first = await CreatePackageFileAsync("first.package", 1);
        var other = await CreatePackageFileAsync("other.package", 3);
        var vm = await OpenAsync(first);
        var before = vm.StatusMessage;
        FailFileExists(other);

        await Within(_ui.RunAsync(() => vm.OpenBookmarkCommand.ExecuteAsync("1:" + other)), "the command ends");

        vm.StatusMessage.Should().Be(before);
        vm.PackagePath.Should().Be(first);
        _ops.Messages.Should().ContainSingle().Which.Should().Contain("the network share went away");
        _ops.MessageTitles.Should().Equal("Open Bookmark");
        await CheckAnotherCommandRunsAsync(vm);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ExportToPackage_TheCheckFails_TheStateIsFree_TheStatusIsTheOneFromBefore_AndAMessageShowsTheError()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("source.package", 2));
        var target = Path.Combine(_tempDir, "target.package");
        _ops.ExportPackages.Enqueue(target);
        var before = vm.StatusMessage;
        FailFileExists(target);

        await Within(_ui.RunAsync(() => vm.ExportToPackageCommand.ExecuteAsync(null)), "the command ends");

        vm.StatusMessage.Should().Be(before);
        _ops.Messages.Should().ContainSingle().Which.Should().Contain("the network share went away").And.Contain(target);
        File.Exists(target).Should().BeFalse("nothing was written");
        await CheckAnotherCommandRunsAsync(vm);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportDroppedFiles_TheCheckFails_TheStateIsFree_TheStatusIsTheOneFromBefore_AndAMessageShowsTheError()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var file = ImportFile("/loose", 5);
        var before = vm.StatusMessage;
        _fileSystem.OnGetPathKind = _ => throw new IOException("the network share went away");

        await Within(_ui.RunAsync(() => vm.ImportDroppedFilesAsync([file])), "the command ends");

        vm.StatusMessage.Should().Be(before);
        _ops.Messages.Should().ContainSingle().Which.Should().Contain("the network share went away");
        _ops.DetailsShown.Should().BeEmpty();
        await CheckAnotherCommandRunsAsync(vm);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportBatchFiles_TheCheckFails_TheStateIsFree_TheStatusIsTheOneFromBefore_AndAMessageShowsTheError()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var files = new[] { ImportFile("/loose", 5), ImportFile("/loose", 6) };
        var before = vm.StatusMessage;
        _fileSystem.OnGetPathKind = i =>
        {
            if (i == 1) throw new IOException("the network share went away");
        };
        var busyAtMessage = true;
        _ops.WhileMessageIsShown = () =>
        {
            busyAtMessage = vm.IsBusy;
            return Task.CompletedTask;
        };

        await Within(_ui.RunAsync(() => vm.ImportBatchFilesAsync(files, "Batch Import")), "the command ends");

        vm.StatusMessage.Should().Be(before);
        _ops.Messages.Should().ContainSingle().Which.Should().Contain("the network share went away");
        busyAtMessage.Should().BeFalse("the message shows after the state is released");
        _ops.BatchesShown.Should().BeEmpty();
        await CheckAnotherCommandRunsAsync(vm);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportDroppedFiles_ALongDropShowsTheCountOfPathsChecked_AndAStatusSetMeanwhileStays()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var step = FileSystemService.PathKindsProgressStep;
        var paths = Enumerable.Range(0, step * 2).Select(i => $"/loose/missing{i}.bin").ToList();
        using var gate = new CallGate(Timeout);
        _fileSystem.OnGetPathKind = i =>
        {
            if (i == step + 1) gate.Block();
        };
        string? statusAtDialog = null;
        _ops.WhileImportBatchIsShown = () =>
        {
            statusAtDialog = vm.StatusMessage;
            return Task.CompletedTask;
        };

        await RunWithBlockedCallAsync(gate, "GetPathKindsAsync", () => vm.ImportDroppedFilesAsync(paths),
            whileBlocked: async () =>
            {
                // The count of the first step was posted to the UI thread before the query blocked.
                await Task.Yield();
                vm.ProgressText.Should().Be($"Checking: {step:N0} of {paths.Count:N0} paths");
                vm.StatusMessage = "A newer status";
            });

        vm.IsBusy.Should().BeFalse();
        _ops.BatchesShown.Should().ContainSingle().Which.Items.Should().BeEmpty("no path is there");
        statusAtDialog.Should().Be("A newer status", "the end of the check puts back the old status only over its own");
        await DisposeOnUiAsync(vm);
    }

    // ---- The open of a package file ----------------------------------------------------------------------------

    [Fact]
    public async Task OpenRecentFile_TheOpenOfThePackageBlocks_TheUiThreadIsFree_AndTheBusyStateCoversIt()
    {
        var first = await CreatePackageFileAsync("first.package", 1);
        var other = await CreatePackageFileAsync("other.package", 3);
        var vm = await OpenAsync(first);
        using var gate = new CallGate(Timeout);
        BlockPackageOpen(vm, gate, other);

        await RunWithBlockedCallAsync(gate, "DbpfPackage.OpenAsync", () => vm.OpenRecentFileCommand.ExecuteAsync(other),
            whileBlocked: async () =>
            {
                // The decision: the busy state covers the close and the open, with Stop.
                vm.IsBusy.Should().BeTrue();
                vm.CanStopBusy.Should().BeTrue();
                vm.StatusMessage.Should().Be("Loading other.package...");
                vm.HasOpenPackage.Should().BeFalse("the old package is closed before the open, as legacy does");
                await vm.NewPackageCommand.ExecuteAsync(null);
                vm.HasOpenPackage.Should().BeFalse("no other command runs while the open waits");
            });

        vm.IsBusy.Should().BeFalse();
        vm.PackagePath.Should().Be(other);
        vm.StatusMessage.Should().Be("Loaded 3 resources");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task OpenBookmark_StopWhileTheOpenOfThePackageBlocks_EndsAtOnce_AndTheLatePackageIsClosed()
    {
        var first = await CreatePackageFileAsync("first.package", 1);
        var other = await CreatePackageFileAsync("other.package", 3);
        var vm = await OpenAsync(first);
        using var gate = new CallGate(Timeout);
        BlockPackageOpen(vm, gate, other);

        var late = await StopWhileBlockedAsync(vm, gate, "DbpfPackage.OpenAsync",
            () => vm.OpenBookmarkCommand.ExecuteAsync("0:" + other));

        vm.StatusMessage.Should().Be(MainWindowViewModel.OpenNoAnswerStatus(other));
        vm.HasOpenPackage.Should().BeFalse("the old package was closed before the open");
        await CheckAnotherCommandRunsAsync(vm);
        var package = (await ReleaseLateAsync(gate, late)).Should().BeOfType<DbpfPackage>().Subject;
        var read = () => package.OpenFileStamp();
        read.Should().Throw<ObjectDisposedException>("the package that opened late is closed");
        vm.PackagePath.Should().BeEmpty("the late package is not attached");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ExportToPackage_TheOpenOfAnExistingTargetBlocks_TheUiThreadIsFree_ThenTheExportGoesOn()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("source.package", 2));
        var target = await CreatePackageFileAsync("target.package", 1);
        _ops.ExportPackages.Enqueue(target);
        using var gate = new CallGate(Timeout);
        BlockPackageOpen(vm, gate, target);

        await RunWithBlockedCallAsync(gate, "DbpfPackage.OpenAsync", () => vm.ExportToPackageCommand.ExecuteAsync(null),
            whileBlocked: () =>
            {
                vm.IsBusy.Should().BeTrue();
                vm.CanStopBusy.Should().BeTrue();
                vm.StatusMessage.Should().Be("Exporting...");
                return Task.CompletedTask;
            });

        _ops.Calls.Should().Contain(nameof(FakeResourceOpsDialogService.AskExportDuplicatesAsync));
        vm.IsBusy.Should().BeFalse();
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ExportToPackage_StopWhileTheOpenOfTheTargetBlocks_EndsAtOnce_AndTheLateTargetIsClosedUnchanged()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("source.package", 2));
        var target = await CreatePackageFileAsync("target.package", 1);
        var before = await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken);
        _ops.ExportPackages.Enqueue(target);
        using var gate = new CallGate(Timeout);
        BlockPackageOpen(vm, gate, target);

        var late = await StopWhileBlockedAsync(vm, gate, "DbpfPackage.OpenAsync", () => vm.ExportToPackageCommand.ExecuteAsync(null));

        vm.ShouldShowStopReport(_ops, new StopReport(0, 2, StopUnit.ResourcesWrittenToPackage, new StopPackageState.NotChanged()) { Target = "target.package" });
        await CheckAnotherCommandRunsAsync(vm);
        var package = (await ReleaseLateAsync(gate, late)).Should().BeOfType<DbpfPackage>().Subject;
        var read = () => package.OpenFileStamp();
        read.Should().Throw<ObjectDisposedException>("the target that opened late is closed");
        _ops.Calls.Should().NotContain(nameof(FakeResourceOpsDialogService.AskExportDuplicatesAsync));
        (await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken)).Should().Equal(before);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportFromPackages_TheOpenOfAPackageBlocks_TheUiThreadIsFree_ThenTheImportGoesOn()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var source = await CreateSourcePackageAsync();
        _ops.Packages.Enqueue([source]);
        _ops.YesNoCancelAnswer = YesNoCancelResult.No;
        using var gate = new CallGate(Timeout);
        BlockPackageOpen(vm, gate, source);

        await RunWithBlockedCallAsync(gate, "DbpfPackage.OpenAsync", () => vm.ImportFromPackagesAsync("Import"),
            whileBlocked: () =>
            {
                vm.IsBusy.Should().BeTrue();
                vm.CanStopBusy.Should().BeTrue();
                return Task.CompletedTask;
            });

        vm.IsBusy.Should().BeFalse();
        vm.Resources.Select(r => r.Key).Should().Contain(KeyOf(9));
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportFromPackages_StopWhileTheOpenOfAPackageBlocks_EndsAtOnce_ImportsNothing_AndTheLatePackageIsClosed()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var source = await CreateSourcePackageAsync();
        _ops.Packages.Enqueue([source]);
        _ops.YesNoCancelAnswer = YesNoCancelResult.No;
        using var gate = new CallGate(Timeout);
        BlockPackageOpen(vm, gate, source);

        var late = await StopWhileBlockedAsync(vm, gate, "DbpfPackage.OpenAsync", () => vm.ImportFromPackagesAsync("Import"));

        vm.StatusMessage.Should().StartWith("Stopped");
        vm.Resources.Select(r => r.Key).Should().NotContain(KeyOf(9));
        var package = (await ReleaseLateAsync(gate, late)).Should().BeOfType<DbpfPackage>().Subject;
        var read = () => package.OpenFileStamp();
        read.Should().Throw<ObjectDisposedException>("the package that opened late is closed");
        vm.Resources.Select(r => r.Key).Should().NotContain(KeyOf(9), "the late package imports nothing");
        await CheckAnotherCommandRunsAsync(vm);
        await DisposeOnUiAsync(vm);
    }

    /// <summary>A package to import, with the one resource <see cref="KeyOf"/>(9).</summary>
    private async Task<string> CreateSourcePackageAsync()
    {
        var path = Path.Combine(_tempDir, "source.package");
        await using var package = DbpfPackage.CreateNew();
        package.AddResource(KeyOf(9), new byte[] { 9 });
        await package.SaveAsAsync(path);
        return path;
    }

    [Fact]
    public async Task OpenBookmark_StopWhileTheOldPackageCloses_OpensNothing_AndAsksNoFile()
    {
        // A read-only bookmark: if the load reported an open after the Stop, the status would be "Opened (read-only)".
        var first = await CreatePackageFileAsync("first.package", 1);
        var other = await CreatePackageFileAsync("other.package", 3);
        var vm = await OpenAsync(first);
        var opens = 0;
        vm.BeforePackageOpenForTesting = _ => Interlocked.Increment(ref opens);
        var closing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.WhileClosingPackageForTesting = () =>
        {
            closing.TrySetResult();
            return release.Task;
        };

        var run = _ui.RunAsync(() => vm.OpenBookmarkCommand.ExecuteAsync("0:" + other));
        await Within(closing.Task, "the old package closes");
        await Within(_ui.RunAsync(() =>
        {
            vm.CanStopBusy.Should().BeTrue("the busy state of the open covers the close");
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        }), "Stop is pressed");
        release.SetResult();
        await Within(run, "the command ends");
        vm.WhileClosingPackageForTesting = null;

        opens.Should().Be(0, "the file is not opened after a Stop during the close");
        vm.StatusMessage.Should().Be(MainWindowViewModel.LoadStoppedStatus);
        vm.HasOpenPackage.Should().BeFalse("the old package was closed");
        await CheckAnotherCommandRunsAsync(vm);
        await DisposeOnUiAsync(vm);
    }

    /// <summary>
    /// A long drop of missing paths, blocked first at a path after the first count and then at a path after the second
    /// count. While the first block holds, a close of the package is refused with the text of the "Checking" phase;
    /// then the count moves on. Returns the gate of the second block (entered) and the status from before the drop.
    /// </summary>
    private async Task<(Task Run, CallGate Second, string Before, string Refusal)> RefuseDuringTheCheckingPhaseAsync(
        MainWindowViewModel vm, CallGate first, CallGate second, Action<int>? atPath = null)
    {
        var step = FileSystemService.PathKindsProgressStep;
        var paths = Enumerable.Range(0, step * 3).Select(i => $"/loose/missing{i}.bin").ToList();
        _fileSystem.OnGetPathKind = i =>
        {
            if (i == step + 1) first.Block();
            if (i == step * 2 + 1) second.Block();
            atPath?.Invoke(i);
        };
        var before = vm.StatusMessage;
        var run = _ui.RunAsync(() => vm.ImportDroppedFilesAsync(paths));
        await first.WaitEnteredAsync("the check reaches the first block");
        var refusal = await Within(_ui.RunAsync(async () =>
        {
            await vm.ClosePackageCommand.ExecuteAsync(null);
            return vm.StatusMessage;
        }), "a close is refused");
        refusal.Should().Be($"Checking {step:N0} of {paths.Count:N0}. Wait, or press Stop.");
        first.Release();
        await second.WaitEnteredAsync("the check reaches the second block");
        await Within(_ui.RunAsync(() =>
        {
            vm.ProgressText.Should().Be($"Checking: {step * 2:N0} of {paths.Count:N0} paths", "the count moved after the refusal");
            return Task.CompletedTask;
        }), "the count is shown");
        return (run, second, before, refusal);
    }

    [Fact]
    public async Task ImportDroppedFiles_ARefusalDuringTheCheck_ThenTheCountMoves_AndTheCheckFails_TheStatusFromBeforeComesBack()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        using var first = new CallGate(Timeout);
        using var second = new CallGate(Timeout);
        var step = FileSystemService.PathKindsProgressStep;

        var (run, _, before, _) = await RefuseDuringTheCheckingPhaseAsync(vm, first, second, i =>
        {
            if (i == step * 2 + 1) throw new IOException("the network share went away");
        });
        second.Release();
        await Within(run, "the command ends");

        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be(before, "the refusal was a text of the check, though its count moved since");
        _ops.Messages.Should().ContainSingle().Which.Should().Contain("the network share went away");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportDroppedFiles_ARefusalDuringTheCheck_ThenTheCountMoves_AndAStop_TheStopStatusShows()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        using var first = new CallGate(Timeout);
        using var second = new CallGate(Timeout);

        var (run, _, _, _) = await RefuseDuringTheCheckingPhaseAsync(vm, first, second);
        await Within(_ui.RunAsync(() =>
        {
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        }), "Stop is pressed");
        await Within(run, "the command ends after Stop, while the query is still blocked");
        second.Release();

        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be(MainWindowViewModel.ImportCheckStoppedStatus);
        await DisposeOnUiAsync(vm);
    }

    /// <summary>
    /// Blocks the check of <paramref name="path"/>, and then makes it fail: the test sets a status of its own while
    /// it blocks.
    /// </summary>
    private void BlockThenFailFileExists(CallGate gate, string path) =>
        _fileSystem.OnFileExists = p =>
        {
            if (p != path) return;
            gate.Block();
            throw new IOException("the network share went away");
        };

    [Fact]
    public async Task ExportToPackage_AStatusSetByOtherCodeDuringTheCheck_StaysWhenTheCheckFails()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("source.package", 2));
        var target = Path.Combine(_tempDir, "target.package");
        _ops.ExportPackages.Enqueue(target);
        using var gate = new CallGate(Timeout);
        BlockThenFailFileExists(gate, target);

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.ExportToPackageCommand.ExecuteAsync(null),
            whileBlocked: () =>
            {
                vm.StatusMessage = "A newer status";
                return Task.CompletedTask;
            });

        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("A newer status", "the end of the check puts back the old status only over its own");
        _ops.Messages.Should().ContainSingle().Which.Should().Contain("the network share went away");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task OpenRecentFile_AStatusSetByOtherCodeDuringTheCheck_StaysWhenTheCheckFails()
    {
        var first = await CreatePackageFileAsync("first.package", 1);
        var other = await CreatePackageFileAsync("other.package", 3);
        var vm = await OpenAsync(first);
        using var gate = new CallGate(Timeout);
        BlockThenFailFileExists(gate, other);

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.OpenRecentFileCommand.ExecuteAsync(other),
            whileBlocked: () =>
            {
                vm.StatusMessage = "A newer status";
                return Task.CompletedTask;
            });

        vm.IsBusy.Should().BeFalse();
        vm.PackagePath.Should().Be(first);
        vm.StatusMessage.Should().Be("A newer status", "the end of the check puts back the old status only over its own");
        _ops.Messages.Should().ContainSingle().Which.Should().Contain("the network share went away");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task OpenRecentFile_StopInTheMomentTheCheckFailed_TheStatusFromBeforeComesBack()
    {
        // The check fails, and Stop is pressed before the command sees the failure: the status at the end of the wait
        // is the Stop text of the holder, and the status from before must come back over it.
        var first = await CreatePackageFileAsync("first.package", 1);
        var other = await CreatePackageFileAsync("other.package", 3);
        var vm = await OpenAsync(first);
        using var gate = new CallGate(Timeout);
        _fileSystem.OnFileExists = p =>
        {
            if (p != other) return;
            gate.Block();
            throw new IOException("the network share went away");
        };
        var before = await _ui.RunAsync(() => Task.FromResult(vm.StatusMessage));
        var run = _ui.RunAsync(() => vm.OpenRecentFileCommand.ExecuteAsync(other));
        await gate.WaitEnteredAsync("the check blocks");

        await Within(_ui.RunAsync(() =>
        {
            // The "UI thread" waits here until the failed check posted the continuation of the command, then presses
            // Stop: the continuation runs after this callback.
            var posts = _ui.PostCount;
            gate.Release();
            SpinWait.SpinUntil(() => _ui.PostCount > posts, Timeout).Should().BeTrue("the failed check posts its continuation");
            vm.StopBusyCommand.Execute(null);
            vm.StatusMessage.Should().Be("Stopping: opening other.package...");
            return Task.CompletedTask;
        }), "Stop is pressed");
        await Within(run, "the command ends");

        _ops.Messages.Should().ContainSingle().Which.Should().Contain("the network share went away");
        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be(before);
        await DisposeOnUiAsync(vm);
    }

    // ---- The command line: a Stop of the open of its package also stops its import ------------------------------

    [Fact]
    public async Task CommandLine_StopWhileTheOpenOfThePackageBlocks_TheImportDoesNotRun()
    {
        // Before, the import ran after the Stop: with no package open it made a new package and imported into it.
        var package = await CreatePackageFileAsync("startup.package", 1);
        var source = await CreateSourcePackageAsync();
        var options = CommandLineOptions.Parse([package, "-import", source]);
        options.Errors.Should().BeEmpty();
        var vm = await Within(_ui.RunAsync(() => Task.FromResult(CreateViewModel())), "the view model is made");
        using var gate = new CallGate(Timeout);
        BlockPackageOpen(vm, gate, package);

        var late = await StopWhileBlockedAsync(vm, gate, "DbpfPackage.OpenAsync",
            () => vm.OpenFromCommandLineAsync(options));

        vm.StatusMessage.Should().Be(MainWindowViewModel.OpenNoAnswerStatus(package));
        vm.HasOpenPackage.Should().BeFalse("the import did not make a new package");
        vm.Resources.Should().BeEmpty();
        await ReleaseLateAsync(gate, late);
        vm.HasOpenPackage.Should().BeFalse("the late package is not attached");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task CommandLine_TheOpenOfThePackageFails_TheImportStillRuns_AsLegacy()
    {
        // Legacy imports into a new package when the open failed (MainForm.cs lines 209-226). Only a Stop ends the
        // command line.
        var broken = Path.Combine(_tempDir, "broken.package");
        await File.WriteAllBytesAsync(broken, [1, 2, 3], TestContext.Current.CancellationToken);
        var source = await CreateSourcePackageAsync();
        var options = CommandLineOptions.Parse([broken, "-import", source]);
        options.Errors.Should().BeEmpty();
        var vm = await Within(_ui.RunAsync(() => Task.FromResult(CreateViewModel())), "the view model is made");

        await Within(_ui.RunAsync(() => vm.OpenFromCommandLineAsync(options)), "the command line is handled");

        vm.HasOpenPackage.Should().BeTrue("the import made a new package");
        await DisposeOnUiAsync(vm);
    }

    // ---- Save As: the reopen of the saved file runs off the UI thread --------------------------------------------

    [Fact]
    public async Task SaveAs_TheReopenOfTheSavedFileBlocks_TheUiThreadIsFree_ThenTheNewFileIsOpen()
    {
        var first = await CreatePackageFileAsync("first.package", 2);
        var target = Path.Combine(_tempDir, "saved-as.package");
        var vm = await OpenAsync(first);
        _dialogs.SavePaths.Enqueue(target);
        using var gate = new CallGate(Timeout);
        BlockPackageOpen(vm, gate, target);

        await RunWithBlockedCallAsync(gate, "DbpfPackage.OpenAsync", () => vm.SaveAsCommand.ExecuteAsync(null),
            whileBlocked: () =>
            {
                vm.IsSaving.Should().BeTrue("the save state stays on until the new file is open");
                return Task.CompletedTask;
            });

        vm.IsSaving.Should().BeFalse();
        vm.PackagePath.Should().Be(target);
        vm.ResourceCount.Should().Be(2);
        await DisposeOnUiAsync(vm);
    }

    // ---- The read of a file inside an import (GitHub issue 317) --------------------------------------------------

    /// <summary>
    /// Blocks the read of the bytes of <paramref name="path"/> on a thread-pool thread, as a read on a dropped share
    /// blocks. The mock reads on the calling thread, so the gate runs in a task of its own: the "UI thread" stays free.
    /// </summary>
    private void BlockRead(CallGate gate, string path) =>
        _fileSystem.BeforeReadBytes = p => p == path ? Task.Run(gate.Block) : Task.CompletedTask;

    [Fact]
    public async Task ImportBatchFiles_StopWhileTheReadOfAFileBlocks_EndsAtOnce_KeepsTheFilesBefore_AndTheLateDataIsIgnored()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var files = new[] { ImportFile("/loose", 5), ImportFile("/loose", 6), ImportFile("/loose", 7) };
        using var gate = new CallGate(Timeout);
        BlockRead(gate, files[1]);

        // The decision: Stop abandons the read at once (it may never return). The file before it stays imported, and
        // the status names the file that did not answer and the true count.
        var late = await StopWhileBlockedAsync(vm, gate, "ReadAllBytesAsync", () => vm.ImportBatchFilesAsync(files, "Batch Import"));

        vm.ShouldShowStopReport(_ops,
            new StopReport(1, 3, StopUnit.FilesImported, new StopPackageState.Unsaved()) { NoAnswerPath = files[1] });
        var stoppedText = vm.LastStopReport!.Summary;
        _ops.Messages.Should().ContainSingle();
        vm.IsBusy.Should().BeFalse();
        var rows = vm.Resources.Select(r => r.Key).ToList();
        rows.Should().Contain(KeyOf(5)).And.NotContain(KeyOf(6)).And.NotContain(KeyOf(7));

        // The late data is ignored: nothing more is imported, and the next file is never read.
        (await ReleaseLateAsync(gate, late)).Should().BeOfType<byte[]>();
        vm.Resources.Select(r => r.Key).Should().Equal(rows);
        vm.StatusMessage.Should().Be(stoppedText);
        _fileSystem.OperationLog.Should().NotContain($"ReadAllBytesAsync: {files[2]}");

        // Another command runs: an import of the last file. (A new package would ask about the unsaved import.)
        vm.IsBusy.Should().BeFalse();
        await Within(_ui.RunAsync(() => vm.ImportBatchFilesAsync([files[2]], "Batch Import")), "another import runs");
        vm.StatusMessage.Should().Be("Imported 1 of 1 file(s)");
        vm.Resources.Select(r => r.Key).Should().Contain(KeyOf(7)).And.NotContain(KeyOf(6));
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportDroppedFile_StopWhileTheReadOfTheFileBlocks_EndsAtOnce_AndImportsNothing()
    {
        // One dropped file goes to Resource Details, and its import holds the state with no Stop: one item is never
        // cut off. Stop is offered for the read alone, because a read that never returns would hold the state for good.
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var file = ImportFile("/loose", 5);
        using var gate = new CallGate(Timeout);
        BlockRead(gate, file);

        var late = await StopWhileBlockedAsync(vm, gate, "ReadAllBytesAsync", () => vm.ImportDroppedFilesAsync([file]));

        var stoppedText = $"Stopped waiting for {file}: it did not answer. Nothing was imported.";
        vm.StatusMessage.Should().Be(stoppedText);
        vm.IsBusy.Should().BeFalse();
        (await ReleaseLateAsync(gate, late)).Should().BeOfType<byte[]>();
        vm.Resources.Select(r => r.Key).Should().NotContain(KeyOf(5), "the late data is not imported");
        vm.StatusMessage.Should().Be(stoppedText);
        await CheckAnotherCommandRunsAsync(vm);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportSingleFile_StopIsOfferedWhileTheFileIsRead_NotAtTheDialogBeforeIt()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var file = ImportFile("/loose", 5);
        bool? canStopAtTheDialog = null;
        _ops.OnResourceDetails = _ =>
        {
            canStopAtTheDialog = vm.CanStopBusy;
            return true;
        };
        var canStopInTheRead = false;
        _fileSystem.BeforeReadBytes = _ =>
        {
            canStopInTheRead = vm.CanStopBusy;
            return Task.CompletedTask;
        };

        await Within(_ui.RunAsync(() => vm.ImportSingleFileAsync(file, "Import Resources")), "the import ends");

        canStopAtTheDialog.Should().BeFalse("the dialog comes before the read");
        canStopInTheRead.Should().BeTrue("Stop is offered while the file is read");
        vm.Resources.Select(r => r.Key).Should().Contain(KeyOf(5));
        vm.StatusMessage.Should().Be("Imported 16 bytes");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportDdsAsDst_AfterTheRead_StopIsNotOfferedAgain_WhileTheBusyStateIsStillHeld()
    {
        // The Resource Details dialog comes after the read and before the end of the import: the state is still held.
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        const string file = "/loose/image.dds";
        _fileSystem.SetupFile(file, TS4Tools.Wrappers.DdsImage.CreateSolid(0xFF336699, 8, 8).SaveToDds());
        bool? busyAtTheDialog = null;
        bool? canStopAtTheDialog = null;
        _ops.OnResourceDetails = _ =>
        {
            busyAtTheDialog = vm.IsBusy;
            canStopAtTheDialog = vm.CanStopBusy;
            return true;
        };
        var canStopInTheRead = false;
        _fileSystem.BeforeReadBytes = _ =>
        {
            canStopInTheRead = vm.CanStopBusy;
            return Task.CompletedTask;
        };

        await Within(_ui.RunAsync(() => vm.ImportDdsAsDstFileAsync(file)), "the import ends");

        canStopInTheRead.Should().BeTrue("Stop is offered while the file is read");
        busyAtTheDialog.Should().BeTrue("the dialog is shown while the import holds the busy state");
        canStopAtTheDialog.Should().BeFalse("Stop is not offered again after the read");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportSingleFile_StopAsTheReadEnds_ImportsNothing_AndTheStatusDoesNotBlameTheFile()
    {
        // Stop in the moment between the end of the read and its use: the user asked to stop before the data was used.
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var file = ImportFile("/loose", 5);
        _fileSystem.BeforeReadBytes = _ =>
        {
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await Within(_ui.RunAsync(() => vm.ImportSingleFileAsync(file, "Import Resources")), "the import ends");

        vm.StatusMessage.Should().Be(MainWindowViewModel.SingleImportStoppedStatus);
        vm.Resources.Select(r => r.Key).Should().NotContain(KeyOf(5));
        vm.IsBusy.Should().BeFalse();
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ImportDdsAsDst_StopWhileTheReadOfTheFileBlocks_EndsAtOnce_AndShowsNoDialog()
    {
        // Before, this import held the state with no Stop during its read: a read that never returned held it for good.
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        const string file = "/loose/image.dds";
        _fileSystem.SetupFile(file, [1, 2, 3]);
        using var gate = new CallGate(Timeout);
        BlockRead(gate, file);
        var rows = vm.Resources.Select(r => r.Key).ToList();

        var late = await StopWhileBlockedAsync(vm, gate, "ReadAllBytesAsync", () => vm.ImportDdsAsDstFileAsync(file));

        var stoppedText = $"Stopped waiting for {file}: it did not answer. Nothing was imported.";
        vm.StatusMessage.Should().Be(stoppedText);
        vm.IsBusy.Should().BeFalse();
        (await ReleaseLateAsync(gate, late)).Should().BeOfType<byte[]>();
        _ops.DetailsShown.Should().BeEmpty("the late data does not go on to Resource Details");
        vm.Resources.Select(r => r.Key).Should().Equal(rows);
        vm.StatusMessage.Should().Be(stoppedText);
        await CheckAnotherCommandRunsAsync(vm);
        await DisposeOnUiAsync(vm);
    }
}
