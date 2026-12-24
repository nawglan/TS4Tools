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
/// Tests for the editor state after an await (issue #174): a commit prompt whose edits were replaced while it was
/// open, the status of a change from outside the editor (the hex editor, Replace Resource) that drops uncommitted
/// edits or whose reload fails, and batches whose read of the package fails.
/// </summary>
/// <remarks>
/// Legacy s4pe cannot get into these states: its prompts, its external editors and its batches block the UI thread
/// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1634-1684, 2609-2642, 3176-3241).
/// </remarks>
public sealed class EditorStateAfterAwaitTests : IAsyncDisposable
{
    private static readonly ResourceKey StblKey = new(0x220557DA, 0, 0x1111);
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 0x3333);
    private const uint NameMapType = 0x0166038C;

    private const string EditsDropped = ". The uncommitted changes in the editor were dropped";

    private const string EditsEndedWhilePromptOpen =
        "Nothing committed: the changes were already committed or dropped while the prompt was open";

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-editstate-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly List<MainWindowViewModel> _viewModels = [];

    /// <summary>
    /// When set, the view factory throws: a load of the resource details then fails. Otherwise it makes a view, so
    /// that a test can see whether the editor area shows one.
    /// </summary>
    private Exception? _viewFactoryFailure;

    /// <summary>
    /// When set, the view factory throws for the property grid only. The grid is built after the editor of a load is
    /// on screen, so the load then fails in a step after the editor.
    /// </summary>
    private Exception? _propertyGridViewFailure;

    public EditorStateAfterAwaitTests() => Directory.CreateDirectory(_tempDir);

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

    private async Task<string> CreatePackageFileAsync()
    {
        var path = Path.Combine(_tempDir, "test.package");
        await using var package = DbpfPackage.CreateNew();
        package.AddResource(StblKey, StringTable("Hello"));
        var text = new TextResource(TextKey, ReadOnlyMemory<byte>.Empty) { Text = "<I n=\"original\"/>" };
        package.AddResource(TextKey, text.Data);
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    /// <summary>
    /// A package with <paramref name="keys"/>; the resources at <paramref name="damaged"/> are stored compressed with
    /// a header that is neither ZLIB nor RefPack, so a read of their data throws a <see cref="PackageFormatException"/>
    /// (as in ExportFolderFailureTests).
    /// </summary>
    private async Task<string> CreateDamagedPackageFileAsync(ResourceKey[] keys, params int[] damaged)
    {
        var path = Path.Combine(_tempDir, "damaged.package");
        await DamagedPackage.CreateAsync(path, keys, damaged);
        _fileSystem.SetupFile(path, []);
        return path;
    }

    private async Task<MainWindowViewModel> OpenAsync(string path, AppSettings? settings = null,
        IProcessLauncher? launcher = null)
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs,
            model => _viewFactoryFailure is { } failure ? throw failure
                : model is PropertyGridViewModel && _propertyGridViewFailure is { } gridFailure ? throw gridFailure
                : new Border { DataContext = model })
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ShellSettings = settings ?? new AppSettings(),
        };
        _viewModels.Add(vm);
        if (launcher != null) vm.ProcessLauncher = launcher;
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        return vm;
    }

    private static async Task SelectAsync(MainWindowViewModel vm, ResourceKey key)
    {
        vm.SelectedResource = vm.Resources.First(r => r.Key == key);
        await vm.PendingSelectionTask;
    }

    private static StblEditorViewModel EditStringTable(MainWindowViewModel vm, string value)
    {
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = value;
        vm.IsResourceDirty.Should().BeTrue();
        return editor;
    }

    private static async Task<byte[]> ReadFromFileAsync(string path, ResourceKey key)
    {
        await using var package = await DbpfPackage.OpenAsync(path);
        return (await package.GetResourceDataAsync(package.Find(key)!)).ToArray();
    }

    /// <summary>
    /// Starts Replace Resource for the string table with its picker open, the replacement a valid string table, and
    /// makes the string table dirty in the editor. The replace goes on when the returned source completes.
    /// </summary>
    private async Task<(MainWindowViewModel Vm, Task Replace, TaskCompletionSource Picker)> ReplaceTheDirtyStringTableAsync(
        string path, byte[] replacement)
    {
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.ReplaceFileGate = picker.Task;
        _ops.ReplaceFiles.Enqueue("/replacement.stbl");
        _fileSystem.SetupFile("/replacement.stbl", replacement);
        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        EditStringTable(vm, "edited");
        return (vm, replace, picker);
    }

    // Point 2 of issue #174: the commit prompt of a save is answered after the data was replaced and the user edited
    // the data that was loaded again. The answer is for the edits that the prompt showed, not for the new ones.

    [Fact]
    public async Task Save_NewEditsAfterAReplaceWhileTheCommitPromptWasOpen_CommitDoesNotCommitThem()
    {
        // Before the fix the prompt compared the row and the dirty flag, which the new edits set again: Commit
        // committed edits that the prompt did not show, and the save went on.
        var path = await CreatePackageFileAsync();
        var replacement = StringTable("replaced");
        var (vm, replace, picker) = await ReplaceTheDirtyStringTableAsync(path, replacement);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the replace asks about the same edits (issue #227)
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            picker.SetResult();
            await replace;
            EditStringTable(vm, "edited again");
        };

        await vm.SaveCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().HaveCount(2, "the save and the replace ask");
        vm.StatusMessage.Should().Be(EditsEndedWhilePromptOpen);
        vm.IsResourceDirty.Should().BeTrue("the new edits are neither committed nor dropped");
        vm.IsPackageDirty.Should().BeTrue("the save did not run");
        (await ReadFromFileAsync(path, StblKey)).Should().Equal(StringTable("Hello"));

        // The package holds the replacement, not the new edits.
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        await vm.SaveCommand.ExecuteAsync(null);
        (await ReadFromFileAsync(path, StblKey)).Should().Equal(replacement);
    }

    [Fact]
    public async Task Save_NewEditsAfterAReplaceWhileTheCommitPromptWasOpen_DiscardAsksAboutTheNewEdits()
    {
        // Before the fix Discard dropped the new edits, which the prompt did not show, and the save went on.
        var path = await CreatePackageFileAsync();
        var (vm, replace, picker) = await ReplaceTheDirtyStringTableAsync(path, StringTable("replaced"));
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the replace asks about the same edits (issue #227)
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            picker.SetResult();
            await replace;
            EditStringTable(vm, "edited again");
        };

        await vm.SaveCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().HaveCount(3, "the replace asks, and the new edits are asked about on their own");
        vm.IsResourceDirty.Should().BeTrue("Cancel keeps the new edits");
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>()
            .Which.Entries.Single().Value.Should().Be("edited again");
        vm.IsPackageDirty.Should().BeTrue("Cancel stops the save");
    }

    // Point 3: a change from outside the editor replaces the data that the uncommitted edits of the resource were
    // made on. Issue #174 added a note in the status. Since issue #227 the change asks about the edits first, as
    // legacy does, so after Discard the edits are gone by choice and the status has no note. The other answers:
    // OutsideReplaceCommitPromptTests.

    [Fact]
    public async Task ReplaceResource_ResourceHasUncommittedEdits_AsksFirst_AndAfterDiscardTheStatusHasNoNote()
    {
        var path = await CreatePackageFileAsync();
        var replacement = StringTable("replaced");
        var (vm, replace, picker) = await ReplaceTheDirtyStringTableAsync(path, replacement);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);

        picker.SetResult();
        await replace;

        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.StatusMessage.Should().Be($"Replaced with {replacement.Length:N0} bytes");
        vm.StatusMessage.Should().NotContain(EditsDropped);
        vm.IsResourceDirty.Should().BeFalse();
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>()
            .Which.Entries.Single().Value.Should().Be("replaced");
    }

    [Fact]
    public async Task ReplaceResource_AnotherResourceHasUncommittedEdits_TheStatusSaysNothingWasDropped()
    {
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, TextKey);
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.ReplaceFileGate = picker.Task;
        _ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [5, 6, 7]);
        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");

        picker.SetResult();
        await replace;

        vm.StatusMessage.Should().Be("Replaced with 3 bytes");
        vm.IsResourceDirty.Should().BeTrue("the edits of the other resource stay");
    }

    [Fact]
    public async Task HexEditor_ResourceHasUncommittedEdits_AsksFirst_AndAfterDiscardTheStatusHasNoNote()
    {
        var path = await CreatePackageFileAsync();
        var edited = StringTable("from the hex editor");
        var launcher = new FakeLauncher(async file => await _fileSystem.WriteAllBytesAsync(file, edited));
        var vm = await OpenAsync(path, new AppSettings { HexEditorCommand = "hexed" }, launcher);
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);

        await vm.ExecuteHexEditorAsync();

        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.StatusMessage.Should().Be("Resource updated from hex editor");
        vm.IsResourceDirty.Should().BeFalse();
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>()
            .Which.Entries.Single().Value.Should().Be("from the hex editor");
    }

    // Point 4: the status of the change is set before the reload. A reload that fails is reported after it, and
    // does not make the change look failed.

    [Fact]
    public async Task HexEditor_ReloadFails_TheStatusSaysTheResourceWasUpdated_AndThatTheLoadFailed()
    {
        // Before the fix the status said "Hex editor error" although the resource was replaced.
        var path = await CreatePackageFileAsync();
        var edited = StringTable("from the hex editor");
        var launcher = new FakeLauncher(async file =>
        {
            await _fileSystem.WriteAllBytesAsync(file, edited);
            _viewFactoryFailure = new InvalidOperationException("the view cannot be made");
        });
        var vm = await OpenAsync(path, new AppSettings { HexEditorCommand = "hexed" }, launcher);
        await SelectAsync(vm, StblKey);

        await vm.ExecuteHexEditorAsync();
        _viewFactoryFailure = null;

        vm.StatusMessage.Should().Be(
            "Resource updated from hex editor. The editor could not load the new data: the view cannot be made");
        vm.IsPackageDirty.Should().BeTrue();
        vm.EditorContent.Should().BeNull("the view of the old data must not stay on screen");
        vm.CurrentEditorViewModel.Should().BeNull();
        vm.SelectedResourceInfo.Should().BeEmpty();
        _fileSystem.WrittenFiles.Values.Where(f => f.AsSpan().SequenceEqual(edited))
            .Should().BeEmpty("the edit is in the package, so no copy is kept");
    }

    [Fact]
    public async Task ReplaceResource_ReloadFails_TheStatusSaysTheResourceWasReplaced_AndThatTheLoadFailed()
    {
        // Before the fix the exception left the command with no status.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        _ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [5, 6, 7]);
        _viewFactoryFailure = new InvalidOperationException("the view cannot be made");

        await vm.ReplaceResourceCommand.ExecuteAsync(null);
        _viewFactoryFailure = null;

        vm.StatusMessage.Should().Be(
            "Replaced with 3 bytes. The editor could not load the new data: the view cannot be made");
        vm.IsPackageDirty.Should().BeTrue();
        vm.EditorContent.Should().BeNull("the view of the old data must not stay on screen");
        vm.CurrentEditorViewModel.Should().BeNull();
        vm.SelectedResourceInfo.Should().BeEmpty();
    }

    // A plain selection change whose load fails: the load itself empties the editor area, for every caller.

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Select_LoadFails_TheEditorAreaIsEmpty_AndTheStatusSaysWhy(bool viewFails)
    {
        // A failed load empties the editor area for every caller, also for a plain selection change. Otherwise the
        // view of the disposed editor of the resource before stays on screen, and edits typed into it never mark the
        // resource dirty.
        ResourceKey good = new(0x12345678, 0, 0x1000);
        ResourceKey other = new(0x12345678, 0, 0x1001);
        var path = await CreateDamagedPackageFileAsync([good, other], viewFails ? [] : [1]);
        var vm = await OpenAsync(path);
        vm.HelperPrograms = HelperProgramsFor(good.ResourceType);
        await SelectAsync(vm, good);
        vm.EditorContent.Should().NotBeNull("the editor of the good resource is shown");
        vm.CurrentEditorViewModel.Should().NotBeNull();
        vm.SelectedResourceInfo.Should().NotBeEmpty();
        vm.HasHelpers.Should().BeTrue("the helper is offered for the good resource");

        if (viewFails) _viewFactoryFailure = new InvalidOperationException("the view cannot be made");
        await SelectAsync(vm, other);
        _viewFactoryFailure = null;

        vm.StatusMessage.Should().StartWith("Error loading resource: ");
        if (viewFails) vm.StatusMessage.Should().Be("Error loading resource: the view cannot be made");
        vm.EditorContent.Should().BeNull("the view of the disposed editor must not stay on screen");
        vm.CurrentEditorViewModel.Should().BeNull();
        vm.SelectedResourceInfo.Should().BeEmpty();
        vm.IsResourceDirty.Should().BeFalse();

        // Before the fix the Helpers menu still offered the helper of the good resource. A helper runs on the
        // selected resource, so it would have got the data of the resource that failed to load.
        vm.HasHelpers.Should().BeFalse("no resource is loaded");
        vm.AvailableHelpers.Should().BeEmpty();
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Select_TheHelpersFolderCannotBeListed_TheEditorIsShown_AndTheStatusHasNoError()
    {
        // A Helpers folder that cannot be listed is treated like a missing folder (issue 231): no helpers, and no
        // "Error loading resource" status while the editor shows the resource. Before the fix the lookup threw,
        // on each selection.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "folder permissions are set with Unix file modes");
        ResourceKey good = new(0x12345678, 0, 0x1000);
        var path = await CreateDamagedPackageFileAsync([good]);
        var vm = await OpenAsync(path);
        var folder = Path.Combine(_tempDir, "unlistable-helpers");
        Directory.CreateDirectory(folder);
        vm.HelperPrograms = new HelperManager(folder);

        // Search (execute) but no read permission: the folder exists and cannot be listed.
        File.SetUnixFileMode(folder, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            FileSystemTestSetups.SkipUnlessUnlistable(folder);

            await SelectAsync(vm, good);
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        vm.StatusMessage.Should().NotStartWith("Error loading resource");
        vm.EditorContent.Should().NotBeNull("the editor of the resource loaded correctly");
        vm.CurrentEditorViewModel.Should().NotBeNull();
        vm.HasHelpers.Should().BeFalse("the folder gave no helpers");
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task ReplaceResource_TheHelpersFolderCannotBeListed_TheEditorShowsTheNewData_AndTheStatusHasNoNote()
    {
        // A Helpers folder that cannot be listed gives no helpers and no failure (issue 231), so the status has no
        // note about a property grid or helpers that could not be loaded.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "folder permissions are set with Unix file modes");
        ResourceKey good = new(0x12345678, 0, 0x1000);
        var path = await CreateDamagedPackageFileAsync([good]);
        var vm = await OpenAsync(path);
        vm.HelperPrograms = HelperProgramsFor(0x0BADF00D);
        await SelectAsync(vm, good);
        vm.EditorContent.Should().NotBeNull();
        var folder = Path.Combine(_tempDir, "unlistable-helpers");
        Directory.CreateDirectory(folder);
        vm.HelperPrograms = new HelperManager(folder);
        _ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [5, 6, 7]);

        // Search (execute) but no read permission: the folder exists and cannot be listed.
        File.SetUnixFileMode(folder, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            FileSystemTestSetups.SkipUnlessUnlistable(folder);

            await vm.ReplaceResourceCommand.ExecuteAsync(null);
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        vm.StatusMessage.Should().StartWith("Replaced with 3 bytes").And.NotContain("could not be loaded");
        vm.IsPackageDirty.Should().BeTrue();
        vm.EditorContent.Should().NotBeNull("the editor of the new data loaded correctly");
        vm.CurrentEditorViewModel.Should().NotBeNull();
        vm.SelectedResourceInfo.Should().Contain("Data Size: 3 bytes");
    }

    [Fact]
    public async Task Select_OnlyThePropertyGridFails_TheEditorIsShown_AndTheStatusSaysWhy()
    {
        // The property grid is built after the editor of the resource is on screen, and a failure of that step must
        // leave the editor: the user can still view the resource. Before issue 231 point 1 a Helpers folder that
        // cannot be listed reached this branch through the helper lookup, which is the step after the grid.
        ResourceKey good = new(0x12345678, 0, 0x1000);
        var vm = await OpenAsync(await CreateDamagedPackageFileAsync([good]));
        vm.TogglePropertyGridCommand.Execute(null);
        vm.ShowPropertyGrid.Should().BeTrue();
        _propertyGridViewFailure = new InvalidOperationException("the grid cannot be made");

        await SelectAsync(vm, good);
        _propertyGridViewFailure = null;

        vm.StatusMessage.Should().Be("Error loading resource: the grid cannot be made");
        vm.EditorContent.Should().NotBeNull("the editor of the resource loaded correctly");
        vm.CurrentEditorViewModel.Should().NotBeNull();
        vm.PropertyGridContent.Should().BeNull("the grid was not built");
    }

    [Fact]
    public async Task ReplaceResource_OnlyThePropertyGridFails_TheEditorShowsTheNewData_AndTheStatusSaysSo()
    {
        // The property grid is built after the editor of the new data is on screen, and a failure of that step leaves
        // the editor. The status must say so: "The editor could not load the new data" would be false. Before issue
        // 231 point 1 a Helpers folder that cannot be listed reached this branch through the helper lookup.
        ResourceKey good = new(0x12345678, 0, 0x1000);
        var vm = await OpenAsync(await CreateDamagedPackageFileAsync([good]));
        vm.TogglePropertyGridCommand.Execute(null);
        await SelectAsync(vm, good);
        vm.EditorContent.Should().NotBeNull();
        vm.PropertyGridContent.Should().NotBeNull();
        _ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [5, 6, 7]);
        _propertyGridViewFailure = new InvalidOperationException("the grid cannot be made");

        await vm.ReplaceResourceCommand.ExecuteAsync(null);
        _propertyGridViewFailure = null;

        vm.StatusMessage.Should().Be("Replaced with 3 bytes. The editor shows the new data, but its property grid or "
            + "helpers could not be loaded: the grid cannot be made");
        vm.IsPackageDirty.Should().BeTrue();
        vm.EditorContent.Should().NotBeNull("the editor of the new data loaded correctly");
        vm.CurrentEditorViewModel.Should().NotBeNull();
        vm.PropertyGridContent.Should().BeNull("the grid of the data before must not stay on screen");
        vm.SelectedResourceInfo.Should().Contain("Data Size: 3 bytes");
    }

    [Fact]
    public async Task Select_Nothing_TheEditorAreaIsEmpty_AndNoHelperIsOffered()
    {
        ResourceKey good = new(0x12345678, 0, 0x1000);
        var path = await CreateDamagedPackageFileAsync([good]);
        var vm = await OpenAsync(path);
        vm.HelperPrograms = HelperProgramsFor(good.ResourceType);
        await SelectAsync(vm, good);
        vm.HasHelpers.Should().BeTrue();

        vm.SelectedResource = null;
        await vm.PendingSelectionTask;

        vm.EditorContent.Should().BeNull();
        vm.CurrentEditorViewModel.Should().BeNull();
        vm.SelectedResourceInfo.Should().BeEmpty();
        vm.HasHelpers.Should().BeFalse("before the fix the helper of the resource before stayed in the menu");
        vm.AvailableHelpers.Should().BeEmpty();
    }

    [Fact]
    public async Task Select_ARowThatIsNotInThePackage_TheEditorAreaIsEmpty_AndNoHelperIsOffered()
    {
        // The list builds every row from an index entry, so the window cannot select such a row; code can. Before the
        // fix the load cleared the edit state and left the view and the helpers of the resource before.
        ResourceKey good = new(0x12345678, 0, 0x1000);
        var path = await CreateDamagedPackageFileAsync([good]);
        var vm = await OpenAsync(path);
        vm.HelperPrograms = HelperProgramsFor(good.ResourceType);
        await SelectAsync(vm, good);
        vm.EditorContent.Should().NotBeNull();
        vm.HasHelpers.Should().BeTrue();

        var missing = new ResourceItemViewModel(new ResourceKey(0x12345678, 0, 0x2000), 0);
        vm.SelectedResource = missing;
        await vm.PendingSelectionTask;

        vm.SelectedResourceKey.Should().Be(missing.DisplayKey);
        vm.SelectedResourceInfo.Should().Be("Resource not found");
        vm.EditorContent.Should().BeNull("the view of the disposed editor must not stay on screen");
        vm.CurrentEditorViewModel.Should().BeNull();
        vm.HasHelpers.Should().BeFalse();
    }

    [Fact]
    public async Task ResourceDetails_NameMapCannotBeRead_ThePackageIsMarkedChangedBeforeTheDialog_AndAnOpenAsksToSaveIt()
    {
        // The dialog of the failed merge does not block the window: an Open whose file picker was open before it can
        // run meanwhile. The package must be marked changed before the dialog. Otherwise the Open closes it with no
        // save prompt and the key change is lost; then the newly opened package is marked changed and the status says
        // "Resource details updated".
        ResourceKey resource = new(0x12345678, 0, 0x1000);
        ResourceKey newKey = new(0x12345678, 0, 0x2000);
        var otherPath = await CreatePackageFileAsync();
        var path = await CreateDamagedPackageFileAsync([new(NameMapType, 0, 0), resource], 0);
        var vm = await OpenAsync(path);
        await SelectAsync(vm, resource);
        vm.IsPackageDirty.Should().BeFalse();
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(newKey);
            d.ResourceName = "renamed";
            d.Settings.UseName = true;
            return true;
        };

        bool? dirtyWhileShown = null;
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        _ops.WhileMessageIsShown = async () =>
        {
            dirtyWhileShown = vm.IsPackageDirty;
            await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
            vm.PackagePath.Should().Be(otherPath);
        };

        await vm.ResourceDetailsCommand.ExecuteAsync(null);

        dirtyWhileShown.Should().BeTrue("the key was changed before the dialog");
        _dialogs.SavePromptCount.Should().Be(1, "the close of the changed package asks to save it");
        _ops.Messages.Should().ContainSingle()
            .Which.Should().StartWith("Resource names cannot be added. Everything else goes on as normal.\n\n");
        vm.PackagePath.Should().Be(otherPath);
        vm.IsPackageDirty.Should().BeFalse("the change was made in the package that was closed");
        vm.StatusMessage.Should().NotBe("Resource details updated");
    }

    [Fact]
    public async Task AddResource_NameMapCannotBeRead_AnotherPackageIsOpenedDuringTheDialog_TheStatusIsNotAboutIt()
    {
        var otherPath = await CreatePackageFileAsync();
        var path = await CreateDamagedPackageFileAsync([new(NameMapType, 0, 0)], 0);
        var vm = await OpenAsync(path);
        var key = new ResourceKey(0x220557DA, 0, 0x7777);
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(key);
            d.ResourceName = "new_strings";
            d.Settings.UseName = true;
            return true;
        };
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        _ops.WhileMessageIsShown = () => vm.OpenRecentFileCommand.ExecuteAsync(otherPath);

        await vm.AddResourceCommand.ExecuteAsync(null);

        _dialogs.SavePromptCount.Should().Be(1, "the added resource marked the package changed");
        vm.PackagePath.Should().Be(otherPath);
        vm.StatusMessage.Should().NotStartWith("Added resource: ");
        vm.Resources.Should().NotContain(r => r.Key == key);
    }

    /// <summary>Helper programs with one helper for the resources of <paramref name="resourceType"/>.</summary>
    private HelperManager HelperProgramsFor(uint resourceType)
    {
        var folder = Path.Combine(_tempDir, "helpers");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "test.helper"),
            $"ResourceType: 0x{resourceType:X8}\nLabel: Test helper\nCommand: test-helper\n");
        return new HelperManager(folder);
    }

    // Point 6: a read of the package that fails with a PackageFormatException ends a batch with its message.

    [Fact]
    public async Task Duplicate_ReadFails_TheBatchEnds_WithACountAndTheReason_AndKeepsTheCopiesBefore()
    {
        // Before the fix the PackageFormatException left the command with no message of the batch.
        ResourceKey[] keys = [new(0x00B2D882, 0, 0x1000), new(0x00B2D882, 0, 0x1001), new(0x00B2D882, 0, 0x1002)];
        var path = await CreateDamagedPackageFileAsync(keys, 1);
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);

        await vm.DuplicateResourceCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        var report = vm.LastStopReport;
        report!.ReadFailure.Should().NotBeNullOrEmpty();
        vm.ShouldShowStopReport(_ops, new StopReport(1, 3, StopUnit.ResourcesDuplicated, new StopPackageState.Unsaved()) { ReadFailure = report.ReadFailure });
        _ops.Messages.Should().ContainSingle();
        vm.Resources.Should().HaveCount(4, "the copy made before the failure stays");
        vm.IsPackageDirty.Should().BeTrue();
    }

    [Fact]
    public async Task Duplicate_OneRow_ReadFails_SaysTheResourceWasNotDuplicated()
    {
        var path = await CreateDamagedPackageFileAsync([new(0x00B2D882, 0, 0x1000)], 0);
        var vm = await OpenAsync(path);
        vm.SelectedResources.Add(vm.Resources.Single());

        await vm.DuplicateResourceCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().StartWith("Resource not duplicated: ");
        _ops.Messages.Should().BeEmpty("nothing was changed");
        vm.Resources.Should().ContainSingle();
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task CleanUpDbc_ReadFails_SaysSoInTheStatusBar()
    {
        // Before the fix the PackageFormatException of the read left the command with no message.
        var stbl = new ResourceKey(0x220557DA, 0, 0x5000);
        var path = await CreateDamagedPackageFileAsync([stbl, stbl], 0);
        var vm = await OpenAsync(path);

        await vm.CleanUpDbcCommand.ExecuteAsync(null);

        _ops.Messages.Should().HaveCount(2, "the confirmation, then the error");
        _ops.Messages[1].Should().StartWith("Could not clean up the DBC import.\n");
        vm.StatusMessage.Should().Be("DBC clean up failed");
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task ImportThumbnails_NameMapCannotBeRead_TheImportGoesOnWithoutTheNames_AndSaysSoOnce()
    {
        // Before the fix the PackageFormatException of the read of the name map left the batch with no message,
        // after the first resource. Then the import went on, but its end status hid that no name was added.
        // Legacy shows "Resource names cannot be added" in a dialog and goes on
        // (legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 212-219, the catch around the
        // merge; lines 742-771, CreateNameMap, skip a name map that cannot be read). After a failed name, the next
        // thumbnail is imported without its name (nmOK, s4pe/Import/Import.cs lines 709-714), so with four
        // thumbnails the third tries again: the dialog is still shown only once for the batch.
        var path = await CreateDamagedPackageFileAsync([new(NameMapType, 0, 0)], 0);
        var vm = await OpenAsync(path);
        _ops.OnImportBatch = batch =>
        {
            batch.Settings.UseName = true;
            return true;
        };

        // A failed merge sets "Resource names cannot be added: ..." in the status bar; a row that does not try to
        // merge leaves the marker that is set before it. Read before rows 2, 3 and 4: the rows before them.
        const string marker = "(no merge)";
        var mergeFailed = new List<bool>();
        vm.BetweenItemsForTesting = _ =>
        {
            mergeFailed.Add(vm.StatusMessage.StartsWith("Resource names cannot be added: ", StringComparison.Ordinal));
            vm.StatusMessage = marker;
            return Task.CompletedTask;
        };

        await vm.ImportThumbnailsAsync([("one.png", new byte[] { 1 }), ("two.png", new byte[] { 2 }),
            ("three.png", new byte[] { 3 }), ("four.png", new byte[] { 4 })]);

        mergeFailed.Should().Equal([true, false, true], "after a failed name the next row does not try (nmOK)");
        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Imported 4 thumbnails");
        vm.Resources.Should().HaveCount(5);
        _ops.Messages.Should().ContainSingle()
            .Which.Should().StartWith("Resource names cannot be added. Everything else goes on as normal.\n\n");
    }

    [Fact]
    public async Task AddResource_NameMapCannotBeRead_TheResourceIsAdded_AndADialogSaysTheNameIsNot()
    {
        // The status of Add Resource replaces the status of the failed merge, so only the dialog says it.
        var path = await CreateDamagedPackageFileAsync([new(NameMapType, 0, 0)], 0);
        var vm = await OpenAsync(path);
        var key = new ResourceKey(0x220557DA, 0, 0x7777);
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(key);
            d.ResourceName = "new_strings";
            d.Settings.UseName = true;
            return true;
        };

        await vm.AddResourceCommand.ExecuteAsync(null);

        vm.Resources.Should().Contain(r => r.Key == key);
        vm.StatusMessage.Should().StartWith("Added resource: ");
        _ops.Messages.Should().ContainSingle()
            .Which.Should().StartWith("Resource names cannot be added. Everything else goes on as normal.\n\n");
    }
}
