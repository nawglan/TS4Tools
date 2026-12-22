using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests that Save, Save As, Save Copy As and Export to Package write the package off the UI thread, and that Stop
/// ends the wait for a temporary file that does not answer with no change of the package or of a file (GitHub issue
/// 316).
/// </summary>
/// <remarks>
/// Planned difference from legacy: s4pe saves on the UI thread under a wait cursor and cannot stop
/// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 841-928). A <see cref="SingleThreadSynchronizationContext"/>
/// stands in for the UI thread, as in <see cref="FileSystemOffUiThreadTests"/>. A <see cref="CallGate"/> in the seam
/// BeforePackageSaveForTesting blocks the save before Core opens its temporary file, as a dropped network share
/// blocks that open.
/// </remarks>
public sealed class SaveOffUiThreadTests : IDisposable
{
    private const uint ResourceType = 0x00B2D882;

    /// <summary>The longest wait for something that must happen. A test that waits longer fails with a message.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-ui-saveoffui-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly SingleThreadSynchronizationContext _ui = new();

    public SaveOffUiThreadTests() => Directory.CreateDirectory(_tempDir);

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
        _fileSystem.SetupFile(path, []); // the existence check of Open Recent and of Export to Package
        return path;
    }

    private MainWindowViewModel CreateViewModel() =>
        new(_fileSystem, _dialogs, _ => null)
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ShellSettings = new AppSettings(),
        };

    /// <summary>
    /// Opens <paramref name="path"/> on the "UI thread" and marks its first resource deleted, so that the package has
    /// an unsaved change. Every resource is selected afterwards, for an export.
    /// </summary>
    private async Task<MainWindowViewModel> OpenWithChangeAsync(string path)
    {
        return await Within(_ui.RunAsync(async () =>
        {
            var vm = CreateViewModel();
            await vm.OpenRecentFileCommand.ExecuteAsync(path);
            vm.HasOpenPackage.Should().BeTrue();
            vm.SelectedResource = vm.Resources.Single(r => r.Key == KeyOf(0));
            vm.ToggleDeletedCommand.Execute(null);
            vm.IsPackageDirty.Should().BeTrue();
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

    /// <summary>Blocks the next save of <paramref name="path"/> before Core starts (the seam of SavePackageFileAsync).</summary>
    private static void BlockSave(MainWindowViewModel vm, CallGate gate, string path) =>
        vm.BeforePackageSaveForTesting = p =>
        {
            if (p == path) gate.Block();
        };

    /// <summary>
    /// Starts <paramref name="command"/> on the "UI thread", waits until <paramref name="gate"/> blocks the save, checks
    /// that the "UI thread" runs <paramref name="whileBlocked"/> meanwhile (it is free) and that the save is not on it,
    /// then releases the gate and waits for the command.
    /// </summary>
    private async Task RunWithBlockedSaveAsync(CallGate gate, Func<Task> command, Func<Task>? whileBlocked = null)
    {
        var run = _ui.RunAsync(command);
        try
        {
            await gate.WaitEnteredAsync("the command saves");
            run.IsCompleted.Should().BeFalse("the command waits for the save");

            var ranOnUi = false;
            await Within(_ui.RunAsync(async () =>
            {
                ranOnUi = _ui.IsCurrent;
                if (whileBlocked != null) await whileBlocked();
            }), "the UI thread runs a posted callback while the save is blocked (it must not block the UI thread)");
            ranOnUi.Should().BeTrue();
            gate.Thread.Should().NotBe(_ui.ThreadId, "the save must not run on the UI thread");
        }
        finally
        {
            gate.Release();
        }
        await Within(run, "the command ends after the gate was released");
    }

    /// <summary>
    /// Starts <paramref name="command"/> on the "UI thread", waits until <paramref name="gate"/> blocks, presses Stop on
    /// the "UI thread", and waits for the command to end while the call is still blocked. Returns a task that completes
    /// with the late outcome of the abandoned work, once the test releases the gate.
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

    private static async Task<int> CountResourcesAsync(string path)
    {
        await using var package = await DbpfPackage.OpenAsync(path);
        return package.Resources.Count;
    }

    private string[] TemporaryFiles() => Directory.GetFiles(_tempDir, "*.tmp-*");

    /// <summary>The state of the open package that a stopped save must keep: unsaved, with the first resource marked deleted.</summary>
    private static void ShouldKeepTheChange(MainWindowViewModel vm, string path)
    {
        vm.IsBusy.Should().BeFalse();
        vm.IsPackageDirty.Should().BeTrue("nothing was saved");
        vm.PackagePath.Should().Be(path);
        vm.Resources.Single(r => r.Key == KeyOf(0)).IsDeleted.Should().BeTrue("the change is still there");
    }

    // ---- The UI thread is free ---------------------------------------------------------------------------------

    [Fact]
    public async Task Save_TheSaveBlocks_TheUiThreadIsFree_ThenThePackageIsSaved()
    {
        var path = await CreatePackageFileAsync("open.package", 3);
        var vm = await OpenWithChangeAsync(path);
        using var gate = new CallGate(Timeout);
        BlockSave(vm, gate, path);

        await RunWithBlockedSaveAsync(gate, () => vm.SaveCommand.ExecuteAsync(null), whileBlocked: () =>
        {
            vm.IsSaving.Should().BeTrue();
            vm.StatusMessage.Should().Be("Saving open.package...", "the window says what it waits for");
            vm.CanStopBusy.Should().BeTrue("Stop is offered while the save waits for its temporary file");
            return Task.CompletedTask;
        });

        vm.StatusMessage.Should().Be("Package saved");
        vm.IsPackageDirty.Should().BeFalse();
        vm.IsBusy.Should().BeFalse();
        vm.Resources.Should().HaveCount(2, "the deleted resource is gone after the save");
        await DisposeOnUiAsync(vm);
        (await CountResourcesAsync(path)).Should().Be(2);
        TemporaryFiles().Should().BeEmpty();
    }

    [Fact]
    public async Task SaveAs_TheSaveBlocks_TheUiThreadIsFree_ThenTheNewFileIsTheOpenPackage()
    {
        var path = await CreatePackageFileAsync("open.package", 3);
        var target = Path.Combine(_tempDir, "saved.package");
        var vm = await OpenWithChangeAsync(path);
        _dialogs.SavePaths.Enqueue(target);
        using var gate = new CallGate(Timeout);
        BlockSave(vm, gate, target);

        await RunWithBlockedSaveAsync(gate, () => vm.SaveAsCommand.ExecuteAsync(null), whileBlocked: () =>
        {
            vm.IsSaving.Should().BeTrue();
            vm.StatusMessage.Should().Be("Saving saved.package...");
            return Task.CompletedTask;
        });

        vm.StatusMessage.Should().Be("Package saved");
        vm.PackagePath.Should().Be(target);
        vm.IsBusy.Should().BeFalse();
        (await CountResourcesAsync(target)).Should().Be(2);
        await DisposeOnUiAsync(vm);
        (await CountResourcesAsync(path)).Should().Be(3, "the old file is not written");
        TemporaryFiles().Should().BeEmpty();
    }

    [Fact]
    public async Task SaveCopyAs_TheSaveBlocks_TheUiThreadIsFree_ThenTheCopyIsWritten()
    {
        var path = await CreatePackageFileAsync("open.package", 3);
        var copy = Path.Combine(_tempDir, "copy.package");
        var vm = await OpenWithChangeAsync(path);
        _dialogs.SavePaths.Enqueue(copy);
        using var gate = new CallGate(Timeout);
        BlockSave(vm, gate, copy);

        await RunWithBlockedSaveAsync(gate, () => vm.SaveCopyAsCommand.ExecuteAsync(null), whileBlocked: () =>
        {
            vm.IsSaving.Should().BeTrue();
            vm.StatusMessage.Should().Be("Saving copy.package...");
            return Task.CompletedTask;
        });

        vm.StatusMessage.Should().Be("Copy saved to copy.package");
        vm.PackagePath.Should().Be(path);
        vm.IsPackageDirty.Should().BeTrue("a copy does not save the package");
        (await CountResourcesAsync(copy)).Should().Be(2);
        await DisposeOnUiAsync(vm);
        TemporaryFiles().Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExportToPackage_TheSaveOfTheTargetBlocks_TheUiThreadIsFree_ThenTheTargetIsWritten(bool newTarget)
    {
        var vm = await OpenWithChangeAsync(await CreatePackageFileAsync("source.package", 2));
        var target = newTarget ? Path.Combine(_tempDir, "target.package") : await CreatePackageFileAsync("target.package", 0);
        _ops.ExportPackages.Enqueue(target);
        using var gate = new CallGate(Timeout);
        BlockSave(vm, gate, target);

        await RunWithBlockedSaveAsync(gate, () => vm.ExportToPackageCommand.ExecuteAsync(null), whileBlocked: () =>
        {
            vm.IsBusy.Should().BeTrue();
            vm.StatusMessage.Should().Be("Saving target.package...", "the window says what it waits for");
            vm.CanStopBusy.Should().BeTrue("Stop is offered while the export waits for its temporary file");
            return Task.CompletedTask;
        });

        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Exported 2 resources");
        (await CountResourcesAsync(target)).Should().Be(2);
        TemporaryFiles().Should().BeEmpty();
        await DisposeOnUiAsync(vm);
    }

    // ---- Stop while the save waits for its temporary file ------------------------------------------------------

    [Fact]
    public async Task Save_StopWhileTheSaveBlocks_EndsAtOnce_TheLateSaveChangesNothing_AndASecondSaveWorks()
    {
        var path = await CreatePackageFileAsync("open.package", 3);
        var before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        var vm = await OpenWithChangeAsync(path);
        using var gate = new CallGate(Timeout);
        BlockSave(vm, gate, path);

        var late = await StopWhileBlockedAsync(vm, gate, "the save", () => vm.SaveCommand.ExecuteAsync(null));

        var stoppedText = MainWindowViewModel.SaveNoAnswerStatus(path);
        stoppedText.Should().Be($"Stopped waiting for {ErrorText.Redact(path)}: it did not answer. Nothing was saved.");
        vm.StatusMessage.Should().Be(stoppedText);
        ShouldKeepTheChange(vm, path);

        (await ReleaseLateAsync(gate, late)).Should().BeAssignableTo<OperationCanceledException>(
            "the abandoned save ends as a cancellation");
        vm.StatusMessage.Should().Be(stoppedText, "the late end of the save sets no status");
        ShouldKeepTheChange(vm, path);
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
        TemporaryFiles().Should().BeEmpty("the abandoned save removed its temporary file");

        // The way out: the next save works and writes the change.
        vm.BeforePackageSaveForTesting = null;
        await Within(_ui.RunAsync(() => vm.SaveCommand.ExecuteAsync(null)), "the second save ends");
        vm.StatusMessage.Should().Be("Package saved");
        vm.IsPackageDirty.Should().BeFalse();
        await DisposeOnUiAsync(vm);
        (await CountResourcesAsync(path)).Should().Be(2);
    }

    [Fact]
    public async Task Save_ASecondSaveWhileTheAbandonedSaveStillBlocks_Works()
    {
        var path = await CreatePackageFileAsync("open.package", 3);
        var vm = await OpenWithChangeAsync(path);
        using var gate = new CallGate(Timeout);
        BlockSave(vm, gate, path);

        var late = await StopWhileBlockedAsync(vm, gate, "the save", () => vm.SaveCommand.ExecuteAsync(null));
        vm.BeforePackageSaveForTesting = null;
        await Within(_ui.RunAsync(() => vm.SaveCommand.ExecuteAsync(null)), "the second save ends");
        vm.StatusMessage.Should().Be("Package saved");
        var saved = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);

        (await ReleaseLateAsync(gate, late)).Should().BeAssignableTo<OperationCanceledException>();
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(saved,
            "the abandoned save does not write over the second one");
        vm.IsPackageDirty.Should().BeFalse();
        TemporaryFiles().Should().BeEmpty();
        await DisposeOnUiAsync(vm);
        (await CountResourcesAsync(path)).Should().Be(2);
    }

    [Fact]
    public async Task SaveAs_StopWhileTheSaveBlocks_WritesNoTarget_AndKeepsThePackage()
    {
        var path = await CreatePackageFileAsync("open.package", 3);
        var target = Path.Combine(_tempDir, "saved.package");
        var vm = await OpenWithChangeAsync(path);
        _dialogs.SavePaths.Enqueue(target);
        using var gate = new CallGate(Timeout);
        BlockSave(vm, gate, target);

        var late = await StopWhileBlockedAsync(vm, gate, "the save", () => vm.SaveAsCommand.ExecuteAsync(null));

        vm.StatusMessage.Should().Be(MainWindowViewModel.SaveNoAnswerStatus(target));
        ShouldKeepTheChange(vm, path);
        File.Exists(target).Should().BeFalse();

        (await ReleaseLateAsync(gate, late)).Should().BeAssignableTo<OperationCanceledException>();
        File.Exists(target).Should().BeFalse("the abandoned save moves nothing into place");
        TemporaryFiles().Should().BeEmpty();
        ShouldKeepTheChange(vm, path);

        // The way out: Save As again.
        vm.BeforePackageSaveForTesting = null;
        _dialogs.SavePaths.Enqueue(target);
        await Within(_ui.RunAsync(() => vm.SaveAsCommand.ExecuteAsync(null)), "the second Save As ends");
        vm.StatusMessage.Should().Be("Package saved");
        vm.PackagePath.Should().Be(target);
        await DisposeOnUiAsync(vm);
        (await CountResourcesAsync(target)).Should().Be(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExportToPackage_StopWhileTheSaveOfTheTargetBlocks_WritesNothing_AndDisposesTheTargetAfterTheLateSave(bool newTarget)
    {
        var vm = await OpenWithChangeAsync(await CreatePackageFileAsync("source.package", 2));
        var target = newTarget ? Path.Combine(_tempDir, "target.package") : await CreatePackageFileAsync("target.package", 0);
        var before = newTarget ? null : await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken);
        DbpfPackage? targetPackage = null;
        vm.ExportTargetOpenedForTesting = p => targetPackage = p;
        _ops.ExportPackages.Enqueue(target);
        using var gate = new CallGate(Timeout);
        BlockSave(vm, gate, target);

        var late = await StopWhileBlockedAsync(vm, gate, "the save of the target",
            () => vm.ExportToPackageCommand.ExecuteAsync(null));

        var stoppedText = MainWindowViewModel.ExportNoAnswerStatus(target);
        stoppedText.Should().Be($"Stopped waiting for {ErrorText.Redact(target)}: it did not answer. Nothing was exported.");
        vm.StatusMessage.Should().Be(stoppedText);
        vm.IsBusy.Should().BeFalse();
        targetPackage.Should().NotBeNull();
        var notYetDisposed = async () => await targetPackage!.SaveToStreamAsync(new MemoryStream());
        await notYetDisposed.Should().NotThrowAsync("the abandoned save still holds the target");

        (await ReleaseLateAsync(gate, late)).Should().BeAssignableTo<OperationCanceledException>();
        vm.StatusMessage.Should().Be(stoppedText);
        if (before == null) File.Exists(target).Should().BeFalse();
        else (await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken)).Should().Equal(before);
        TemporaryFiles().Should().BeEmpty();
        var disposed = async () => await targetPackage!.SaveToStreamAsync(new MemoryStream());
        await disposed.Should().ThrowAsync<ObjectDisposedException>("the target is disposed after the late save ended");
        await DisposeOnUiAsync(vm);
    }

    // ---- Stop after the temporary file is open ------------------------------------------------------------------

    [Fact]
    public async Task Save_StopAfterTheTemporaryFileIsOpen_WaitsForTheSave_WhichStopsAsBefore()
    {
        var path = await CreatePackageFileAsync("open.package", 3);
        var before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        var vm = await OpenWithChangeAsync(path);
        using var gate = new CallGate(Timeout);
        vm.SaveWritingForTesting = p =>
        {
            if (p == path) gate.Block();
        };
        var abandoned = false;
        vm.AbandonedWorkEndedForTesting = _ => abandoned = true;

        var run = _ui.RunAsync(() => vm.SaveCommand.ExecuteAsync(null));
        await gate.WaitEnteredAsync("the save writes");
        await Within(_ui.RunAsync(() =>
        {
            vm.CanStopBusy.Should().BeTrue("Stop is offered while the resources are written");
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        }), "Stop is pressed");
        await Within(_ui.RunAsync(() => Task.CompletedTask), "the UI thread is idle");
        run.IsCompleted.Should().BeFalse("after the temporary file is open, Stop waits for the save");
        vm.IsSaving.Should().BeTrue();

        gate.Release();
        await Within(run, "the save ends after the gate was released");
        vm.StatusMessage.Should().Be("Save stopped. open.package was not changed.");
        abandoned.Should().BeFalse("the save was not abandoned");
        ShouldKeepTheChange(vm, path);
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(before);
        TemporaryFiles().Should().BeEmpty();
        await DisposeOnUiAsync(vm);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExportToPackage_AfterTheTemporaryFileIsOpen_StopIsNotOffered_AndTheTargetIsWritten(bool newTarget)
    {
        var vm = await OpenWithChangeAsync(await CreatePackageFileAsync("source.package", 2));
        var target = newTarget ? Path.Combine(_tempDir, "target.package") : await CreatePackageFileAsync("target.package", 0);
        _ops.ExportPackages.Enqueue(target);
        using var gate = new CallGate(Timeout);
        vm.SaveWritingForTesting = p =>
        {
            if (p == target) gate.Block();
        };

        var run = _ui.RunAsync(() => vm.ExportToPackageCommand.ExecuteAsync(null));
        try
        {
            await gate.WaitEnteredAsync("the export writes the target");
            await Within(_ui.RunAsync(() => Task.CompletedTask), "the UI thread is idle");
            await Within(_ui.RunAsync(() =>
            {
                vm.IsBusy.Should().BeTrue();
                vm.CanStopBusy.Should().BeFalse("the write of the target is not stopped once its temporary file is open");
                return Task.CompletedTask;
            }), "the state is read");
        }
        finally
        {
            gate.Release();
        }
        await Within(run, "the export ends");

        vm.StatusMessage.Should().Be("Exported 2 resources");
        (await CountResourcesAsync(target)).Should().Be(2);
        await DisposeOnUiAsync(vm);
    }

    // ---- Stop during the reopen after Save As ------------------------------------------------------------------

    [Fact]
    public async Task SaveAs_StopWhileTheSavedFileOpens_KeepsThePackageFromBeforeTheSave_AndSaysWhereTheFileIs()
    {
        var path = await CreatePackageFileAsync("open.package", 3);
        var target = Path.Combine(_tempDir, "saved.package");
        var vm = await OpenWithChangeAsync(path);
        _dialogs.SavePaths.Enqueue(target);
        using var gate = new CallGate(Timeout);
        vm.BeforePackageOpenForTesting = p =>
        {
            if (p == target) gate.Block();
        };

        var late = await StopWhileBlockedAsync(vm, gate, "the open of the saved file", () => vm.SaveAsCommand.ExecuteAsync(null));

        var stoppedText = MainWindowViewModel.ReopenNoAnswerStatus("saved.package", target);
        stoppedText.Should().Be($"Saved saved.package, but stopped waiting for {ErrorText.Redact(target)} to open. " +
            "The package from before the save is still open.");
        vm.StatusMessage.Should().Be(stoppedText);
        _ops.Messages.Should().ContainSingle().Which.Should().Be(MainWindowViewModel.ReopenNoAnswerMessage(target));
        _ops.Messages[0].Should().Be(ErrorText.Redact($"The package was saved to:\n{target}\n\n" +
            "The wait for the saved file to open was stopped: it did not answer.\n\n" +
            "The package from before the save is still open. Later saves go to its own file, not to the new file. " +
            "To work in the new file, open it with File > Open."));
        ShouldKeepTheChange(vm, path);
        (await CountResourcesAsync(target)).Should().Be(2, "the file was saved");

        (await ReleaseLateAsync(gate, late)).Should().BeOfType<DbpfPackage>("the late open returns the package, which is closed again");
        vm.PackagePath.Should().Be(path);
        vm.StatusMessage.Should().Be(stoppedText);

        // The next save goes to the old file, as the dialog says.
        vm.BeforePackageOpenForTesting = null;
        await Within(_ui.RunAsync(() => vm.SaveCommand.ExecuteAsync(null)), "the next save ends");
        vm.StatusMessage.Should().Be("Package saved");
        await DisposeOnUiAsync(vm);
        (await CountResourcesAsync(path)).Should().Be(2);
    }

    // ---- The check of the target in Save As ---------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAsAndSaveCopyAs_TheCheckOfTheTargetBlocks_TheUiThreadIsFree_AndStopEndsItWithNoSave(bool copy)
    {
        // Save As and Save Copy As first find out whether the chosen file is the open package. That check reads the
        // folders of both paths, off the UI thread, under a busy state of its own with Stop.
        var path = await CreatePackageFileAsync("open.package", 3);
        var target = Path.Combine(_tempDir, "saved.package");
        var vm = await OpenWithChangeAsync(path);
        _dialogs.SavePaths.Enqueue(target);
        var saves = 0;
        vm.BeforePackageSaveForTesting = _ => saves++;
        using var gate = new CallGate(Timeout);
        vm.BeforeTargetCheckForTesting = p =>
        {
            if (p == target) gate.Block();
        };
        Func<Task> command = copy ? () => vm.SaveCopyAsCommand.ExecuteAsync(null) : () => vm.SaveAsCommand.ExecuteAsync(null);

        var late = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.AbandonedWorkEndedForTesting = outcome => late.TrySetResult(outcome);
        var run = _ui.RunAsync(command);
        await gate.WaitEnteredAsync("the command checks the target");
        await Within(_ui.RunAsync(() =>
        {
            _ui.IsCurrent.Should().BeTrue();
            vm.IsBusy.Should().BeTrue();
            vm.StatusMessage.Should().Be(MainWindowViewModel.CheckingTargetStatus(target));
            vm.StatusMessage.Should().Be($"Checking {ErrorText.Redact(target)}...");
            vm.CanStopBusy.Should().BeTrue();
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        }), "the UI thread runs while the check blocks, and Stop is pressed");
        gate.Thread.Should().NotBe(_ui.ThreadId, "the check must not run on the UI thread");
        await Within(run, "the command ends after Stop, while the check is still blocked");

        vm.StatusMessage.Should().Be(MainWindowViewModel.SaveNoAnswerStatus(target));
        ShouldKeepTheChange(vm, path);
        (await ReleaseLateAsync(gate, late.Task)).Should().Be(FileMatch.Different);
        saves.Should().Be(0, "nothing is saved after the stop, also when the check answers later");
        File.Exists(target).Should().BeFalse();
        vm.StatusMessage.Should().Be(MainWindowViewModel.SaveNoAnswerStatus(target));
        await DisposeOnUiAsync(vm);
    }
}
