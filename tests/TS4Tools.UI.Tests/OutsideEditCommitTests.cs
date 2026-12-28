using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the four paths that change a resource from outside the built-in editor (the text editor, a helper, the
/// hex editor and Replace Resource) when the resource changes while the program or the file picker is open
/// (issue #168).
/// </summary>
/// <remarks>
/// Legacy s4pe disables its window while the program runs (legacy_references/Sims4Tools/s4pe/MainForm.cs lines
/// 3147-3241), so nothing can change the resource before the commit. TS4Tools does not block the window. One rule
/// holds for all four paths: a resource that is marked deleted gets the change in place and keeps its mark.
/// </remarks>
public sealed class OutsideEditCommitTests : IAsyncDisposable
{
    private static readonly ResourceKey Key = new(0x00B2D882, 0, 0x5555);

    private const string MarkedDeletedNote =
        ". The resource is marked deleted: restore it, or the next save drops the change";

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-outside-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();

    public OutsideEditCommitTests() => Directory.CreateDirectory(_tempDir);

    /// <summary>The view models of the test: disposed after it, also when an assertion failed.</summary>
    private readonly List<MainWindowViewModel> _viewModels = [];

    public async ValueTask DisposeAsync()
    {
        // A test that failed did not reach its own dispose: the package file is then still open, and the folder
        // could not be deleted on Windows. A second dispose of a view model does nothing.
        foreach (var vm in _viewModels) await vm.DisposeAsync();
        try { Directory.Delete(_tempDir, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>A helper for the resource with <paramref name="key"/> (<see cref="Key"/> if null).</summary>
    private static HelperInstance Helper(ResourceKey? key = null) => new(
        new HelperDefinition { Id = "test", Label = "Test helper", Command = "sh", Arguments = "-c \"exit 0\"" },
        (key ?? Key).ResourceType, 0, 1);

    /// <summary>A package file with <paramref name="copies"/> resources that all have <see cref="Key"/>, with data
    /// { 1 }, { 2 }, and so on.</summary>
    private async Task<string> CreatePackageFileAsync(int copies, string name = "test.package")
    {
        var path = Path.Combine(_tempDir, name);
        await using var package = DbpfPackage.CreateNew();
        for (var i = 0; i < copies; i++)
        {
            package.AddResource(Key, new[] { (byte)(i + 1) }, rejectDuplicates: false);
        }
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    /// <summary>
    /// When set, the view factory of the view model throws: a load of the resource details then fails. Otherwise it
    /// makes a view, so that a test can see whether the editor area shows one.
    /// </summary>
    private Exception? _viewFactoryFailure;

    private Border? CreateView(object model) =>
        _viewFactoryFailure is { } failure ? throw failure : new Border { DataContext = model };

    private async Task<MainWindowViewModel> OpenAsync(string path, AppSettings? settings = null,
        IProcessLauncher? launcher = null)
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, CreateView)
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

    /// <summary>Hands a package to a view model that the test made itself. The package is closed if that fails.</summary>
    private async Task AttachAsync(MainWindowViewModel vm, DbpfPackage package, string path, bool readOnly)
    {
        _viewModels.Add(vm);
        try
        {
            await vm.AttachPackageAsync(package, path, readOnly);
        }
        catch
        {
            await package.DisposeAsync();
            throw;
        }
    }

    private static async Task SelectAsync(MainWindowViewModel vm, int index)
    {
        vm.SelectedResource = vm.Resources[index];
        await vm.PendingSelectionTask;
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

    /// <summary>
    /// Checks the result of a change that reached a resource marked deleted: the status has the note, the only row
    /// keeps its mark, no entry was added, the edit is not kept in a file (it was applied), and the marked entry
    /// holds the new data (seen after the mark is removed and the package is saved).
    /// </summary>
    private async Task ShouldHaveReplacedTheMarkedEntryAsync(MainWindowViewModel vm, string path, string status,
        byte[] edited)
    {
        vm.StatusMessage.Should().Be(status + MarkedDeletedNote);
        vm.Resources.Should().ContainSingle("no entry was added").Which.IsDeleted.Should().BeTrue("the mark stays");
        vm.IsPackageDirty.Should().BeTrue();
        _fileSystem.WrittenFiles.Values.Where(f => f.AsSpan().SequenceEqual(edited))
            .Should().BeEmpty("the edit was applied, so no copy is kept");

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        (await ReadAllFromFileAsync(path)).Should().ContainSingle().Which.Should().Equal(edited);
    }

    [Fact]
    public async Task TextEditor_ResourceMarkedDeletedWhileTheEditorRan_ReplacesTheDataOfTheMarkedEntry()
    {
        byte[] edited = [9, 9];
        var path = await CreatePackageFileAsync(1);
        MainWindowViewModel? viewModel = null;
        var launcher = new FakeLauncher(async file =>
        {
            await _fileSystem.WriteAllBytesAsync(file, edited);
            viewModel!.ToggleDeletedCommand.Execute(null);
        });
        var vm = await OpenAsync(path, new AppSettings { TextEditorCommand = "ed" }, launcher);
        viewModel = vm;
        await SelectAsync(vm, 0);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        await ShouldHaveReplacedTheMarkedEntryAsync(vm, path, "Resource updated from text editor", edited);
    }

    [Fact]
    public async Task HexEditor_ResourceMarkedDeletedWhileTheEditorRan_ReplacesTheDataOfTheMarkedEntry()
    {
        byte[] edited = [9, 9];
        var path = await CreatePackageFileAsync(1);
        MainWindowViewModel? viewModel = null;
        var launcher = new FakeLauncher(async file =>
        {
            await _fileSystem.WriteAllBytesAsync(file, edited);
            viewModel!.ToggleDeletedCommand.Execute(null);
        });
        var vm = await OpenAsync(path, new AppSettings { HexEditorCommand = "hexed" }, launcher);
        viewModel = vm;
        await SelectAsync(vm, 0);

        await vm.ExecuteHexEditorAsync();

        await ShouldHaveReplacedTheMarkedEntryAsync(vm, path, "Resource updated from hex editor", edited);
    }

    [Fact]
    public async Task ReplaceResource_ResourceMarkedDeletedWhilePickerWasOpen_ReplacesTheDataOfTheMarkedEntry()
    {
        byte[] edited = [9, 9];
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        await SelectAsync(vm, 0);
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.ReplaceFileGate = picker.Task;
        _ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", edited);

        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        vm.ToggleDeletedCommand.Execute(null);
        vm.Resources[0].IsDeleted.Should().BeTrue();
        picker.SetResult();
        await replace;

        _fileSystem.DeleteFile("/replacement.bin"); // the source file is not a kept edit
        await ShouldHaveReplacedTheMarkedEntryAsync(vm, path, "Replaced with 2 bytes", edited);
    }

    [Fact]
    public async Task HelperCommit_TwoResourcesWithTheKey_TheSecondIsEdited_ReplacesTheSecond()
    {
        // Before the fix the commit replaced by key: it deleted the first live resource with the key, which is not
        // the one the user edited.
        var path = await CreatePackageFileAsync(2);
        var vm = await OpenAsync(path);
        vm.Clipboard = new GatedHelperClipboard(Task.FromResult<byte[]?>([9, 9]));
        await SelectAsync(vm, 1);
        var first = vm.Resources[0];
        var second = vm.Resources[1];
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await vm.ExecuteHelperAsync(Helper());
        await vm.PendingSelectionTask;

        vm.StatusMessage.Should().Be("Resource updated by Test helper");
        vm.Resources.Should().HaveCount(3, "the replaced entry stays listed, and the new one is added");
        vm.Resources[0].Should().BeSameAs(first);
        first.IsDeleted.Should().BeFalse("the first resource is not the one that was edited");
        second.IsDeleted.Should().BeTrue("the edited resource is replaced");
        vm.Resources[2].IsDeleted.Should().BeFalse();
        vm.SelectedResource.Should().BeSameAs(vm.Resources[2], "the new entry is selected, as in legacy");

        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        var data = await ReadAllFromFileAsync(path);
        data.Should().HaveCount(2);
        data[0].Should().Equal(1);
        data[1].Should().Equal(9, 9);
    }

    [Fact]
    public async Task HelperCommit_SaveAsWhileTheHelperRan_TwoResourcesWithTheKey_SaysWhy_AndKeepsTheData()
    {
        // The Save As reopens the package and rebuilds the list, so the row of the edited resource is gone. Two
        // resources have its key, so the key does not tell which one was edited. The resource is still listed, so
        // "no longer in the open package" would be wrong.
        var path = await CreatePackageFileAsync(2);
        var newPath = Path.Combine(_tempDir, "new.package");
        var vm = await OpenAsync(path);
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        await SelectAsync(vm, 1);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var helper = await StartHelperAsync(vm, result);

        _dialogs.SavePaths.Enqueue(newPath);
        await vm.SaveAsCommand.ExecuteAsync(null);
        vm.PackagePath.Should().Be(newPath);
        result.SetResult([9, 9]);
        await helper.WaitAsync(TimeSpan.FromSeconds(30));

        var kept = _fileSystem.SingleFileWith([9, 9]);
        vm.StatusMessage.Should().Be("Test helper changes not committed: more than one resource has its key, and the "
            + $"edited one cannot be found after the save. The edited data was kept: {kept}. {ExternalEditFolder.KeptFileHint}");
        vm.Resources.Should().HaveCount(2).And.OnlyContain(r => !r.IsDeleted);
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
    }

    /// <summary>The folder of kept edits of <see cref="MockFileSystemService"/>.</summary>
    private static readonly string MockEditsFolder = Path.Combine("/mock/documents", "TS4Tools", "Edits");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HelperCommit_DataNotApplied_IsKeptInTheKeptEditsFolder_OrInTempWhenItTakesNoFile(bool folderFails)
    {
        // Issue #179: the copy of the data of a helper that was not applied is in Documents/TS4Tools/Edits, which the
        // view model creates. When that folder takes no file, the copy goes to the temporary folder, as before.
        var path = await CreatePackageFileAsync(2);
        var newPath = Path.Combine(_tempDir, "new.package");
        var vm = await OpenAsync(path);
        if (folderFails)
        {
            _fileSystem.WriteBytesError = file => file.StartsWith(MockEditsFolder, StringComparison.Ordinal)
                ? new IOException("the drive is full")
                : null;
            _fileSystem.FailedWriteLeavesPartialFile = true;
        }

        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        await SelectAsync(vm, 1);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var helper = await StartHelperAsync(vm, result);
        _dialogs.SavePaths.Enqueue(newPath);
        await vm.SaveAsCommand.ExecuteAsync(null);
        result.SetResult([9, 9]);
        await helper.WaitAsync(TimeSpan.FromSeconds(30));

        var kept = _fileSystem.SingleFileWith([9, 9]);
        Path.GetDirectoryName(kept).Should().Be(
            Path.GetDirectoryName(Path.Combine(folderFails ? "/tmp/mock" : MockEditsFolder, "x")));
        _fileSystem.CreatedDirectories.Should().Contain(MockEditsFolder);
        if (folderFails)
        {
            _fileSystem.WrittenFiles.Keys.Should().NotContain(
                f => f.StartsWith(MockEditsFolder, StringComparison.Ordinal), "a failed write leaves no part of a file");
        }

        vm.StatusMessage.Should().EndWith($"The edited data was kept: {kept}. {ExternalEditFolder.KeptFileHint}");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task HexEditor_SaveAsWhileTheEditorRan_TwoResourcesWithTheKey_SaysWhy_AndKeepsTheData()
    {
        byte[] edited = [9, 9];
        var path = await CreatePackageFileAsync(2);
        var newPath = Path.Combine(_tempDir, "new.package");
        MainWindowViewModel? viewModel = null;
        string? editorFile = null;
        var launcher = new FakeLauncher(async file =>
        {
            editorFile = file;
            await _fileSystem.WriteAllBytesAsync(file, edited);
            _dialogs.SavePaths.Enqueue(newPath);
            await viewModel!.SaveAsCommand.ExecuteAsync(null);
        });
        var vm = await OpenAsync(path, new AppSettings { HexEditorCommand = "hexed" }, launcher);
        viewModel = vm;
        await SelectAsync(vm, 1);

        await vm.ExecuteHexEditorAsync();

        vm.PackagePath.Should().Be(newPath);
        _fileSystem.SingleFileWith(edited).Should().Be(editorFile, "the file of the editor holds the edit and is kept");
        vm.StatusMessage.Should().Be("Hex editor changes not applied: more than one resource has its key, and the "
            + $"edited one cannot be found after the save. The edited data was kept: {editorFile}. {ExternalEditFolder.KeptFileHint}");
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ReplaceResource_SaveAsWhilePickerWasOpen_TwoResourcesWithTheKey_SaysWhy()
    {
        var path = await CreatePackageFileAsync(2);
        var newPath = Path.Combine(_tempDir, "new.package");
        var vm = await OpenAsync(path);
        await SelectAsync(vm, 1);
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.ReplaceFileGate = picker.Task;
        _ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [9, 9]);
        _dialogs.SavePaths.Enqueue(newPath);

        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        await vm.SaveAsCommand.ExecuteAsync(null);
        vm.PackagePath.Should().Be(newPath);
        picker.SetResult();
        await replace;

        vm.StatusMessage.Should().Be(
            "Resource not replaced: more than one resource has its key, and it cannot be found after the save");
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task HelperCommit_ResourceMarkedDeleted_ReadOnlyPackage_FailsAndKeepsTheData()
    {
        // The change in place of a marked entry refuses where the commit by key refuses: a read-only package is not
        // changed, and the edit is kept in a file.
        var path = await CreatePackageFileAsync(1);
        var package = await DbpfPackage.OpenAsync(path);
        ((IMutableResourceIndexEntry)package.Resources[0]).IsDeleted = true;
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null)
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            Clipboard = new GatedHelperClipboard(Task.FromResult<byte[]?>([9, 9])),
        };
        await AttachAsync(vm, package, path, readOnly: true);
        await SelectAsync(vm, 0);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await vm.ExecuteHelperAsync(Helper());

        var kept = _fileSystem.SingleFileWith([9, 9]);
        vm.StatusMessage.Should().Be(
            $"Test helper changes not committed. Package is read-only. The edited data was kept: {kept}. {ExternalEditFolder.KeptFileHint}",
            "the status gives the reason of the refusal");
        vm.Resources.Should().ContainSingle().Which.IsDeleted.Should().BeTrue();
        (await package.GetResourceDataAsync(package.Resources[0])).ToArray().Should().Equal(1);
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
    }

    // Issue #241 point 2: Replace Resource and the hex editor write in place through one method, which refuses a
    // package that is open read-only.

    [Fact]
    public async Task HexEditor_ReadOnlyPackage_TheEditIsNotApplied_SaysWhy_AndKeepsTheEditorFile()
    {
        // The hex editor can be started on a package that is open read-only. Before issue #241 its write went to the
        // package with no check, and the package threw: the status said "Hex editor error: Package is read-only.".
        byte[] edited = [9, 9];
        var path = await CreatePackageFileAsync(1);
        var package = await DbpfPackage.OpenAsync(path);
        string? editorFile = null;
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, CreateView)
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ShellSettings = new AppSettings { HexEditorCommand = "hexed" },
            ProcessLauncher = new FakeLauncher(async file =>
            {
                editorFile = file;
                await _fileSystem.WriteAllBytesAsync(file, edited);
            }),
        };
        await AttachAsync(vm, package, path, readOnly: true);
        await SelectAsync(vm, 0);

        await vm.ExecuteHexEditorAsync();

        _fileSystem.SingleFileWith(edited).Should().Be(editorFile, "the file of the editor holds the edit and is kept");
        vm.StatusMessage.Should().Be(
            $"Hex editor changes not applied. Package is read-only. The edited data was kept: {editorFile}. {ExternalEditFolder.KeptFileHint}");
        (await package.GetResourceDataAsync(package.Resources[0])).ToArray().Should().Equal(1);
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ReplaceResource_ReadOnlyPackage_IsRefusedBeforeThePicker_AndChangesNothing()
    {
        // This test pins the check of Replace Resource before its file picker (EnsureWritable), not the refusal of
        // the write in place: the command stops before it reaches ReplaceInPlace. The hex editor test above pins that
        // refusal.
        var path = await CreatePackageFileAsync(1);
        var package = await DbpfPackage.OpenAsync(path);
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, CreateView)
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
        };
        await AttachAsync(vm, package, path, readOnly: true);
        await SelectAsync(vm, 0);
        _ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [9, 9]);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Package is read-only");
        _ops.ReplaceFiles.Should().ContainSingle("the picker was not shown");
        (await package.GetResourceDataAsync(package.Resources[0])).ToArray().Should().Equal(1);
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
    }

    // The commit of the text editor or a helper into a live entry adds a new entry (NewResourceForOutsideChange). On
    // a package that is open read-only it refuses before the write, as the write in place does. Before, the mark of
    // the old entry threw in the package: "Text editor error: Package is read-only.".

    [Fact]
    public async Task TextEditor_ReadOnlyPackage_LiveEntry_TheEditIsNotCommitted_SaysWhy_AndKeepsTheEditorFile()
    {
        byte[] edited = [9, 9];
        var path = await CreatePackageFileAsync(1);
        var package = await DbpfPackage.OpenAsync(path);
        string? editorFile = null;
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, CreateView)
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ShellSettings = new AppSettings { TextEditorCommand = "ed" },
            ProcessLauncher = new FakeLauncher(async file =>
            {
                editorFile = file;
                await _fileSystem.WriteAllBytesAsync(file, edited);
            }),
        };
        await AttachAsync(vm, package, path, readOnly: true);
        await SelectAsync(vm, 0);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        _fileSystem.SingleFileWith(edited).Should().Be(editorFile, "the file of the editor holds the edit and is kept");
        vm.StatusMessage.Should().Be(
            $"Text editor changes not committed. Package is read-only. The edited data was kept: {editorFile}. {ExternalEditFolder.KeptFileHint}");
        vm.Resources.Should().ContainSingle().Which.IsDeleted.Should().BeFalse();
        (await package.GetResourceDataAsync(package.Resources[0])).ToArray().Should().Equal(1);
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task HelperCommit_ReadOnlyPackage_LiveEntry_FailsAndKeepsTheData()
    {
        var path = await CreatePackageFileAsync(1);
        var package = await DbpfPackage.OpenAsync(path);
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null)
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            Clipboard = new GatedHelperClipboard(Task.FromResult<byte[]?>([9, 9])),
        };
        await AttachAsync(vm, package, path, readOnly: true);
        await SelectAsync(vm, 0);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await vm.ExecuteHelperAsync(Helper());

        var kept = _fileSystem.SingleFileWith([9, 9]);
        vm.StatusMessage.Should().Be(
            $"Test helper changes not committed. Package is read-only. The edited data was kept: {kept}. {ExternalEditFolder.KeptFileHint}");
        vm.Resources.Should().ContainSingle().Which.IsDeleted.Should().BeFalse();
        (await package.GetResourceDataAsync(package.Resources[0])).ToArray().Should().Equal(1);
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
    }

    /// <summary>Starts a helper on the selected row and waits until it runs; the helper returns
    /// <paramref name="result"/> when the test completes it.</summary>
    private static async Task<Task> StartHelperAsync(MainWindowViewModel vm, TaskCompletionSource<byte[]?> result,
        ResourceKey? key = null)
    {
        var clipboard = new GatedHelperClipboard(result.Task);
        vm.Clipboard = clipboard;
        var helper = vm.ExecuteHelperAsync(Helper(key));
        await clipboard.WaitUntilTheHelperRunsAsync(helper, () => vm.StatusMessage);
        return helper;
    }

    /// <summary>
    /// Runs a helper on the selected row and commits its data: the entry of the row is marked deleted, and a new
    /// entry with the key holds <paramref name="data"/> and is selected (a replace supersedes the entry).
    /// </summary>
    private async Task CommitHelperEditAsync(MainWindowViewModel vm, byte[] data)
    {
        vm.Clipboard = new GatedHelperClipboard(Task.FromResult<byte[]?>(data));
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        await vm.ExecuteHelperAsync(Helper());
        await vm.PendingSelectionTask;
        vm.StatusMessage.Should().Be("Resource updated by Test helper");
    }

    /// <summary>
    /// Checks that a change was not applied to a resource that another commit replaced: the replaced row keeps its
    /// mark, the new row is live, and after a save the file holds only the data of the other commit.
    /// </summary>
    private static async Task ShouldHaveLeftTheSupersededEntryAsync(MainWindowViewModel vm, string path, byte[] other)
    {
        vm.Resources.Should().HaveCount(2);
        vm.Resources[0].IsDeleted.Should().BeTrue("the replaced entry keeps its mark");
        vm.Resources[1].IsDeleted.Should().BeFalse();

        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        (await ReadAllFromFileAsync(path)).Should().ContainSingle().Which.Should().Equal(other);
    }

    [Fact]
    public async Task HelperCommit_AnotherCommitReplacedTheResourceWhileTheHelperRan_SaysWhy_AndKeepsTheData()
    {
        // Two programs run on one resource. The commit of the first one marks the entry deleted and adds a new
        // entry. The row of the old entry stays listed, but the user did not mark it: a change in place would be
        // dropped by the next save, and "restore it" would give two live resources with one key.
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        await SelectAsync(vm, 0);
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var helper = await StartHelperAsync(vm, result);

        await CommitHelperEditAsync(vm, [7]);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        result.SetResult([9, 9]);
        await helper.WaitAsync(TimeSpan.FromSeconds(30));

        var kept = _fileSystem.SingleFileWith([9, 9]);
        vm.StatusMessage.Should().Be("Test helper changes not committed: another change replaced the resource. "
            + $"The edited data was kept: {kept}. {ExternalEditFolder.KeptFileHint}");
        await ShouldHaveLeftTheSupersededEntryAsync(vm, path, [7]);
    }

    [Fact]
    public async Task HexEditor_AnotherCommitReplacedTheResourceWhileTheEditorRan_SaysWhy_AndKeepsTheData()
    {
        byte[] edited = [9, 9];
        var path = await CreatePackageFileAsync(1);
        MainWindowViewModel? viewModel = null;
        string? editorFile = null;
        var launcher = new FakeLauncher(async file =>
        {
            editorFile = file;
            await _fileSystem.WriteAllBytesAsync(file, edited);
            await CommitHelperEditAsync(viewModel!, [7]);
        });
        var vm = await OpenAsync(path, new AppSettings { HexEditorCommand = "hexed" }, launcher);
        viewModel = vm;
        await SelectAsync(vm, 0);

        await vm.ExecuteHexEditorAsync();

        _fileSystem.SingleFileWith(edited).Should().Be(editorFile, "the file of the editor holds the edit and is kept");
        vm.StatusMessage.Should().Be("Hex editor changes not applied: another change replaced the resource. "
            + $"The edited data was kept: {editorFile}. {ExternalEditFolder.KeptFileHint}");
        await ShouldHaveLeftTheSupersededEntryAsync(vm, path, [7]);
    }

    [Fact]
    public async Task ReplaceResource_AnotherCommitReplacedTheResourceWhilePickerWasOpen_SaysWhy()
    {
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        await SelectAsync(vm, 0);
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.ReplaceFileGate = picker.Task;
        _ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [9, 9]);

        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        await CommitHelperEditAsync(vm, [7]);
        picker.SetResult();
        await replace;

        vm.StatusMessage.Should().Be("Resource not replaced: another change replaced it");
        await ShouldHaveLeftTheSupersededEntryAsync(vm, path, [7]);
    }

    [Fact]
    public async Task HelperCommit_DbcCleanUpMergedTheStringTableWhileTheHelperRan_SaysWhy_AndKeepsTheData()
    {
        // The DBC clean up replaces the string tables that have one key with one merged table: the old tables are
        // marked deleted, but not by the user. A change in place would be dropped by the next save, and "restore
        // it" would bring back two tables with one key.
        var stblKey = new ResourceKey(0x220557DA, 0, 0x7777);
        var path = Path.Combine(_tempDir, "stbl.package");
        await using (var package = DbpfPackage.CreateNew())
        {
            for (uint i = 1; i <= 2; i++)
            {
                var stbl = new StblResource(stblKey, ReadOnlyMemory<byte>.Empty);
                stbl.Add(i, $"text {i}");
                package.AddResource(stblKey, stbl.Data, rejectDuplicates: false);
            }
            await package.SaveAsAsync(path);
        }
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        var vm = await OpenAsync(path);
        await SelectAsync(vm, 0);
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var helper = await StartHelperAsync(vm, result, stblKey);

        await vm.CleanUpDbcCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("DBC clean up finished");
        vm.Resources.Should().HaveCount(3);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        result.SetResult([9, 9]);
        await helper.WaitAsync(TimeSpan.FromSeconds(30));

        var kept = _fileSystem.SingleFileWith([9, 9]);
        vm.StatusMessage.Should().Be("Test helper changes not committed: another change replaced the resource. "
            + $"The edited data was kept: {kept}. {ExternalEditFolder.KeptFileHint}");
        vm.Resources.Select(r => r.IsDeleted).Should().Equal(true, true, false);
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        var saved = (await ReadAllFromFileAsync(path)).Should().ContainSingle().Subject;
        new StblResource(stblKey, saved).Entries.Select(e => e.Value).Should().Equal("text 1", "text 2");
    }

    [Fact]
    public async Task ReplaceResource_ReplacedEntryInASelectionThatIsMarkedAsAWhole_IsStillRefused()
    {
        // A selection of a marked row and a live row marks them all. The mark of the replaced entry does not
        // change, so the user did not make it theirs, and the entry still takes no change.
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        await SelectAsync(vm, 0);
        await CommitHelperEditAsync(vm, [7]);
        vm.SelectedResources.Clear();
        vm.SelectedResources.Add(vm.Resources[0]);
        vm.SelectedResources.Add(vm.Resources[1]);
        vm.ToggleDeletedCommand.Execute(null);
        vm.Resources.Should().OnlyContain(r => r.IsDeleted);
        vm.SelectedResources.Clear();
        await SelectAsync(vm, 0);
        _ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [9, 9]);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Resource not replaced: another change replaced it");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ReplaceResource_ReplacedEntryWithAKeyChangedByTheUser_ReplacesTheDataOfTheMarkedEntry()
    {
        // After Resource Details gave the replaced entry another key, the entry that replaced it has a different
        // key: a restore gives no two resources with one key, so the rule for a marked resource holds again.
        var newKey = new ResourceKey(Key.ResourceType, 0, 0x6666);
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        await SelectAsync(vm, 0);
        await CommitHelperEditAsync(vm, [7]);
        await SelectAsync(vm, 0);
        _ops.OnResourceDetails = details => { details.SetKey(newKey); return true; };
        await vm.ResourceDetailsCommand.ExecuteAsync(null);
        vm.Resources[0].Key.Should().Be(newKey);
        _ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [9, 9]);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Replaced with 2 bytes" + MarkedDeletedNote);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ReplaceResource_ReplacedEntryRestoredAndMarkedAgainByTheUser_ReplacesTheDataOfTheMarkedEntry()
    {
        // When the user toggles the mark of an entry that a commit replaced, the mark is the user's from then on,
        // and the rule for a marked resource holds again.
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        await SelectAsync(vm, 0);
        await CommitHelperEditAsync(vm, [7]);
        await SelectAsync(vm, 0);
        vm.ToggleDeletedCommand.Execute(null);
        vm.Resources[0].IsDeleted.Should().BeFalse();
        vm.ToggleDeletedCommand.Execute(null);
        vm.Resources[0].IsDeleted.Should().BeTrue();
        _ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", [9, 9]);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Replaced with 2 bytes" + MarkedDeletedNote);
        vm.ToggleDeletedCommand.Execute(null);
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        var data = await ReadAllFromFileAsync(path);
        data.Should().HaveCount(2);
        data[0].Should().Equal(9, 9);
        data[1].Should().Equal(7);
    }

    [Fact]
    public async Task HelperCommit_SaveAsThenMarkedDeletedWhileTheHelperRan_ReplacesTheDataOfTheMarkedEntry()
    {
        // The Save As rebuilds the list, so the row that the helper captured is gone, and the resource is found by
        // its key. Before the fix that lookup skipped entries marked deleted, and the commit was refused as if the
        // resource were gone, although its row was listed.
        var path = await CreatePackageFileAsync(1);
        var newPath = Path.Combine(_tempDir, "new.package");
        var vm = await OpenAsync(path);
        await SelectAsync(vm, 0);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var helper = await StartHelperAsync(vm, result);

        _dialogs.SavePaths.Enqueue(newPath);
        await vm.SaveAsCommand.ExecuteAsync(null);
        vm.PackagePath.Should().Be(newPath);
        await SelectAsync(vm, 0);
        vm.ToggleDeletedCommand.Execute(null);
        result.SetResult([9, 9]);
        await helper.WaitAsync(TimeSpan.FromSeconds(30));

        await ShouldHaveReplacedTheMarkedEntryAsync(vm, newPath, "Resource updated by Test helper", [9, 9]);
    }

    [Fact]
    public async Task HexEditor_SaveAsThenMarkedDeletedWhileTheEditorRan_ReplacesTheDataOfTheMarkedEntry()
    {
        byte[] edited = [9, 9];
        var path = await CreatePackageFileAsync(1);
        var newPath = Path.Combine(_tempDir, "new.package");
        MainWindowViewModel? viewModel = null;
        var launcher = new FakeLauncher(async file =>
        {
            await _fileSystem.WriteAllBytesAsync(file, edited);
            _dialogs.SavePaths.Enqueue(newPath);
            await viewModel!.SaveAsCommand.ExecuteAsync(null);
            await SelectAsync(viewModel, 0);
            viewModel.ToggleDeletedCommand.Execute(null);
        });
        var vm = await OpenAsync(path, new AppSettings { HexEditorCommand = "hexed" }, launcher);
        viewModel = vm;
        await SelectAsync(vm, 0);

        await vm.ExecuteHexEditorAsync();

        vm.PackagePath.Should().Be(newPath);
        await ShouldHaveReplacedTheMarkedEntryAsync(vm, newPath, "Resource updated from hex editor", edited);
    }

    [Fact]
    public async Task HelperCommit_SaveAsThenOneOfTwoResourcesWithTheKeyMarkedDeleted_SaysWhy_AndChangesNothing()
    {
        // After the Save As, the key alone does not tell the two resources apart. Before the fix the lookup skipped
        // the marked one, found the other one as the only match, and replaced the data of the wrong resource.
        var path = await CreatePackageFileAsync(2);
        var newPath = Path.Combine(_tempDir, "new.package");
        var vm = await OpenAsync(path);
        await SelectAsync(vm, 1);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var helper = await StartHelperAsync(vm, result);

        _dialogs.SavePaths.Enqueue(newPath);
        await vm.SaveAsCommand.ExecuteAsync(null);
        await SelectAsync(vm, 1);
        vm.ToggleDeletedCommand.Execute(null);
        result.SetResult([9, 9]);
        await helper.WaitAsync(TimeSpan.FromSeconds(30));

        var kept = _fileSystem.SingleFileWith([9, 9]);
        vm.StatusMessage.Should().Be("Test helper changes not committed: more than one resource has its key, and the "
            + $"edited one cannot be found after the save. The edited data was kept: {kept}. {ExternalEditFolder.KeptFileHint}");
        vm.Resources.Should().HaveCount(2, "no entry was added");
        vm.Resources[0].IsDeleted.Should().BeFalse();
        vm.Resources[1].IsDeleted.Should().BeTrue();

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        var data = await ReadAllFromFileAsync(newPath);
        data.Should().HaveCount(2);
        data[0].Should().Equal(1);
        data[1].Should().Equal(2);
    }

    [Fact]
    public async Task HelperCommit_ResourceMarkedDeletedInACleanPackage_MarksThePackageChanged()
    {
        // The mark is set on the entry itself, with no command, so the package is not marked changed before the
        // commit. The change in place must mark it, or a close would not ask to save it.
        var path = await CreatePackageFileAsync(1);
        var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        ((IMutableResourceIndexEntry)package.Resources[0]).IsDeleted = true;
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, CreateView)
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            Clipboard = new GatedHelperClipboard(Task.FromResult<byte[]?>([9, 9])),
        };
        await AttachAsync(vm, package, path, readOnly: false);
        await SelectAsync(vm, 0);
        vm.IsPackageDirty.Should().BeFalse();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await vm.ExecuteHelperAsync(Helper());

        vm.StatusMessage.Should().Be("Resource updated by Test helper" + MarkedDeletedNote);
        vm.IsPackageDirty.Should().BeTrue();
        (await package.GetResourceDataAsync(package.Resources[0])).ToArray().Should().Equal(9, 9);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task HelperCommit_ResourceMarkedDeleted_ReloadFails_TheEditCountsAsApplied()
    {
        // The data is in the package before the details are loaded again. A load that fails must not make the edit
        // count as not applied: no copy is kept, as in the hex editor. The status says that the resource was
        // updated, and that the load failed (issue #174; before, it said only "Helper error").
        var path = await CreatePackageFileAsync(1);
        var vm = await OpenAsync(path);
        await SelectAsync(vm, 0);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var helper = await StartHelperAsync(vm, result);

        vm.ToggleDeletedCommand.Execute(null);
        _viewFactoryFailure = new InvalidOperationException("the view cannot be made");
        result.SetResult([9, 9]);
        await helper.WaitAsync(TimeSpan.FromSeconds(30));
        _viewFactoryFailure = null;

        vm.StatusMessage.Should().Be("Resource updated by Test helper" + MarkedDeletedNote
            + ". The editor could not load the new data: the view cannot be made");
        _fileSystem.WrittenFiles.Values.Where(f => f.AsSpan().SequenceEqual(new byte[] { 9, 9 }))
            .Should().BeEmpty("the edit is in the package, so no copy is kept");
        vm.Resources.Should().ContainSingle().Which.IsDeleted.Should().BeTrue();
        vm.IsPackageDirty.Should().BeTrue();
        vm.EditorContent.Should().BeNull("the view of the old data must not stay on screen");
        vm.CurrentEditorViewModel.Should().BeNull();

        vm.ToggleDeletedCommand.Execute(null);
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        (await ReadAllFromFileAsync(path)).Should().ContainSingle().Which.Should().Equal(9, 9);
    }
}
