using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests that Export to Folder and the single Export Resource make their file-system calls (the check for a file
/// that is there, the write, the delete of a partial file and the check for a file that is still there) off the UI
/// thread, so that a call that blocks on a dropped network share or a slow drive does not freeze the window and
/// Stop still gets a turn (GitHub issue 202).
/// </summary>
/// <remarks>
/// Legacy s4pe exports on the UI thread with synchronous calls (legacy_references/Sims4Tools/s4pe/MainForm.cs lines
/// 1793-1880, ExportBatch/ExportFile); this behaviour is new in TS4Tools. A <see cref="SingleThreadSynchronizationContext"/>
/// stands in for the UI thread. A gate in the mock file system blocks one call; the test then posts a callback to the
/// "UI thread" and expects it to run while the call is still blocked.
/// </remarks>
public sealed class ExportOffUiThreadTests : IDisposable
{
    private const uint ResourceType = 0x00B2D882;
    private const int DiskFull = unchecked((int)0x80070070);
    private const string OutDir = "/out";

    /// <summary>The longest wait for something that must happen. A test that waits longer fails with a message.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-ui-exportoffui-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly SingleThreadSynchronizationContext _ui = new();
    private readonly string? _savedExportPath = SettingsService.Instance.Settings.LastExportPath;

    /// <summary>The threads that called FileExists or DeleteFile for a file in <see cref="OutDir"/>.</summary>
    private readonly ConcurrentQueue<(string Call, int Thread)> _calls = new();

    public ExportOffUiThreadTests()
    {
        Directory.CreateDirectory(_tempDir);
        _fileSystem.OnFileExists = p => RecordCall("FileExists", p);
        _fileSystem.OnDeleteFile = p => RecordCall("DeleteFile", p);
    }

    public void Dispose()
    {
        SettingsService.Instance.Settings.LastExportPath = _savedExportPath;
        _ui.Dispose();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private void RecordCall(string call, string path)
    {
        if (InOutDir(path) || path.StartsWith(OutDir, StringComparison.Ordinal))
        {
            _calls.Enqueue((call, Environment.CurrentManagedThreadId));
        }
    }

    private static ResourceKey KeyOf(int index) => new(ResourceType, 0, (ulong)(0x1000 + index));

    /// <summary>The export path of resource <paramref name="index"/>, built as the product builds it.</summary>
    private static string OutFile(int index) => Path.Combine(OutDir, Tgin.From(KeyOf(index)).ToFileName());

    private static bool InOutDir(string path) => Path.GetDirectoryName(path) == Path.GetDirectoryName(OutFile(0));

    private static IOException DiskFullAt(string path) => new($"There is not enough space on the disk: '{path}'", DiskFull);

    private async Task<string> CreatePackageFileAsync(int resources)
    {
        var path = Path.Combine(_tempDir, "test.package");
        await using (var package = DbpfPackage.CreateNew())
        {
            for (var i = 0; i < resources; i++)
            {
                package.AddResource(KeyOf(i), Enumerable.Repeat((byte)i, 40).ToArray());
            }
            await package.SaveAsAsync(path);
        }
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    /// <summary>Opens a package of <paramref name="resources"/> resources on the "UI thread" and selects them all.</summary>
    private async Task<MainWindowViewModel> OpenSelectedAsync(int resources)
    {
        var path = await CreatePackageFileAsync(resources);
        return await Within(_ui.RunAsync(async () =>
        {
            var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null) { ResourceOpsDialogs = _ops };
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
    /// that the "UI thread" runs a posted callback meanwhile (it is free) and that the blocked call is not on it, runs
    /// <paramref name="whileBlocked"/> on the "UI thread", then releases the gate and waits for the command.
    /// </summary>
    private async Task RunWithBlockedCallAsync(CallGate gate, string call, Func<Task> command, Action? whileBlocked = null)
    {
        var run = _ui.RunAsync(command);
        try
        {
            await gate.WaitEnteredAsync($"the export calls {call}");

            var ranOnUi = false;
            await Within(_ui.InvokeAsync(() =>
            {
                ranOnUi = _ui.IsCurrent;
                whileBlocked?.Invoke();
            }), $"the UI thread runs a posted callback while {call} is blocked (it must not block the UI thread)");
            ranOnUi.Should().BeTrue();
            gate.Thread.Should().NotBe(_ui.ThreadId, $"{call} must not be called on the UI thread");
        }
        finally
        {
            gate.Release();
        }
        await Within(run, "the export ends after the gate was released");
    }

    private void CallsWereOffTheUiThread()
    {
        _calls.Should().NotBeEmpty();
        _calls.Should().AllSatisfy(c => c.Thread.Should().NotBe(_ui.ThreadId, $"{c.Call} must not run on the UI thread"));
    }

    /// <summary>The operations of the mock file system on <paramref name="path"/>, in order, without the path.</summary>
    private List<string> OperationsOn(string path) =>
        [.. _fileSystem.OperationLog.Where(o => o.EndsWith(": " + path, StringComparison.Ordinal))
            .Select(o => o[..o.IndexOf(':', StringComparison.Ordinal)])];

    [Fact]
    public async Task ExportToFolder_FileExistsBlocks_TheUiThreadIsFree_AndTheExportFinishes()
    {
        var vm = await OpenSelectedAsync(2);
        _ops.ExportFolders.Enqueue(OutDir);
        using var gate = new CallGate(Timeout);
        var before = _fileSystem.OnFileExists;
        _fileSystem.OnFileExists = p =>
        {
            before?.Invoke(p);
            if (p == OutFile(0)) gate.Block();
        };

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.ExportToFolderCommand.ExecuteAsync(null));

        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Exported 2 resources to folder");
        _fileSystem.WrittenFiles.Should().ContainKeys(OutFile(0), OutFile(1));
        OperationsOn(OutFile(0)).Should().Equal("FileExists", "WriteAllBytesAsync");
        CallsWereOffTheUiThread();
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ExportToFolder_TheStartOfAWriteBlocks_TheUiThreadIsFree_AndTheWriteIsNotOnIt()
    {
        // File.WriteAllBytesAsync opens the file on the calling thread before it returns its task.
        var vm = await OpenSelectedAsync(2);
        _ops.ExportFolders.Enqueue(OutDir);
        using var gate = new CallGate(Timeout);
        _fileSystem.BeforeWriteBytes = p =>
        {
            if (p == OutFile(1)) gate.Block();
            return Task.CompletedTask;
        };

        await RunWithBlockedCallAsync(gate, "WriteAllBytesAsync", () => vm.ExportToFolderCommand.ExecuteAsync(null));

        vm.StatusMessage.Should().Be("Exported 2 resources to folder");
        _fileSystem.WrittenFiles[OutFile(1)].Should().HaveCount(40);
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ExportToFolder_TheDeleteOfAPartialFileBlocks_TheUiThreadIsFree_AndTheFileIsDeleted()
    {
        var vm = await OpenSelectedAsync(2);
        _ops.ExportFolders.Enqueue(OutDir);
        _fileSystem.FailedWriteLeavesPartialFile = true;
        _fileSystem.WriteBytesError = p => p == OutFile(0) ? DiskFullAt(p) : null;
        using var gate = new CallGate(Timeout);
        var before = _fileSystem.OnDeleteFile;
        _fileSystem.OnDeleteFile = p =>
        {
            before?.Invoke(p);
            if (p == OutFile(0)) gate.Block();
        };

        await RunWithBlockedCallAsync(gate, "DeleteFile", () => vm.ExportToFolderCommand.ExecuteAsync(null));

        _fileSystem.WrittenFiles.Keys.Where(InOutDir).Should().Equal([OutFile(1)], "the partial file was deleted");
        OperationsOn(OutFile(0)).Should().Equal("FileExists", "WriteAllBytesAsync", "DeleteFile", "FileExists");
        _ops.Messages.Should().ContainSingle().Which.Should().Contain(
            $"{Path.GetFileName(OutFile(0))}: There is not enough space on the disk: '{OutFile(0)}'")
            .And.NotContain("still in the folder");
        vm.StatusMessage.Should().Be("Exported 1 resources (1 errors)");
        CallsWereOffTheUiThread();
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ExportToFolder_TheCheckForAPartialFileBlocks_TheUiThreadIsFree_AndTheFileIsReported()
    {
        var vm = await OpenSelectedAsync(2);
        _ops.ExportFolders.Enqueue(OutDir);
        _fileSystem.FailedWriteLeavesPartialFile = true;
        _fileSystem.WriteBytesError = p => p == OutFile(0) ? DiskFullAt(p) : null;
        _fileSystem.FailDelete = p => p == OutFile(0);
        using var gate = new CallGate(Timeout);
        var checks = 0;
        var before = _fileSystem.OnFileExists;
        _fileSystem.OnFileExists = p =>
        {
            before?.Invoke(p);
            if (p == OutFile(0) && Interlocked.Increment(ref checks) == 2) gate.Block();
        };

        await RunWithBlockedCallAsync(gate, "FileExists after the failed write", () => vm.ExportToFolderCommand.ExecuteAsync(null));

        OperationsOn(OutFile(0)).Should().Equal("FileExists", "WriteAllBytesAsync", "DeleteFile", "FileExists");
        _ops.Messages.Should().ContainSingle().Which.Should().Contain(
            $"{Path.GetFileName(OutFile(0))}: There is not enough space on the disk: '{OutFile(0)}' " +
            "A file with part of the data is still in the folder.");
        CallsWereOffTheUiThread();
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ExportToFolder_ThePromptTheProgressAndTheStatus_AreOnTheUiThread()
    {
        var vm = await OpenSelectedAsync(3);
        _ops.ExportFolders.Enqueue(OutDir);
        _fileSystem.SetupFile(OutFile(1), [1, 2, 3]);
        _ops.OverwriteAnswers.Enqueue(OverwritePromptResult.Yes);
        var promptOnUi = new List<bool>();
        _ops.WhileOverwriteIsShown = () =>
        {
            promptOnUi.Add(_ui.IsCurrent);
            return Task.CompletedTask;
        };
        var texts = new List<string>();
        vm.BetweenItemsForTesting = _ =>
        {
            texts.Add(vm.ProgressText);
            return Task.CompletedTask;
        };
        var changesOffUi = new ConcurrentQueue<string>();
        PropertyChangedEventHandler handler = (_, e) =>
        {
            if (!_ui.IsCurrent) changesOffUi.Enqueue(e.PropertyName ?? "");
        };
        vm.PropertyChanged += handler;
        try
        {
            await Within(_ui.RunAsync(() => vm.ExportToFolderCommand.ExecuteAsync(null)), "the export ends");
        }
        finally
        {
            vm.PropertyChanged -= handler;
        }

        promptOnUi.Should().Equal([true], "the overwrite prompt is asked once, on the UI thread");
        changesOffUi.Should().BeEmpty("the progress, the counters and the status change on the UI thread only");
        texts.Should().Equal("Exporting: 1 of 3 files", "Exporting: 2 of 3 files");
        vm.StatusMessage.Should().Be("Exported 3 resources to folder");
        vm.IsBusy.Should().BeFalse();
        _fileSystem.WrittenFiles[OutFile(1)].Should().HaveCount(40, "the file was overwritten");
        CallsWereOffTheUiThread();
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ExportToFolder_StopWhileACheckBlocks_DoesNotWriteThatFile_AndStartsNoOther()
    {
        // The user can press Stop while the check blocks, because the UI thread is free. Nothing was read or written
        // for that file yet, so the stop takes effect after the check: no prompt, no read and no write for it.
        var vm = await OpenSelectedAsync(4);
        _ops.ExportFolders.Enqueue(OutDir);
        using var gate = new CallGate(Timeout);
        var before = _fileSystem.OnFileExists;
        _fileSystem.OnFileExists = p =>
        {
            before?.Invoke(p);
            if (p == OutFile(1)) gate.Block();
        };

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.ExportToFolderCommand.ExecuteAsync(null),
            whileBlocked: () =>
            {
                vm.StopBusyCommand.CanExecute(null).Should().BeTrue("Stop is offered during the export");
                vm.StopBusyCommand.Execute(null);
            });

        vm.IsBusy.Should().BeFalse();
        _fileSystem.WrittenFiles.Keys.Where(InOutDir).Should().BeEquivalentTo([OutFile(0)]);
        OperationsOn(OutFile(1)).Should().Equal(["FileExists"], "nothing is done for the file after its check");
        OperationsOn(OutFile(2)).Should().BeEmpty("no file starts after the stop");
        OperationsOn(OutFile(3)).Should().BeEmpty("no file starts after the stop");
        vm.StatusMessage.Should().Be($"Stopped. 1 of 4 files written to {OutDir}.");
        _ops.Messages.Should().BeEmpty();
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ExportToFolder_StopWhileACheckBlocks_AfterAFailure_CountsThatFileAsNotTried()
    {
        // The count of files that were not tried shows only in the failure dialog, so file 0 fails. The file whose
        // check was stopped was not started: it counts as not tried, with the two files after it.
        var vm = await OpenSelectedAsync(4);
        _ops.ExportFolders.Enqueue(OutDir);
        _fileSystem.WriteBytesError = p => p == OutFile(0) ? DiskFullAt(p) : null;
        using var gate = new CallGate(Timeout);
        var before = _fileSystem.OnFileExists;
        _fileSystem.OnFileExists = p =>
        {
            before?.Invoke(p);
            if (p == OutFile(1)) gate.Block();
        };

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.ExportToFolderCommand.ExecuteAsync(null),
            whileBlocked: () => vm.StopBusyCommand.Execute(null));

        vm.IsBusy.Should().BeFalse();
        OperationsOn(OutFile(1)).Should().Equal(["FileExists"], "nothing is done for the file after its check");
        _ops.Messages.Should().ContainSingle().Which.Should().Contain("The export was stopped. 3 files were not tried.");
        vm.StatusMessage.Should().Be($"Stopped. 0 of 4 files written to {OutDir} (1 errors).");
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ExportToFolder_StopWhileTheStartOfAWriteBlocks_FinishesThatFile_AndStartsNoOther()
    {
        // A file whose write started is finished; Stop takes effect before the next file.
        var vm = await OpenSelectedAsync(4);
        _ops.ExportFolders.Enqueue(OutDir);
        using var gate = new CallGate(Timeout);
        _fileSystem.BeforeWriteBytes = p =>
        {
            if (p == OutFile(1)) gate.Block();
            return Task.CompletedTask;
        };

        await RunWithBlockedCallAsync(gate, "WriteAllBytesAsync", () => vm.ExportToFolderCommand.ExecuteAsync(null),
            whileBlocked: () =>
            {
                vm.StopBusyCommand.CanExecute(null).Should().BeTrue("Stop is offered during the export");
                vm.StopBusyCommand.Execute(null);
            });

        vm.IsBusy.Should().BeFalse();
        _fileSystem.WrittenFiles.Keys.Where(InOutDir).Should().BeEquivalentTo([OutFile(0), OutFile(1)]);
        _fileSystem.WrittenFiles[OutFile(1)].Should().HaveCount(40, "the file whose write started is finished");
        OperationsOn(OutFile(2)).Should().BeEmpty("no file starts after the stop");
        OperationsOn(OutFile(3)).Should().BeEmpty("no file starts after the stop");
        vm.StatusMessage.Should().Be($"Stopped. 2 of 4 files written to {OutDir}.");
        _ops.Messages.Should().BeEmpty();
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ExportToFolder_StopBetweenTwoFiles_StartsNoOther()
    {
        var vm = await OpenSelectedAsync(4);
        _ops.ExportFolders.Enqueue(OutDir);
        vm.BusyYieldInterval = TimeSpan.Zero;
        var yieldsOnUi = new List<bool>();
        vm.YieldForTesting = busy =>
        {
            yieldsOnUi.Add(_ui.IsCurrent);
            if (busy.Completed == 2) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await Within(_ui.RunAsync(() => vm.ExportToFolderCommand.ExecuteAsync(null)), "the export ends");

        yieldsOnUi.Should().Equal(true, true);
        _fileSystem.WrittenFiles.Keys.Where(InOutDir).Should().BeEquivalentTo([OutFile(0), OutFile(1)]);
        OperationsOn(OutFile(2)).Should().BeEmpty();
        vm.StatusMessage.Should().Be($"Stopped. 2 of 4 files written to {OutDir}.");
        await DisposeOnUiAsync(vm);
    }

    /// <summary>Selects the first resource only, for the single Export Resource, which writes "/out/one.bin".</summary>
    private void SelectOneForSingleExport(MainWindowViewModel vm)
    {
        vm.SelectedResources.Clear();
        vm.SelectedResources.Add(vm.Resources[0]);
        _ops.ExportFiles.Enqueue("/out/one.bin");
    }

    [Fact]
    public async Task ExportResource_Single_FileExistsBlocks_TheUiThreadIsFree()
    {
        var vm = await OpenSelectedAsync(2);
        await Within(_ui.InvokeAsync(() => SelectOneForSingleExport(vm)), "the selection changes");
        using var gate = new CallGate(Timeout);
        var before = _fileSystem.OnFileExists;
        _fileSystem.OnFileExists = p =>
        {
            before?.Invoke(p);
            if (p == "/out/one.bin") gate.Block();
        };

        await RunWithBlockedCallAsync(gate, "FileExists", () => vm.ExportResourceCommand.ExecuteAsync(null));

        vm.StatusMessage.Should().Be("Exported 40 bytes");
        _fileSystem.WrittenFiles.Should().ContainKey("/out/one.bin");
        OperationsOn("/out/one.bin").Should().Equal("FileExists", "WriteAllBytesAsync");
        CallsWereOffTheUiThread();
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ExportResource_Single_TheDeleteOfAPartialFileBlocks_TheUiThreadIsFree()
    {
        var vm = await OpenSelectedAsync(2);
        await Within(_ui.InvokeAsync(() => SelectOneForSingleExport(vm)), "the selection changes");
        _fileSystem.FailedWriteLeavesPartialFile = true;
        _fileSystem.WriteBytesError = DiskFullAt;
        using var gate = new CallGate(Timeout);
        var before = _fileSystem.OnDeleteFile;
        _fileSystem.OnDeleteFile = p =>
        {
            before?.Invoke(p);
            if (p == "/out/one.bin") gate.Block();
        };

        await RunWithBlockedCallAsync(gate, "DeleteFile", () => vm.ExportResourceCommand.ExecuteAsync(null));

        _fileSystem.WrittenFiles.Should().NotContainKey("/out/one.bin");
        OperationsOn("/out/one.bin").Should().Equal("FileExists", "WriteAllBytesAsync", "DeleteFile");
        vm.StatusMessage.Should().Be("Export error: There is not enough space on the disk: '/out/one.bin'");
        CallsWereOffTheUiThread();
        await DisposeOnUiAsync(vm);
    }

    [Fact]
    public async Task ExportToFolder_PassesTheDataOfTheResourceToTheWrite_WithNoCopy()
    {
        // GitHub issue 173: the export copied each resource (data.ToArray()) to pass a byte[] to the write. The data of
        // a resource that is changed in memory is the array that the entry holds, the same at each read, so the write
        // must get that array itself.
        var vm = await OpenSelectedAsync(2);
        ArraySegment<byte> held = default;
        await Within(_ui.RunAsync(async () =>
        {
            var package = vm.CurrentPackageForTesting!;
            var entry = vm.Resources[0].Entry!;
            package.ReplaceResource(entry, Enumerable.Repeat((byte)7, 40).ToArray());
            MemoryMarshal.TryGetArray(await package.GetResourceDataAsync(entry), out held).Should().BeTrue();
            MemoryMarshal.TryGetArray(await package.GetResourceDataAsync(entry), out var again).Should().BeTrue();
            again.Array.Should().BeSameAs(held.Array, "the entry gives the array that it holds at each read");
        }), "the resource is changed in memory");
        var written = new ConcurrentDictionary<string, ArraySegment<byte>>();
        _fileSystem.OnWriteBytes = (path, memory) =>
        {
            if (MemoryMarshal.TryGetArray(memory, out var segment)) written[path] = segment;
        };
        _ops.ExportFolders.Enqueue(OutDir);

        await Within(_ui.RunAsync(() => vm.ExportToFolderCommand.ExecuteAsync(null)), "the export ends");

        vm.StatusMessage.Should().Be("Exported 2 resources to folder");
        written.Should().ContainKey(OutFile(0));
        written[OutFile(0)].Array.Should().BeSameAs(held.Array, "the write gets the data of the resource, not a copy");
        written[OutFile(0)].Offset.Should().Be(held.Offset);
        written[OutFile(0)].Count.Should().Be(held.Count);
        _fileSystem.WrittenFiles[OutFile(0)].Should().Equal(Enumerable.Repeat((byte)7, 40));
        await DisposeOnUiAsync(vm);
    }
}
