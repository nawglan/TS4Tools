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

    /// <summary>
    /// Reads a file that the application can have open for writing. On Windows, File.ReadAllBytesAsync refuses such a
    /// file, because it does not share the file with a writer.
    /// </summary>
    private static async Task<byte[]> ReadWhileOpenAsync(string path)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            4096, FileOptions.Asynchronous);
        var bytes = new byte[stream.Length];
        await stream.ReadExactlyAsync(bytes, TestContext.Current.CancellationToken);
        return bytes;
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
        var before = await ReadWhileOpenAsync(path);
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
        (await ReadWhileOpenAsync(path)).Should().Equal(before);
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
        var saved = await ReadWhileOpenAsync(path);

        (await ReleaseLateAsync(gate, late)).Should().BeAssignableTo<OperationCanceledException>();
        (await ReadWhileOpenAsync(path)).Should().Equal(saved,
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

    [Fact]
    public async Task ExportToPackage_ASubscriberThrowsWhenStopIsOffered_TheCommandWaitsForTheSaveBeforeItFails()
    {
        // The save runs already when the offer of Stop fails. The command must not end, and dispose its target,
        // while the save still runs: it cancels the save, waits for it, and fails after that.
        var vm = await OpenWithChangeAsync(await CreatePackageFileAsync("source.package", 2));
        var target = Path.Combine(_tempDir, "target.package");
        DbpfPackage? targetPackage = null;
        vm.ExportTargetOpenedForTesting = p => targetPackage = p;
        _ops.ExportPackages.Enqueue(target);
        using var gate = new CallGate(Timeout);
        BlockSave(vm, gate, target);
        var armed = false;
        PropertyChangedEventHandler thrower = (_, e) =>
        {
            // The status of the write is set right before the save starts: the next change of Stop is the offer.
            if (e.PropertyName == nameof(MainWindowViewModel.StatusMessage) && vm.StatusMessage == "Saving target.package...")
            {
                armed = true;
            }
            else if (e.PropertyName == nameof(MainWindowViewModel.CanStopBusy) && armed)
            {
                armed = false;
                throw new InvalidOperationException("a subscriber failed");
            }
        };
        await Within(_ui.RunAsync(() =>
        {
            vm.PropertyChanged += thrower;
            return Task.CompletedTask;
        }), "the subscriber is added");

        var run = _ui.RunAsync(() => vm.ExportToPackageCommand.ExecuteAsync(null));
        try
        {
            await gate.WaitEnteredAsync("the save of the target");
            for (var i = 0; i < 5; i++)
            {
                await Within(_ui.RunAsync(() => Task.CompletedTask), "the UI thread runs what waits");
            }
            run.IsCompleted.Should().BeFalse("the command waits for the save that it started");
            var use = async () => await targetPackage!.SaveToStreamAsync(new MemoryStream());
            await use.Should().NotThrowAsync("the target is not disposed while the save runs");
        }
        finally
        {
            gate.Release();
        }

        var failed = async () => await Within(run, "the export ends after the save");
        (await failed.Should().ThrowAsync<InvalidOperationException>()).WithMessage("a subscriber failed");
        await Within(_ui.RunAsync(() =>
        {
            vm.PropertyChanged -= thrower;
            return Task.CompletedTask;
        }), "the subscriber is removed");
        File.Exists(target).Should().BeFalse("the save was cancelled before it wrote a resource");
        TemporaryFiles().Should().BeEmpty();
        vm.IsBusy.Should().BeFalse();
        await DisposeOnUiAsync(vm);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExportToPackage_StopWhileTheSaveOfTheTargetBlocks_WritesNothing_AndDisposesTheTargetAfterTheLateSave(bool newTarget)
    {
        var vm = await OpenWithChangeAsync(await CreatePackageFileAsync("source.package", 2));
        var target = newTarget ? Path.Combine(_tempDir, "target.package") : await CreatePackageFileAsync("target.package", 0);
        var before = newTarget ? null : await ReadWhileOpenAsync(target);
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
        else (await ReadWhileOpenAsync(target)).Should().Equal(before);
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
        var before = await ReadWhileOpenAsync(path);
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
        (await ReadWhileOpenAsync(path)).Should().Equal(before);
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

        var recorder = await RecordStatusesOnUiAsync(vm);
        var late = await StopWhileBlockedAsync(vm, gate, "the open of the saved file", () => vm.SaveAsCommand.ExecuteAsync(null));
        await Within(_ui.RunAsync(() =>
        {
            recorder.Dispose();
            return Task.CompletedTask;
        }), "the recorder stops");

        // The file is written, so the wait and the Stop name the wait for the open, not the save.
        recorder.Statuses.Should().ContainInOrder(
            MainWindowViewModel.ReopeningStatus("saved.package"), MainWindowViewModel.StoppingTheWaitStatus);
        recorder.Statuses.Should().NotContain("Stopping the save...");
        MainWindowViewModel.StoppingTheWaitStatus.Should().Be("Stopping the wait...");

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

    // ---- Stop once more, after a Stop that the holder handled or that had no effect -----------------------------

    /// <summary>
    /// Starts an export of the 3 resources of an open package, presses Stop after the first resource was copied, and
    /// blocks the write of the copied resource before its temporary file is open. Returns the command, the holder and
    /// the target package once the write waits at the gate.
    /// </summary>
    private async Task<(Task Run, MainWindowViewModel.BusyOperation Holder, DbpfPackage Target)> ExportStoppedDuringTheCopyAsync(
        MainWindowViewModel vm, CallGate gate, string target)
    {
        DbpfPackage? targetPackage = null;
        vm.ExportTargetOpenedForTesting = p => targetPackage = p;
        MainWindowViewModel.BusyOperation? holder = null;
        vm.BetweenItemsForTesting = busy =>
        {
            if (busy.Completed == 1 && holder == null)
            {
                holder = busy;
                vm.StopBusyCommand.Execute(null);
            }
            return Task.CompletedTask;
        };
        _ops.ExportPackages.Enqueue(target);
        BlockSave(vm, gate, target);

        var run = _ui.RunAsync(() => vm.ExportToPackageCommand.ExecuteAsync(null));
        await gate.WaitEnteredAsync("the export writes the resource that it copied before the Stop");
        holder.Should().NotBeNull("Stop was pressed during the copy");
        targetPackage.Should().NotBeNull();
        return (run, holder!, targetPackage!);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExportToPackage_StopDuringTheCopy_ThenTheWriteBlocks_StopIsOfferedAgain_AndASecondStopEndsTheWait(bool newTarget)
    {
        var source = await CreatePackageFileAsync("source.package", 3);
        var vm = await OpenWithChangeAsync(source);
        var target = newTarget ? Path.Combine(_tempDir, "target.package") : await CreatePackageFileAsync("target.package", 0);
        var before = newTarget ? null : await ReadWhileOpenAsync(target);
        var late = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.AbandonedWorkEndedForTesting = outcome => late.TrySetResult(outcome);
        using var gate = new CallGate(Timeout);

        var (run, holder, targetPackage) = await ExportStoppedDuringTheCopyAsync(vm, gate, target);
        await Within(_ui.RunAsync(() =>
        {
            vm.IsBusy.Should().BeTrue();
            vm.CanStopBusy.Should().BeTrue("Stop is offered once more while the write waits for its temporary file");
            holder.CanStop.Should().BeFalse("the offer does not change the Stop of the holder");
            holder.IsStopRequested.Should().BeTrue("the offer does not undo the first Stop");
            vm.StatusMessage.Should().Be(MainWindowViewModel.StopAgainWaitStatus(target));
            vm.StatusMessage.Should().Be($"Waiting for {ErrorText.Redact(target)} to answer. Press Stop to stop waiting.");
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        }), "the second Stop is pressed");
        await Within(run, "the export ends at the second Stop, while the write still blocks");

        var stoppedText = MainWindowViewModel.ExportStopAgainNoAnswerStatus(target);
        stoppedText.Should().Be($"Stopped waiting for {ErrorText.Redact(target)}: it did not answer. Nothing was written to the file.");
        vm.StatusMessage.Should().Be(stoppedText);
        vm.IsBusy.Should().BeFalse();
        vm.CanStopBusy.Should().BeFalse();
        holder.OffersStopAgain.Should().BeFalse();
        holder.CanStop.Should().BeFalse();
        _ops.Messages.Should().BeEmpty("the open package is not changed, so the status bar says it");
        ShouldKeepTheChange(vm, source);
        var notYetDisposed = async () => await targetPackage.SaveToStreamAsync(new MemoryStream());
        await notYetDisposed.Should().NotThrowAsync("the abandoned save still holds the target");

        (await ReleaseLateAsync(gate, late.Task)).Should().BeAssignableTo<OperationCanceledException>();
        vm.StatusMessage.Should().Be(stoppedText);
        if (before == null) File.Exists(target).Should().BeFalse();
        else (await ReadWhileOpenAsync(target)).Should().Equal(before);
        TemporaryFiles().Should().BeEmpty();
        var disposed = async () => await targetPackage.SaveToStreamAsync(new MemoryStream());
        await disposed.Should().ThrowAsync<ObjectDisposedException>("the target is disposed after the late save ended");
        ShouldKeepTheChange(vm, source);
        await DisposeOnUiAsync(vm);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExportToPackage_StopDuringTheCopy_WithNoSecondStop_WritesThePartialTargetAsBefore(bool newTarget)
    {
        var source = await CreatePackageFileAsync("source.package", 3);
        var vm = await OpenWithChangeAsync(source);
        var target = newTarget ? Path.Combine(_tempDir, "target.package") : await CreatePackageFileAsync("target.package", 0);
        using var gate = new CallGate(Timeout);

        var (run, holder, _) = await ExportStoppedDuringTheCopyAsync(vm, gate, target);
        await Within(_ui.RunAsync(() =>
        {
            vm.CanStopBusy.Should().BeTrue();
            return Task.CompletedTask;
        }), "the state is read");
        gate.Release();
        await Within(run, "the export ends after the gate was released");

        vm.StatusMessage.Should().Be("Stopped. 1 of 3 resources written to target.package.");
        _ops.Messages.Should().BeEmpty();
        vm.IsBusy.Should().BeFalse();
        holder.OffersStopAgain.Should().BeFalse();
        (await CountResourcesAsync(target)).Should().Be(1);
        TemporaryFiles().Should().BeEmpty();
        ShouldKeepTheChange(vm, source);
        await DisposeOnUiAsync(vm);
    }

    // ---- A text that says to press Stop goes away when the Stop offer ends --------------------------------------

    /// <summary>Waits on the "UI thread" until <paramref name="condition"/> is true; fails after <see cref="Timeout"/>.</summary>
    private async Task WaitOnUiUntilAsync(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!await Within(_ui.RunAsync(() => Task.FromResult(condition())), what))
        {
            if (DateTime.UtcNow > deadline) Assert.Fail($"Timed out after {Timeout.TotalSeconds:N0} s waiting until {what}.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Blocks the next save of <paramref name="path"/> at its first progress report, after the stage ended.</summary>
    private static void BlockWrite(MainWindowViewModel vm, CallGate gate, string path) =>
        vm.SaveWritingForTesting = p =>
        {
            if (p == path) gate.Block();
        };

    /// <summary>
    /// On the "UI thread": the user picks a refused command (Save) or closes the window, and the status says so. Returns
    /// the status.
    /// </summary>
    private async Task<string> RefuseOnUiAsync(MainWindowViewModel vm, bool close) =>
        await Within(_ui.RunAsync(async () =>
        {
            if (close) (await vm.PrepareWindowCloseAsync()).Should().BeFalse("the window stays open while the export runs");
            else await vm.SaveCommand.ExecuteAsync(null);
            vm.IsBusy.Should().BeTrue();
            return vm.StatusMessage;
        }), close ? "the close of the window is refused" : "the command is refused");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExportToPackage_RefusalDuringTheSecondStopOffer_NamesStop_AndGoesAwayWhenTheOfferEnds(bool close)
    {
        var source = await CreatePackageFileAsync("source.package", 3);
        var vm = await OpenWithChangeAsync(source);
        var target = Path.Combine(_tempDir, "target.package");
        using var gate = new CallGate(Timeout);
        using var writing = new CallGate(Timeout);
        BlockWrite(vm, writing, target);

        var (run, holder, _) = await ExportStoppedDuringTheCopyAsync(vm, gate, target);
        try
        {
            // During the offer Stop can end the wait, so the refusal names Stop (issue #170).
            var refusal = await RefuseOnUiAsync(vm, close);
            refusal.Should().Be(close
                ? "Exporting 1 of 3. Close the window after it ends, or press Stop."
                : "Exporting 1 of 3. Wait, or press Stop.");
            holder.OffersStopAgain.Should().BeTrue();

            // The temporary file opens: the offer ends with no Stop, and the write goes on with no Stop.
            gate.Release();
            await writing.WaitEnteredAsync("the export writes the target");
            await WaitOnUiUntilAsync(() => !holder.OffersStopAgain, "the offer of Stop ends");
            await Within(_ui.RunAsync(() =>
            {
                vm.IsBusy.Should().BeTrue("the write goes on");
                vm.CanStopBusy.Should().BeFalse();
                vm.StatusMessage.Should().Be("Saving target.package...",
                    "the refusal named Stop, which ends nothing now, so the status from before the offer comes back");
                return Task.CompletedTask;
            }), "the state is read after the offer ended");

            // A refusal now names no Stop, and it stays.
            (await RefuseOnUiAsync(vm, close)).Should().Be(close
                ? "Exporting 1 of 3. Close the window after it ends. If it hangs, close the window again in 10 seconds to exit without it."
                : "Exporting 1 of 3. Wait for it to finish.");
        }
        finally
        {
            gate.Release();
            writing.Release();
        }
        await Within(run, "the export ends");

        vm.StatusMessage.Should().Be("Stopped. 1 of 3 resources written to target.package.");
        vm.IsBusy.Should().BeFalse();
        (await CountResourcesAsync(target)).Should().Be(1);
        TemporaryFiles().Should().BeEmpty();
        await DisposeOnUiAsync(vm);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExportToPackage_RefusalWhileTheWriteWaitsForItsTemporaryFile_NamesStop_AndGoesAwayAfterThatStage(bool close)
    {
        // The write of an export target has no Stop of its own. SavePackageFileAsync offers Stop for the stage before
        // the temporary file is open, and stops offering it after that stage.
        var vm = await OpenWithChangeAsync(await CreatePackageFileAsync("source.package", 2));
        var target = Path.Combine(_tempDir, "target.package");
        _ops.ExportPackages.Enqueue(target);
        using var gate = new CallGate(Timeout);
        using var writing = new CallGate(Timeout);
        BlockSave(vm, gate, target);
        BlockWrite(vm, writing, target);

        var run = _ui.RunAsync(() => vm.ExportToPackageCommand.ExecuteAsync(null));
        try
        {
            await gate.WaitEnteredAsync("the export waits for the temporary file");
            (await RefuseOnUiAsync(vm, close)).Should().Be(close
                ? "Exporting 2 of 2. Close the window after it ends, or press Stop."
                : "Exporting 2 of 2. Wait, or press Stop.");

            gate.Release();
            await writing.WaitEnteredAsync("the export writes the target");
            await WaitOnUiUntilAsync(() => !vm.CanStopBusy, "Stop is no longer offered");
            await Within(_ui.RunAsync(() =>
            {
                vm.IsBusy.Should().BeTrue("the write goes on");
                vm.StatusMessage.Should().Be("Saving target.package...",
                    "the refusal named Stop, which ends nothing now, so the status from before the refusal comes back");
                return Task.CompletedTask;
            }), "the state is read after the stage ended");
        }
        finally
        {
            gate.Release();
            writing.Release();
        }
        await Within(run, "the export ends");

        vm.StatusMessage.Should().Be("Exported 2 resources");
        vm.IsBusy.Should().BeFalse();
        (await CountResourcesAsync(target)).Should().Be(2);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ExportToPackage_StopAfterARefusalDuringTheSecondStopOffer_EndsTheWaitWithItsOwnText()
    {
        // The rule touches no text after a Stop: the caller sets its outcome text as before.
        var source = await CreatePackageFileAsync("source.package", 3);
        var vm = await OpenWithChangeAsync(source);
        var target = Path.Combine(_tempDir, "target.package");
        var late = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.AbandonedWorkEndedForTesting = outcome => late.TrySetResult(outcome);
        using var gate = new CallGate(Timeout);

        var (run, _, _) = await ExportStoppedDuringTheCopyAsync(vm, gate, target);
        (await RefuseOnUiAsync(vm, close: false)).Should().Be("Exporting 1 of 3. Wait, or press Stop.");
        await Within(_ui.RunAsync(() =>
        {
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        }), "the second Stop is pressed");
        await Within(run, "the export ends at the second Stop");

        vm.StatusMessage.Should().Be(MainWindowViewModel.ExportStopAgainNoAnswerStatus(target));
        (await ReleaseLateAsync(gate, late.Task)).Should().BeAssignableTo<OperationCanceledException>();
        File.Exists(target).Should().BeFalse();
        await DisposeOnUiAsync(vm);
    }

    /// <summary>
    /// Starts Save As to <paramref name="target"/>, presses Stop when Core has returned from the write (Core no longer
    /// looks at the token then), and blocks the open of the saved file. Returns the command once the open waits.
    /// </summary>
    private async Task<Task> SaveAsStoppedLateInTheWriteAsync(MainWindowViewModel vm, CallGate opening, string target)
    {
        _dialogs.SavePaths.Enqueue(target);
        using var written = new CallGate(Timeout);
        vm.SaveWrittenForTesting = p =>
        {
            if (p == target) written.Block();
        };
        vm.BeforePackageOpenForTesting = p =>
        {
            if (p == target) opening.Block();
        };

        var run = _ui.RunAsync(() => vm.SaveAsCommand.ExecuteAsync(null));
        try
        {
            await written.WaitEnteredAsync("Core returned from the write");
            await Within(_ui.RunAsync(() =>
            {
                vm.CanStopBusy.Should().BeTrue("the window does not know yet that the write ended");
                vm.StopBusyCommand.Execute(null);
                return Task.CompletedTask;
            }), "Stop is pressed late in the write");
        }
        finally
        {
            written.Release();
        }
        await opening.WaitEnteredAsync("Save As opens the saved file");
        return run;
    }

    [Fact]
    public async Task SaveAs_StopLateInTheWrite_ThenTheOpenOfTheSavedFileBlocks_StopIsOfferedAgain_AndASecondStopEndsTheWait()
    {
        var path = await CreatePackageFileAsync("open.package", 3);
        var target = Path.Combine(_tempDir, "saved.package");
        var vm = await OpenWithChangeAsync(path);
        var late = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.AbandonedWorkEndedForTesting = outcome => late.TrySetResult(outcome);
        using var opening = new CallGate(Timeout);

        var run = await SaveAsStoppedLateInTheWriteAsync(vm, opening, target);
        await Within(_ui.RunAsync(() =>
        {
            vm.IsSaving.Should().BeTrue();
            vm.CanStopBusy.Should().BeTrue("Stop is offered once more while the saved file opens");
            vm.StatusMessage.Should().Be(MainWindowViewModel.ReopenWaitStatus("saved.package", target));
            vm.StatusMessage.Should().Be($"Saved saved.package. Waiting for {ErrorText.Redact(target)} to open. Press Stop to stop waiting.");
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        }), "the second Stop is pressed");
        await Within(run, "Save As ends at the second Stop, while the open still blocks");

        vm.StatusMessage.Should().Be(MainWindowViewModel.ReopenNoAnswerStatus("saved.package", target));
        _ops.Messages.Should().ContainSingle().Which.Should().Be(MainWindowViewModel.ReopenNoAnswerMessage(target));
        vm.CanStopBusy.Should().BeFalse();
        ShouldKeepTheChange(vm, path);
        (await CountResourcesAsync(target)).Should().Be(2, "the file was saved");

        var latePackage = (await ReleaseLateAsync(opening, late.Task)).Should().BeOfType<DbpfPackage>().Subject;
        var useLate = async () => await latePackage.SaveToStreamAsync(new MemoryStream());
        await useLate.Should().ThrowAsync<ObjectDisposedException>("the late open is closed again");
        vm.PackagePath.Should().Be(path);
        vm.StatusMessage.Should().Be(MainWindowViewModel.ReopenNoAnswerStatus("saved.package", target));
        await DisposeOnUiAsync(vm);
        (await CountResourcesAsync(path)).Should().Be(3, "the old file is not written");
    }

    [Fact]
    public async Task SaveAs_StopLateInTheWrite_WithNoSecondStop_TheSavedFileOpensAsBefore()
    {
        var path = await CreatePackageFileAsync("open.package", 3);
        var target = Path.Combine(_tempDir, "saved.package");
        var vm = await OpenWithChangeAsync(path);
        using var opening = new CallGate(Timeout);

        var run = await SaveAsStoppedLateInTheWriteAsync(vm, opening, target);
        await Within(_ui.RunAsync(() =>
        {
            vm.CanStopBusy.Should().BeTrue();
            return Task.CompletedTask;
        }), "the state is read");
        opening.Release();
        await Within(run, "Save As ends after the open");

        vm.StatusMessage.Should().Be("Package saved");
        vm.PackagePath.Should().Be(target);
        vm.IsPackageDirty.Should().BeFalse();
        vm.IsBusy.Should().BeFalse();
        vm.CanStopBusy.Should().BeFalse();
        _ops.Messages.Should().BeEmpty();
        await DisposeOnUiAsync(vm);
        (await CountResourcesAsync(target)).Should().Be(2);
    }

    // ---- A refusal while Save As waits for the open of the file that it wrote ---------------------------------

    /// <summary>The refusal of a command or of a close while Save As waits for the open of <paramref name="target"/>.</summary>
    private static string ReopenRefusal(string target, bool close) => close
        ? MainWindowViewModel.ReopenCloseRefusedStatus("saved.package", target)
        : MainWindowViewModel.ReopenRefusedStatus("saved.package", target);

    /// <summary>Checks the complete text of <see cref="ReopenRefusal"/>.</summary>
    private static void ShouldBeTheReopenRefusal(string refusal, string target, bool close) =>
        refusal.Should().Be(close
            ? $"Saved saved.package. Waiting for {ErrorText.Redact(target)} to open. Close the window after it opens, or press Stop."
            : $"Saved saved.package. Waiting for {ErrorText.Redact(target)} to open. Wait, or press Stop.");

    /// <summary>
    /// On the "UI thread": records each status that <paramref name="vm"/> shows from now on. Dispose the result on the
    /// "UI thread" to stop.
    /// </summary>
    private async Task<StatusRecorder> RecordStatusesOnUiAsync(MainWindowViewModel vm) =>
        await Within(_ui.RunAsync(() => Task.FromResult(new StatusRecorder(vm))), "the recorder starts");

    /// <summary>Records each status of a view model until it is disposed.</summary>
    private sealed class StatusRecorder : IDisposable
    {
        private readonly MainWindowViewModel _vm;

        public StatusRecorder(MainWindowViewModel vm)
        {
            _vm = vm;
            _vm.PropertyChanged += OnChanged;
        }

        public List<string> Statuses { get; } = [];

        private void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainWindowViewModel.StatusMessage)) Statuses.Add(_vm.StatusMessage);
        }

        public void Dispose() => _vm.PropertyChanged -= OnChanged;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAs_RefusalWhileTheSavedFileOpens_NamesTheWaitAndStop_ThenThePackageIsSavedAsBefore(bool close)
    {
        // The file is written, and Stop ends the wait for its open: "Wait for the save to finish." would be false.
        var path = await CreatePackageFileAsync("open.package", 3);
        var target = Path.Combine(_tempDir, "saved.package");
        var vm = await OpenWithChangeAsync(path);
        _dialogs.SavePaths.Enqueue(target);
        using var opening = new CallGate(Timeout);
        vm.BeforePackageOpenForTesting = p =>
        {
            if (p == target) opening.Block();
        };

        var run = _ui.RunAsync(() => vm.SaveAsCommand.ExecuteAsync(null));
        StatusRecorder? recorder = null;
        try
        {
            await opening.WaitEnteredAsync("Save As opens the saved file");
            var opensText = await Within(_ui.RunAsync(() => Task.FromResult(vm.StatusMessage)), "the status is read");
            opensText.Should().Be(MainWindowViewModel.ReopeningStatus("saved.package"), "the file is written");
            opensText.Should().Be("Saved saved.package. Opening it...");
            var refusal = await RefuseOnUiAsync(vm, close);
            ShouldBeTheReopenRefusal(refusal, target, close);
            refusal.Should().Be(ReopenRefusal(target, close));

            // Stop is offered, so a second close keeps the same text and asks no question to exit.
            (await RefuseOnUiAsync(vm, close)).Should().Be(refusal);
            vm.CanStopBusy.Should().BeTrue();
            _ops.Messages.Should().BeEmpty();
            recorder = await RecordStatusesOnUiAsync(vm);
        }
        finally
        {
            opening.Release();
        }
        await Within(run, "Save As ends after the open");
        await Within(_ui.RunAsync(() =>
        {
            recorder?.Dispose();
            return Task.CompletedTask;
        }), "the recorder stops");

        // The refusal named Stop, which ends nothing after the open: the status from before it comes back first.
        recorder!.Statuses.Should().NotBeEmpty().And.NotContain(t => t.Contains("press Stop", StringComparison.OrdinalIgnoreCase));
        recorder.Statuses[0].Should().Be(MainWindowViewModel.ReopeningStatus("saved.package"));
        vm.StatusMessage.Should().Be("Package saved");
        vm.PackagePath.Should().Be(target);
        vm.IsBusy.Should().BeFalse();
        _ops.Messages.Should().BeEmpty();
        await DisposeOnUiAsync(vm);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAs_StopLateInTheWrite_RefusalDuringTheSecondStopOffer_NamesTheWaitAndStop_AndGoesAwayWhenTheFileOpens(bool close)
    {
        var path = await CreatePackageFileAsync("open.package", 3);
        var target = Path.Combine(_tempDir, "saved.package");
        var vm = await OpenWithChangeAsync(path);
        using var opening = new CallGate(Timeout);

        var run = await SaveAsStoppedLateInTheWriteAsync(vm, opening, target);
        StatusRecorder? recorder = null;
        try
        {
            var refusal = await RefuseOnUiAsync(vm, close);
            ShouldBeTheReopenRefusal(refusal, target, close);
            (await RefuseOnUiAsync(vm, close)).Should().Be(refusal, "Stop is offered, so a second close is the same");
            vm.CanStopBusy.Should().BeTrue();
            _ops.Messages.Should().BeEmpty();
            recorder = await RecordStatusesOnUiAsync(vm);
        }
        finally
        {
            opening.Release();
        }
        await Within(run, "Save As ends after the open");
        await Within(_ui.RunAsync(() =>
        {
            recorder?.Dispose();
            return Task.CompletedTask;
        }), "the recorder stops");

        // The offer ends with no Stop: the refusal goes, then the text of the offer goes as for an offer with no
        // refusal (the status from before the offer comes back), and the save ends as usual. The status from before
        // the offer says that the file is written: "Stopping the save..." would be false while the file is shown.
        recorder!.Statuses.Should().Equal(
            MainWindowViewModel.ReopenWaitStatus("saved.package", target), MainWindowViewModel.ReopeningStatus("saved.package"),
            "Package saved");

        vm.StatusMessage.Should().Be("Package saved");
        vm.PackagePath.Should().Be(target);
        vm.IsPackageDirty.Should().BeFalse();
        vm.IsBusy.Should().BeFalse();
        vm.CanStopBusy.Should().BeFalse();
        _ops.Messages.Should().BeEmpty();
        await DisposeOnUiAsync(vm);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAs_StopLateInTheWrite_StopAfterARefusalDuringTheSecondStopOffer_EndsTheWaitWithItsOwnText(bool close)
    {
        var path = await CreatePackageFileAsync("open.package", 3);
        var target = Path.Combine(_tempDir, "saved.package");
        var vm = await OpenWithChangeAsync(path);
        var late = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.AbandonedWorkEndedForTesting = outcome => late.TrySetResult(outcome);
        using var opening = new CallGate(Timeout);

        var run = await SaveAsStoppedLateInTheWriteAsync(vm, opening, target);
        ShouldBeTheReopenRefusal(await RefuseOnUiAsync(vm, close), target, close);
        await Within(_ui.RunAsync(() =>
        {
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        }), "the second Stop is pressed");
        await Within(run, "Save As ends at the second Stop, while the open still blocks");

        vm.StatusMessage.Should().Be(MainWindowViewModel.ReopenNoAnswerStatus("saved.package", target));
        _ops.Messages.Should().ContainSingle().Which.Should().Be(MainWindowViewModel.ReopenNoAnswerMessage(target));
        ShouldKeepTheChange(vm, path);
        var latePackage = (await ReleaseLateAsync(opening, late.Task)).Should().BeOfType<DbpfPackage>().Subject;
        var useLate = async () => await latePackage.SaveToStreamAsync(new MemoryStream());
        await useLate.Should().ThrowAsync<ObjectDisposedException>("the late open is closed again");
        vm.StatusMessage.Should().Be(MainWindowViewModel.ReopenNoAnswerStatus("saved.package", target));
        await DisposeOnUiAsync(vm);
    }

    // ---- The auto-save of a batch ------------------------------------------------------------------------------

    /// <summary>Two source packages of one resource each (keys 101 and 102).</summary>
    private async Task<List<string>> CreateSourcesAsync()
    {
        var sources = new List<string>();
        for (var n = 1; n <= 2; n++)
        {
            var source = Path.Combine(_tempDir, $"source{n}.package");
            await using (var package = DbpfPackage.CreateNew())
            {
                package.AddResource(KeyOf(100 + n), new[] { (byte)n });
                await package.SaveAsAsync(source);
            }
            sources.Add(source);
        }
        return sources;
    }

    [Fact]
    public async Task ImportWithAutoSave_RefusalWhileTheSaveAsOpensTheSavedFile_NamesTheImport_ThenTheImportGoesOn()
    {
        // The auto-save of a package with no file is a Save As under the holder of the import. After the open the
        // import goes on, and Stop stops the import: the refusal names the import, not only the wait.
        var sources = await CreateSourcesAsync();
        var target = Path.Combine(_tempDir, "saved.package");
        var vm = await Within(_ui.RunAsync(async () =>
        {
            var vm = CreateViewModel();
            await vm.NewPackageCommand.ExecuteAsync(null);
            return vm;
        }), "the new package is made");
        _ops.Packages.Enqueue(sources);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        _dialogs.SavePaths.Enqueue(target);
        using var opening = new CallGate(Timeout);
        vm.BeforePackageOpenForTesting = p =>
        {
            if (p == target) opening.Block();
        };

        var run = _ui.RunAsync(() => vm.ImportFromPackageCommand.ExecuteAsync(null));
        StatusRecorder? recorder = null;
        try
        {
            await opening.WaitEnteredAsync("the auto-save opens the saved file");
            var refusal = await RefuseOnUiAsync(vm, close: false);
            refusal.Should().Be(MainWindowViewModel.OwnerReopenRefusedStatus("Importing 1 of 2", "saved.package", target));
            refusal.Should().Be(
                $"Saved saved.package. Waiting for {ErrorText.Redact(target)} to open. Importing 1 of 2. Wait, or press Stop.");

            var closeRefusal = await RefuseOnUiAsync(vm, close: true);
            closeRefusal.Should().Be(
                MainWindowViewModel.OwnerReopenCloseRefusedStatus("Importing 1 of 2", "saved.package", target));
            closeRefusal.Should().Be($"Saved saved.package. Waiting for {ErrorText.Redact(target)} to open. " +
                "Importing 1 of 2. Close the window after it ends, or press Stop.");
            (await RefuseOnUiAsync(vm, close: true)).Should().Be(closeRefusal, "Stop is offered, so a second close is the same");
            vm.CanStopBusy.Should().BeTrue();
            _ops.Messages.Should().BeEmpty();
            recorder = await RecordStatusesOnUiAsync(vm);
        }
        finally
        {
            opening.Release();
        }
        await Within(run, "the import ends after the open");
        await Within(_ui.RunAsync(() =>
        {
            recorder?.Dispose();
            return Task.CompletedTask;
        }), "the recorder stops");

        // The refusal named Stop, which ends nothing after the open: the status from before it comes back, then the
        // import goes on and ends with its usual message.
        recorder!.Statuses.Should().NotBeEmpty().And.NotContain(t => t.Contains("press Stop", StringComparison.OrdinalIgnoreCase));
        recorder.Statuses[0].Should().Be(MainWindowViewModel.ReopeningStatus("saved.package"));
        vm.StatusMessage.Should().Be("Imported 2 resource(s)");
        vm.IsBusy.Should().BeFalse();
        vm.PackagePath.Should().Be(target);
        vm.IsPackageDirty.Should().BeFalse();
        vm.Resources.Select(r => r.Key).Should().BeEquivalentTo([KeyOf(101), KeyOf(102)]);
        _ops.Messages.Should().BeEmpty();
        await DisposeOnUiAsync(vm);
        (await CountResourcesAsync(target)).Should().Be(2, "the second auto-save wrote the second source");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportWithAutoSave_StopLateInTheWrite_RefusalWhileTheSavedFileOpens_NamesOnlyTheWait(bool close)
    {
        // The Stop of the import came when Core no longer looked at the token. The import does not go on after the
        // open, and Stop now ends only the wait: the refusal is the one of a plain Save As, with no progress of the
        // import.
        var sources = await CreateSourcesAsync();
        var target = Path.Combine(_tempDir, "saved.package");
        var vm = await Within(_ui.RunAsync(async () =>
        {
            var vm = CreateViewModel();
            await vm.NewPackageCommand.ExecuteAsync(null);
            return vm;
        }), "the new package is made");
        _ops.Packages.Enqueue(sources);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        _dialogs.SavePaths.Enqueue(target);
        using var written = new CallGate(Timeout);
        using var opening = new CallGate(Timeout);
        vm.SaveWrittenForTesting = p =>
        {
            if (p == target) written.Block();
        };
        vm.BeforePackageOpenForTesting = p =>
        {
            if (p == target) opening.Block();
        };

        var run = _ui.RunAsync(() => vm.ImportFromPackageCommand.ExecuteAsync(null));
        try
        {
            try
            {
                await written.WaitEnteredAsync("Core returned from the write of the auto-save");
                await Within(_ui.RunAsync(() =>
                {
                    vm.StopBusyCommand.Execute(null);
                    return Task.CompletedTask;
                }), "Stop is pressed late in the write");
            }
            finally
            {
                written.Release();
            }
            await opening.WaitEnteredAsync("the auto-save opens the saved file");

            var refusal = await RefuseOnUiAsync(vm, close);
            refusal.Should().Be(close
                ? $"Saved saved.package. Waiting for {ErrorText.Redact(target)} to open. Close the window after it opens, or press Stop."
                : $"Saved saved.package. Waiting for {ErrorText.Redact(target)} to open. Wait, or press Stop.");
            vm.CanStopBusy.Should().BeTrue();
        }
        finally
        {
            opening.Release();
        }
        await Within(run, "the import stops after the open");

        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().StartWith("Stopped.");
        vm.PackagePath.Should().Be(target);
        await DisposeOnUiAsync(vm);
        (await CountResourcesAsync(target)).Should().Be(1, "the import stopped after the first source");
    }

    [Fact]
    public async Task ImportWithAutoSave_StopWhileTheSaveBlocks_EndsTheWait_TheImportStops_AndTheFileIsNotChanged()
    {
        var path = await CreatePackageFileAsync("open.package", 1);
        var before = await ReadWhileOpenAsync(path);
        var sources = await CreateSourcesAsync();
        var vm = await Within(_ui.RunAsync(async () =>
        {
            var vm = CreateViewModel();
            await vm.OpenRecentFileCommand.ExecuteAsync(path);
            return vm;
        }), "the package opens");
        _ops.Packages.Enqueue(sources);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        using var gate = new CallGate(Timeout);
        BlockSave(vm, gate, path);
        MainWindowViewModel.BusyOperation? holder = null;
        var late = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.AbandonedWorkEndedForTesting = outcome => late.TrySetResult(outcome);

        var run = _ui.RunAsync(() => vm.ImportFromPackageCommand.ExecuteAsync(null));
        await gate.WaitEnteredAsync("the import saves");
        await Within(_ui.RunAsync(() =>
        {
            holder = vm.BusyStateForTesting.Holder;
            vm.IsSaving.Should().BeTrue();
            vm.StatusMessage.Should().Be("Saving open.package...");
            vm.CanStopBusy.Should().BeTrue("Stop is offered while the auto-save waits for its temporary file");
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        }), "Stop is pressed");
        await Within(run, "the import ends after Stop, while the save is still blocked");

        holder.Should().NotBeNull();
        holder!.CanStop.Should().BeTrue("the Stop of the import is as it was");
        holder.OffersStopAgain.Should().BeFalse();
        vm.IsBusy.Should().BeFalse();
        vm.IsSaving.Should().BeFalse();
        vm.CanStopBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Stopped. 1 of 2 source packages imported.");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 1 of 2 source packages imported.\n\n" +
            "No source package was saved to the file. The resources of the 1st package are in the package but are not saved.");
        vm.IsPackageDirty.Should().BeTrue();
        vm.Resources.Select(r => r.Key).Should().Contain(KeyOf(101)).And.NotContain(KeyOf(102));

        (await ReleaseLateAsync(gate, late.Task)).Should().BeAssignableTo<OperationCanceledException>(
            "the abandoned save ends as a cancellation");
        (await ReadWhileOpenAsync(path)).Should().Equal(before);
        TemporaryFiles().Should().BeEmpty();
        vm.IsPackageDirty.Should().BeTrue("the abandoned save does not change the package");
        vm.Resources.Select(r => r.Key).Should().Contain(KeyOf(101));
        await DisposeOnUiAsync(vm);
    }
}
