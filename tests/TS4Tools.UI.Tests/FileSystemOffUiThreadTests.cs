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

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.ExportToPackageCommand.ExecuteAsync(null),
            whileBlocked: () =>
            {
                vm.StopBusyCommand.CanExecute(null).Should().BeTrue("Stop is offered during the export");
                vm.StopBusyCommand.Execute(null);
                return Task.CompletedTask;
            });

        vm.IsBusy.Should().BeFalse();
        opened.Should().Be(0, "the target is not opened after the stop");
        _ops.Calls.Should().NotContain(nameof(FakeResourceOpsDialogService.AskExportDuplicatesAsync));
        vm.StatusMessage.Should().Be("Stopped. 0 of 2 resources exported. Nothing was written to target.package.");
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
        // A real folder with one file (the walk of a folder reads the disk), and a loose file.
        var folder = Directory.CreateDirectory(Path.Combine(_tempDir, "drop")).FullName;
        var inFolder = ImportFile(folder, 5);
        await File.WriteAllBytesAsync(inFolder, [0xEE], TestContext.Current.CancellationToken);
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
        // The decision: a Stop pressed during the checks is kept, as a Stop during the walk of a folder is, and takes
        // effect before the first file.
        var vm = await OpenAsync(await CreatePackageFileAsync("open.package", 1));
        var files = new[] { ImportFile("/loose", 5), ImportFile("/loose", 6) };
        using var gate = new CallGate(Timeout);
        _fileSystem.OnGetPathKinds = _ => gate.Block();

        await RunWithBlockedCallAsync(gate, "GetPathKindsAsync", () => vm.ImportBatchFilesAsync(files, "Batch Import"),
            whileBlocked: () =>
            {
                vm.StopBusyCommand.CanExecute(null).Should().BeTrue("Stop is offered during the import");
                vm.StopBusyCommand.Execute(null);
                return Task.CompletedTask;
            });

        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Stopped. 0 of 2 files imported.");
        vm.Resources.Select(r => r.Key).Should().NotContain([KeyOf(5), KeyOf(6)]);
        _fileSystem.OperationLog.Should().NotContain(o => o.StartsWith("ReadAllBytesAsync: /loose", StringComparison.Ordinal));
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
        var folder = Directory.CreateDirectory(Path.Combine(_tempDir, "drop")).FullName;
        var inFolder = ImportFile(folder, 5);
        await File.WriteAllBytesAsync(inFolder, [0xEE], TestContext.Current.CancellationToken);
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
                // The decision: the busy state is held for the check, with no Stop; no other command starts.
                vm.IsBusy.Should().BeTrue();
                vm.CanStopBusy.Should().BeFalse("the check changes nothing, and a stop could not end the wait sooner");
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

    // ---- Open Recent and Open Bookmark -------------------------------------------------------------------------

    /// <summary>
    /// The decision for Open Recent and Open Bookmark, checked while the check of <paramref name="path"/> blocks: the
    /// busy state is held for the check, the status names the file, Stop is not offered, and the commands that open,
    /// close or replace a package are refused, so the package that was open before the check is still open after it.
    /// </summary>
    private static async Task CheckWhileTheOpenWaitsAsync(MainWindowViewModel vm, string openBefore, string other)
    {
        vm.IsBusy.Should().BeTrue();
        vm.StatusMessage.Should().Be($"Opening {Path.GetFileName(other)}...");
        vm.CanStopBusy.Should().BeFalse("the check changes nothing, and a stop could not end the wait sooner");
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
}
