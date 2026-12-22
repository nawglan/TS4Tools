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
public sealed class SaveProgressTests : IAsyncDisposable
{
    private static readonly ResourceKey StblKey = new(0x220557DA, 0, 0x1111);
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 0x3333);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-ui-save-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();

    public SaveProgressTests() => Directory.CreateDirectory(_tempDir);

    // Cleanup runs also when an assertion fails halfway through a test (issue #166). Each gate is released first,
    // so that a held save or a held picker ends. Then each view model is disposed, so that it closes its package
    // file. Then the folder goes. Disposing a view model a second time does nothing, so a test can still dispose
    // its view model itself where it reads the file afterwards.
    private readonly List<MainWindowViewModel> _viewModels = [];
    private readonly List<SaveGate> _saveGates = [];
    private readonly List<TaskCompletionSource> _pickers = [];

    public async ValueTask DisposeAsync()
    {
        foreach (var gate in _saveGates) gate.Release();
        foreach (var picker in _pickers) picker.TrySetResult();
        foreach (var vm in _viewModels) await vm.DisposeAsync();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private MainWindowViewModel Track(MainWindowViewModel vm)
    {
        _viewModels.Add(vm);
        return vm;
    }

    private SaveGate NewGate()
    {
        var gate = new SaveGate();
        _saveGates.Add(gate);
        return gate;
    }

    private TaskCompletionSource NewPicker()
    {
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pickers.Add(picker);
        return picker;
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

    // A window close saves the settings. Without NoSettingsSave, a test whose close is accepted saves the settings
    // of the test process (TestAssemblySetup points them at a temp file, so that a missed case cannot write the
    // user's real settings file).
    private async Task<MainWindowViewModel> OpenAsync(string path)
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null)
        {
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave
        };
        Track(vm);
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        return vm;
    }

    private async Task<MainWindowViewModel> OpenAsync(string path, FakeResourceOpsDialogService ops)
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null)
        {
            ResourceOpsDialogs = ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave
        };
        Track(vm);
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        return vm;
    }

    /// <summary>
    /// Reads the bytes of a file that a view model can have open as its package. The package holds its file open
    /// for writing, and on Windows a read that does not share the file for writing (File.ReadAllBytes) then fails.
    /// </summary>
    private static async Task<byte[]> ReadFileSharedAsync(string path)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous);
        var bytes = new byte[stream.Length];
        await stream.ReadExactlyAsync(bytes);
        return bytes;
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
        var gate = NewGate();
        vm.SaveStartingForTesting = gate.Hook;

        var save = vm.SaveCommand.ExecuteAsync(null);
        await gate.Started;

        vm.IsSaving.Should().BeTrue();
        vm.StatusMessage.Should().Be("Saving test.package...");
        vm.IsProgressIndeterminate.Should().BeTrue("no count is known before the first report");

        gate.Release();
        await save;

        vm.IsSaving.Should().BeFalse();
        vm.StatusMessage.Should().Be("Package saved");
        vm.ProgressText.Should().BeEmpty();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Save_ReportsResourceCount_AndLateReportsAreIgnored()
    {
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        var gate = NewGate();
        vm.SaveStartingForTesting = gate.Hook;
        var texts = new List<string>();
        PropertyChangedEventHandler handler = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.ProgressText)) texts.Add(vm.ProgressText);
        };
        vm.PropertyChanged += handler;

        try
        {
            var save = vm.SaveCommand.ExecuteAsync(null);
            var progress = await gate.Started;

            progress.Report(new PackageSaveProgress(PackageSavePhase.WritingResources, 12345, 48537));
            vm.IsProgressIndeterminate.Should().BeFalse();
            vm.ProgressValue.Should().Be(12345);
            vm.ProgressMaximum.Should().Be(48537);
            vm.ProgressText.Should().Be($"{12345:N0} / {48537:N0} resources");

            progress.Report(new PackageSaveProgress(PackageSavePhase.ReplacingFile, 50, 200));
            vm.ProgressText.Should().Be("Replacing file: 25%");

            gate.Release();
            await save;

            // The real save reported its own resources (2 in this package) before it finished.
            texts.Should().Contain("2 / 2 resources");

            // A report that arrives after the save ended changes nothing.
            progress.Report(new PackageSaveProgress(PackageSavePhase.WritingResources, 1, 2));
            vm.IsSaving.Should().BeFalse();
            vm.ProgressText.Should().BeEmpty();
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
        var gate = NewGate();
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
        var picker = NewPicker();
        _dialogs.SavePathGate = picker.Task;
        _dialogs.SavePaths.Enqueue(newPath);
        var gate = NewGate();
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
        var gate = NewGate();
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

    /// <summary>
    /// A save that replaces the file has no Stop, and it is the write that can hang on a share (issue #170). The
    /// refused close names the save and the way out. Progress between the close requests means that the save does
    /// not hang. With no progress for the quiet time, the question names the temporary file of the save, which can
    /// hold the complete package.
    /// </summary>
    [Fact]
    public async Task CloseWindow_WhileASaveReplacesTheFile_OffersTheExitOnlyWhenTheSaveDoesNotMove()
    {
        var path = await CreatePackageFileAsync();
        var ops = new FakeResourceOpsDialogService();
        var clock = new ManualClock();
        var exits = 0;
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null)
        {
            ResourceOpsDialogs = ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ExitProcess = () => exits++,
            Clock = clock,
        };
        Track(vm);
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        var gate = NewGate();
        vm.SaveStartingForTesting = gate.Hook;
        var save = vm.SaveCommand.ExecuteAsync(null);
        var progress = await gate.Started;
        progress.Report(new PackageSaveProgress(PackageSavePhase.ReplacingFile, 50, 200));
        vm.CanStopBusy.Should().BeFalse("the phase that replaces the file has no Stop");

        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        vm.StatusMessage.Should().Be("Saving test.package. Close the window after the save. "
            + "If it hangs, close the window again in 10 seconds to exit without it.");

        // The copy moves: no question, however much time passed.
        clock.PassQuietTime();
        progress.Report(new PackageSaveProgress(PackageSavePhase.ReplacingFile, 100, 200));
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        ops.Choices.Should().BeEmpty();

        // The copy stands still for the quiet time.
        clock.PassQuietTime();
        ops.ChoiceAnswers.Enqueue(MainWindowViewModel.ExitAnywayAnswer);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        var question = ops.Choices.Should().ContainSingle().Subject;
        question.Message.Should().StartWith("Saving test.package reported no progress in the last 10 seconds.")
            .And.Contain("with a name like test.package.tmp-xxxxxxxx")
            .And.Contain($"it is in {ErrorText.Redact(Path.GetTempPath())} with a name that starts with tmp")
            .And.EndWith("It can hold the complete package, so look at it before you delete it.");
        exits.Should().Be(1);

        gate.Release();
        await save;
        await vm.DisposeAsync();
    }

    /// <summary>
    /// The usual case of issue #170: the user closes the window with unsaved changes and answers "Save", and the save
    /// hangs while it replaces the file. The close of the window is then still at work, and the window sends each
    /// further close request to <see cref="MainWindowViewModel.RefuseCloseRequestDuringCloseAsync"/>. It must lead
    /// to the exit question by the same rule as every other refused close.
    /// </summary>
    [Fact]
    public async Task CloseWindow_TheSaveOfTheCloseHangs_AFurtherCloseRequestOffersTheExit()
    {
        var path = await CreatePackageFileAsync();
        var ops = new FakeResourceOpsDialogService();
        var clock = new ManualClock();
        var exits = 0;
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null)
        {
            ResourceOpsDialogs = ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ExitProcess = () => exits++,
            Clock = clock,
        };
        Track(vm);
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        await SelectAsync(vm, StblKey);
        vm.ToggleCompressedCommand.Execute(null);
        vm.IsPackageDirty.Should().BeTrue();
        var gate = NewGate();
        vm.SaveStartingForTesting = gate.Hook;
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);

        var close = vm.PrepareWindowCloseAsync();
        var progress = await gate.Started;
        progress.Report(new PackageSaveProgress(PackageSavePhase.ReplacingFile, 50, 200));
        close.IsCompleted.Should().BeFalse("the close waits for the save");

        await vm.RefuseCloseRequestDuringCloseAsync();
        vm.StatusMessage.Should().Be("Saving test.package. Close the window after the save. "
            + "If it hangs, close the window again in 10 seconds to exit without it.");
        ops.Choices.Should().BeEmpty();

        clock.PassQuietTime();
        ops.ChoiceAnswers.Enqueue(MainWindowViewModel.KeepWaitingAnswer);
        await vm.RefuseCloseRequestDuringCloseAsync();
        ops.Choices.Should().ContainSingle().Which.Message.Should().StartWith("Saving test.package reported no progress");
        exits.Should().Be(0);

        // A close request while the question is open opens no second question.
        ops.ChoiceAnswers.Enqueue(MainWindowViewModel.ExitAnywayAnswer);
        ops.WhileChoiceIsShown = async () =>
        {
            await vm.RefuseCloseRequestDuringCloseAsync();
            (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        };
        await vm.RefuseCloseRequestDuringCloseAsync();
        ops.Choices.Should().HaveCount(2);
        exits.Should().Be(1);

        // The save ends after all: the close that waited for it goes on, and a further request has nothing to do.
        gate.Release();
        (await close).Should().BeTrue();
        await vm.RefuseCloseRequestDuringCloseAsync();
        ops.Choices.Should().HaveCount(2);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task DuringSave_SecondSaveCloseOpenAndNew_AreRefused()
    {
        var path = await CreatePackageFileAsync();
        var otherPath = await CreatePackageFileAsync("other.package");
        var vm = await OpenAsync(path);
        var gate = NewGate();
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

        vm.StatusMessage.Should().Be("Saving test.package... Wait for the save to finish.");

        // Issue #158: a refused close of the window says which file is saved.
        var storedSettings = false;
        (await vm.PrepareWindowCloseAsync(() => storedSettings = true)).Should().BeFalse("the window cannot close during a save");
        storedSettings.Should().BeFalse();
        vm.StatusMessage.Should().Be("Saving test.package. Close the window after the save.");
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
        var gate = NewGate();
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
        vm.NewResourceForOutsideChange(new ResourceKey(0x03B33DDF, 0, 0x9999), new byte[] { 1, 2, 3 }, ImportDuplicateHandling.Allow, compress: false, replacing: null)
            .Should().BeNull();

        // A name map merge with no owner (Add Resource, Resource Details after their dialog) waits until the busy
        // state is released instead of dropping the names.
        var merge = vm.MergeNameMapAsync([new KeyValuePair<ulong, string>(0x42, "name")], create: true, replace: true, vm.PackageSessionForTesting);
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

        var gate = NewGate();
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

    // The data of a resource can be replaced from outside the editor (Replace Resource, the hex editor) while the
    // window is in any state, because the file picker and the external editor do not block it. Legacy s4pe cannot
    // get there: its dialogs and its helpers block the UI thread.

    /// <summary>
    /// Starts Replace Resource for the string table with its picker open, and makes the string table dirty in the
    /// editor. The replace goes on when the returned source completes.
    /// </summary>
    private async Task<(MainWindowViewModel Vm, Task Replace, TaskCompletionSource Picker)> ReplaceTheDirtyStringTableAsync(string path)
    {
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        await SelectAsync(vm, StblKey);
        var picker = NewPicker();
        ops.ReplaceFileGate = picker.Task;
        ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [5, 6, 7]);
        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);

        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = "edited";
        vm.IsResourceDirty.Should().BeTrue();
        return (vm, replace, picker);
    }

    [Fact]
    public async Task ReplaceResource_FinishedWhileItsCommitPromptWasOpen_CommitDoesNotCommitTheOtherResource()
    {
        // Before the fix the replace loaded the newly selected resource while the prompt for the replaced one was
        // open, and Commit then committed that other resource.
        var path = await CreatePackageFileAsync();
        var (vm, replace, picker) = await ReplaceTheDirtyStringTableAsync(path);
        var textBefore = await ReadFromFileAsync(path, TextKey);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the replace asks about the same edits (issue #227)
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            picker.SetResult();
            await replace;
        };

        await SelectAsync(vm, TextKey);

        _dialogs.CommitPrompts.Should().HaveCount(2, "the selection change and the replace ask");
        vm.StatusMessage.Should().Be("Nothing committed: the changes were already committed or dropped while the prompt was open");
        vm.SelectedResource!.Key.Should().Be(TextKey);
        vm.SelectedResourceKey.Should().Be(vm.SelectedResource.DisplayKey, "the editor shows the selected resource");
        vm.IsResourceDirty.Should().BeFalse();

        // The status above is what shows the defect: a commit of the other resource writes the same bytes, so the
        // file cannot tell. The file is still checked for the replace.
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        (await ReadFromFileAsync(path, StblKey)).Should().Equal(5, 6, 7);
        (await ReadFromFileAsync(path, TextKey)).Should().Equal(textBefore);
    }

    [Fact]
    public async Task ReplaceResource_FinishedWhileItsCommitPromptWasOpen_CancelShowsTheReplacedResource()
    {
        // Before the fix Cancel selected the replaced resource again while the editor showed the other one.
        var path = await CreatePackageFileAsync();
        var (vm, replace, picker) = await ReplaceTheDirtyStringTableAsync(path);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the replace asks about the same edits (issue #227)
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            picker.SetResult();
            await replace;
        };

        await SelectAsync(vm, TextKey);

        vm.SelectedResource!.Key.Should().Be(StblKey, "Cancel keeps the selection");
        vm.SelectedResourceKey.Should().Be(vm.SelectedResource.DisplayKey, "the editor shows the selected resource");
        vm.SelectedResourceInfo.Should().Contain("Data Size: 3 bytes", "the editor shows the replaced data");
        vm.IsResourceDirty.Should().BeFalse("the edits were committed at the prompt of the replace, which then wrote over them");
        vm.StatusMessage.Should().Be("Nothing committed: the changes were already committed or dropped while the prompt was open");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Save_ReplaceFinishedWhileItsCommitPromptWasOpen_CommitStopsTheSave_AndTheMessageStays()
    {
        // The user asked for a commit that cannot happen: the replace asked about the edits too, and the data that
        // they were made on was then replaced (issue #227). A save that goes on would put "Package saved" over the
        // message that says so.
        var path = await CreatePackageFileAsync();
        var (vm, replace, picker) = await ReplaceTheDirtyStringTableAsync(path);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the replace asks about the same edits (issue #227)
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            picker.SetResult();
            await replace;
        };

        await vm.SaveCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Nothing committed: the changes were already committed or dropped while the prompt was open");
        vm.IsPackageDirty.Should().BeTrue("the save did not run");
        vm.IsResourceDirty.Should().BeFalse();
        vm.SelectedResourceInfo.Should().Contain("Data Size: 3 bytes", "the editor shows the replaced data");
        await vm.DisposeAsync();
    }

    // A batch can start while a prompt is open: an import takes the busy state only after its file picker, and a
    // picker that was open before the prompt does not block the window on every platform. The tests take the state
    // from inside the prompt, as that import does.

    [Fact]
    public async Task ClosePackage_BatchStartedWhileTheSavePromptWasOpen_ThePackageStaysOpen()
    {
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        vm.ToggleCompressedCommand.Execute(null);
        vm.IsPackageDirty.Should().BeTrue();
        MainWindowViewModel.BusyOperation? busy = null;
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        _dialogs.WhileSavePromptIsShown = () =>
        {
            busy = vm.TryBeginBusy("Importing", "resources");
            return Task.CompletedTask;
        };

        (await vm.ConfirmClosePackageAsync()).Should().BeFalse("the package cannot be closed under the batch");

        busy.Should().NotBeNull();
        vm.HasOpenPackage.Should().BeTrue();
        vm.IsPackageDirty.Should().BeTrue("\"Don't save\" did not clear the flag of a package that the batch changes");
        vm.StatusMessage.Should().Be("Importing. Wait, or press Stop.");
        busy!.Dispose();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ClosePackage_BatchStartedWhileTheCommitPromptWasOpen_KeepsTheEdits_AndThePackageStaysOpen()
    {
        // Before the fix the commit was refused under the busy state, its result was not used, and the close went
        // on: the edits were lost and the package was closed under the batch.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = "edited";
        MainWindowViewModel.BusyOperation? busy = null;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            busy = vm.TryBeginBusy("Importing", "resources");
            return Task.CompletedTask;
        };

        (await vm.ConfirmClosePackageAsync()).Should().BeFalse();

        vm.HasOpenPackage.Should().BeTrue();
        vm.IsResourceDirty.Should().BeTrue("the edits stay for a commit after the batch");
        _dialogs.SavePromptCount.Should().Be(0);
        busy!.Dispose();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task SelectionChange_BatchStartedWhileTheCommitPromptWasOpen_KeepsTheSelectionAndTheEdits()
    {
        // Before the fix the commit was refused under the busy state and the other resource was loaded anyway, which
        // dropped the edits.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = "edited";
        MainWindowViewModel.BusyOperation? busy = null;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            busy = vm.TryBeginBusy("Importing", "resources");
            return Task.CompletedTask;
        };

        await SelectAsync(vm, TextKey);

        vm.SelectedResource!.Key.Should().Be(StblKey);
        vm.IsResourceDirty.Should().BeTrue("the edits stay for a commit after the batch");
        vm.CurrentEditorViewModel.Should().BeSameAs(editor);
        vm.StatusMessage.Should().Be("Importing. Wait, or press Stop.");
        busy!.Dispose();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ReplaceResource_SaveAsWhilePickerWasOpen_TheEditorShowsTheReplacedData()
    {
        // Save As builds the list again with new rows, so the row captured before the picker is not the row that is
        // selected after it, although it is the same resource. The editor must still load the replaced data: an
        // editor that keeps the old data writes it over the new data with its next commit.
        var path = await CreatePackageFileAsync();
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        await SelectAsync(vm, TextKey);
        var picker = NewPicker();
        ops.ReplaceFileGate = picker.Task;
        ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [5, 6, 7]);
        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);

        _dialogs.SavePaths.Enqueue(Path.Combine(_tempDir, "saved.package"));
        await vm.SaveAsCommand.ExecuteAsync(null);
        await SelectAsync(vm, TextKey);
        vm.SelectedResourceInfo.Should().NotContain("Data Size: 3 bytes");
        picker.SetResult();
        await replace;

        vm.StatusMessage.Should().Be("Replaced with 3 bytes");
        vm.SelectedResourceInfo.Should().Contain("Data Size: 3 bytes", "the editor shows the replaced data");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ReplaceResource_SaveFinishedWhilePickerWasOpen_ChangeReachesTheFile()
    {
        var path = await CreatePackageFileAsync();
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        await SelectAsync(vm, TextKey);
        var picker = NewPicker();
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
    public async Task ImportFromPackage_SaveTriedDuringImport_IsRefused_AndImportsEverything()
    {
        // Issue #159: the import holds the busy state from after its file picker, so a save cannot start during it
        // (before #159 the import waited for the save). The import is not disturbed and adds everything.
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
        vm.SaveStartingForTesting = _ => throw new InvalidOperationException("no save may start during the import");
        ops.Packages.Enqueue([sourcePath]);

        // The user presses Save while the batch dialog of the import is shown.
        string? status = null;
        ops.OnImportBatch = _ =>
        {
            vm.SaveCommand.CanExecute(null).Should().BeFalse();
            vm.SaveCommand.Execute(null);
            status = vm.StatusMessage;
            return true;
        };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        status.Should().Be("Importing. Answer the open dialog first.", "the import waits in its dialog (issue #319)");
        vm.StatusMessage.Should().Be("Imported 1 resource(s)");
        vm.Resources.Should().Contain(r => r.Key == importedKey);
        vm.IsPackageDirty.Should().BeTrue();

        vm.SaveStartingForTesting = null;
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        (await ReadFromFileAsync(path, importedKey)).Should().Equal(1, 2, 3);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task PackageClosedOrReplacedWhileSavePickerIsOpen_PickerResultIsRefused(bool copy, bool closeOnly)
    {
        var path = await CreatePackageFileAsync();
        var otherPath = await CreatePackageFileAsync("other.package");
        var newPath = Path.Combine(_tempDir, "second.package");
        var vm = await OpenAsync(path);
        var picker = NewPicker();
        _dialogs.SavePathGate = picker.Task;
        _dialogs.SavePaths.Enqueue(newPath);

        var pickerSave = copy ? vm.SaveCopyAsCommand.ExecuteAsync(null) : vm.SaveAsCommand.ExecuteAsync(null);
        if (closeOnly)
        {
            await vm.ClosePackageCommand.ExecuteAsync(null);
            vm.HasOpenPackage.Should().BeFalse();
        }
        else
        {
            await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
            vm.PackagePath.Should().Be(otherPath);
        }

        picker.SetResult();
        await pickerSave;

        vm.StatusMessage.Should().Be("Not saved: the open package changed while the file picker was open.");
        vm.IsSaving.Should().BeFalse();
        File.Exists(newPath).Should().BeFalse();
        if (!closeOnly) vm.PackagePath.Should().Be(otherPath);
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAsEndedWhileSavePickerIsOpen_PickerResultIsSaved(bool copy)
    {
        // Issue #165: Save As keeps the session of the package and replaces the package object. Before the fix the
        // check after the picker compared the object, so the copy (or the second Save As) was refused although the
        // same package was open.
        var path = await CreatePackageFileAsync();
        var savedPath = Path.Combine(_tempDir, "saved.package");
        var secondPath = Path.Combine(_tempDir, "second.package");
        var vm = await OpenAsync(path);
        var picker = NewPicker();
        _dialogs.SavePathGate = picker.Task;
        var pickerSave = copy ? vm.SaveCopyAsCommand.ExecuteAsync(null) : vm.SaveAsCommand.ExecuteAsync(null);

        // A Save As runs to its end while the first picker is open.
        _dialogs.SavePathGate = null;
        _dialogs.SavePaths.Enqueue(savedPath);
        await vm.SaveAsCommand.ExecuteAsync(null);
        vm.PackagePath.Should().Be(savedPath);
        vm.StatusMessage.Should().Be("Package saved");

        _dialogs.SavePaths.Enqueue(secondPath);
        picker.SetResult();
        await pickerSave;

        vm.StatusMessage.Should().Be(copy ? "Copy saved to second.package" : "Package saved");
        vm.IsSaving.Should().BeFalse();
        vm.PackagePath.Should().Be(copy ? savedPath : secondPath);
        (await ReadFromFileAsync(secondPath, TextKey)).Should().Equal(await ReadFromFileAsync(path, TextKey));
        (await ReadAllFromFileAsync(secondPath)).Should().HaveCount(2);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task SaveAs_SavedFileCannotBeOpened_TheDialogComesAfterTheSaveEnded_AndWorkThatWaitedGoesOn()
    {
        // Issue #165: before the fix the dialog was awaited before EndSave, so while it was open the progress bar
        // and the wait cursor stayed on, and work that waited for the save (here a name map merge) did not go on.
        var path = await CreatePackageFileAsync();
        var newPath = Path.Combine(_tempDir, "new.package");
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        var gate = NewGate();
        vm.SaveStartingForTesting = gate.Hook;
        vm.ReopeningSavedPackageForTesting = _ => throw new IOException("simulated reopen failure");
        _dialogs.SavePaths.Enqueue(newPath);

        var save = vm.SaveAsCommand.ExecuteAsync(null);
        await gate.Started;
        var merge = vm.MergeNameMapAsync([new KeyValuePair<ulong, string>(0x42, "name")], create: true, replace: true, vm.PackageSessionForTesting);
        merge.IsCompleted.Should().BeFalse("the merge waits for the save");

        bool? savingWhileShown = null;
        bool? busyWhileShown = null;
        string? statusWhileShown = null;
        bool? mergedWhileShown = null;
        ops.WhileMessageIsShown = async () =>
        {
            savingWhileShown = vm.IsSaving;
            busyWhileShown = vm.IsBusy;
            statusWhileShown = vm.StatusMessage;
            mergedWhileShown = await merge.WaitAsync(TimeSpan.FromSeconds(10));
        };

        gate.Release();
        await save;

        savingWhileShown.Should().BeFalse("the save state ended before the dialog");
        busyWhileShown.Should().BeFalse();
        statusWhileShown.Should().Be("Saved new.package, but could not open it. The package from before the save is still open.");
        mergedWhileShown.Should().BeTrue("the work that waited for the save went on while the dialog was open");
        ops.Messages.Should().ContainSingle().Which.Should().Contain("The saved file could not be opened:\nsimulated reopen failure");
        ops.MessageTitles.Should().Equal("Save Package As");
        vm.PackagePath.Should().Be(path, "the package from before the save stays open");
        File.Exists(newPath).Should().BeTrue();
        vm.Resources.Should().HaveCount(3, "the merge added a name map");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Close_SaveAsCannotOpenTheSavedFile_AnotherPackageIsOpenedDuringTheDialog_TheCloseLeavesItOpen()
    {
        // The dialog of a Save As whose saved file cannot be opened is shown after the busy state was released, so
        // another command can open a package while it is open. The close must stop when the dialog is closed: if it
        // went on, it would clear the dirty flag of the package that is open then and close it, although it never
        // asked about that package.
        var otherPath = await CreatePackageFileAsync("other.package");
        var savedPath = Path.Combine(_tempDir, "saved.package");
        var ops = new FakeResourceOpsDialogService();
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null) { ResourceOpsDialogs = ops };
        Track(vm);
        await vm.NewPackageCommand.ExecuteAsync(null);
        vm.IsPackageDirty.Should().BeTrue("a new package has no file");
        vm.ReopeningSavedPackageForTesting = _ => throw new IOException("simulated reopen failure");
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        _dialogs.SavePaths.Enqueue(savedPath);

        // The open asks about the package from before the Save As, which is still open and unsaved.
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        ops.WhileMessageIsShown = async () =>
        {
            await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
            vm.PackagePath.Should().Be(otherPath);
        };

        await vm.ClosePackageCommand.ExecuteAsync(null);

        ops.Messages.Should().ContainSingle().Which.Should().Contain("The saved file could not be opened");
        _dialogs.SaveAnswers.Should().BeEmpty();
        vm.HasOpenPackage.Should().BeTrue("the close did not ask about the package that was opened meanwhile");
        vm.PackagePath.Should().Be(otherPath);
        vm.StatusMessage.Should().Be(AnotherPackageOpenedDuringClose);
        File.Exists(savedPath).Should().BeTrue();
        await vm.DisposeAsync();
    }

    private const string AnotherPackageOpenedDuringClose =
        "Another package was opened while the package was being closed, so the close stopped. Try again.";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Close_SaveAsCannotOpenTheSavedFile_ThePackageIsClosedDuringTheDialog_TheCloseEnds(bool windowClose)
    {
        // Another command only closed the package: nothing is open, so nothing can be lost and there is nothing to
        // try again. The close, and the close of the window, must end as a close does: a refusal would ask the user
        // to repeat a command that has nothing left to do.
        var savedPath = Path.Combine(_tempDir, "saved.package");
        var ops = new FakeResourceOpsDialogService();
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null)
        {
            ResourceOpsDialogs = ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
        };
        Track(vm);
        await vm.NewPackageCommand.ExecuteAsync(null);
        vm.ReopeningSavedPackageForTesting = _ => throw new IOException("simulated reopen failure");
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        _dialogs.SavePaths.Enqueue(savedPath);

        // The close asks about the package from before the Save As, which is still open and unsaved.
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        ops.WhileMessageIsShown = async () =>
        {
            await vm.ClosePackageCommand.ExecuteAsync(null);
            vm.HasOpenPackage.Should().BeFalse();
        };

        if (windowClose)
        {
            (await vm.PrepareWindowCloseAsync()).Should().BeTrue("nothing is open, so nothing can be lost");
        }
        else
        {
            await vm.ClosePackageCommand.ExecuteAsync(null);
            vm.StatusMessage.Should().Be("Ready", "the close ended as a close does");
        }

        _dialogs.SaveAnswers.Should().BeEmpty();
        vm.HasOpenPackage.Should().BeFalse();
        File.Exists(savedPath).Should().BeTrue();
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Close_ThePackageIsClosedWhileTheSavePromptIsOpen_SaveIsAnswered_TheCloseSucceedsWithNoSave(
        bool windowClose)
    {
        // The answer Save is for a package that another command closed meanwhile. Nothing is open, so nothing can be
        // lost: the close succeeds. Without the check for "no package is open", the close would go into Save As with
        // no package, which returns false, and the close would be refused with no status.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        vm.ToggleCompressedCommand.Execute(null);
        vm.IsPackageDirty.Should().BeTrue();
        var savesStarted = 0;
        vm.SaveStartingForTesting = _ =>
        {
            savesStarted++;
            return Task.CompletedTask;
        };

        // FakeDialogService takes the answer before it runs WhileSavePromptIsShown: the first answer is for the outer
        // close, the second for the close that runs while its prompt is open.
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        _dialogs.WhileSavePromptIsShown = async () =>
        {
            await vm.ClosePackageCommand.ExecuteAsync(null);
            vm.HasOpenPackage.Should().BeFalse();

            // The inner close set "Ready"; only an outer close that ends as a close sets it again.
            vm.StatusMessage = "the inner close ended";
        };

        if (windowClose)
        {
            (await vm.PrepareWindowCloseAsync()).Should().BeTrue("nothing is open, so nothing can be lost");
        }
        else
        {
            await vm.ClosePackageCommand.ExecuteAsync(null);
            vm.StatusMessage.Should().Be("Ready", "the close ended as a close does");
        }

        _dialogs.SaveAnswers.Should().BeEmpty();
        _dialogs.SavePathRequests.Should().BeEmpty("there is no package to save");
        savesStarted.Should().Be(0);
        vm.HasOpenPackage.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData(SavePromptResult.DontSave)]
    [InlineData(SavePromptResult.Save)]
    public async Task Close_AnotherPackageIsOpenedWhileTheSavePromptIsOpen_TheCloseLeavesItOpen(SavePromptResult answer)
    {
        // The save prompt does not block a file picker that was open before it. Before the fix "Don't save" closed
        // the package that was opened meanwhile, and "Save" wrote it, although the prompt was not about it.
        var path = await CreatePackageFileAsync();
        var otherPath = await CreatePackageFileAsync("other.package");
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        vm.ToggleCompressedCommand.Execute(null);
        vm.IsPackageDirty.Should().BeTrue();
        var fileBefore = await ReadFileSharedAsync(path);
        var otherBefore = await ReadFileSharedAsync(otherPath);
        var savesStarted = 0;
        vm.SaveStartingForTesting = _ =>
        {
            savesStarted++;
            return Task.CompletedTask;
        };

        _dialogs.SaveAnswers.Enqueue(answer);

        // The open asks about the first package, which is still open and changed.
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        _dialogs.WhileSavePromptIsShown = async () =>
        {
            await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
            vm.PackagePath.Should().Be(otherPath);
        };

        await vm.ClosePackageCommand.ExecuteAsync(null);

        _dialogs.SaveAnswers.Should().BeEmpty();
        vm.HasOpenPackage.Should().BeTrue("the close did not ask about the package that was opened meanwhile");
        vm.PackagePath.Should().Be(otherPath);
        vm.StatusMessage.Should().Be(AnotherPackageOpenedDuringClose);
        savesStarted.Should().Be(0);
        (await ReadFileSharedAsync(otherPath)).Should().Equal(otherBefore);
        (await ReadFileSharedAsync(path)).Should().Equal(fileBefore);
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData(CommitPromptResult.Discard)]
    [InlineData(CommitPromptResult.Commit)]
    public async Task Close_AnotherPackageIsOpenedWhileTheCommitPromptIsOpen_TheCloseLeavesItOpen(CommitPromptResult answer)
    {
        // Before the fix Discard went on and closed the package that was opened meanwhile, and Commit stopped with a
        // status that said that the data of the resource was replaced while the prompt was open, which did not
        // happen.
        var path = await CreatePackageFileAsync();
        var otherPath = await CreatePackageFileAsync("other.package");
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = "edited";
        vm.IsResourceDirty.Should().BeTrue();

        _dialogs.CommitAnswers.Enqueue(answer);

        // The open asks about the same uncommitted edits.
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
            vm.PackagePath.Should().Be(otherPath);
        };

        await vm.ClosePackageCommand.ExecuteAsync(null);

        _dialogs.CommitAnswers.Should().BeEmpty();
        _dialogs.SavePromptCount.Should().Be(0);
        vm.HasOpenPackage.Should().BeTrue("the close did not ask about the package that was opened meanwhile");
        vm.PackagePath.Should().Be(otherPath);
        vm.StatusMessage.Should().Be(AnotherPackageOpenedDuringClose);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Close_ThePackageIsClosedWhileTheCommitPromptIsOpen_CommitIsAnswered_TheCloseEnds_AndNoReplaceIsReported()
    {
        // The edits that the prompt asked about went with the package. "Changes not committed: the data of the
        // resource was replaced while the prompt was open" would name a replace that did not happen. The close has
        // nothing left to do and ends as a close does: its status "Ready" replaces the status of the other close,
        // which is true, because the package is closed.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = "edited";
        vm.IsResourceDirty.Should().BeTrue();

        // FakeDialogService takes the answer before it runs WhileCommitPromptIsShown: the first answer is for the outer
        // close, the second for the close that runs while its prompt is open. The package has no unsaved changes, so
        // the inner close shows no save prompt.
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await vm.ClosePackageCommand.ExecuteAsync(null);
            vm.HasOpenPackage.Should().BeFalse();
            vm.StatusMessage = OtherCommandEnded;
        };

        // The Commit could not be done because the package is gone, so the outer close has nothing left to do and ends
        // as a close does (issue #229 point 7, see CommitPromptOutcomeTests).
        await vm.ClosePackageCommand.ExecuteAsync(null);

        _dialogs.CommitAnswers.Should().BeEmpty();
        _dialogs.SavePromptCount.Should().Be(0);
        vm.HasOpenPackage.Should().BeFalse();
        vm.StatusMessage.Should().Be("Ready", "the close ended as a close does, with no text about a replace");
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Select_ThePackageIsClosedOrReplacedWhileTheCommitPromptIsOpen_CommitIsAnswered_TheStatusOfTheOtherCommandStays(
        bool openAnother)
    {
        // The selection change keeps the selection while its commit prompt is open, and a file picker that was open
        // before the prompt can close the package or open another one. The edits that the prompt asked about went
        // with the package. The status about edits that ended while the prompt was open would hide the status of that
        // command.
        var path = await CreatePackageFileAsync();
        var otherPath = await CreatePackageFileAsync("other.package");
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = "edited";
        vm.IsResourceDirty.Should().BeTrue();

        // The first answer is for the selection change, the second for the close or the open in the hook, which asks
        // about the same edits.
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            if (openAnother)
            {
                await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
                vm.PackagePath.Should().Be(otherPath);
            }
            else
            {
                await vm.ClosePackageCommand.ExecuteAsync(null);
                vm.HasOpenPackage.Should().BeFalse();
            }
            vm.StatusMessage = OtherCommandEnded;
        };

        vm.SelectedResource = vm.Resources.Single(r => r.Key == TextKey);
        var selection = vm.PendingSelectionTask;
        await selection;
        await vm.PendingSelectionTask;

        _dialogs.CommitAnswers.Should().BeEmpty();
        vm.StatusMessage.Should().Be(OtherCommandEnded);
        if (openAnother) vm.PackagePath.Should().Be(otherPath);
        else vm.HasOpenPackage.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Save_AnotherPackageIsOpenedWhileTheCommitPromptIsOpen_CommitIsAnswered_TheStatusOfTheOpenStays()
    {
        // The edits that the prompt asked about went with the package that was open before. Nothing was replaced, and
        // nothing sets the status after the save stops, so the status about edits that ended while the prompt was
        // open would stay in the status bar and hide the status of the open.
        var path = await CreatePackageFileAsync();
        var otherPath = await CreatePackageFileAsync("other.package");
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = "edited";
        vm.IsResourceDirty.Should().BeTrue();
        var fileBefore = await ReadFileSharedAsync(path);
        var otherBefore = await ReadFileSharedAsync(otherPath);

        // The first answer is for the save, the second for the open, which asks about the same edits.
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
            vm.PackagePath.Should().Be(otherPath);
            vm.StatusMessage = OtherCommandEnded;
        };

        await vm.SaveCommand.ExecuteAsync(null);

        _dialogs.CommitAnswers.Should().BeEmpty();
        vm.PackagePath.Should().Be(otherPath);
        vm.StatusMessage.Should().Be(OtherCommandEnded);
        (await ReadFileSharedAsync(path)).Should().Equal(fileBefore);
        (await ReadFileSharedAsync(otherPath)).Should().Equal(otherBefore);
        await vm.DisposeAsync();
    }

    /// <summary>A status that a test sets at the end of a command that ran while a prompt was open.</summary>
    private const string OtherCommandEnded = "the other command ended";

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
        var picker = NewPicker();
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
        var picker = NewPicker();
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
        var picker = NewPicker();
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
    public async Task DuplicateResource_SaveTriedBetweenTwoResources_IsRefused_AndAllAreDuplicated()
    {
        // Issue #159: Duplicate holds the busy state, so a save cannot start while it runs (before #159 the second
        // read waited for the save). The duplicate is not disturbed and adds all its copies.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        vm.SaveStartingForTesting = _ => throw new InvalidOperationException("no save may start during the duplicate");

        string? status = null;
        var saving = true;
        vm.BetweenItemsForTesting = async _ =>
        {
            vm.SaveCommand.CanExecute(null).Should().BeFalse();
            await vm.SaveCommand.ExecuteAsync(null);
            status = vm.StatusMessage;
            saving = vm.IsSaving;
        };

        await vm.DuplicateResourceCommand.ExecuteAsync(null);

        status.Should().Be("Duplicating 1 of 2. Wait, or press Stop.");
        saving.Should().BeFalse();
        vm.Resources.Should().HaveCount(4);
        vm.StatusMessage.Should().Be("Duplicated 2 resources");
        vm.IsPackageDirty.Should().BeTrue();

        vm.SaveStartingForTesting = null;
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
        var picker = NewPicker();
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
    [InlineData(false)]
    [InlineData(true)]
    public async Task Import_PackageGoneBeforeTheImportStarts_Stops(bool closeOnly)
    {
        // The import belongs to the package that was open when the command started. The user closes it, or opens
        // another one, while the DBC warning is shown: before the file picker, so before the import takes the busy
        // state. (Issue #159: the other imports take the busy state right after their file picker, so a close or an
        // open during their batch dialog is refused; see BusyImportTests.)
        var sourcePath = await CreateImportSourceAsync();
        var path = await CreatePackageFileAsync();
        var otherPath = await CreatePackageFileAsync("other.package");
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        ops.Packages.Enqueue([sourcePath]);
        Func<Task> userAction = closeOnly
            ? () => vm.ClosePackageCommand.ExecuteAsync(null)
            : () => vm.OpenRecentFileCommand.ExecuteAsync(otherPath);

        ops.WhileDbcWarningIsShown = userAction;
        await vm.ImportDbcCommand.ExecuteAsync(null);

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
    public async Task Import_OtherPackageOpenedDuringTheAutoSavePrompt_IsRefused_AndTheImportGoesOn()
    {
        // Before issue #159 the other package could be opened while the auto-save prompt of the import was shown, and
        // the import stopped with nothing added. Now the import holds the busy state, so the open is refused and the
        // import adds the resource and the name to its own package.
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
        string? status = null;
        ops.WhileYesNoCancelIsShown = async () =>
        {
            await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
            status = vm.StatusMessage;
        };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        status.Should().Be("Importing. Answer the open dialog first.", "the import waits in its dialog (issue #319)");
        vm.PackagePath.Should().Be(path);
        vm.StatusMessage.Should().Be("Imported 1 resource(s)");
        vm.Resources.Should().Contain(r => r.Key == ImportedKey);
        vm.Resources.Should().Contain(r => r.Key.ResourceType == NameMapType);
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

    /// <summary>
    /// A save that fails while it writes over the package file keeps the saved package in a recovery file. The status
    /// line alone loses the path with the next status, so the user gets a dialog with the path, and the title keeps
    /// the path until the package is closed (issue #157). The failure is the real one of the package
    /// (<see cref="OverwriteFailure"/>).
    /// </summary>
    [Fact]
    public async Task Save_FailsWhileOverwriting_ShowsDialogWithRecoveryPath_AndTitleKeepsItUntilClose()
    {
        var path = await CreatePackageFileAsync();
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        OverwriteFailure.Arm(vm.CurrentPackageForTesting!);
        bool? savingWhileShown = null;
        ops.WhileMessageIsShown = () =>
        {
            savingWhileShown = vm.IsSaving;
            return Task.CompletedTask;
        };

        await vm.SaveCommand.ExecuteAsync(null);

        var recovery = Directory.GetFiles(_tempDir, "test.package.tmp-*").Should().ContainSingle().Subject;
        var shownRecovery = ErrorText.Redact(recovery);
        ops.MessageTitles.Should().Equal(MainWindowViewModel.SaveDamagedDialogTitle);
        ops.Messages.Should().ContainSingle().Which.Should().StartWith("A save failed while it wrote over ")
            .And.Contain(shownRecovery).And.Contain("may be damaged").And.Contain("Close the package")
            .And.Contain(OverwriteFailure.Text);
        savingWhileShown.Should().BeFalse("the dialog is shown after the save state ends");
        vm.StatusMessage.Should().StartWith("Save error: ").And.Contain(shownRecovery);
        vm.Title.Should().Contain(shownRecovery);

        // Another status replaces the text of the status line. The title still names the file.
        vm.StatusMessage = "Something else";
        vm.Title.Should().Contain(shownRecovery);

        // The package refuses each later save. Each one shows the dialog again, with a text for that case.
        await vm.SaveCommand.ExecuteAsync(null);
        _dialogs.SavePaths.Enqueue(Path.Combine(_tempDir, "copy.package"));
        await vm.SaveCopyAsCommand.ExecuteAsync(null);
        _dialogs.SavePaths.Enqueue(Path.Combine(_tempDir, "other.package"));
        await vm.SaveAsCommand.ExecuteAsync(null);
        ops.Messages.Should().HaveCount(4);
        ops.Messages.Skip(1).Should().AllSatisfy(message =>
            message.Should().StartWith("An earlier save failed while it wrote over ").And.Contain(shownRecovery));
        File.Exists(Path.Combine(_tempDir, "copy.package")).Should().BeFalse();
        File.Exists(Path.Combine(_tempDir, "other.package")).Should().BeFalse();
        vm.Title.Should().Contain(shownRecovery);

        // The note belongs to that package. It ends with the close, and a package that is opened later has none.
        await vm.ClosePackageCommand.ExecuteAsync(null);
        vm.HasOpenPackage.Should().BeFalse();
        vm.Title.Should().Be("TS4Tools");
        vm.HasSaveDamageNoteForTesting.Should().BeFalse("the note must not keep the closed package in memory");
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.Title.Should().Be("TS4Tools - test.package");
        await vm.DisposeAsync();
    }

    /// <summary>Another failure of a save stays in the status line and shows no dialog.</summary>
    [Fact]
    public async Task Save_FailsBeforeOverwriting_ShowsNoDialog()
    {
        var path = await CreatePackageFileAsync();
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        vm.SaveStartingForTesting = _ => throw new IOException("disk full");

        await vm.SaveCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Save error: disk full");
        ops.Messages.Should().BeEmpty();
        vm.Title.Should().Be("TS4Tools - test.package");
        await vm.DisposeAsync();
    }

    /// <summary>A dialog that fails does not replace the result of the save: the status still names the recovery file.</summary>
    [Fact]
    public async Task Save_FailsWhileOverwriting_AndTheDialogFails_KeepsTheStatus()
    {
        var path = await CreatePackageFileAsync();
        var ops = new FakeResourceOpsDialogService();
        var vm = await OpenAsync(path, ops);
        OverwriteFailure.Arm(vm.CurrentPackageForTesting!);
        ops.WhileMessageIsShown = () => throw FakeFailures.OnPurpose(new InvalidOperationException("the window is gone"));

        await vm.SaveCommand.ExecuteAsync(null);

        var recovery = Directory.GetFiles(_tempDir, "test.package.tmp-*").Should().ContainSingle().Subject;
        vm.StatusMessage.Should().StartWith("Save error: ").And.Contain(ErrorText.Redact(recovery));
        vm.IsSaving.Should().BeFalse();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// The dialog text for a package that a command wrote and closed has no "Close the package", and a recovery file
    /// in the folder for temporary files gets a line that says so.
    /// </summary>
    [Fact]
    public void SaveDamagedMessage_SaysWhatToDo_ForEachCase()
    {
        var package = Path.Combine(_tempDir, "x.package");
        var beside = new PackageSaveDamagedException("m", package, package + ".tmp-0123abcd", new IOException("x"));
        var inTemp = new PackageSaveDamagedException("m", package, Path.Combine(_tempDir, "other-folder", "tmp1234.tmp"));
        const string Soon = "Do this soon";

        var open = MainWindowViewModel.SaveDamagedMessage(beside, isOpenPackage: true);
        open.Should().StartWith("A save failed").And.Contain("Close the package").And.NotContain(Soon);

        var closed = MainWindowViewModel.SaveDamagedMessage(inTemp, isOpenPackage: false);
        closed.Should().StartWith("An earlier save failed").And.NotContain("Close the package")
            .And.Contain("Copy the file above").And.Contain(Soon);
    }
}
