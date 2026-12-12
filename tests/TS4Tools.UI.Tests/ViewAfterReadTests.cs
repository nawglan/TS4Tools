using Avalonia.Controls;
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
/// Tests for the two commands that read the data of a resource and then put a view of it into the editor area: a
/// change of the Auto mode (Off, Hex, Preview) and the Hex button (issue #231 points 4 and 4b). Another command can
/// run during their read. The view must not go into an editor area that was emptied, or that shows another resource
/// or another package, during that read.
/// </summary>
/// <remarks>
/// Legacy s4pe reads on the UI thread in both commands (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2802-2850,
/// controlPanel1_AutoChanged, and lines 2874-2886, controlPanel1_HexClick), so no command can run during the read.
/// These tests have no legacy counterpart.
/// </remarks>
public sealed class ViewAfterReadTests : IAsyncDisposable
{
    private static readonly ResourceKey First = new(0x220557DA, 0, 0x1111);
    private static readonly ResourceKey Second = new(0x220557DA, 0, 0x2222);

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-view-after-read-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly List<MainWindowViewModel> _viewModels = [];

    public ViewAfterReadTests() => Directory.CreateDirectory(_tempDir);

    public async ValueTask DisposeAsync()
    {
        foreach (var vm in _viewModels) await vm.DisposeAsync();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static byte[] StringTable(ResourceKey key, string value)
    {
        var stbl = new StblResource(key, ReadOnlyMemory<byte>.Empty);
        stbl.Add(0x00000001, value);
        return stbl.Data.ToArray();
    }

    /// <summary>A package in the temp folder with two string tables, "First" and "Second".</summary>
    private async Task<string> CreatePackageFileAsync(string name = "test.package")
    {
        var path = Path.Combine(_tempDir, name);
        await using var package = DbpfPackage.CreateNew();
        package.AddResource(First, StringTable(First, "First"));
        package.AddResource(Second, StringTable(Second, "Second"));
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    private async Task<MainWindowViewModel> OpenAsync(string path)
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, model => new Border { DataContext = model })
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ShellSettings = new AppSettings(),
        };
        _viewModels.Add(vm);
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        return vm;
    }

    private static ResourceItemViewModel Row(MainWindowViewModel vm, ResourceKey key) =>
        vm.Resources.First(r => r.Key == key && !r.IsDeleted);

    private static async Task SelectAsync(MainWindowViewModel vm, ResourceKey key)
    {
        vm.SelectedResource = Row(vm, key);
        await vm.PendingSelectionTask;
    }

    private static void EditTheLoadedTable(MainWindowViewModel vm, string value)
    {
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Which.Entries.Single().Value = value;
        vm.IsResourceDirty.Should().BeTrue();
    }

    /// <summary>
    /// Selects <see cref="First"/>, commits the value "committed" (so the package has unsaved changes and a close asks
    /// to save) and edits it again to "discarded" with no commit (so a close asks to commit).
    /// </summary>
    private static async Task<ResourceItemViewModel> CommitThenEditAsync(MainWindowViewModel vm)
    {
        await SelectAsync(vm, First);
        EditTheLoadedTable(vm, "committed");
        vm.CommitCommand.Execute(null);
        vm.IsResourceDirty.Should().BeFalse();
        vm.IsPackageDirty.Should().BeTrue();
        EditTheLoadedTable(vm, "discarded");
        return vm.SelectedResource!;
    }

    /// <summary>
    /// Holds the next read of <see cref="MainWindowViewModel.ViewDataReadStartingForTesting"/>, and lets every later
    /// read go on at once. The returned source ends the held read: a result lets it go on.
    /// </summary>
    private static TaskCompletionSource HoldTheNextViewRead(MainWindowViewModel vm)
    {
        var gate = new TaskCompletionSource();
        var held = false;
        vm.ViewDataReadStartingForTesting = () =>
        {
            if (held) return Task.CompletedTask;
            held = true;
            return gate.Task;
        };
        return gate;
    }

    /// <summary>The model of the view that the editor area shows, or null if it is empty.</summary>
    private static object? Shown(MainWindowViewModel vm) => (vm.EditorContent as Border)?.DataContext;

    /// <summary>The editor area is empty and no resource is loaded.</summary>
    private static bool EditorAreaIsEmpty(MainWindowViewModel vm) =>
        vm.EditorContent == null && vm.CurrentEditorViewModel == null && !vm.IsResourceDirty;

    /// <summary>
    /// <paramref name="row"/> is selected and loaded with <paramref name="value"/> and no edits. With the Auto mode
    /// Hex, the editor area shows a hex view; else it shows the editor.
    /// </summary>
    private static void TheRowIsLoaded(MainWindowViewModel vm, ResourceItemViewModel row, string value, bool hex)
    {
        vm.SelectedResource.Should().BeSameAs(row);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value.Should().Be(value);
        vm.IsResourceDirty.Should().BeFalse();
        if (hex) Shown(vm).Should().BeOfType<HexViewerViewModel>();
        else Shown(vm).Should().BeSameAs(editor);
    }

    // The Auto mode.

    [Fact]
    public async Task AutoHex_TheReadEnds_TheHexViewIsShown()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, First);
        var gate = HoldTheNextViewRead(vm);

        vm.OnAutoModeChanged(1);
        vm.AutoDisplayTask.IsCompleted.Should().BeFalse("the read is held");
        gate.SetResult();
        await vm.AutoDisplayTask.WaitAsync(TimeSpan.FromSeconds(30));

        Shown(vm).Should().BeOfType<HexViewerViewModel>();
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>("the editor stays loaded");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task ShowHexView_TheAutoModeChangesToOffOrPreviewDuringTheRead_TheHexViewIsNotShown(int mode)
    {
        // The change of the mode is the newer command, so it owns the editor area. It changes none of the things
        // that the other tests of the read see (the package, the load, the selection, the loaded editor). Before the
        // fix the read of the Hex button ended later and put its hex view over the view of the mode.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, First);
        var gate = HoldTheNextViewRead(vm);
        vm.ShowHexView();
        vm.HexViewTask.IsCompleted.Should().BeFalse("the read is held");

        vm.OnAutoModeChanged(mode);
        gate.SetResult();
        await vm.HexViewTask.WaitAsync(TimeSpan.FromSeconds(30));

        if (mode == 0)
            vm.EditorContent.Should().BeNull("Off shows nothing");
        else
            Shown(vm).Should().BeOfType<StblEditorViewModel>("Preview shows the editor of the resource");
        vm.StatusMessage.Should().Be(mode == 0 ? "Auto mode: Off" : "Auto mode: Preview");
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>("the editor stays loaded");
    }

    [Fact]
    public async Task ShowHexView_TheAutoModeChangesWhileNoEditorIsLoaded_TheHexViewIsStillShown()
    {
        // The load of the row failed, so no editor is loaded, and the Hex button is the way to see the resource. A
        // change of the Auto mode sets nothing then, so it is no newer choice of view. Before the fix it still
        // counted as one, and the read of the Hex button that ended after it showed nothing.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        vm.ResourceReadStartingForTesting = () => Task.FromException(new IOException("the load fails"));
        await SelectAsync(vm, First);
        vm.ResourceReadStartingForTesting = null;
        vm.CurrentEditorViewModel.Should().BeNull("the load failed");
        var gate = HoldTheNextViewRead(vm);
        vm.ShowHexView();
        vm.HexViewTask.IsCompleted.Should().BeFalse("the read is held");

        vm.OnAutoModeChanged(1);
        gate.SetResult();
        await vm.HexViewTask.WaitAsync(TimeSpan.FromSeconds(30));

        Shown(vm).Should().BeOfType<HexViewerViewModel>();
        vm.StatusMessage.Should().Be("Hex view");
    }

    [Fact]
    public async Task ShowHexView_TheValueButtonIsPressedDuringTheRead_TheEditorStaysShown()
    {
        // The Value button is the newer command. Before the fix the read of the Hex button ended later and put its
        // hex view over the editor that the Value button showed.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, First);
        var gate = HoldTheNextViewRead(vm);
        vm.ShowHexView();

        vm.ShowValueView();
        gate.SetResult();
        await vm.HexViewTask.WaitAsync(TimeSpan.FromSeconds(30));

        Shown(vm).Should().BeOfType<StblEditorViewModel>();
        vm.StatusMessage.Should().Be("Preview view");
    }

    [Fact]
    public async Task AutoHex_TheModeChangesToPreviewDuringTheRead_AFailedReadIsNotReported()
    {
        // Preview uses no data. Before the fix a Hex read that still ran when the mode changed, and then failed, put
        // "Error updating preview" over the status of a mode that it has no part in.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, First);
        var gate = HoldTheNextViewRead(vm);
        vm.OnAutoModeChanged(1);
        var hexRead = vm.AutoDisplayTask;
        hexRead.IsCompleted.Should().BeFalse("the read is held");

        vm.OnAutoModeChanged(2);
        gate.SetException(new IOException("the read fails"));
        await hexRead.WaitAsync(TimeSpan.FromSeconds(30));
        await vm.AutoDisplayTask.WaitAsync(TimeSpan.FromSeconds(30));

        vm.StatusMessage.Should().Be("Auto mode: Preview");
        Shown(vm).Should().BeOfType<StblEditorViewModel>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task AutoOffOrPreview_ReadsNoData_AndChangesTheEditorAreaAtOnce(int mode)
    {
        // Only the Hex mode uses the data of the resource (legacy MainForm.cs lines 2802-2850 reads the stream only
        // for AutoHex). Before the fix Off and Preview read it too, so a read that failed or was out of date stopped
        // the change of the mode: the hex view stayed, with "Error updating preview" for a failed read.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, First);
        vm.OnAutoModeChanged(1);
        await vm.AutoDisplayTask.WaitAsync(TimeSpan.FromSeconds(30));
        Shown(vm).Should().BeOfType<HexViewerViewModel>();
        var reads = 0;
        vm.ViewDataReadStartingForTesting = () =>
        {
            reads++;
            return Task.FromException(new IOException("the read fails"));
        };

        vm.OnAutoModeChanged(mode);

        // No await before these checks: the change needs no read, so it is done when the call returns.
        if (mode == 0)
            vm.EditorContent.Should().BeNull("Off shows nothing");
        else
            Shown(vm).Should().BeOfType<StblEditorViewModel>("Preview shows the editor of the resource");
        await vm.AutoDisplayTask.WaitAsync(TimeSpan.FromSeconds(30));
        reads.Should().Be(0);
        vm.StatusMessage.Should().Be(mode == 0 ? "Auto mode: Off" : "Auto mode: Preview");
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>("the editor stays loaded");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutoHex_DiscardAtACloseEmptiesTheEditorDuringTheRead_TheEditorAreaStaysEmpty_ThenTheStoppedCloseLoadsTheRow(
        bool readEndsAfterTheCloseStopped)
    {
        // Issue #231 point 4b. Discard at the commit prompt of a close empties the editor area, keeps the selection
        // and starts no load. Before the fix a read of the Auto mode that ended then put a hex view of the row into
        // that area, while no resource was loaded. When the read ends after the close stopped, the load of the
        // stopped close has started and the read is out of date by its load version (that case passed before too).
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await CommitThenEditAsync(vm);
        var gate = HoldTheNextViewRead(vm);
        vm.OnAutoModeChanged(1);
        var refresh = vm.AutoDisplayTask;
        refresh.IsCompleted.Should().BeFalse("the read is held");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);
        var emptyAfterTheRead = false;
        var restoreGate = new TaskCompletionSource();

        if (readEndsAfterTheCloseStopped)
        {
            // Holds the read of the load of the stopped close, so that the read of the Auto mode ends first.
            vm.ResourceReadStartingForTesting = () => restoreGate.Task;
        }
        else
        {
            restoreGate.SetResult();
            _dialogs.WhileSavePromptIsShown = async () =>
            {
                gate.SetResult();
                await refresh;

                // Set last: an exception above would end in the status of the close, not in the test.
                emptyAfterTheRead = EditorAreaIsEmpty(vm) && ReferenceEquals(vm.SelectedResource, row);
            };
        }

        await vm.ClosePackageCommand.ExecuteAsync(null);
        if (readEndsAfterTheCloseStopped)
        {
            gate.SetResult();
            await refresh.WaitAsync(TimeSpan.FromSeconds(30));
            emptyAfterTheRead = EditorAreaIsEmpty(vm) && ReferenceEquals(vm.SelectedResource, row);
            restoreGate.SetResult();
        }
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        emptyAfterTheRead.Should().BeTrue("the read ended after the Discard emptied the editor area");
        vm.HasOpenPackage.Should().BeTrue("Cancel at the save prompt stops the close");
        TheRowIsLoaded(vm, row, "committed", hex: true);
    }

    [Fact]
    public async Task AutoHex_ABatchDropsTheEditsOfTheSelectedResourceDuringTheRead_TheEditorAreaStaysEmpty_ThenTheRowIsLoaded()
    {
        // Issue #231 point 4, the drop of edits of a replaced resource (DropEditsOfSupersededEntry): a batch import
        // replaces the selected resource, empties the editor area and keeps the selection, with no new load. Before
        // the fix a read of the Auto mode that ended during the batch put a hex view of the row into that area.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, First);
        var row = vm.SelectedResource!;
        EditTheLoadedTable(vm, "edited");
        var gate = HoldTheNextViewRead(vm);
        vm.OnAutoModeChanged(1);
        var refresh = vm.AutoDisplayTask;
        var firstFile = "/import/" + Tgin.From(First).ToFileName();
        var secondFile = "/import/" + Tgin.From(Second).ToFileName();
        _fileSystem.SetupFile(firstFile, StringTable(First, "imported"));
        _fileSystem.SetupFile(secondFile, StringTable(Second, "imported too"));
        bool? emptyDuringTheBatch = null;
        vm.BetweenItemsForTesting = async _ =>
        {
            if (emptyDuringTheBatch != null) return;
            gate.SetResult();
            await refresh;
            emptyDuringTheBatch = EditorAreaIsEmpty(vm) && ReferenceEquals(vm.SelectedResource, row);
        };

        await vm.ImportBatchFilesAsync([firstFile, secondFile], "test");
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));
        await vm.ReplacedEditsNoticeTask.WaitAsync(TimeSpan.FromSeconds(30));

        emptyDuringTheBatch.Should().BeTrue("the read ended after the batch emptied the editor area");
        row.IsDeleted.Should().BeTrue();
        TheRowIsLoaded(vm, row, "First", hex: true);
    }

    [Fact]
    public async Task AutoHex_ThePackageIsClosedDuringTheRead_NothingIsShown_AndNoErrorIsReported()
    {
        // The read of a closed package fails. Before the fix that failure was reported as "Error updating preview:
        // ..." next to a window that is correct: the close owns the editor area and the status.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, First);
        var gate = HoldTheNextViewRead(vm);
        vm.OnAutoModeChanged(1);
        var refresh = vm.AutoDisplayTask;

        await vm.ClosePackageCommand.ExecuteAsync(null);
        var status = vm.StatusMessage;
        gate.SetResult();
        await refresh.WaitAsync(TimeSpan.FromSeconds(30));

        vm.HasOpenPackage.Should().BeFalse();
        vm.EditorContent.Should().BeNull();
        vm.StatusMessage.Should().Be(status);
    }

    // The Hex button.

    [Fact]
    public async Task ShowHexView_TheReadEnds_TheHexViewIsShown_AndTheEditorStaysLoaded()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, First);
        var editor = vm.CurrentEditorViewModel;

        vm.ShowHexView();
        await vm.HexViewTask.WaitAsync(TimeSpan.FromSeconds(30));

        Shown(vm).Should().BeOfType<HexViewerViewModel>().Which.DataLength.Should().BeGreaterThan(0);
        vm.StatusMessage.Should().Be("Hex view");
        vm.CurrentEditorViewModel.Should().BeSameAs(editor, "the hex view only swaps the shown control");
    }

    [Fact]
    public async Task ShowHexView_AnotherRowIsSelectedDuringTheRead_TheEditorOfThatRowStays()
    {
        // Before the fix the hex view of the row before replaced the editor of the new selection.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, First);
        var gate = HoldTheNextViewRead(vm);

        vm.ShowHexView();
        await SelectAsync(vm, Second);
        var status = vm.StatusMessage;
        gate.SetResult();
        await vm.HexViewTask.WaitAsync(TimeSpan.FromSeconds(30));

        TheRowIsLoaded(vm, Row(vm, Second), "Second", hex: false);
        vm.StatusMessage.Should().Be(status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ShowHexView_ThePackageIsClosedOrAnotherIsOpenedDuringTheRead_NothingIsShown(bool openAnother)
    {
        // Before the fix the hex view of a resource of the closed package went into the editor area.
        var path = await CreatePackageFileAsync();
        var other = await CreatePackageFileAsync("other.package");
        var vm = await OpenAsync(path);
        await SelectAsync(vm, First);
        var gate = HoldTheNextViewRead(vm);

        vm.ShowHexView();
        if (openAnother) await vm.OpenRecentFileCommand.ExecuteAsync(other);
        else await vm.ClosePackageCommand.ExecuteAsync(null);
        var status = vm.StatusMessage;
        gate.SetResult();
        await vm.HexViewTask.WaitAsync(TimeSpan.FromSeconds(30));

        vm.HasOpenPackage.Should().Be(openAnother);
        if (openAnother) vm.PackagePath.Should().Be(other);
        vm.SelectedResource.Should().BeNull();
        vm.EditorContent.Should().BeNull();
        vm.StatusMessage.Should().Be(status);
    }

    [Fact]
    public async Task ShowHexView_DiscardAtACloseEmptiesTheEditorDuringTheRead_TheEditorAreaStaysEmpty_ThenTheStoppedCloseLoadsTheRow()
    {
        // Before the fix the hex view went into the editor area that the Discard emptied, while no resource was
        // loaded.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await CommitThenEditAsync(vm);
        var gate = HoldTheNextViewRead(vm);
        vm.ShowHexView();
        var hex = vm.HexViewTask;
        hex.IsCompleted.Should().BeFalse("the read is held");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);
        var emptyAfterTheRead = false;
        _dialogs.WhileSavePromptIsShown = async () =>
        {
            gate.SetResult();
            await hex;
            emptyAfterTheRead = EditorAreaIsEmpty(vm) && ReferenceEquals(vm.SelectedResource, row);
        };

        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        emptyAfterTheRead.Should().BeTrue("the read ended after the Discard emptied the editor area");
        TheRowIsLoaded(vm, row, "committed", hex: false);
    }

    [Fact]
    public async Task ShowHexView_TheReadFails_TheStatusSaysWhy_AndTheEditorStays()
    {
        // Before the fix a failed read was dropped with no word.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, First);
        vm.ViewDataReadStartingForTesting = () => Task.FromException(new IOException("the network share went away"));

        vm.ShowHexView();
        var hex = vm.HexViewTask;
        await hex.WaitAsync(TimeSpan.FromSeconds(30));

        hex.IsCompletedSuccessfully.Should().BeTrue("the failure is reported, not left in a task that nobody awaits");
        vm.StatusMessage.Should().Be("Error showing hex view: the network share went away");
        TheRowIsLoaded(vm, Row(vm, First), "First", hex: false);
    }
}
