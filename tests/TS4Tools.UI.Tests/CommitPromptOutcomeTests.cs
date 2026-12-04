using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// What a commit prompt does when its answer cannot be carried out (issue #229 points 1, 2, 4, 7 and 8, issue #228
/// point 2): a commit that fails, a Discard of a close that then stops, a Cancel after the package was replaced, a
/// step of a close that could not be done because another command closed the package, a save whose package is gone
/// when its prompt is answered, and a reload after Discard that fails.
/// </summary>
/// <remarks>
/// Legacy behaviour: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3060-3073 (controlPanel1_CommitClick has no
/// catch, so an exception of the wrapper leaves the prompt that called it and stops the selection change or the
/// close), lines 2609-2642 (browserWidget1_SelectedResourceChanging) and lines 628-683 (the close clears the
/// selection before it asks to save). Legacy prompts block the UI thread, so the package cannot be closed while they
/// are open: points 4, 7 and 8 have no legacy counterpart.
/// </remarks>
public sealed class CommitPromptOutcomeTests : IAsyncDisposable
{
    private static readonly ResourceKey TrimKey = new(PlatformTrimResource.TypeId, 0, 0x7777);
    private static readonly ResourceKey StblKey = new(0x220557DA, 0, 0x1111);

    /// <summary>A version of the platform trim that has no known layout: its wrapper refuses to write it.</summary>
    private const string UnwritableVersion = "0x00000006";

    private const string EditsDroppedByReplace =
        "Changes not committed: the data of the resource was replaced while the prompt was open";

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-commit-outcome-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly List<MainWindowViewModel> _viewModels = [];

    /// <summary>When set, the view factory throws, so a load of the resource details fails.</summary>
    private Exception? _viewFactoryFailure;

    public CommitPromptOutcomeTests() => Directory.CreateDirectory(_tempDir);

