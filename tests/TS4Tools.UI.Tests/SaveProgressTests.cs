using Avalonia.Input;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the save feedback and the "save in progress" guard of the main window (issue #155).
/// </summary>
/// <remarks>
/// Legacy s4pe saves on the UI thread under a wait cursor (legacy_references/Sims4Tools/s4pe/MainForm.cs lines
/// 841-928), so nothing else can run during a save. TS4Tools saves asynchronously; these tests check that the same
/// exclusion holds (no second save, no close, no edit while <see cref="MainWindowViewModel.IsSaving"/>) and that the
/// status bar says a save is running. A save is held "in progress" with the
/// <see cref="MainWindowViewModel.SaveStartingForTesting"/> seam.
/// </remarks>
public sealed class SaveProgressTests : IDisposable
{
    private static readonly ResourceKey StblKey = new(0x220557DA, 0, 0x1111);
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 0x3333);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-ui-save-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();

    public SaveProgressTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Holds a save at its start until <see cref="Release"/> is called.</summary>
    private sealed class SaveGate
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<IProgress<PackageSaveProgress>> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<IProgress<PackageSaveProgress>> Started => _started.Task;

        public Func<IProgress<PackageSaveProgress>, Task> Hook => progress =>
        {
            _started.TrySetResult(progress);
            return _release.Task;
        };

        public void Release() => _release.TrySetResult();
    }

    private async Task<string> CreatePackageFileAsync(string name = "test.package")
    {
        var path = Path.Combine(_tempDir, name);
        await using var package = DbpfPackage.CreateNew();
        var stbl = new StblResource(StblKey, ReadOnlyMemory<byte>.Empty);
        stbl.Add(0x00000001, "Hello");
        package.AddResource(StblKey, stbl.Data);
        var text = new TextResource(TextKey, ReadOnlyMemory<byte>.Empty) { Text = "<I n=\"original\"/>" };
        package.AddResource(TextKey, text.Data);
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    private async Task<MainWindowViewModel> OpenAsync(string path)
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null);
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        return vm;
    }

    private async Task<MainWindowViewModel> OpenAsync(string path, FakeResourceOpsDialogService ops)
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null) { ResourceOpsDialogs = ops };
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        return vm;
    }

    private static async Task<byte[]> ReadFromFileAsync(string path, ResourceKey key)
    {
        await using var package = await DbpfPackage.OpenAsync(path);
        var entry = package.Find(key);
        entry.Should().NotBeNull();
        return (await package.GetResourceDataAsync(entry!)).ToArray();
    }

    private static async Task SelectAsync(MainWindowViewModel vm, ResourceKey key)
    {
        vm.SelectedResource = vm.Resources.Single(r => r.Key == key);
        await vm.PendingSelectionTask;
    }

    [Fact]
    public async Task Save_WhileRunning_ShowsStatusAndIsSaving_ThenClears()
    {
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        var gate = new SaveGate();
        vm.SaveStartingForTesting = gate.Hook;

        var save = vm.SaveCommand.ExecuteAsync(null);
        await gate.Started;

        vm.IsSaving.Should().BeTrue();
        vm.StatusMessage.Should().Be("Saving test.package...");
        vm.IsSaveProgressIndeterminate.Should().BeTrue("no count is known before the first report");

        gate.Release();
        await save;

        vm.IsSaving.Should().BeFalse();
        vm.StatusMessage.Should().Be("Package saved");
        vm.SaveProgressText.Should().BeEmpty();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Save_ReportsResourceCount_AndLateReportsAreIgnored()
    {
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        var gate = new SaveGate();
        vm.SaveStartingForTesting = gate.Hook;
        var texts = new List<string>();
        PropertyChangedEventHandler handler = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.SaveProgressText)) texts.Add(vm.SaveProgressText);
        };
        vm.PropertyChanged += handler;

        try
        {
            var save = vm.SaveCommand.ExecuteAsync(null);
            var progress = await gate.Started;

            progress.Report(new PackageSaveProgress(PackageSavePhase.WritingResources, 12345, 48537));
            vm.IsSaveProgressIndeterminate.Should().BeFalse();
            vm.SaveProgressValue.Should().Be(12345);
            vm.SaveProgressMaximum.Should().Be(48537);
            vm.SaveProgressText.Should().Be($"{12345:N0} / {48537:N0} resources");

            progress.Report(new PackageSaveProgress(PackageSavePhase.ReplacingFile, 50, 200));
            vm.SaveProgressText.Should().Be("Replacing file: 25%");

            gate.Release();
            await save;

            // The real save reported its own resources (2 in this package) before it finished.
            texts.Should().Contain("2 / 2 resources");

            // A report that arrives after the save ended changes nothing.
            progress.Report(new PackageSaveProgress(PackageSavePhase.WritingResources, 1, 2));
            vm.IsSaving.Should().BeFalse();
            vm.SaveProgressText.Should().BeEmpty();
            vm.StatusMessage.Should().Be("Package saved");
        }
        finally
        {
            vm.PropertyChanged -= handler;
        }
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Save_Fails_ClearsIsSavingAndReportsError()
    {
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        vm.SaveStartingForTesting = _ => throw new IOException("simulated failure");

        await vm.SaveCommand.ExecuteAsync(null);

        vm.IsSaving.Should().BeFalse();
        vm.StatusMessage.Should().Be("Save error: simulated failure");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task SaveAs_Fails_ClearsIsSaving()
    {
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        _dialogs.SavePaths.Enqueue(Path.Combine(_tempDir, "missing-folder", "new.package"));

        await vm.SaveAsCommand.ExecuteAsync(null);

        vm.IsSaving.Should().BeFalse();
        vm.StatusMessage.Should().StartWith("Save error:");
        vm.PackagePath.Should().Be(path);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task SaveAs_WhileRunning_ShowsStatusAndIsSaving_ThenReopensNewFile()
    {
        var path = await CreatePackageFileAsync();
        var newPath = Path.Combine(_tempDir, "new.package");
        var vm = await OpenAsync(path);
        var gate = new SaveGate();
        vm.SaveStartingForTesting = gate.Hook;
        _dialogs.SavePaths.Enqueue(newPath);

        var save = vm.SaveAsCommand.ExecuteAsync(null);
        await gate.Started;

        vm.IsSaving.Should().BeTrue();
        vm.StatusMessage.Should().Be("Saving new.package...");
        (await vm.ConfirmClosePackageAsync()).Should().BeFalse();
        vm.PackagePath.Should().Be(path);

        gate.Release();
        await save;

        vm.IsSaving.Should().BeFalse();
        vm.PackagePath.Should().Be(newPath);
        vm.StatusMessage.Should().Be("Package saved");
        File.Exists(newPath).Should().BeTrue();
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveStartedWhileSavePickerIsOpen_PickerResultIsRefused(bool copy)
    {
        // The picker does not block the window on every platform, so a save can start while it is open. The
        // picker's result must then not start a second save of the same package.
        var path = await CreatePackageFileAsync();
        var newPath = Path.Combine(_tempDir, "second.package");
        var vm = await OpenAsync(path);
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _dialogs.SavePathGate = picker.Task;
        _dialogs.SavePaths.Enqueue(newPath);
        var gate = new SaveGate();
        vm.SaveStartingForTesting = gate.Hook;

        var pickerSave = copy ? vm.SaveCopyAsCommand.ExecuteAsync(null) : vm.SaveAsCommand.ExecuteAsync(null);
        var save = vm.SaveCommand.ExecuteAsync(null);
        await gate.Started;
        vm.SaveStartingForTesting = _ => throw new InvalidOperationException("a second save must not start");

        picker.SetResult();
        await pickerSave;

        vm.IsSaving.Should().BeTrue("the first save still runs");
        vm.StatusMessage.Should().Be("Saving test.package... Wait for the save to finish.");
        File.Exists(newPath).Should().BeFalse();

        gate.Release();
        await save;

        vm.IsSaving.Should().BeFalse();
        vm.PackagePath.Should().Be(path);
        File.Exists(newPath).Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task SaveCopyAs_WhileRunning_IsSaving_ThenClears()
    {
        var path = await CreatePackageFileAsync();
        var copyPath = Path.Combine(_tempDir, "copy.package");
        var vm = await OpenAsync(path);
        var gate = new SaveGate();
        vm.SaveStartingForTesting = gate.Hook;
        _dialogs.SavePaths.Enqueue(copyPath);

        var save = vm.SaveCopyAsCommand.ExecuteAsync(null);
        await gate.Started;

        vm.IsSaving.Should().BeTrue();
        vm.StatusMessage.Should().Be("Saving copy.package...");

        gate.Release();
        await save;

        vm.IsSaving.Should().BeFalse();
        vm.StatusMessage.Should().Be("Copy saved to copy.package");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task DuringSave_SecondSaveCloseOpenAndNew_AreRefused()
    {
        var path = await CreatePackageFileAsync();
        var otherPath = await CreatePackageFileAsync("other.package");
        var vm = await OpenAsync(path);
        var gate = new SaveGate();
        vm.SaveStartingForTesting = gate.Hook;

        var save = vm.SaveCommand.ExecuteAsync(null);
        await gate.Started;
        vm.SaveStartingForTesting = _ => throw new InvalidOperationException("a second save must not start");

        await vm.SaveCommand.ExecuteAsync(null);
        await vm.SaveAsCommand.ExecuteAsync(null);
        await vm.SaveCopyAsCommand.ExecuteAsync(null);
        _dialogs.SavePathRequests.Should().BeEmpty("no save dialog opens while a save runs");

        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.NewPackageCommand.ExecuteAsync(null);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        await vm.OpenBookmarkCommand.ExecuteAsync("1:" + otherPath);
        await vm.RefreshCommand.ExecuteAsync(null);
        _dialogs.SavePromptCount.Should().Be(0);
        vm.HasOpenPackage.Should().BeTrue();
        vm.PackagePath.Should().Be(path);

        var storedSettings = false;
        (await vm.PrepareWindowCloseAsync(() => storedSettings = true)).Should().BeFalse("the window cannot close during a save");
        storedSettings.Should().BeFalse();

        vm.StatusMessage.Should().Be("Saving test.package... Wait for the save to finish.");
        vm.IsSaving.Should().BeTrue();

        gate.Release();
        await save;

        vm.IsSaving.Should().BeFalse();
        vm.StatusMessage.Should().Be("Package saved");
        vm.PackagePath.Should().Be(path);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task DuringSave_CommitAndResourceEdits_AreRefused_AndNameMapMergeWaits()
    {
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = "edited";
        vm.IsResourceDirty.Should().BeTrue();

        // Save Copy As does not commit pending edits (legacy FileSaveCopyAs), so the edit is still pending during it.
        var gate = new SaveGate();
        vm.SaveStartingForTesting = gate.Hook;
        _dialogs.SavePaths.Enqueue(Path.Combine(_tempDir, "copy.package"));
        var save = vm.SaveCopyAsCommand.ExecuteAsync(null);
        await gate.Started;

        vm.CommitCommand.Execute(null);
        vm.IsResourceDirty.Should().BeTrue("the commit was refused");

        vm.ToggleDeletedCommand.Execute(null);
        vm.ToggleCompressedCommand.Execute(null);
        await vm.DuplicateResourceCommand.ExecuteAsync(null);
        await vm.PasteResourceCommand.ExecuteAsync(null);
        vm.NewResource(new ResourceKey(0x03B33DDF, 0, 0x9999), new byte[] { 1, 2, 3 }, ImportDuplicateHandling.Allow, compress: false)
            .Should().BeNull();

        // A name map merge is a step of an import that passed its check before the save started: it waits for the
        // save instead of dropping the names.
        var merge = vm.MergeNameMapAsync([new KeyValuePair<ulong, string>(0x42, "name")], create: true, replace: true);
        merge.IsCompleted.Should().BeFalse("the merge waits for the save");

        // Selecting another resource does not load it while the package is written.
        vm.SelectedResource = vm.Resources.Single(r => r.Key == TextKey);
        await vm.PendingSelectionTask;
        vm.SelectedResource!.Key.Should().Be(StblKey);

        vm.Resources.Should().HaveCount(2);
        vm.Resources.Should().AllSatisfy(r => r.IsDeleted.Should().BeFalse());
        vm.IsPackageDirty.Should().BeFalse("nothing changed the package");

        gate.Release();
        await save;
        (await merge).Should().BeTrue("the merge ran after the save");
        vm.Resources.Should().HaveCount(3, "the merge added a name map");

        vm.IsSaving.Should().BeFalse();
        vm.CommitCommand.Execute(null);
        vm.IsResourceDirty.Should().BeFalse("after the save the commit works again");
        vm.IsPackageDirty.Should().BeTrue();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task DuringSave_KeyboardShortcutsResolveToNothing()
    {
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        MainWindowShortcuts.Resolve(Key.S, KeyModifiers.Control | KeyModifiers.Shift, vm, null).Should().NotBeNull();

        var gate = new SaveGate();
        vm.SaveStartingForTesting = gate.Hook;
        var save = vm.SaveCommand.ExecuteAsync(null);
        await gate.Started;

        MainWindowShortcuts.Resolve(Key.S, KeyModifiers.Control | KeyModifiers.Shift, vm, null).Should().BeNull();
        MainWindowShortcuts.Resolve(Key.N, KeyModifiers.Control, vm, null).Should().BeNull();
        MainWindowShortcuts.Resolve(Key.V, KeyModifiers.Control, vm, null).Should().BeNull();
        (await MainWindowShortcuts.TryExecuteAsync(Key.O, KeyModifiers.Control, vm, null)).Should().BeFalse();

        gate.Release();
        await save;
        MainWindowShortcuts.Resolve(Key.S, KeyModifiers.Control | KeyModifiers.Shift, vm, null).Should().NotBeNull();
        await vm.DisposeAsync();
    }

    // The tests below cover changes that await (a file picker, a file read, an external editor) between the capture
    // of an entry and the change. A save re-reads the index of the package, so the entry captured before a save is
    // no longer part of the package. Legacy s4pe cannot get there: its save blocks the UI thread
    // (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 841-928).

    [Fact]
    public async Task ReplaceResource_SaveFinishedWhilePickerWasOpen_ChangeReachesTheFile()
    {
        var path = await CreatePackageFileAsync();
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        await SelectAsync(vm, TextKey);
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ops.ReplaceFileGate = picker.Task;
        ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [5, 6, 7]);

        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        await vm.SaveCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Package saved");

        picker.SetResult();
        await replace;
        vm.IsPackageDirty.Should().BeTrue();

        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        (await ReadFromFileAsync(path, TextKey)).Should().Equal(5, 6, 7);
    }

    [Fact]
    public async Task ImportFromPackage_SaveStartsDuringImport_ImportsEverything()
    {
        var importedKey = new ResourceKey(0x00B2D882, 0, 0x7777);
        var sourcePath = Path.Combine(_tempDir, "source.package");
        await using (var source = DbpfPackage.CreateNew())
        {
            source.AddResource(importedKey, new byte[] { 1, 2, 3 });
            await source.SaveAsAsync(sourcePath);
        }

        var path = await CreatePackageFileAsync();
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        var gate = new SaveGate();
        vm.SaveStartingForTesting = gate.Hook;
        ops.Packages.Enqueue([sourcePath]);

        // The save starts after the import passed its own check: here, while the batch dialog closes.
        Task? save = null;
        ops.OnImportBatch = _ =>
        {
            save = vm.SaveCommand.ExecuteAsync(null);
            return true;
        };

        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.WaitingForSaveForTesting = () => waiting.TrySetResult();

        var import = vm.ImportFromPackageCommand.ExecuteAsync(null);
        await gate.Started;
        vm.IsSaving.Should().BeTrue();

        // The save ends only after the import reached the point where it adds resources.
        await Task.WhenAny(waiting.Task, import);
        waiting.Task.IsCompleted.Should().BeTrue("the import waits for the save");
        import.IsCompleted.Should().BeFalse();

        gate.Release();
        await import;
        await save!;

        vm.StatusMessage.Should().Be("Imported 1 resource(s)");
        vm.Resources.Should().Contain(r => r.Key == importedKey);
        vm.IsPackageDirty.Should().BeTrue("the import ended after the save");

        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        (await ReadFromFileAsync(path, importedKey)).Should().Equal(1, 2, 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PackageClosedWhileSavePickerIsOpen_PickerResultIsRefused(bool copy)
    {
        var path = await CreatePackageFileAsync();
        var newPath = Path.Combine(_tempDir, "second.package");
        var vm = await OpenAsync(path);
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _dialogs.SavePathGate = picker.Task;
        _dialogs.SavePaths.Enqueue(newPath);

        var pickerSave = copy ? vm.SaveCopyAsCommand.ExecuteAsync(null) : vm.SaveAsCommand.ExecuteAsync(null);
        await vm.ClosePackageCommand.ExecuteAsync(null);
        vm.HasOpenPackage.Should().BeFalse();

        picker.SetResult();
        await pickerSave;

        vm.StatusMessage.Should().Be("Not saved: the open package changed while the file picker was open.");
        vm.IsSaving.Should().BeFalse();
        File.Exists(newPath).Should().BeFalse();
        await vm.DisposeAsync();
    }

    private static readonly ResourceKey DuplicatedKey = new(0x00B2D882, 0, 0x5555);

    /// <summary>A package file with two resources that have the same key, with data { 1 } and { 2 }.</summary>
    private async Task<string> CreatePackageFileWithDuplicateKeyAsync()
    {
        var path = Path.Combine(_tempDir, "duplicates.package");
        await using var package = DbpfPackage.CreateNew();
        package.AddResource(DuplicatedKey, new byte[] { 1 }, rejectDuplicates: false);
        package.AddResource(DuplicatedKey, new byte[] { 2 }, rejectDuplicates: false);
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []);
        return path;
    }

    private static async Task<List<byte[]>> ReadAllFromFileAsync(string path)
    {
        await using var package = await DbpfPackage.OpenAsync(path);
        var result = new List<byte[]>();
        foreach (var entry in package.Resources)
        {
            result.Add((await package.GetResourceDataAsync(entry)).ToArray());
        }
        return result;
    }

    [Fact]
    public async Task ReplaceResource_SaveFinishedWhilePickerWasOpen_DuplicateKey_ChangesTheSelectedCopy()
    {
        // After the save, the key alone does not tell the two copies apart. The list row does.
        var path = await CreatePackageFileWithDuplicateKeyAsync();
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        vm.SelectedResource = vm.Resources[1];
        await vm.PendingSelectionTask;
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ops.ReplaceFileGate = picker.Task;
        ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [5, 6, 7]);

        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        await vm.SaveCommand.ExecuteAsync(null);
        picker.SetResult();
        await replace;

        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        var data = await ReadAllFromFileAsync(path);
        data.Should().HaveCount(2);
        data[0].Should().Equal(1);
        data[1].Should().Equal(5, 6, 7);
    }

    [Fact]
    public async Task ReplaceResource_SaveAsFinishedWhilePickerWasOpen_ChangeReachesTheNewFile()
    {
        var path = await CreatePackageFileAsync();
        var newPath = Path.Combine(_tempDir, "new.package");
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        await SelectAsync(vm, TextKey);
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ops.ReplaceFileGate = picker.Task;
        ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [5, 6, 7]);
        _dialogs.SavePaths.Enqueue(newPath);

        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        await vm.SaveAsCommand.ExecuteAsync(null);
        vm.PackagePath.Should().Be(newPath);
        picker.SetResult();
        await replace;
        vm.IsPackageDirty.Should().BeTrue("the reopened file is the same package to the pending replace");

        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        (await ReadFromFileAsync(newPath, TextKey)).Should().Equal(5, 6, 7);
    }

    [Fact]
    public async Task ReplaceResource_OtherPackageOpenedWhilePickerWasOpen_IsNotApplied()
    {
        // The other package has a resource with the same key. The change belongs to the first package.
        var path = await CreatePackageFileAsync();
        var otherPath = await CreatePackageFileAsync("other.package");
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        await SelectAsync(vm, TextKey);
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ops.ReplaceFileGate = picker.Task;
        ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [5, 6, 7]);

        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        vm.PackagePath.Should().Be(otherPath);
        picker.SetResult();
        await replace;

        vm.StatusMessage.Should().Be("Resource not replaced: it is no longer in the open package");
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task DuplicateResource_SaveStartsBetweenTwoResources_WaitsAndDuplicatesAll()
    {
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        var gate = new SaveGate();
        vm.SaveStartingForTesting = gate.Hook;
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.WaitingForSaveForTesting = () => waiting.TrySetResult();

        // The save starts when the first duplicate is listed, before the second resource is read.
        Task? save = null;
        PropertyChangedEventHandler handler = (_, e) =>
        {
            if (e.PropertyName == "Count" && save == null) save = vm.SaveCommand.ExecuteAsync(null);
        };
        var list = (INotifyPropertyChanged)vm.Resources;
        list.PropertyChanged += handler;
        try
        {
            var duplicate = vm.DuplicateResourceCommand.ExecuteAsync(null);
            await Task.WhenAny(waiting.Task, duplicate);
            waiting.Task.IsCompleted.Should().BeTrue("the second duplicate waits for the save");
            vm.Resources.Should().HaveCount(3, "nothing is added to the package while it is written");

            gate.Release();
            await duplicate;
            await save!;
        }
        finally
        {
            list.PropertyChanged -= handler;
        }

        vm.Resources.Should().HaveCount(4);
        vm.IsPackageDirty.Should().BeTrue("the second duplicate was added after the save");
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        (await ReadAllFromFileAsync(path)).Should().HaveCount(4);
    }

    [Fact]
    public async Task ExportResource_MarkedDeletedWithNoSave_IsExported()
    {
        // The deleted mark is a toggle (legacy s4pe MainForm.cs lines 1574-1582): the row and its entry stay in the
        // package until the next save, so the resource can still be exported.
        var path = await CreatePackageFileWithDuplicateKeyAsync();
        var ops = new FakeResourceOpsDialogService();
        await using var vm = await OpenAsync(path, ops);
        vm.SelectedResource = vm.Resources[1];
        await vm.PendingSelectionTask;
        vm.ToggleDeletedCommand.Execute(null);
        vm.Resources[1].IsDeleted.Should().BeTrue();
        ops.ExportFiles.Enqueue("/out/deleted.bin");

        await vm.ExportResourceCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Exported 1 bytes");
        _fileSystem.WrittenFiles["/out/deleted.bin"].Should().Equal(2);
    }

    [Fact]
    public async Task ReplaceResource_MarkedDeletedWithNoSave_ChangesTheSelectedCopy()
    {
        // No save ran, so the row still has its entry. The replacement goes to the copy that the user chose, and
        // not to the other copy with the same key.
        var path = await CreatePackageFileWithDuplicateKeyAsync();
        var ops = new FakeResourceOpsDialogService();
        await using var vm = await OpenAsync(path, ops);
        vm.SelectedResource = vm.Resources[1];
        await vm.PendingSelectionTask;
        vm.ToggleDeletedCommand.Execute(null);
        ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [5, 6, 7]);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().NotBe("Resource not replaced: it is no longer in the open package");
        vm.ToggleDeletedCommand.Execute(null);
        await vm.SaveCommand.ExecuteAsync(null);
        var data = await ReadAllFromFileAsync(path);
        data.Should().HaveCount(2);
        data[0].Should().Equal(1);
        data[1].Should().Equal(5, 6, 7);
    }

    [Fact]
    public async Task ReplaceResource_ResourceDeletedAndSavedWhilePickerWasOpen_IsNotAppliedToTheOtherCopy()
    {
        // The save removes the deleted copy and its row. The other copy has the same key, but it is not the
        // resource that the user chose to replace.
        var path = await CreatePackageFileWithDuplicateKeyAsync();
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        vm.SelectedResource = vm.Resources[1];
        await vm.PendingSelectionTask;
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ops.ReplaceFileGate = picker.Task;
        ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [5, 6, 7]);

        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        vm.ToggleDeletedCommand.Execute(null);
        await vm.SaveCommand.ExecuteAsync(null);
        vm.Resources.Should().ContainSingle();
        picker.SetResult();
        await replace;

        vm.StatusMessage.Should().Be("Resource not replaced: it is no longer in the open package");
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
        var data = await ReadAllFromFileAsync(path);
        data.Should().ContainSingle().Which.Should().Equal(1);
    }

    /// <summary>
    /// A source package for an import: a name map, then one resource that the name map names. The name map is
    /// first, so an import merges it before it reads anything else.
    /// </summary>
    private async Task<string> CreateImportSourceAsync()
    {
        var sourcePath = Path.Combine(_tempDir, "source.package");
        await using var source = DbpfPackage.CreateNew();
        var names = new NameMapResource(new ResourceKey(NameMapType, 0, 7), ReadOnlyMemory<byte>.Empty)
        {
            { ImportedKey.Instance, "imported_name" },
        };
        source.AddResource(names.Key, names.Data);
        source.AddResource(ImportedKey, new byte[] { 1, 2, 3 });
        await source.SaveAsAsync(sourcePath);
        return sourcePath;
    }

    private const uint NameMapType = 0x0166038C;
    private static readonly ResourceKey ImportedKey = new(0x00B2D882, 0, 0x7777);

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Import_PackageGoneBeforeTheImportStarts_Stops(bool dbc, bool closeOnly)
    {
        // The import belongs to the package that was open when the command started. The user closes it, or opens
        // another one, while a dialog of the import is shown.
        var sourcePath = await CreateImportSourceAsync();
        var path = await CreatePackageFileAsync();
        var otherPath = await CreatePackageFileAsync("other.package");
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        ops.Packages.Enqueue([sourcePath]);
        Func<Task> userAction = closeOnly
            ? () => vm.ClosePackageCommand.ExecuteAsync(null)
            : () => vm.OpenRecentFileCommand.ExecuteAsync(otherPath);

        if (dbc)
        {
            ops.WhileDbcWarningIsShown = userAction;
            await vm.ImportDbcCommand.ExecuteAsync(null);
        }
        else
        {
            ops.WhileImportBatchIsShown = userAction;
            await vm.ImportFromPackageCommand.ExecuteAsync(null);
        }

        vm.StatusMessage.Should().Be("Import stopped: the package is no longer open");
        vm.IsPackageDirty.Should().BeFalse();
        if (closeOnly)
        {
            vm.HasOpenPackage.Should().BeFalse();
        }
        else
        {
            vm.PackagePath.Should().Be(otherPath);
            vm.Resources.Should().HaveCount(2, "nothing was imported into the other package");
        }
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Import_OtherPackageOpenedAfterTheImportStarted_MergesNoNamesAndAddsNothingThere()
    {
        // The other package is opened while the auto-save prompt of the import is shown: after the import took
        // its package, before it reads the source. An import merges the name map of the source before it adds
        // resources, so the names must not go into the other package either.
        var sourcePath = await CreateImportSourceAsync();
        var path = await CreatePackageFileAsync();
        var otherPath = await CreatePackageFileAsync("other.package");
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        ops.Packages.Enqueue([sourcePath]);
        ops.OnImportBatch = batch =>
        {
            batch.Settings.UseName = true;
            return true;
        };
        ops.YesNoCancelAnswer = YesNoCancelResult.No;
        ops.WhileYesNoCancelIsShown = () => vm.OpenRecentFileCommand.ExecuteAsync(otherPath);

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        vm.PackagePath.Should().Be(otherPath);
        vm.StatusMessage.Should().Be("Import stopped after 0 resource(s): the package is no longer open");
        vm.Resources.Should().HaveCount(2, "no resource and no name map was added to the other package");
        vm.Resources.Should().NotContain(r => r.Key.ResourceType == NameMapType);
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Import_SourceWithNameMap_SameSetupAsTheStopTest_ImportsResourceAndName()
    {
        // The control for the test above: with no package switch, the same import adds the resource and the name.
        var sourcePath = await CreateImportSourceAsync();
        var path = await CreatePackageFileAsync();
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        ops.Packages.Enqueue([sourcePath]);
        ops.OnImportBatch = batch =>
        {
            batch.Settings.UseName = true;
            return true;
        };
        ops.YesNoCancelAnswer = YesNoCancelResult.No;

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Imported 1 resource(s)");
        vm.Resources.Should().Contain(r => r.Key == ImportedKey);
        vm.Resources.Should().Contain(r => r.Key.ResourceType == NameMapType);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task DuringExport_SaveIsRefused_AndWorksAgainAfterIt()
    {
        // A save replaces every entry of the package. An export that goes on with the entries from before the save
        // can fail or export wrong data, so a save does not start while an export reads the package. Legacy s4pe
        // cannot overlap the two: both block the UI thread (MainForm.cs lines 841-865 and 1793-1864).
        var settings = SettingsService.Instance.Settings;
        var savedExportPath = settings.LastExportPath;
        try
        {
            var path = await CreatePackageFileAsync();
            var ops = new FakeResourceOpsDialogService();
            var vm = await OpenAsync(path, ops);
            foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);

            // The first export creates the files, so that the second one shows the overwrite prompt.
            ops.ExportFolders.Enqueue("/out");
            await vm.ExportToFolderCommand.ExecuteAsync(null);
            vm.StatusMessage.Should().Be("Exported 2 resources to folder");

            // The user presses Save while the overwrite prompt of the second export is shown.
            string? statusAfterSaveAttempt = null;
            var savingAfterSaveAttempt = true;
            ops.WhileOverwriteIsShown = async () =>
            {
                await vm.SaveCommand.ExecuteAsync(null);
                statusAfterSaveAttempt = vm.StatusMessage;
                savingAfterSaveAttempt = vm.IsSaving;
                await vm.SaveCopyAsCommand.ExecuteAsync(null);
            };
            ops.ExportFolders.Enqueue("/out");
            ops.OverwriteAnswers.Enqueue(OverwritePromptResult.YesToAll);
            await vm.ExportToFolderCommand.ExecuteAsync(null);

            statusAfterSaveAttempt.Should().Be("An export is running. Save after it finishes.");
            savingAfterSaveAttempt.Should().BeFalse();
            _dialogs.SavePathRequests.Should().BeEmpty("Save Copy As is refused before its file picker");
            vm.StatusMessage.Should().Be("Exported 2 resources to folder");

            await vm.SaveCommand.ExecuteAsync(null);
            vm.StatusMessage.Should().Be("Package saved", "the export ended");
            await vm.DisposeAsync();
        }
        finally
        {
            settings.LastExportPath = savedExportPath;
        }
    }
}
