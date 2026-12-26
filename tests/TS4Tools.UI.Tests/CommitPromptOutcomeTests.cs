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
    private static readonly ResourceKey SecondStblKey = new(0x220557DA, 0, 0x2222);

    /// <summary>A version of the platform trim that has no known layout: its wrapper refuses to write it.</summary>
    private const string UnwritableVersion = "0x00000006";

    private const string EditsEndedWhilePromptOpen =
        "Nothing committed: the changes were already committed or dropped while the prompt was open";

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-commit-outcome-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly List<MainWindowViewModel> _viewModels = [];

    /// <summary>When set, the view factory throws, so a load of the resource details fails.</summary>
    private Exception? _viewFactoryFailure;

    /// <summary>
    /// When set, the view factory throws for the property grid only. The grid is built after the editor is on
    /// screen, so only the last steps of a load fail.
    /// </summary>
    private Exception? _propertyGridViewFailure;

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

    /// <summary>
    /// A package file with a platform trim (edited through the property grid) and a string table, and a second string
    /// table if <paramref name="withSecondStringTable"/> is set.
    /// </summary>
    private async Task<string> CreatePackageFileAsync(string name = "test.package", bool withSecondStringTable = false)
    {
        var path = Path.Combine(_tempDir, name);
        await using var package = DbpfPackage.CreateNew();
        package.AddResource(TrimKey, new PlatformTrimResource(TrimKey, ReadOnlyMemory<byte>.Empty).Data);
        package.AddResource(StblKey, StringTable("Hello"));
        if (withSecondStringTable) package.AddResource(SecondStblKey, StringTable("Second"));
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    private MainWindowViewModel CreateViewModel()
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs,
            model => _viewFactoryFailure is { } failure ? throw failure
                : model is PropertyGridViewModel && _propertyGridViewFailure is { } gridFailure ? throw gridFailure
                : new Border { DataContext = model })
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

    /// <summary>
    /// The commit prompt that an import opens when it selects the resource it added is not a step of the import: the
    /// import does not wait for it (HandleSelectedResourceChangedAsync). So the prompt does not mark the import as
    /// waiting for an answer, although the import still holds the busy state when the prompt opens (issue #319).
    /// Before the fix the flow of the holder flowed into the task of the selection change that nobody waits for.
    /// </summary>
    [Fact]
    public async Task ImportSelectsItsResource_TheCommitPromptOfTheSelection_DoesNotMarkTheImportAsWaiting()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");
        var added = new ResourceKey(0x00B2D882, 0, 0x9999);
        var file = "/single/" + Tgin.From(added).ToFileName();
        _fileSystem.SetupFile(file, [1, 2, 3]);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        (bool Busy, bool Awaiting, bool CanStop, bool StopShown)? atThePrompt = null;
        _dialogs.OnEachCall = call =>
        {
            if (call == nameof(IDialogService.AskCommitChangesAsync))
            {
                atThePrompt = (vm.IsBusy, vm.IsBusyAwaitingAnswer, vm.CanStopBusy, vm.IsStopBusyShown);
            }
        };

        await vm.ImportSingleFileAsync(file, "test");
        await vm.PendingSelectionTask;

        // A single import has no Stop after its read, and its Stop button shows (disabled) as for any work.
        atThePrompt.Should().Be((true, false, false, true), "the import holds the state and does not wait for the prompt");
        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.IsBusy.Should().BeFalse();
        vm.SelectedResource!.Key.Should().Be(added);
    }

    // Issue #229 point 2: Discard at the commit prompt of a close that then stops. Legacy clears the selection before
    // it asks to save. The port empties the editor area and keeps the selection, and it loads the selected resource
    // again only if the close stops. The close does not wait for that load.

    /// <summary>The status of a stopped close whose load of the resource failed with "the view cannot be made".</summary>
    private const string NotLoadedAgain = "The resource could not be loaded again: the view cannot be made. "
        + "Select another resource, then select this one again to load it.";

    /// <summary>Commits "committed" to the string table, then edits it to "discarded" and leaves that uncommitted.</summary>
    private static async Task CommitThenEditAsync(MainWindowViewModel vm)
    {
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "committed");
        vm.CommitCommand.Execute(null);
        vm.IsPackageDirty.Should().BeTrue();
        EditStringTable(vm, "discarded");
    }

    /// <summary>Counts the reads of resource data that the view model starts from now on.</summary>
    private static Func<int> CountReads(MainWindowViewModel vm)
    {
        var reads = 0;
        vm.ResourceReadStartingForTesting = () =>
        {
            reads++;
            return Task.CompletedTask;
        };
        return () => reads;
    }

    /// <summary>The row is selected, and the editor shows the data that the package holds, with no edits.</summary>
    private static void TheRowIsLoadedWithThePackageData(MainWindowViewModel vm, ResourceItemViewModel row)
    {
        vm.HasOpenPackage.Should().BeTrue();
        vm.SelectedResource.Should().BeSameAs(row, "the user keeps their place");
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>()
            .Which.Entries.Single().Value.Should().Be("committed", "the editor shows the data that the package holds");
        vm.EditorContent.Should().NotBeNull();
        vm.IsResourceDirty.Should().BeFalse();
        vm.SelectedResourceKey.Should().Be(row.DisplayKey);
        vm.SelectedResourceTypeName.Should().Be(row.TypeName);
        vm.SelectedResourceInfo.Should().Contain("Instance: 0x0000000000001111");
    }

    [Fact]
    public async Task Close_DiscardThenCancelAtTheSavePrompt_TheRowStaysSelected_AndTheEditorShowsThePackageData()
    {
        // Before #229 the editor still showed the discarded edits, marked as not changed, and a later commit wrote
        // them. Then the close cleared the selection, as legacy does, and the user lost their place. Now the row
        // stays selected, and the close that stops loads it again.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await CommitThenEditAsync(vm);
        var row = vm.SelectedResource!;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);

        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.SavePromptCount.Should().Be(1);
        vm.HasOpenPackage.Should().BeTrue("Cancel at the save prompt stops the close");
        TheRowIsLoadedWithThePackageData(vm, row);
        vm.IsPackageDirty.Should().BeTrue("the committed change is still unsaved");

        // A commit and a save write the committed change, not the discarded one.
        vm.CommitCommand.Execute(null);
        await vm.SaveCommand.ExecuteAsync(null);
        (await ReadFromFileAsync(path, StblKey)).Should().Equal(StringTable("committed"));
    }

    [Fact]
    public async Task Close_Discard_NoUnsavedChanges_ThePackageCloses_AndNothingIsRead()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "discarded");
        var reads = CountReads(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);

        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.SavePromptCount.Should().Be(0, "the package has no unsaved changes");
        reads().Should().Be(0, "a close that goes on loads nothing");
        vm.HasOpenPackage.Should().BeFalse();
        vm.SelectedResource.Should().BeNull();
        vm.CurrentEditorViewModel.Should().BeNull();
        vm.StatusMessage.Should().Be("Ready");
    }

    [Fact]
    public async Task Close_DiscardThenDontSave_NothingIsReadBeforeTheSavePromptOrAfterIt()
    {
        // Before the fix Discard loaded the resource again before the save prompt, and the close then threw the
        // load away. While the save prompt is open, the editor area is empty and the row stays selected: the
        // details pane shows its type and key, as during a load.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await CommitThenEditAsync(vm);
        var row = vm.SelectedResource!;
        var reads = CountReads(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        var readsBeforeTheSavePrompt = -1;
        var stateAtTheSavePrompt = false;
        _dialogs.WhileSavePromptIsShown = () =>
        {
            var editorEmpty = vm.CurrentEditorViewModel == null && vm.EditorContent == null
                && vm.PropertyGridContent == null && !vm.IsResourceDirty;
            var details = vm.SelectedResourceKey == row.DisplayKey && vm.SelectedResourceTypeName == row.TypeName
                && vm.SelectedResourceInfo.Length == 0;

            // Set last: an exception above would end in the status of the close, not in the test.
            stateAtTheSavePrompt = editorEmpty && details && ReferenceEquals(vm.SelectedResource, row);
            readsBeforeTheSavePrompt = reads();
            return Task.CompletedTask;
        };

        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        readsBeforeTheSavePrompt.Should().Be(0, "Discard for a close reads nothing");
        stateAtTheSavePrompt.Should().BeTrue(
            "the editor area is empty, and the row stays selected with its type and key in the details pane");
        reads().Should().Be(0, "a close that goes on loads nothing");
        vm.HasOpenPackage.Should().BeFalse();
    }

    [Fact]
    public async Task Close_Discard_TheCloseHasNoAwaitAfterTheAnswer()
    {
        // Before the fix the close awaited the read of a reload between Discard and its end. During that read the
        // user could select another row and edit it, and the close of a package with no unsaved changes then closed
        // it with those edits. The prompt of the fake dialog service answers at once, so a close with no await after
        // the answer is complete when the call returns. The read is held for ever: a close that read would not be.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "discarded");
        var neverReleased = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = 0;
        vm.ResourceReadStartingForTesting = () =>
        {
            reads++;
            return neverReleased.Task;
        };
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);

        var close = vm.ConfirmClosePackageAsync();
        var completedAtOnce = close.IsCompleted;
        neverReleased.SetResult();

        completedAtOnce.Should().BeTrue("nothing awaits between the answer Discard and the end of the close");
        (await close).Should().BeTrue();
        reads.Should().Be(0);
    }

    /// <summary>The callers of the close of the package that a test of a stopped close runs.</summary>
    public enum CloseCaller
    {
        ConfirmClose,
        WindowClose,
        OpenRecent,
    }

    [Theory]
    [InlineData(CloseCaller.ConfirmClose)]
    [InlineData(CloseCaller.WindowClose)]
    [InlineData(CloseCaller.OpenRecent)]
    public async Task Close_DiscardThenCancel_TheCloseDoesNotWaitForTheLoad_AndTheLoadShowsTheRowAfterIt(
        CloseCaller caller)
    {
        // The window close is blocked until the close returns (MainWindow.OnWindowClosing). A read that does not
        // return, for example on a stalled network share, must not keep it blocked.
        var path = await CreatePackageFileAsync();
        var other = await CreatePackageFileAsync("other.package");
        var vm = await OpenAsync(path);
        await CommitThenEditAsync(vm);
        var row = vm.SelectedResource!;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = 0;
        vm.ResourceReadStartingForTesting = () =>
        {
            reads++;
            return gate.Task;
        };
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);

        var closes = caller switch
        {
            CloseCaller.ConfirmClose => await vm.ConfirmClosePackageAsync().WaitAsync(TimeSpan.FromSeconds(30)),
            CloseCaller.WindowClose => await vm.PrepareWindowCloseAsync().WaitAsync(TimeSpan.FromSeconds(30)),
            _ => await OpenRecentAsync(vm, other),
        };
        var readsWhileHeld = reads;
        var editorWhileHeld = vm.CurrentEditorViewModel;
        gate.SetResult();
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        closes.Should().BeFalse("Cancel at the save prompt stops the close");
        vm.PackagePath.Should().Be(path);
        readsWhileHeld.Should().Be(1, "the close that stopped started the load and returned while its read was held");
        editorWhileHeld.Should().BeNull("the discarded edits are not on screen");
        TheRowIsLoadedWithThePackageData(vm, row);
    }

    /// <summary>Runs Open Recent, and returns true if it opened <paramref name="path"/>.</summary>
    private static async Task<bool> OpenRecentAsync(MainWindowViewModel vm, string path)
    {
        await vm.OpenRecentFileCommand.ExecuteAsync(path).WaitAsync(TimeSpan.FromSeconds(30));
        return vm.PackagePath == path;
    }

    [Fact]
    public async Task Close_DiscardThenCancel_TheLoadFails_TheRowStaysSelected_AndTheStatusSaysWhy()
    {
        // Cancel sets no status, so only the failure of the load shows.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await CommitThenEditAsync(vm);
        var row = vm.SelectedResource!;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);
        _dialogs.WhileSavePromptIsShown = () =>
        {
            _viewFactoryFailure = new InvalidOperationException("the view cannot be made");
            return Task.CompletedTask;
        };

        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));
        _viewFactoryFailure = null;

        vm.HasOpenPackage.Should().BeTrue("Cancel at the save prompt stops the close");
        vm.StatusMessage.Should().Be(NotLoadedAgain);
        vm.SelectedResource.Should().BeSameAs(row);
        vm.IsResourceDirty.Should().BeFalse("the edits were discarded");
        vm.CurrentEditorViewModel.Should().BeNull("no discarded edits stay on screen");
        vm.EditorContent.Should().BeNull("the load emptied the editor area");
        vm.PropertyGridContent.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Close_DiscardThenASaveThatFails_TheStatusOfTheSaveStays_AndAFailedLoadIsAddedToIt(bool loadFails)
    {
        // The status of the save says why the close stopped. A failed load must not hide it. The message of the save
        // error ends with a period, and the joined text must not get a second one.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await CommitThenEditAsync(vm);
        var row = vm.SelectedResource!;
        vm.SaveStartingForTesting = _ => throw new IOException("simulated failure.");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        if (loadFails)
        {
            _dialogs.WhileSavePromptIsShown = () =>
            {
                _viewFactoryFailure = new InvalidOperationException("the view cannot be made");
                return Task.CompletedTask;
            };
        }

        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));
        _viewFactoryFailure = null;

        vm.HasOpenPackage.Should().BeTrue("the save failed, so the close stopped");
        vm.SelectedResource.Should().BeSameAs(row);
        if (loadFails)
        {
            vm.StatusMessage.Should().Be("Save error: simulated failure. " + NotLoadedAgain);
            vm.CurrentEditorViewModel.Should().BeNull();
        }
        else
        {
            vm.StatusMessage.Should().Be("Save error: simulated failure.");
            TheRowIsLoadedWithThePackageData(vm, row);
        }
    }

    [Fact]
    public async Task Close_DiscardThenCancel_OnlyThePropertyGridOfTheLoadFails_TheStatusSaysTheResourceWasLoaded()
    {
        // The property grid is built after the editor is on screen, so its failure leaves the editor. This runs on
        // every OS, unlike a Helpers folder that cannot be listed.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await CommitThenEditAsync(vm);
        var row = vm.SelectedResource!;
        vm.TogglePropertyGridCommand.Execute(null);
        vm.ShowPropertyGrid.Should().BeTrue();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);
        _dialogs.WhileSavePromptIsShown = () =>
        {
            _propertyGridViewFailure = new InvalidOperationException("the grid cannot be made");
            return Task.CompletedTask;
        };

        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));
        _propertyGridViewFailure = null;

        vm.StatusMessage.Should().Be(
            "The resource was loaded again, but its property grid or helpers could not be loaded: the grid cannot be made");
        TheRowIsLoadedWithThePackageData(vm, row);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Close_ThePackageIsClosedOrAnotherIsOpenedDuringTheSavePromptAfterDiscard_NoLoadStarts(
        bool openAnother)
    {
        // The row selected at the Discard belongs to the package of the close. Nothing of it may be loaded once that
        // package is gone, and nothing of the other package is touched.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var other = await CreatePackageFileAsync("other.package");
        var otherBefore = await ReadFileSharedAsync(other);
        await CommitThenEditAsync(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel); // the close
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave); // the command that runs while its save prompt is open
        var reads = CountReads(vm);
        var otherCommandRan = false;
        _dialogs.WhileSavePromptIsShown = async () =>
        {
            if (openAnother) await vm.OpenRecentFileCommand.ExecuteAsync(other);
            else await vm.ClosePackageCommand.ExecuteAsync(null);

            // Set last: an exception above would end in the status of the close, not in the test.
            otherCommandRan = openAnother ? vm.PackagePath == other : !vm.HasOpenPackage;
        };

        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        otherCommandRan.Should().BeTrue();
        reads().Should().Be(0, "no load starts for the row of a package that is gone");
        vm.SelectedResource.Should().BeNull();
        vm.CurrentEditorViewModel.Should().BeNull();
        vm.HasOpenPackage.Should().Be(openAnother);
        if (openAnother)
        {
            vm.PackagePath.Should().Be(other);
            vm.StatusMessage.Should().Be(
                "Another package was opened while the package was being closed, so the close stopped. Try again.");
            vm.IsPackageDirty.Should().BeFalse();
            (await ReadFileSharedAsync(other)).Should().Equal(otherBefore);
        }
    }

    [Fact]
    public async Task Close_ABatchHoldsTheStateWhenTheCloseStopsAfterDiscard_NothingIsLoadedOrSelected()
    {
        // No resource is loaded while an operation holds the busy state. A selected row with no editor would be
        // worse than no selection: selecting the same row again does not load it. So the close leaves the legacy
        // state: no selection and empty details.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var source = await CreatePackageFileAsync("source.package");
        await CommitThenEditAsync(vm);

        var batchDialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.Packages.Enqueue([source]);
        _ops.WhileImportBatchIsShown = () => batchDialog.Task;
        _ops.OnImportBatch = _ => false;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        var reads = CountReads(vm);
        Task? merge = null;
        var batchHoldsTheState = false;
        _dialogs.WhileSavePromptIsShown = () =>
        {
            merge = vm.MergePackagesCommand.ExecuteAsync(null);

            // Set last: an exception above would end in the status of the close, not in the test.
            batchHoldsTheState = vm.IsBusy;
            return Task.CompletedTask;
        };

        await vm.ClosePackageCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));
        var status = vm.StatusMessage;
        var stillOpen = vm.HasOpenPackage;
        var selected = vm.SelectedResource;
        var details = (vm.SelectedResourceKey, vm.SelectedResourceTypeName, vm.SelectedResourceInfo);
        var editor = vm.CurrentEditorViewModel;
        var readsBeforeTheBatchEnded = reads();
        batchDialog.SetResult();
        await merge!.WaitAsync(TimeSpan.FromSeconds(30));

        batchHoldsTheState.Should().BeTrue("the batch took the state while the save prompt was open");
        stillOpen.Should().BeTrue("the package is not closed under a batch");
        status.Should().EndWith(". Answer the open dialog first.",
            "the busy check after the save prompt refused the close; the batch waits in its dialog (issue #319)");
        readsBeforeTheBatchEnded.Should().Be(0, "nothing is loaded while the batch holds the state");
        selected.Should().BeNull();
        details.Should().Be((string.Empty, string.Empty, string.Empty));
        editor.Should().BeNull();
        vm.IsResourceDirty.Should().BeFalse("the edits were discarded");
    }

    [Fact]
    public async Task Close_StopsWithNoDiscard_DoesNotLoadARowWhoseLoadFailedEarlier()
    {
        // The close has no edits to ask about, so it has no Discard, and it stops. The selected row is not loaded,
        // because its load failed earlier: a close must not retry that load, which would replace the status with a
        // second load error.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "committed");
        vm.CommitCommand.Execute(null);
        _viewFactoryFailure = new InvalidOperationException("the view cannot be made");
        await SelectAsync(vm, TrimKey);
        _viewFactoryFailure = null;
        var statusOfTheFailedLoad = vm.StatusMessage;
        statusOfTheFailedLoad.Should().Be("Error loading resource: the view cannot be made");
        var row = vm.SelectedResource!;
        vm.CurrentEditorViewModel.Should().BeNull();
        var reads = CountReads(vm);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);

        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.CommitPrompts.Should().BeEmpty("the close had no edits to ask about");
        vm.HasOpenPackage.Should().BeTrue();
        reads().Should().Be(0, "the close had no Discard, so it loads nothing");
        vm.SelectedResource.Should().BeSameAs(row);
        vm.CurrentEditorViewModel.Should().BeNull();
        vm.StatusMessage.Should().Be(statusOfTheFailedLoad);
    }

    [Fact]
    public async Task Close_DiscardThenTheSameRowIsLoadedAgainAndThatLoadFails_CancelStartsNoSecondLoad()
    {
        // While the save prompt is open, the user selects another row and then the first row again, and that load
        // fails. The same row is selected again and nothing is loaded, as after the Discard: only the load version
        // tells that a newer load owns the editor area. A second load would replace the status of the failed load.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await CommitThenEditAsync(vm);
        var row = vm.SelectedResource!;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);
        var reads = CountReads(vm);
        var readsWhileThePromptWasOpen = -1;
        string? statusOfTheFailedLoad = null;
        var sameRowSelectedAndNotLoaded = false;
        _dialogs.WhileSavePromptIsShown = async () =>
        {
            await SelectAsync(vm, TrimKey);
            _viewFactoryFailure = new InvalidOperationException("the view cannot be made");
            await SelectAsync(vm, StblKey);
            _viewFactoryFailure = null;

            // Set last: an exception above would end in the status of the close, not in the test.
            statusOfTheFailedLoad = vm.StatusMessage;
            readsWhileThePromptWasOpen = reads();
            sameRowSelectedAndNotLoaded = ReferenceEquals(vm.SelectedResource, row)
                && vm.CurrentEditorViewModel == null && vm.CurrentResourceWrapper == null;
        };

        await vm.ClosePackageCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        vm.HasOpenPackage.Should().BeTrue("Cancel at the save prompt stops the close");
        statusOfTheFailedLoad.Should().Be("Error loading resource: the view cannot be made");
        sameRowSelectedAndNotLoaded.Should().BeTrue();
        readsWhileThePromptWasOpen.Should().Be(2, "the user loaded the trim, then the string table");
        reads().Should().Be(2, "the close that stopped starts no second load");
        vm.StatusMessage.Should().Be(statusOfTheFailedLoad);
        vm.SelectedResource.Should().BeSameAs(row);
        vm.CurrentEditorViewModel.Should().BeNull();
    }

    [Fact]
    public async Task WindowClose_DiscardThenThePackageChangesWhileTheSettingsAreSaved_TheRowIsLoadedAgain()
    {
        // The close of the package said yes ("Don't save"), and then the close of the window stopped because a change
        // was applied while the settings were saved. Before the fix the record of the Discard was lost with the yes:
        // the row stayed selected with an empty editor, and selecting it again did not load it.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await CommitThenEditAsync(vm);
        var row = vm.SelectedResource!;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        var changedDuringTheSettingsSave = false;
        vm.SaveSettingsAsync = () =>
        {
            // A real command that changes the package with no await: it marks the selected row compressed.
            vm.ToggleCompressedCommand.Execute(null);
            changedDuringTheSettingsSave = vm.StatusMessage == "Marked compressed";
            return Task.CompletedTask;
        };

        var closes = await vm.PrepareWindowCloseAsync().WaitAsync(TimeSpan.FromSeconds(30));
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        changedDuringTheSettingsSave.Should().BeTrue();
        closes.Should().BeFalse("the change is not saved");
        vm.StatusMessage.Should().Be(
            "The package changed while it was being closed. Try again: the new changes are not saved.");
        TheRowIsLoadedWithThePackageData(vm, row);
    }

    [Fact]
    public async Task WindowClose_DiscardThenAnOperationHoldsTheStateAfterTheSettingsSave_NothingIsSelected()
    {
        // As above, but an operation takes the busy state while the settings are saved. No resource is loaded under
        // the busy state, so the window close leaves the legacy state: no selection and empty details.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var source = await CreatePackageFileAsync("source.package");
        await CommitThenEditAsync(vm);
        var batchDialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.Packages.Enqueue([source]);
        _ops.WhileImportBatchIsShown = () => batchDialog.Task;
        _ops.OnImportBatch = _ => false;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        var reads = CountReads(vm);
        Task? merge = null;
        var batchHoldsTheState = false;
        vm.SaveSettingsAsync = () =>
        {
            merge = vm.MergePackagesCommand.ExecuteAsync(null);
            batchHoldsTheState = vm.IsBusy;
            return Task.CompletedTask;
        };

        bool closes;
        string status;
        ResourceItemViewModel? selected;
        (string, string, string) details;
        object? editor;
        int readsBeforeTheBatchEnded;
        try
        {
            closes = await vm.PrepareWindowCloseAsync().WaitAsync(TimeSpan.FromSeconds(30));
            await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));
            status = vm.StatusMessage;
            selected = vm.SelectedResource;
            details = (vm.SelectedResourceKey, vm.SelectedResourceTypeName, vm.SelectedResourceInfo);
            editor = vm.CurrentEditorViewModel;
            readsBeforeTheBatchEnded = reads();
        }
        finally
        {
            batchDialog.TrySetResult();
            if (merge != null) await merge.WaitAsync(TimeSpan.FromSeconds(30));
        }

        batchHoldsTheState.Should().BeTrue("the batch took the state while the settings were saved");
        closes.Should().BeFalse("the window is not closed under a batch");
        vm.HasOpenPackage.Should().BeTrue();
        // The batch waits for an answer in its dialog: no Stop to name (issue #319).
        status.Should().EndWith(
            ". Answer the open dialog first. If you cannot find or answer it, close the window again in 10 seconds to exit.");
        readsBeforeTheBatchEnded.Should().Be(0, "nothing is loaded while the batch holds the state");
        selected.Should().BeNull();
        details.Should().Be((string.Empty, string.Empty, string.Empty));
        editor.Should().BeNull();
        vm.IsResourceDirty.Should().BeFalse("the edits were discarded");
    }

    [Fact]
    public async Task Close_ACommandSetsAStatusDuringTheLoadOfAStoppedClose_AFailedLoadKeepsThatStatus()
    {
        // The save of the close fails, so the close stops with "Save error: ...", and its load starts. During the read
        // a real command (Mark compressed) sets a newer status. Before the fix the failed load wrote the old text of
        // the stop over it, so the user read "Save error" after a command that worked.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await CommitThenEditAsync(vm);
        vm.SaveStartingForTesting = _ => throw new IOException("simulated failure.");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.ResourceReadStartingForTesting = () =>
        {
            readStarted.TrySetResult();
            return gate.Task;
        };

        string statusOfTheStop;
        string statusOfTheCommand;
        try
        {
            await vm.ClosePackageCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));
            await readStarted.Task.WaitAsync(TimeSpan.FromSeconds(30));
            statusOfTheStop = vm.StatusMessage;
            vm.ToggleCompressedCommand.Execute(null);
            statusOfTheCommand = vm.StatusMessage;
            _viewFactoryFailure = new InvalidOperationException("the view cannot be made");
        }
        finally
        {
            gate.TrySetResult();
        }
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));
        _viewFactoryFailure = null;

        statusOfTheStop.Should().Be("Save error: simulated failure.");
        statusOfTheCommand.Should().Be("Marked compressed");
        vm.StatusMessage.Should().Be("Marked compressed. " + NotLoadedAgain);
    }

    [Theory]
    [InlineData(CommitPromptResult.Commit)]
    [InlineData(CommitPromptResult.Discard)]
    [InlineData(CommitPromptResult.Cancel)]
    public async Task SelectionChange_ACloseWithDiscardStopsWhileThePromptIsOpen_EachAnswerEndsWithTheSelectedRowLoaded(
        CommitPromptResult answer)
    {
        // The selection-change prompt asks about the string table, and the trim is the target. A close that runs
        // while the prompt is open asks about the same edits: Discard empties the editor area, and the close stops.
        // The close then loads the selected row, the trim, while the prompt is open. The answer of the selection
        // change finds its edits gone, and loads the trim again, or the string table after Cancel. That is one extra
        // read. No answer may write the discarded edits, and the list and the editor must agree.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await CommitThenEditAsync(vm);
        var stblRow = vm.SelectedResource!;
        _dialogs.CommitAnswers.Enqueue(answer); // the selection change
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the close
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel); // the close
        var reads = CountReads(vm);
        var readsWhileThePromptWasOpen = -1;
        var closeStopped = false;
        var trimLoadedWhileThePromptWasOpen = false;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await vm.ClosePackageCommand.ExecuteAsync(null);
            var stopped = vm.HasOpenPackage && !vm.IsResourceDirty;
            await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

            // Set last: an exception above would end in the status of the selection change, not in the test.
            readsWhileThePromptWasOpen = reads();
            trimLoadedWhileThePromptWasOpen = vm.SelectedResource?.Key == TrimKey
                && vm.CurrentResourceWrapper is PlatformTrimResource;
            closeStopped = stopped;
        };

        vm.SelectedResource = vm.Resources.First(r => r.Key == TrimKey);
        await vm.PendingSelectionTask.WaitAsync(TimeSpan.FromSeconds(30));
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        closeStopped.Should().BeTrue("the close stopped after its Discard");
        trimLoadedWhileThePromptWasOpen.Should().BeTrue("the close that stopped loaded the selected row");
        readsWhileThePromptWasOpen.Should().Be(1, "the close that stopped loaded the selected row");
        reads().Should().Be(2, "the selection change loads a row after the answer too");
        vm.IsResourceDirty.Should().BeFalse();
        if (answer == CommitPromptResult.Cancel)
        {
            vm.SelectedResource.Should().BeSameAs(stblRow, "Cancel goes back to the row before");
            vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>()
                .Which.Entries.Single().Value.Should().Be("committed");
        }
        else
        {
            vm.SelectedResource!.Key.Should().Be(TrimKey);
            vm.CurrentResourceWrapper.Should().BeOfType<PlatformTrimResource>();
            await SelectAsync(vm, StblKey);
            vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>()
                .Which.Entries.Single().Value.Should().Be("committed", "the discarded edits were not committed");
        }
    }

    [Theory]
    [InlineData(CommitPromptResult.Commit)]
    [InlineData(CommitPromptResult.Discard)]
    public async Task SelectionChange_TwoPromptsAndACloseThatStopsAfterDiscard_TheRowSelectedAgainIsLoaded(
        CommitPromptResult answer)
    {
        // The string table is loaded with edits. The user selects the trim (prompt 1). While prompt 1 is open, the
        // user selects the second string table (prompt 2) and cancels it, so the first string table is selected
        // again. Then a close asks about the same edits: Discard empties the editor area, and Cancel at the save
        // prompt stops the close. Prompt 1 is then answered. Its target, the trim, is no longer selected, so it loads
        // nothing. Before the fix the close loaded nothing while prompt 1 was open, so the string table stayed
        // selected with an empty editor, and selecting it again did not load it.
        var vm = await OpenAsync(await CreatePackageFileAsync(withSecondStringTable: true));
        await CommitThenEditAsync(vm);
        var stblRow = vm.SelectedResource!;
        _dialogs.CommitAnswers.Enqueue(answer); // prompt 1: the selection of the trim
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel); // prompt 2: the selection of the second table
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the close
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel); // the close
        var stateBeforeTheAnswer = false;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            vm.SelectedResource = vm.Resources.First(r => r.Key == SecondStblKey);
            await vm.PendingSelectionTask.WaitAsync(TimeSpan.FromSeconds(30));
            var backAtTheRowBefore = ReferenceEquals(vm.SelectedResource, stblRow) && vm.IsResourceDirty;
            await vm.ClosePackageCommand.ExecuteAsync(null);

            // Set last: an exception above would end in the status of the selection change, not in the test.
            stateBeforeTheAnswer = backAtTheRowBefore && vm.HasOpenPackage && !vm.IsResourceDirty
                && _dialogs.CommitPrompts.Count == 3 && _dialogs.SavePromptCount == 1;
        };

        vm.SelectedResource = vm.Resources.First(r => r.Key == TrimKey);
        await vm.PendingSelectionTask.WaitAsync(TimeSpan.FromSeconds(30));
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        stateBeforeTheAnswer.Should().BeTrue(
            "prompt 2 was cancelled, and the close stopped after its Discard, before prompt 1 was answered");
        TheRowIsLoadedWithThePackageData(vm, stblRow);
    }

    [Fact]
    public async Task SelectionChange_APromptOfAClosedPackageIsOpen_AStoppedCloseInTheNextPackageLoadsItsRow()
    {
        // The commit prompt of a selection change of the first package is open. Meanwhile the other package is
        // opened: the close of the first package answers Discard and goes on. In the other package a resource is
        // edited, and a close stops after Discard and Cancel. Before the fix the open prompt of the first package
        // stopped the load in the other package, so its row stayed selected with an empty editor. The answer of that
        // prompt then changes nothing in the other package.
        var path = await CreatePackageFileAsync();
        var other = await CreatePackageFileAsync("other.package");
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "not committed");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the selection change in the first package
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the open of the other package
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the close in the other package
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel); // the close in the other package
        var reads = CountReads(vm);
        ResourceItemViewModel? otherRow = null;
        object? editorBeforeTheAnswer = null;
        string? statusBeforeTheAnswer = null;
        var readsBeforeTheAnswer = -1;
        var otherRowLoadedBeforeTheAnswer = false;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await vm.OpenRecentFileCommand.ExecuteAsync(other);
            if (vm.PackagePath != other) return;
            await CommitThenEditAsync(vm);
            var row = vm.SelectedResource;
            await vm.ClosePackageCommand.ExecuteAsync(null);
            await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

            // Set last: an exception above would end in the status of the selection change, not in the test.
            otherRow = row;
            editorBeforeTheAnswer = vm.CurrentEditorViewModel;
            statusBeforeTheAnswer = vm.StatusMessage;
            readsBeforeTheAnswer = reads();
            otherRowLoadedBeforeTheAnswer = vm.PackagePath == other && row != null
                && ReferenceEquals(vm.SelectedResource, row)
                && vm.CurrentEditorViewModel is StblEditorViewModel editor
                && editor.Entries.Single().Value == "committed" && !vm.IsResourceDirty;
        };

        vm.SelectedResource = vm.Resources.First(r => r.Key == TrimKey);
        await vm.PendingSelectionTask.WaitAsync(TimeSpan.FromSeconds(30));
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        otherRowLoadedBeforeTheAnswer.Should().BeTrue(
            "the close in the other package stopped and loaded its row while the prompt of the first package was open");
        vm.PackagePath.Should().Be(other);
        TheRowIsLoadedWithThePackageData(vm, otherRow!);
        vm.CurrentEditorViewModel.Should().BeSameAs(editorBeforeTheAnswer, "the answer changes nothing in the other package");
        vm.StatusMessage.Should().Be(statusBeforeTheAnswer);
        reads().Should().Be(readsBeforeTheAnswer);
    }

    [Fact]
    public async Task WindowClose_DiscardThenTheSaveOfTheSettingsThrows_TheExceptionLeaves_AndTheRowIsLoadedAgain()
    {
        // The close of the package said yes after Discard, and then the save of the settings threw. Before the fix
        // the exception left before the exit of the close, so the row stayed selected with an empty editor. The
        // exception must still reach the caller, which writes it to crash.log.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await CommitThenEditAsync(vm);
        var row = vm.SelectedResource!;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        var failure = new InvalidOperationException("the settings cannot be saved");
        vm.SaveSettingsAsync = () => Task.FromException(failure);

        var close = () => vm.PrepareWindowCloseAsync().WaitAsync(TimeSpan.FromSeconds(30));

        (await close.Should().ThrowAsync<InvalidOperationException>()).Which.Should().BeSameAs(failure);
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));
        TheRowIsLoadedWithThePackageData(vm, row);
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
        vm.StatusMessage.Should().NotBe(EditsEndedWhilePromptOpen);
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
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save); // the close of the open: Save As of the new package
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave); // the close of the other command
        _dialogs.SavePaths.Enqueue(Path.Combine(_tempDir, "saved.package"));
        var closedWhilePickerShown = false;
        // The open looks for the file off the UI thread first (GitHub issue 204), so the picker is not open when the
        // command returns its task: the other command closes the package while the picker is shown.
        _dialogs.WhileSavePathPickerIsShown = async () =>
        {
            _dialogs.SavePathRequests.Should().ContainSingle("the Save As picker of the close is open");
            await vm.ClosePackageCommand.ExecuteAsync(null);
            closedWhilePickerShown = !vm.HasOpenPackage;
        };

        await vm.OpenRecentFileCommand.ExecuteAsync(other);

        closedWhilePickerShown.Should().BeTrue("the other command closed the package while the picker was shown");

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

    [Theory]
    [InlineData("the view cannot be made")]
    [InlineData("the view cannot be made.")]
    public async Task Save_DiscardAndTheReloadFails_TheSaveStops_AndTheStatusSaysWhy(string message)
    {
        // Before the fix the exception left the command and ended in crash.log as an unhandled exception. Most .NET
        // messages end with a period: the status must have one period after the message, not two.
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
            _viewFactoryFailure = new InvalidOperationException(message);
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
    public async Task Save_DiscardAndOnlyThePropertyGridOfTheReloadFails_TheSaveStops_AndTheStatusSaysTheResourceWasLoaded()
    {
        // The helper lookup of the reload can no longer fail for a Helpers folder that cannot be listed (issue 231), so the
        // branch is reached through the property grid, which runs on every OS and also as root.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        vm.TogglePropertyGridCommand.Execute(null);
        vm.ShowPropertyGrid.Should().BeTrue();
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
            _propertyGridViewFailure = new InvalidOperationException("the grid cannot be made.");
            return Task.CompletedTask;
        };

        await vm.SaveCommand.ExecuteAsync(null);
        _propertyGridViewFailure = null;

        saveStarted.Should().BeFalse("a step of the commit prompt failed, so the save stops");
        vm.StatusMessage.Should().Be(
            "Not saved. The changes to the resource were discarded and it was loaded again, but its property grid or "
            + "helpers could not be loaded: the grid cannot be made. Save again to save the package.");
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
        // The replace asks about the same edits first (issue #227), and Commit commits them. Cancel at the prompt of
        // the selection change then loads the resource again and says that nothing was committed. Before the fix that
        // text replaced the status of an open that ran during the read of that load: it was about a package that was
        // no longer open.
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
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the replace asks about the same edits (issue #227)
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

        // The replace asks about the same edits (issue #227). Commit keeps the editor of the replaced resource loaded,
        // so the replace still finds it loaded and not selected, and empties the editor area.
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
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

    [Fact]
    public async Task Discard_WithAnActionThatIsNotAMember_Throws_AndDoesNotTakeTheActionOfAnotherMember()
    {
        // Issue #234 point 4: before, every value other than EmptyEditorAndKeepSelection took the reload of a save. A
        // new member with no case of its own must fail in its first test. The enum and the method are private, so
        // the test reaches them through reflection, as BusyStateTests does for the commands.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "discarded");
        var reads = CountReads(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);

        var resolve = typeof(MainWindowViewModel).GetMethod(
            "ResolvePendingResourceEditsAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        // The second parameter is the texts of a failed reload, which only the reload member takes: null here.
        var parameters = resolve.GetParameters();
        parameters.Should().HaveCount(2);
        var actionType = parameters[0].ParameterType;
        actionType.IsEnum.Should().BeTrue();
        var notAMember = Enum.ToObject(actionType, 99);
        Enum.IsDefined(actionType, notAMember).Should().BeFalse();

        var act = () => (Task)resolve.Invoke(vm, [notAMember, null])!;

        (await act.Should().ThrowAsync<ArgumentOutOfRangeException>()).Which.ParamName.Should().Be("afterDiscard");
        reads().Should().Be(0, "no reload of a save runs for a value that is not a member");
        vm.SelectedResource.Should().NotBeNull("the editor area was not emptied and the selection stays");
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>(
            "no action ran: the editor area is not emptied either");
    }

    [Fact]
    public async Task ResolvePendingResourceEdits_TheReloadWithNoTextsOfAFailedReload_Throws_BeforeThePrompt()
    {
        // The second review of issue #245: one reload member, with the texts of a failed reload as data. The reload
        // needs them, so a call without them is refused before anything is asked.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");

        var resolve = typeof(MainWindowViewModel).GetMethod(
            "ResolvePendingResourceEditsAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var actionType = resolve.GetParameters()[0].ParameterType;
        var reload = Enum.Parse(actionType, "ReloadNowAndStopIfItFails");

        var act = () => (Task)resolve.Invoke(vm, [reload, null])!;

        (await act.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("reloadFailed");
        _dialogs.CommitPrompts.Should().BeEmpty("the prompt did not open");
        vm.IsResourceDirty.Should().BeTrue("the edits stay");
    }

    // Issue #236: edits made while the window close saves the settings. No dialog is open and no busy state is held
    // during that save, so the user can edit a resource. Legacy saves the settings on the UI thread: no counterpart.

    private const string EditedDuringWindowClose =
        "A resource was edited while the close was in progress. Try again: the new edits are not committed.";

    [Fact]
    public async Task WindowClose_AfterAPrompt_ANewEditDuringTheSettingsSave_KeepsTheWindowOpen()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await CommitThenEditAsync(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        var save = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var saveStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.SaveSettingsAsync = () =>
        {
            saveStarted.SetResult();
            return save.Task;
        };

        var close = vm.PrepareWindowCloseAsync();
        await saveStarted.Task.WaitAsync(TimeSpan.FromSeconds(30));
        vm.IsResourceDirty.Should().BeFalse("the prompt committed the first edits");
        EditStringTable(vm, "during the save");
        save.SetResult();
        var closes = await close.WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.CommitPrompts.Should().ContainSingle();
        closes.Should().BeFalse("the new edits were not asked about");
        vm.StatusMessage.Should().Be(EditedDuringWindowClose);
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        vm.HasOpenPackage.Should().BeTrue();
    }

    [Fact]
    public async Task WindowClose_WithNoPrompt_ANewEditDuringTheSettingsSave_KeepsTheWindowOpen()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        vm.HasUnsavedChanges.Should().BeFalse("no prompt runs");
        var save = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var saveStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.SaveSettingsAsync = () =>
        {
            saveStarted.SetResult();
            return save.Task;
        };

        var close = vm.PrepareWindowCloseAsync();
        await saveStarted.Task.WaitAsync(TimeSpan.FromSeconds(30));
        EditStringTable(vm, "during the save");
        save.SetResult();
        var closes = await close.WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.CommitPrompts.Should().BeEmpty();
        _dialogs.SavePromptCount.Should().Be(0);
        closes.Should().BeFalse();
        vm.StatusMessage.Should().Be(EditedDuringWindowClose);
        vm.IsResourceDirty.Should().BeTrue();
    }

    [Fact]
    public async Task WindowClose_WithNoEditsDuringTheSettingsSave_Closes()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var saved = false;
        vm.SaveSettingsAsync = () =>
        {
            saved = true;
            return Task.CompletedTask;
        };

        var closes = await vm.PrepareWindowCloseAsync().WaitAsync(TimeSpan.FromSeconds(30));

        saved.Should().BeTrue();
        closes.Should().BeTrue();
    }

    [Fact]
    public async Task WindowClose_AfterAPrompt_WithNoEditsDuringTheSettingsSave_Closes()
    {
        // A commit that keeps edits that no command can write (CommitResult.NothingToCommit) cannot be made with the
        // viewers of the test package. The close keeps the edit state of the prompt, so such edits do not stop it.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await CommitThenEditAsync(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);

        var closes = await vm.PrepareWindowCloseAsync().WaitAsync(TimeSpan.FromSeconds(30));

        closes.Should().BeTrue("nothing was edited during the settings save");
    }

    [Fact]
    public async Task WindowClose_EditDuringTheSavePrompt_KeepsTheWindowOpen_AndTheNextCloseAsks()
    {
        // The window is usable while the save prompt is open. Edits made then were not asked about. Before the fix
        // the close took them for the edits of the commit prompt, because the edit state of the editor did not change.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await CommitThenEditAsync(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        _dialogs.WhileSavePromptIsShown = () =>
        {
            EditStringTable(vm, "during the save prompt");
            return Task.CompletedTask;
        };

        var closes = await vm.PrepareWindowCloseAsync().WaitAsync(TimeSpan.FromSeconds(30));

        closes.Should().BeFalse("the new edits were not asked about");
        vm.StatusMessage.Should().Be(EditedDuringWindowClose);
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        vm.HasOpenPackage.Should().BeTrue();

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        var commitPromptsBefore = _dialogs.CommitPrompts.Count;

        var closesAgain = await vm.PrepareWindowCloseAsync().WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.CommitPrompts.Count.Should().Be(commitPromptsBefore + 1, "the second close asks about the new edits");
        closesAgain.Should().BeTrue();
    }

    [Fact]
    public async Task ClosePackage_EditDuringTheSavePrompt_KeepsThePackageOpen_AndTheNextCloseAsks()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await CommitThenEditAsync(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        _dialogs.WhileSavePromptIsShown = () =>
        {
            EditStringTable(vm, "during the save prompt");
            return Task.CompletedTask;
        };

        var closes = await vm.ConfirmClosePackageAsync().WaitAsync(TimeSpan.FromSeconds(30));

        closes.Should().BeFalse("the new edits were not asked about");
        vm.StatusMessage.Should().Be(EditedDuringWindowClose);
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        vm.HasOpenPackage.Should().BeTrue();

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        var commitPromptsBefore = _dialogs.CommitPrompts.Count;

        var closesAgain = await vm.ConfirmClosePackageAsync().WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.CommitPrompts.Count.Should().Be(commitPromptsBefore + 1, "the second close asks about the new edits");
        closesAgain.Should().BeTrue();
    }

    [Theory]
    [InlineData(CommitPromptResult.Commit)]
    [InlineData(CommitPromptResult.Discard)]
    public async Task OpenRecent_ARefusalAtTheAnswerOfACommitPromptDuringTheCheck_ThenTheCheckFails_TheStatusFromBeforeComesBack(
        CommitPromptResult answer)
    {
        // The answer of the commit prompt of a selection change finds that Open Recent took the busy state meanwhile,
        // and shows its refusal. That refusal is a text of the holder of the check: when the check then fails, the
        // status from before comes back (review of GitHub issue 204).
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var other = await CreatePackageFileAsync("other.package");
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");
        var before = vm.StatusMessage;
        using var gate = new CallGate(TimeSpan.FromSeconds(10));
        _fileSystem.OnFileExists = p =>
        {
            if (p != other) return;
            gate.Block();
            throw new IOException("the network share went away");
        };
        _dialogs.CommitAnswers.Enqueue(answer);
        Task? open = null;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            open = vm.OpenRecentFileCommand.ExecuteAsync(other);
            await gate.WaitEnteredAsync("the check of Open Recent blocks");
        };

        await SelectAsync(vm, TrimKey);
        var refusal = vm.StatusMessage;
        gate.Release();
        await open!;

        refusal.Should().Be("Opening other.package. Wait, or press Stop.");
        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be(before);
        await vm.DisposeAsync();
    }

    // Issue #366: a commit that a commit prompt starts sets the status of the Commit command, by the result of the
    // commit. Before the fix it set none, so an old status stayed, for example "Commit error: ..." of the commit that
    // failed before it. The command that asked sets its own status after the commit, if it has one.

    private const string ChangesCommitted = "Changes committed";

    private const string NoChangesToCommit = "No changes to commit: the data is the same as the data in the package";

    /// <summary>
    /// Sets the version of the platform trim back to the one that the wrapper writes, after
    /// <see cref="MakeUncommittableEditAsync"/>, and changes the material variant, so that the data to commit
    /// differs from the stored data and the commit prompt asks.
    /// </summary>
    private static void CorrectTheUncommittableEdit(MainWindowViewModel vm)
    {
        var properties = vm.CurrentPropertyGrid!.Properties;
        properties.Single(p => p.Name == nameof(PlatformTrimResource.Version)).Value = "0x00000007";
        properties.Single(p => p.Name == nameof(PlatformTrimResource.MaterialVariant)).Value = "0x00000005";
    }

    /// <summary>The steps of the issue up to the failed commit: an edit that cannot be committed, and a commit prompt
    /// of a selection change whose commit fails.</summary>
    private async Task<MainWindowViewModel> FailACommitAtTheSelectionPromptAsync()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var wrapper = await MakeUncommittableEditAsync(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        await SelectAsync(vm, StblKey);
        TheUncommittableEditStays(vm, wrapper);
        return vm;
    }

    [Fact]
    public async Task SelectionChange_CommitSucceedsAfterAFailedCommit_TheStatusSaysChangesCommitted()
    {
        var vm = await FailACommitAtTheSelectionPromptAsync();
        CorrectTheUncommittableEdit(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await SelectAsync(vm, StblKey);

        _dialogs.CommitPrompts.Should().HaveCount(2);
        vm.StatusMessage.Should().Be(ChangesCommitted, "the old \"Commit error\" is about a commit that failed before");
        vm.IsPackageDirty.Should().BeTrue();
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>("the selection change went on");
    }

    [Fact]
    public async Task SelectionChange_TheDataIsTheStoredDataWhenTheCommitRuns_TheStatusSaysNoChangesToCommit()
    {
        // The test of the data before the prompt finds a change, so the prompt asks. The edit is undone while it is
        // open (only code can do that: the prompt is modal), so the commit finds the stored data.
        var vm = await FailACommitAtTheSelectionPromptAsync();
        CorrectTheUncommittableEdit(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            vm.CurrentPropertyGrid!.Properties
                .Single(p => p.Name == nameof(PlatformTrimResource.MaterialVariant)).Value = "0x00000000";
            return Task.CompletedTask;
        };

        await SelectAsync(vm, StblKey);

        _dialogs.CommitPrompts.Should().HaveCount(2);
        vm.StatusMessage.Should().Be(NoChangesToCommit);
        vm.IsPackageDirty.Should().BeFalse("the commit wrote nothing");
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>("the selection change went on");
    }

    [Fact]
    public async Task Close_CommitSucceedsAfterAFailedCommit_ThenCancelAtTheSavePrompt_TheStatusSaysChangesCommitted()
    {
        // The close stops at the save prompt and sets no status of its own, so the status of the commit stays.
        var vm = await FailACommitAtTheSelectionPromptAsync();
        CorrectTheUncommittableEdit(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);

        var closes = await vm.ConfirmClosePackageAsync().WaitAsync(TimeSpan.FromSeconds(30));

        closes.Should().BeFalse();
        _dialogs.SavePromptCount.Should().Be(1);
        vm.HasOpenPackage.Should().BeTrue();
        vm.IsResourceDirty.Should().BeFalse();
        vm.IsPackageDirty.Should().BeTrue();
        vm.StatusMessage.Should().Be(ChangesCommitted);
    }

    [Fact]
    public async Task Save_CommitSucceedsAfterAFailedCommit_TheStatusOfTheSaveReplacesIt()
    {
        var vm = await FailACommitAtTheSelectionPromptAsync();
        CorrectTheUncommittableEdit(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await vm.SaveCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Package saved");
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task SaveAs_CommitSucceedsAfterAFailedCommit_ThenThePickerIsCancelled_TheStatusSaysChangesCommitted()
    {
        // The commit of the prompt of a save goes through ResolvePendingResourceEditsCoreAsync. No path is queued,
        // so the picker gives none: the save stops with no status of its own, and the status of the commit stays.
        // The status is also read while the picker is open, after the commit and before any status of the save.
        var vm = await FailACommitAtTheSelectionPromptAsync();
        CorrectTheUncommittableEdit(vm);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        string? whileThePickerIsOpen = null;
        _dialogs.WhileSavePathPickerIsShown = () =>
        {
            whileThePickerIsOpen = vm.StatusMessage;
            return Task.CompletedTask;
        };

        await vm.SaveAsCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().HaveCount(2);
        whileThePickerIsOpen.Should().Be(ChangesCommitted);
        vm.StatusMessage.Should().Be(ChangesCommitted);
        vm.IsResourceDirty.Should().BeFalse();
        vm.IsPackageDirty.Should().BeTrue("the edits are in the package, and nothing was saved");
    }
}