    public async ValueTask DisposeAsync()
    {
        foreach (var vm in _viewModels) await vm.DisposeAsync();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static byte[] StringTable(string value)
    {
        var stbl = new StblResource(StblKey, ReadOnlyMemory<byte>.Empty);
        stbl.Add(0x00000001, value);
        return stbl.Data.ToArray();
    }

    /// <summary>A package file with a platform trim (edited through the property grid) and a string table.</summary>
    private async Task<string> CreatePackageFileAsync(string name = "test.package")
    {
        var path = Path.Combine(_tempDir, name);
        await using var package = DbpfPackage.CreateNew();
        package.AddResource(TrimKey, new PlatformTrimResource(TrimKey, ReadOnlyMemory<byte>.Empty).Data);
        package.AddResource(StblKey, StringTable("Hello"));
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    private MainWindowViewModel CreateViewModel()
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs,
            model => _viewFactoryFailure is { } failure ? throw failure : new Border { DataContext = model })
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ShellSettings = new AppSettings(),
        };
        _viewModels.Add(vm);
        return vm;
    }

    private async Task<MainWindowViewModel> OpenAsync(string path)
    {
        var vm = CreateViewModel();
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        return vm;
    }

    private static async Task SelectAsync(MainWindowViewModel vm, ResourceKey key)
    {
        vm.SelectedResource = vm.Resources.First(r => r.Key == key);
        await vm.PendingSelectionTask;
    }

    /// <summary>
    /// Selects the platform trim and sets its version in the property grid to one that the wrapper cannot write, so
    /// that a commit fails with "Commit error: ...".
    /// </summary>
    private static async Task<PlatformTrimResource> MakeUncommittableEditAsync(MainWindowViewModel vm)
    {
        await SelectAsync(vm, TrimKey);
        if (!vm.ShowPropertyGrid) vm.TogglePropertyGridCommand.Execute(null);
        vm.CurrentPropertyGrid!.Properties.Single(p => p.Name == nameof(PlatformTrimResource.Version)).Value =
            UnwritableVersion;
        vm.IsResourceDirty.Should().BeTrue();
        return vm.CurrentResourceWrapper.Should().BeOfType<PlatformTrimResource>().Subject;
    }

    private static StblEditorViewModel EditStringTable(MainWindowViewModel vm, string value)
    {
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = value;
        vm.IsResourceDirty.Should().BeTrue();
        return editor;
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
        return (await package.GetResourceDataAsync(package.Find(key)!)).ToArray();
    }

    /// <summary>The edits of the platform trim are still in the editor, uncommitted, and its row is loaded.</summary>
    private static void TheUncommittableEditStays(MainWindowViewModel vm, PlatformTrimResource wrapper)
    {
        vm.StatusMessage.Should().StartWith("Commit error: ");
        vm.HasOpenPackage.Should().BeTrue();
        vm.IsResourceDirty.Should().BeTrue("the edits that could not be committed stay");
        vm.SelectedResource!.Key.Should().Be(TrimKey);
        vm.CurrentResourceWrapper.Should().BeSameAs(wrapper, "the editor of the edits stays loaded");
        wrapper.Version.Should().Be(6u);
    }

    // Issue #229 point 1: a commit that fails stops the command as Cancel does.

    [Fact]
    public async Task Close_CommitFails_TheCloseStops_AndTheEditsStay()
    {
        // Before the fix the close went on: the package closed with the edits, and "Ready" replaced "Commit error".
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var wrapper = await MakeUncommittableEditAsync(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await vm.ClosePackageCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().ContainSingle();
        _dialogs.SavePromptCount.Should().Be(0, "the close stopped at the commit prompt");
        TheUncommittableEditStays(vm, wrapper);
    }

    [Fact]
    public async Task Save_CommitFails_TheSaveStops_AndTheEditsStay()
    {
        // Before the fix the save went on, and "Package saved" replaced "Commit error".
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var wrapper = await MakeUncommittableEditAsync(vm);
        var saveStarted = false;
        vm.SaveStartingForTesting = _ =>
        {
            saveStarted = true;
            return Task.CompletedTask;
        };
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await vm.SaveCommand.ExecuteAsync(null);

        saveStarted.Should().BeFalse("the save stopped at the commit prompt");
        TheUncommittableEditStays(vm, wrapper);
    }

    [Fact]
    public async Task SelectionChange_CommitFails_TheOldRowStaysSelected_AndTheEditsStay()
    {
        // Before the fix the next resource was loaded, and the edits were gone.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var wrapper = await MakeUncommittableEditAsync(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await SelectAsync(vm, StblKey);

        _dialogs.CommitPrompts.Should().ContainSingle();
        TheUncommittableEditStays(vm, wrapper);

        // The edits can still be dropped: the next selection change asks again.
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        await SelectAsync(vm, StblKey);
        vm.IsResourceDirty.Should().BeFalse();
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>();
    }

    // Issue #229 point 2: Discard at the commit prompt of a close that then stops. Unlike legacy, which clears the
    // selection, the port loads the resource again, so that the user keeps their place if the close stops.

    /// <summary>The status after Discard for a close, when the reload fails with "the view cannot be made".</summary>
    private const string NotReloadedAfterDiscardForClose =
        "The changes to the resource were discarded, but it could not be loaded again: the view cannot be made.";

    /// <summary>Commits "committed" to the string table, then edits it to "discarded" and leaves that uncommitted.</summary>
    private static async Task CommitThenEditAsync(MainWindowViewModel vm)
    {
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "committed");
        vm.CommitCommand.Execute(null);
        vm.IsPackageDirty.Should().BeTrue();
        EditStringTable(vm, "discarded");
    }

    [Fact]
    public async Task Close_DiscardThenCancelAtTheSavePrompt_TheRowStaysSelected_AndTheEditorShowsThePackageData()
    {
        // Before #229 the editor still showed the discarded edits, marked as not changed, and a later commit wrote
        // them. Then the close cleared the selection, as legacy does, and the user lost their place. Now the row
        // stays selected and the editor shows the data that the package holds.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await CommitThenEditAsync(vm);
        var row = vm.SelectedResource!;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);

        await vm.ClosePackageCommand.ExecuteAsync(null);

        _dialogs.SavePromptCount.Should().Be(1);
        vm.HasOpenPackage.Should().BeTrue("Cancel at the save prompt stops the close");
        vm.SelectedResource.Should().BeSameAs(row, "the user keeps their place");
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>()
            .Which.Entries.Single().Value.Should().Be("committed", "the editor shows the data that the package holds");
        vm.EditorContent.Should().NotBeNull();
        vm.IsResourceDirty.Should().BeFalse();
        vm.SelectedResourceKey.Should().Be(row.DisplayKey);
        vm.SelectedResourceTypeName.Should().Be(row.TypeName);
        vm.SelectedResourceInfo.Should().Contain("Instance: 0x0000000000001111");
        vm.IsPackageDirty.Should().BeTrue("the committed change is still unsaved");

        // A commit and a save write the committed change, not the discarded one.
        vm.CommitCommand.Execute(null);
        await vm.SaveCommand.ExecuteAsync(null);
        (await ReadFromFileAsync(path, StblKey)).Should().Equal(StringTable("committed"));
    }

    [Fact]
    public async Task Close_Discard_NoUnsavedChanges_ThePackageCloses()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "discarded");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);

        await vm.ClosePackageCommand.ExecuteAsync(null);

        _dialogs.SavePromptCount.Should().Be(0, "the package has no unsaved changes");
        vm.HasOpenPackage.Should().BeFalse();
        vm.SelectedResource.Should().BeNull();
        vm.CurrentEditorViewModel.Should().BeNull();
        vm.StatusMessage.Should().Be("Ready");
    }

    [Fact]
    public async Task Close_DiscardAndTheReloadFails_NoUnsavedChanges_TheCloseGoesOn()
    {
        // A failed read must not stop a close.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "discarded");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            _viewFactoryFailure = new InvalidOperationException("the view cannot be made");
            return Task.CompletedTask;
        };

        var closed = await vm.ConfirmClosePackageAsync();
        _viewFactoryFailure = null;

        closed.Should().BeTrue("a failed reload does not stop a close");
    }

    [Fact]
    public async Task Close_DiscardAndTheReloadFails_ThenCancelAtTheSavePrompt_TheEditorIsEmpty_AndTheStatusSaysWhy()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await CommitThenEditAsync(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            _viewFactoryFailure = new InvalidOperationException("the view cannot be made");
            return Task.CompletedTask;
        };

        await vm.ClosePackageCommand.ExecuteAsync(null);
        _viewFactoryFailure = null;

        _dialogs.SavePromptCount.Should().Be(1, "the failed reload did not stop the close");
        vm.HasOpenPackage.Should().BeTrue("Cancel at the save prompt stops the close");
        vm.StatusMessage.Should().Be(NotReloadedAfterDiscardForClose);
        vm.IsResourceDirty.Should().BeFalse("the edits were discarded");
        vm.CurrentEditorViewModel.Should().BeNull("no discarded edits stay on screen");
        vm.EditorContent.Should().BeNull("the load emptied the editor area");
        vm.PropertyGridContent.Should().BeNull();
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Close_DiscardAndOnlyTheHelperLookupOfTheReloadFails_ThenCancelAtTheSavePrompt_TheStatusSaysTheResourceWasLoaded()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "folder permissions are set with Unix file modes");
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await CommitThenEditAsync(vm);
        var row = vm.SelectedResource!;
        var folder = Path.Combine(_tempDir, "unlistable-helpers");
        Directory.CreateDirectory(folder);
        vm.HelperPrograms = new HelperManager(folder);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);

        // Search (execute) but no read permission: the folder exists and cannot be listed.
        File.SetUnixFileMode(folder, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            FileSystemTestSetups.SkipUnlessUnlistable(folder);

            await vm.ClosePackageCommand.ExecuteAsync(null);
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        _dialogs.SavePromptCount.Should().Be(1, "the failed helper lookup did not stop the close");
        vm.HasOpenPackage.Should().BeTrue("Cancel at the save prompt stops the close");
        vm.StatusMessage.Should().StartWith(
            "The changes to the resource were discarded and it was loaded again, but its property grid or helpers "
            + "could not be loaded: ");
        vm.StatusMessage.Should().EndWith(".");
        vm.IsResourceDirty.Should().BeFalse("the edits were discarded");
        vm.SelectedResource.Should().BeSameAs(row);
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>()
            .Which.Entries.Single().Value.Should().Be("committed");
    }

    [Fact]
    public async Task Close_AnotherPackageIsOpenedDuringTheReloadAfterDiscard_TheCloseStops_AndTheOtherPackageIsLeftAsItIs()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var other = await CreatePackageFileAsync("other.package");
        var otherBefore = await ReadFileSharedAsync(other);
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "discarded");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        var held = false;
        var openedDuringTheRead = false;
        vm.ResourceReadStartingForTesting = async () =>
        {
            if (held) return;
            held = true;
            await vm.OpenRecentFileCommand.ExecuteAsync(other);

            // Set last: an exception above would end in the status of the close, not in the test.
            openedDuringTheRead = vm.PackagePath == other;
        };

        await vm.ClosePackageCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));

        openedDuringTheRead.Should().BeTrue("the other package was opened while the reload read");
        vm.HasOpenPackage.Should().BeTrue("the close did not close the package that was opened meanwhile");
        vm.PackagePath.Should().Be(other);
        vm.StatusMessage.Should().Be(
            "Another package was opened while the package was being closed, so the close stopped. Try again.");
        vm.IsPackageDirty.Should().BeFalse();
        vm.SelectedResource.Should().BeNull("the close does not load anything in the other package");
        vm.CurrentEditorViewModel.Should().BeNull();
        _dialogs.SavePromptCount.Should().Be(0);
        (await ReadFileSharedAsync(other)).Should().Equal(otherBefore);
    }

    [Fact]
    public async Task Close_ABatchTakesTheStateDuringTheReloadAfterDiscard_TheCloseStops_AsASaveDoes()
    {
        // The save branch does the same: the reload ends, and the busy check after it stops the command.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var source = await CreatePackageFileAsync("source.package");
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "discarded");

        var batchDialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.Packages.Enqueue([source]);
        _ops.WhileImportBatchIsShown = () => batchDialog.Task;
        _ops.OnImportBatch = _ => false;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        Task? merge = null;
        var held = false;
        var batchHoldsTheState = false;
        vm.ResourceReadStartingForTesting = () =>
        {
            if (held) return Task.CompletedTask;
            held = true;
            merge = vm.MergePackagesCommand.ExecuteAsync(null);

            // Set last: an exception above would end in the status of the close, not in the test.
            batchHoldsTheState = vm.IsBusy;
            return Task.CompletedTask;
        };

        await vm.ClosePackageCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));
        var status = vm.StatusMessage;
        var stillOpen = vm.HasOpenPackage;
        batchDialog.SetResult();
        await merge!.WaitAsync(TimeSpan.FromSeconds(30));

        batchHoldsTheState.Should().BeTrue("the batch took the state during the read of the reload");
        stillOpen.Should().BeTrue("the package is not closed under a batch");
        status.Should().EndWith(". Wait, or press Stop.", "the busy check after the reload refused the close");
        _dialogs.SavePromptCount.Should().Be(0);
        vm.SelectedResource.Should().BeSameAs(row);
        vm.IsResourceDirty.Should().BeFalse("the edits were discarded");
    }

    // Issue #229 point 4: Cancel at the commit prompt of a selection change after another package was opened.

    [Fact]
    public async Task SelectionChange_CancelAfterAnotherPackageWasOpened_TheOldRowIsNotSelectedAgain()
    {
        // Before the fix Cancel selected the row of the closed package again and loaded its entry from the new
        // package, and the status said that the data was replaced.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var other = await CreatePackageFileAsync("other.package");
        await SelectAsync(vm, StblKey);
        var oldRow = vm.SelectedResource;
        EditStringTable(vm, "edited");

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel); // the selection change
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the close of the open
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await vm.OpenRecentFileCommand.ExecuteAsync(other);
        };

        await SelectAsync(vm, TrimKey);

        vm.PackagePath.Should().Be(other);
        vm.SelectedResource.Should().NotBeSameAs(oldRow);
        vm.SelectedResource.Should().BeNull("the open of the other package cleared the selection");
        vm.CurrentEditorViewModel.Should().BeNull();
        vm.StatusMessage.Should().NotBe(EditsDroppedByReplace);
        vm.StatusMessage.Should().StartWith("Loaded 2 resources");
    }

    // Issue #229 point 7: a step of a close that could not be done because another command closed the package.

    [Fact]
    public async Task Open_CommitAnsweredAfterAnotherCommandClosedThePackage_TheOpenGoesOn()
    {
        // Before the fix the commit prompt returned false, as after Cancel, so the open stopped and the user had to
        // repeat it. The edits went with the closed package, so the close of the open has nothing left to do.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var other = await CreatePackageFileAsync("other.package");
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the close of the open
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the close of the other command
        var closedDuringPrompt = false;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await vm.ClosePackageCommand.ExecuteAsync(null);

            // Recorded here and checked after the command: an assertion that fails in the prompt would end in the
            // status of the open, not in the test.
            closedDuringPrompt = !vm.HasOpenPackage;
        };

        await vm.OpenRecentFileCommand.ExecuteAsync(other);

        closedDuringPrompt.Should().BeTrue("the other command closed the package while the prompt was open");
        vm.HasOpenPackage.Should().BeTrue();
        vm.PackagePath.Should().Be(other);
        vm.StatusMessage.Should().StartWith("Loaded 2 resources");
    }

    [Fact]
    public async Task Open_CancelAfterAnotherCommandClosedThePackage_TheOpenStops()
    {
        // Cancel of the user still stops the close, also when the package went meanwhile.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var other = await CreatePackageFileAsync("other.package");
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel); // the close of the open
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the close of the other command
        _dialogs.WhileCommitPromptIsShown = async () => await vm.ClosePackageCommand.ExecuteAsync(null);

        await vm.OpenRecentFileCommand.ExecuteAsync(other);

        vm.HasOpenPackage.Should().BeFalse("Cancel stops the open");
    }

    [Fact]
    public async Task Open_SaveAsOfTheCloseFindsThePackageGoneAfterItsPicker_TheOpenGoesOn()
    {
        // Before the fix Save As returned false, as after a cancelled picker, so the open stopped.
        var vm = CreateViewModel();
        await vm.NewPackageCommand.ExecuteAsync(null);
        vm.IsPackageDirty.Should().BeTrue("a new package is unsaved");
        var other = await CreatePackageFileAsync("other.package");
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _dialogs.SavePathGate = picker.Task;
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save); // the close of the open: Save As of the new package
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave); // the close of the other command

        var open = vm.OpenRecentFileCommand.ExecuteAsync(other);
        _dialogs.SavePathRequests.Should().ContainSingle("the Save As picker of the close is open");
        await vm.ClosePackageCommand.ExecuteAsync(null);
        vm.HasOpenPackage.Should().BeFalse();
        _dialogs.SavePaths.Enqueue(Path.Combine(_tempDir, "saved.package"));
        picker.SetResult();
        await open;

        vm.HasOpenPackage.Should().BeTrue();
        vm.PackagePath.Should().Be(other);
        File.Exists(Path.Combine(_tempDir, "saved.package")).Should().BeFalse("the package was gone, so nothing was saved");
    }

    [Fact]
    public async Task Open_SaveAsPickerOfTheCloseCancelled_TheOpenStops()
    {
        // A cancelled picker is a Cancel of the user: the close stops, as before.
        var vm = CreateViewModel();
        await vm.NewPackageCommand.ExecuteAsync(null);
        var other = await CreatePackageFileAsync("other.package");
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);

        await vm.OpenRecentFileCommand.ExecuteAsync(other);

        vm.HasOpenPackage.Should().BeTrue();
        vm.PackagePath.Should().BeEmpty("the new package stays open");
        vm.IsPackageDirty.Should().BeTrue();
    }

    [Fact]
    public async Task Open_DiscardAfterAnotherCommandClosedThePackage_TheOpenGoesOn()
    {
        // The edits went with the closed package, so there is nothing left to discard, as after Commit.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var other = await CreatePackageFileAsync("other.package");
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the close of the open
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the close of the other command
        _dialogs.WhileCommitPromptIsShown = async () => await vm.ClosePackageCommand.ExecuteAsync(null);

        await vm.OpenRecentFileCommand.ExecuteAsync(other);

        _dialogs.CommitAnswers.Should().BeEmpty("the other command closed the package while the prompt was open");
        vm.PackagePath.Should().Be(other);
        vm.StatusMessage.Should().StartWith("Loaded 2 resources");
    }

    [Fact]
    public async Task Close_CancelAfterAnotherPackageWasOpened_TheCloseStops_AndSaysWhy()
    {
        // The close stops after Cancel in any case. The status says why the other package is still open.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var other = await CreatePackageFileAsync("other.package");
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel); // the close
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the close of the open
        _dialogs.WhileCommitPromptIsShown = async () => await vm.OpenRecentFileCommand.ExecuteAsync(other);

        await vm.ClosePackageCommand.ExecuteAsync(null);

        _dialogs.CommitAnswers.Should().BeEmpty("the open ran while the prompt was open");
        vm.HasOpenPackage.Should().BeTrue("the close did not close the package that was opened meanwhile");
        vm.PackagePath.Should().Be(other);
        vm.StatusMessage.Should().Be(
            "Another package was opened while the package was being closed, so the close stopped. Try again.");
    }

    // Issue #229 point 8: the commit prompt of a save, answered after another command closed the package or opened
    // another one.

    /// <summary>The status that the test sets at the end of the command that runs while the prompt is open.</summary>
    private const string OtherCommandEnded = "the other command ended";

    [Theory]
    [InlineData(CommitPromptResult.Commit, false, false)]
    [InlineData(CommitPromptResult.Discard, false, false)]
    [InlineData(CommitPromptResult.Cancel, false, false)]
    [InlineData(CommitPromptResult.Commit, true, false)]
    [InlineData(CommitPromptResult.Discard, true, false)]
    [InlineData(CommitPromptResult.Cancel, true, false)]
    [InlineData(CommitPromptResult.Commit, false, true)]
    [InlineData(CommitPromptResult.Discard, false, true)]
    [InlineData(CommitPromptResult.Cancel, false, true)]
    [InlineData(CommitPromptResult.Commit, true, true)]
    [InlineData(CommitPromptResult.Discard, true, true)]
    [InlineData(CommitPromptResult.Cancel, true, true)]
    public async Task Save_ThePackageIsGoneWhenThePromptIsAnswered_NothingIsSaved_AndTheOtherPackageIsLeftAsItIs(
        CommitPromptResult answer, bool saveAs, bool openAnother)
    {
        // Before the fix Discard went on: Save wrote the package that was opened meanwhile, and Save As opened its
        // picker for it. The prompt was not about that package. Commit and Cancel already stopped.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var other = await CreatePackageFileAsync("other.package");
        var otherBefore = await ReadFileSharedAsync(other);
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");
        var savesStarted = 0;
        vm.SaveStartingForTesting = _ =>
        {
            savesStarted++;
            return Task.CompletedTask;
        };

        _dialogs.CommitAnswers.Enqueue(answer); // the save
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the close of the other command
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            if (openAnother) await vm.OpenRecentFileCommand.ExecuteAsync(other);
            else await vm.ClosePackageCommand.ExecuteAsync(null);

            // Set last: the final check of the status also shows that nothing above threw. An exception here would
            // end in the status of the save (RunGuardedAsync), not in the test.
            vm.StatusMessage = OtherCommandEnded;
        };

        await (saveAs ? vm.SaveAsCommand : vm.SaveCommand).ExecuteAsync(null);

        _dialogs.CommitAnswers.Should().BeEmpty("the other command ran while the prompt was open");
        savesStarted.Should().Be(0, "the prompt was about a package that is no longer open");
        _dialogs.SavePathRequests.Should().BeEmpty("Save As must not ask where to save a package it was not asked for");
        vm.StatusMessage.Should().Be(OtherCommandEnded, "the save has nothing true to add");
        vm.HasOpenPackage.Should().Be(openAnother);
        if (openAnother)
        {
            vm.PackagePath.Should().Be(other);
            vm.SelectedResource.Should().BeNull("the save does not load anything in the other package");
            vm.CurrentEditorViewModel.Should().BeNull();
            vm.IsPackageDirty.Should().BeFalse();
            (await ReadFileSharedAsync(other)).Should().Equal(otherBefore);
        }
    }

    // Issue #228 point 2: Save after Discard, with a reload that fails.

    /// <summary>The status after Discard for a save, when the reload fails with "the view cannot be made".</summary>
    private const string NotReloadedAfterDiscard =
        "Not saved. The changes to the resource were discarded, but it could not be loaded again: the view cannot be "
        + "made. Save again to save the package.";

    [Fact]
    public async Task Save_DiscardAndTheReloadFails_TheSaveStops_AndTheStatusSaysWhy()
    {
        // Before the fix the exception left the command and ended in crash.log as an unhandled exception.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");
        var saveStarted = false;
        vm.SaveStartingForTesting = _ =>
        {
            saveStarted = true;
            return Task.CompletedTask;
        };
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            _viewFactoryFailure = new InvalidOperationException("the view cannot be made");
            return Task.CompletedTask;
        };

        await vm.SaveCommand.ExecuteAsync(null);
        _viewFactoryFailure = null;

        saveStarted.Should().BeFalse("the save stops when the reload after Discard fails");
        vm.StatusMessage.Should().Be(NotReloadedAfterDiscard);
        vm.IsResourceDirty.Should().BeFalse("the edits were discarded");
        vm.EditorContent.Should().BeNull("the load emptied the editor area");
        vm.CurrentEditorViewModel.Should().BeNull();
    }

    [Fact]
    public async Task SaveAs_DiscardAndTheReloadFails_TheSaveStops_AndTheStatusSaysWhy()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            _viewFactoryFailure = new InvalidOperationException("the view cannot be made");
            return Task.CompletedTask;
        };

        await vm.SaveAsCommand.ExecuteAsync(null);
        _viewFactoryFailure = null;

        _dialogs.SavePathRequests.Should().BeEmpty("the save stops before its picker");
        vm.StatusMessage.Should().Be(NotReloadedAfterDiscard);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Save_DiscardAndOnlyTheHelperLookupOfTheReloadFails_TheSaveStops_AndTheStatusSaysTheResourceWasLoaded()
    {
        // Before the fix the status said that the resource could not be loaded again, while the editor showed it:
        // only the helper lookup, which runs after the editor is on screen, had failed.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "folder permissions are set with Unix file modes");
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");
        var folder = Path.Combine(_tempDir, "unlistable-helpers");
        Directory.CreateDirectory(folder);
        vm.HelperPrograms = new HelperManager(folder);
        var saveStarted = false;
        vm.SaveStartingForTesting = _ =>
        {
            saveStarted = true;
            return Task.CompletedTask;
        };
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);

        // Search (execute) but no read permission: the folder exists and cannot be listed.
        File.SetUnixFileMode(folder, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            FileSystemTestSetups.SkipUnlessUnlistable(folder);

            await vm.SaveCommand.ExecuteAsync(null);
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        saveStarted.Should().BeFalse("a step of the commit prompt failed, so the save stops");
        vm.StatusMessage.Should().StartWith(
            "Not saved. The changes to the resource were discarded and it was loaded again, but its property grid or "
            + "helpers could not be loaded: ");
        vm.StatusMessage.Should().EndWith(". Save again to save the package.");
        vm.IsResourceDirty.Should().BeFalse("the edits were discarded");
        vm.EditorContent.Should().NotBeNull("the editor of the resource is on screen");
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>()
            .Which.Entries.Single().Value.Should().Be("Hello");
    }

    // The reload after Discard awaits a read, and the window is not blocked during it: another command can open
    // another package then.

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Save_AnotherPackageIsOpenedDuringTheReloadAfterDiscard_NothingIsSaved_AndTheOtherPackageIsLeftAsItIs(
        bool saveAs)
    {
        // Before the fix the reload was out of date and returned with no error, so the commit prompt returned Done:
        // Save wrote the package that was opened during the read, and Save As opened its picker for it.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var other = await CreatePackageFileAsync("other.package");
        var otherBefore = await ReadFileSharedAsync(other);
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");
        var savesStarted = 0;
        vm.SaveStartingForTesting = _ =>
        {
            savesStarted++;
            return Task.CompletedTask;
        };
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        var held = false;
        var openedDuringTheRead = false;
        vm.ResourceReadStartingForTesting = async () =>
        {
            if (held) return;
            held = true;
            await vm.OpenRecentFileCommand.ExecuteAsync(other);

            // Set last: an exception above would end in the status of the save, not in the test.
            openedDuringTheRead = vm.PackagePath == other;
            vm.StatusMessage = OtherCommandEnded;
        };

        await (saveAs ? vm.SaveAsCommand : vm.SaveCommand).ExecuteAsync(null);

        openedDuringTheRead.Should().BeTrue("the other package was opened while the reload read");
        savesStarted.Should().Be(0, "the prompt was about a package that is no longer open");
        _dialogs.SavePathRequests.Should().BeEmpty("Save As must not ask where to save a package it was not asked for");
        vm.StatusMessage.Should().Be(OtherCommandEnded, "the save has nothing true to add");
        vm.PackagePath.Should().Be(other);
        vm.IsPackageDirty.Should().BeFalse();
        vm.SelectedResource.Should().BeNull("the save does not load anything in the other package");
        vm.CurrentEditorViewModel.Should().BeNull();
        (await ReadFileSharedAsync(other)).Should().Equal(otherBefore);
    }

    [Fact]
    public async Task SelectionChange_CancelAfterAReplace_AnotherPackageIsOpenedDuringTheReload_TheStatusOfTheOpenStays()
    {
        // Cancel after the data of the resource was replaced loads the resource again and says that its edits were
        // dropped. Before the fix that text replaced the status of an open that ran during the read of that load:
        // it was about a package that was no longer open.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var other = await CreatePackageFileAsync("other.package");
        await SelectAsync(vm, StblKey);
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.ReplaceFileGate = picker.Task;
        _ops.ReplaceFiles.Enqueue("/replacement.stbl");
        _fileSystem.SetupFile("/replacement.stbl", StringTable("replaced"));
        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        EditStringTable(vm, "edited");

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel); // the selection change
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave); // the close of the open: the replace is unsaved
        var held = false;
        var openedDuringTheRead = false;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            picker.SetResult();
            await replace;
            vm.ResourceReadStartingForTesting = async () =>
            {
                if (held) return;
                held = true;
                await vm.OpenRecentFileCommand.ExecuteAsync(other);

                // Set last: an exception above would end in the status of the selection change, not in the test.
                openedDuringTheRead = vm.PackagePath == other;
                vm.StatusMessage = OtherCommandEnded;
            };
        };

        await SelectAsync(vm, TrimKey);

        openedDuringTheRead.Should().BeTrue("the other package was opened while the load after Cancel read");
        vm.StatusMessage.Should().Be(OtherCommandEnded);
        vm.PackagePath.Should().Be(other);
        vm.SelectedResource.Should().BeNull("the open of the other package cleared the selection");
        vm.CurrentEditorViewModel.Should().BeNull();
    }

    // The branch of a selection change for a batch that started while its prompt was open.

    [Theory]
    [InlineData(CommitPromptResult.Commit)]
    [InlineData(CommitPromptResult.Discard)]
    [InlineData(CommitPromptResult.Cancel)]
    public async Task SelectionChange_ABatchOnAnotherPackageHoldsTheStateWhenThePromptIsAnswered_TheOldRowIsNotSelectedAgain(
        CommitPromptResult answer)
    {
        // The row before the prompt belongs to the package that was closed. Selecting it again would show a row that
        // is not in the open package, and a later load would read its entry from the wrong package. The answer is
        // about a package that is no longer open, so the selection change adds no status either: before the fix it
        // said that the batch refused the answer ("... Wait, or press Stop."), but waiting would never carry it out.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var other = await CreatePackageFileAsync("other.package");
        var source = await CreatePackageFileAsync("source.package");
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");

        var batchDialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.Packages.Enqueue([source]);
        _ops.WhileImportBatchIsShown = () => batchDialog.Task;
        _ops.OnImportBatch = _ => false;
        _dialogs.CommitAnswers.Enqueue(answer); // the selection change
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the close of the open
        Task? merge = null;
        var batchHoldsTheState = false;
        string? statusOfTheOtherCommands = null;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await vm.OpenRecentFileCommand.ExecuteAsync(other);
            merge = vm.MergePackagesCommand.ExecuteAsync(null);

            // Set last: an exception above would end in the status of the selection change, not in the test.
            batchHoldsTheState = vm.PackagePath == other && vm.IsBusy;
            statusOfTheOtherCommands = vm.StatusMessage;
        };

        await SelectAsync(vm, TrimKey);
        var status = vm.StatusMessage;
        var selected = vm.SelectedResource;
        batchDialog.SetResult();
        await merge!;

        batchHoldsTheState.Should().BeTrue("the batch on the other package held the state when the prompt was answered");
        status.Should().Be(statusOfTheOtherCommands, "the answer is about a package that is no longer open");
        selected.Should().BeNull("the open of the other package cleared the selection, and the row before is not in it");
        vm.PackagePath.Should().Be(other);
        vm.CurrentEditorViewModel.Should().BeNull();
    }

    [Theory]
    [InlineData(CommitPromptResult.Commit)]
    [InlineData(CommitPromptResult.Discard)]
    [InlineData(CommitPromptResult.Cancel)]
    public async Task SelectionChange_SaveAsThenABatchRunWhileThePromptIsOpen_NoRowOfTheOldListIsSelected(
        CommitPromptResult answer)
    {
        // Save As keeps the session of the package and builds the list again with new rows. Before the fix the
        // branch for a batch that holds the state selected the old row of the loaded resource again: a row that is
        // not in the list, whose entry belongs to the package object from before the Save As.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var source = await CreatePackageFileAsync("source.package");
        var savedPath = Path.Combine(_tempDir, "saved.package");
        await SelectAsync(vm, StblKey);
        var oldRows = vm.Resources.ToList();
        EditStringTable(vm, "edited");

        var batchDialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.Packages.Enqueue([source]);
        _ops.WhileImportBatchIsShown = () => batchDialog.Task;
        _ops.OnImportBatch = _ => false;
        _dialogs.CommitAnswers.Enqueue(answer); // the selection change
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // Save As
        _dialogs.SavePaths.Enqueue(savedPath);
        Task? merge = null;
        var batchHoldsTheState = false;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await vm.SaveAsCommand.ExecuteAsync(null);
            merge = vm.MergePackagesCommand.ExecuteAsync(null);

            // Set last: an exception above would end in the status of the selection change, not in the test.
            batchHoldsTheState = vm.PackagePath == savedPath && vm.IsBusy;
        };

        await SelectAsync(vm, TrimKey);
        var selected = vm.SelectedResource;
        var details = (vm.SelectedResourceKey, vm.SelectedResourceInfo);
        batchDialog.SetResult();
        await merge!;

        batchHoldsTheState.Should().BeTrue("the batch held the state when the prompt was answered");
        oldRows.Should().NotContain(selected!, "no row of the list from before the Save As is selected");
        selected.Should().BeNull("nothing is loaded, so nothing is selected: the selection and the editor agree");
        details.Should().Be((string.Empty, string.Empty));
        vm.CurrentEditorViewModel.Should().BeNull();
    }

    [Theory]
    [InlineData(CommitPromptResult.Commit)]
    [InlineData(CommitPromptResult.Discard)]
    [InlineData(CommitPromptResult.Cancel)]
    public async Task SelectionChange_AReplaceThenABatchRunWhileThePromptIsOpen_NothingIsSelectedAndTheDetailsAreEmpty(
        CommitPromptResult answer)
    {
        // A replace of the loaded resource while the prompt is open empties the editor area and leaves the details
        // pane on that resource (EndOutsideChangeAsync): the selection change sets it when the prompt is answered.
        // A batch then holds the state, so the selection change loads nothing. It selects nothing, and it must also
        // empty the details pane, or the pane names a resource that is neither selected nor loaded. Save As empties
        // the details itself, so only a replace shows this.
        var path = await CreatePackageFileAsync();
        var source = await CreatePackageFileAsync("source.package");
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        var replacedRow = vm.SelectedResource!;
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.ReplaceFileGate = picker.Task;
        _ops.ReplaceFiles.Enqueue("/replacement.stbl");
        _fileSystem.SetupFile("/replacement.stbl", StringTable("replaced"));
        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        EditStringTable(vm, "edited");

        var batchDialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.Packages.Enqueue([source]);
        _ops.WhileImportBatchIsShown = () => batchDialog.Task;
        _ops.OnImportBatch = _ => false;
        _dialogs.CommitAnswers.Enqueue(answer);
        Task? merge = null;
        var detailsStayedOnTheReplacedResource = false;
        var batchHoldsTheState = false;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            picker.SetResult();
            await replace.WaitAsync(TimeSpan.FromSeconds(30));
            var editorEmptied = vm.CurrentEditorViewModel == null;
            var detailsOnReplaced = vm.SelectedResourceKey == replacedRow.DisplayKey;
            merge = vm.MergePackagesCommand.ExecuteAsync(null);

            // Set last: an exception above would end in the status of the selection change, not in the test.
            detailsStayedOnTheReplacedResource = editorEmptied && detailsOnReplaced;
            batchHoldsTheState = vm.IsBusy;
        };

        await SelectAsync(vm, TrimKey);
        var selected = vm.SelectedResource;
        var details = (vm.SelectedResourceKey, vm.SelectedResourceTypeName, vm.SelectedResourceInfo);
        batchDialog.SetResult();
        await merge!.WaitAsync(TimeSpan.FromSeconds(30));

        detailsStayedOnTheReplacedResource.Should().BeTrue(
            "the replace emptied the editor area and left the details pane on the replaced resource");
        batchHoldsTheState.Should().BeTrue("the batch held the state when the prompt was answered");
        selected.Should().BeNull("nothing is loaded, so nothing is selected: the selection and the editor agree");
        details.Should().Be((string.Empty, string.Empty, string.Empty),
            "the details pane must not name a resource that is neither selected nor loaded");
        vm.CurrentEditorViewModel.Should().BeNull();
    }
}
