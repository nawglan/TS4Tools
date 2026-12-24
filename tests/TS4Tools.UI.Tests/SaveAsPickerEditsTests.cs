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
/// Edits that the user makes in the built-in editor while the file picker of Save As is open (issue #242). Save As
/// opens the saved file again and clears the view of the package, so such edits went with the editor and no prompt
/// asked about them. Save As now asks about them after the picker, with the usual Commit / Discard / Cancel question.
/// </summary>
/// <remarks>
/// Legacy has no counterpart: the legacy file dialog is modal (legacy_references/Sims4Tools/s4pe/MainForm.cs lines
/// 643-672 and 867-901), so nothing can be edited while it is open. A read-only package is not covered here: its
/// edits are view-only and never become uncommitted edits (OnResourceEdited), so only a new package, which has no
/// file, reaches Save As with edits that can be lost.
/// </remarks>
public sealed class SaveAsPickerEditsTests : IAsyncDisposable
{
    private static readonly ResourceKey StblKey = new(0x220557DA, 0, 0x1111);
    private static readonly ResourceKey OtherKey = new(0x220557DA, 0, 0x2222);
    private static readonly ResourceKey SecondKey = new(0x220557DA, 0, 0x3333);
    private static readonly ResourceKey DamagedKey = new(0x220557DA, 0, 0x4444);

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-save-as-picker-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly FakeClipboardService _clipboard = new();
    private readonly List<MainWindowViewModel> _viewModels = [];

    public SaveAsPickerEditsTests() => Directory.CreateDirectory(_tempDir);

    public async ValueTask DisposeAsync()
    {
        foreach (var vm in _viewModels) await vm.DisposeAsync();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private string SavedPath => Path.Combine(_tempDir, "saved.package");

    /// <summary>When set, the view factory throws: a load of the resource details then fails.</summary>
    private Exception? _viewFactoryFailure;

    /// <summary>
    /// A new package (no file) with a string table whose value "committed" is committed, so that the package has
    /// unsaved changes and the editor has no uncommitted edits. The string table stays loaded.
    /// </summary>
    /// <param name="withSecondTable">Whether the package also holds a second string table
    /// (<see cref="SecondKey"/>), for a test that edits another row.</param>
    /// <param name="withDamagedTable">Whether the package also holds a string table that cannot be parsed
    /// (<see cref="DamagedKey"/>): its view has no editor and no wrapper, so no command can write edits of it.</param>
    private async Task<MainWindowViewModel> NewPackageWithCommittedEditAsync(bool withSecondTable = false,
        bool withDamagedTable = false)
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs,
            model => _viewFactoryFailure is { } failure ? throw failure : new Border { DataContext = model })
        {
            ResourceOpsDialogs = _ops,
            Clipboard = _clipboard,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ShellSettings = new AppSettings(),
        };
        _viewModels.Add(vm);

        var package = DbpfPackage.CreateNew();
        var stbl = new StblResource(StblKey, ReadOnlyMemory<byte>.Empty);
        stbl.Add(0x00000001, "Hello");
        package.AddResource(StblKey, stbl.Data);
        if (withSecondTable)
        {
            var second = new StblResource(SecondKey, ReadOnlyMemory<byte>.Empty);
            second.Add(0x00000003, "Second");
            package.AddResource(SecondKey, second.Data);
        }
        if (withDamagedTable) package.AddResource(DamagedKey, new byte[] { 1, 2, 3 });
        await vm.AttachPackageAsync(package, "");

        await SelectStringTableAsync(vm);
        EditStringTable(vm, "committed");
        vm.CommitCommand.Execute(null);
        vm.IsResourceDirty.Should().BeFalse();
        vm.IsPackageDirty.Should().BeTrue();
        vm.PackagePath.Should().BeEmpty("the package is new, so a save is a Save As");
        return vm;
    }

    private static async Task SelectStringTableAsync(MainWindowViewModel vm)
    {
        vm.SelectedResource = vm.Resources.First(r => r.Key == StblKey);
        await vm.PendingSelectionTask;
    }

    private static void EditStringTable(MainWindowViewModel vm, string value)
    {
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = value;
        vm.IsResourceDirty.Should().BeTrue();
    }

    private static string? EditorValue(MainWindowViewModel vm) =>
        (vm.CurrentEditorViewModel as StblEditorViewModel)?.Entries.Single().Value;

    /// <summary>The value of the string table in the open package, as a new load of it shows.</summary>
    private static async Task<string?> PackageValueAsync(MainWindowViewModel vm)
    {
        vm.SelectedResource = null;
        await vm.PendingSelectionTask;
        await SelectStringTableAsync(vm);
        return EditorValue(vm);
    }

    /// <summary>The picker of Save As edits the string table, then returns <paramref name="path"/>.</summary>
    private void EditWhileThePickerIsOpen(MainWindowViewModel vm, string? path)
    {
        if (path != null) _dialogs.SavePaths.Enqueue(path);
        _dialogs.WhileSavePathPickerIsShown = () =>
        {
            EditStringTable(vm, "during the picker");
            return Task.CompletedTask;
        };
    }

    /// <summary>
    /// While the next read of resource data waits (the load again after Discard), the user selects the second string
    /// table and edits it. The editor is empty and has no uncommitted edits then, so the selection change asks nothing.
    /// </summary>
    private static void EditTheSecondTableDuringTheNextRead(MainWindowViewModel vm)
    {
        vm.ResourceReadStartingForTesting = async () =>
        {
            vm.ResourceReadStartingForTesting = null; // the load of the second table reads too
            vm.SelectedResource = vm.Resources.First(r => r.Key == SecondKey);
            await vm.PendingSelectionTask;
            EditStringTable(vm, "during the reload");
        };
    }

    /// <summary>A package file with one string table (<see cref="OtherKey"/>), the source of a merge.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="key">The key of the string table; <see cref="OtherKey"/> if null.</param>
    private async Task<string> CreateSourcePackageAsync(string name = "source.package", ResourceKey? key = null)
    {
        var path = Path.Combine(_tempDir, name);
        await using var package = DbpfPackage.CreateNew();
        var other = new StblResource(key ?? OtherKey, ReadOnlyMemory<byte>.Empty);
        other.Add(0x00000002, "from the source");
        package.AddResource(key ?? OtherKey, other.Data);
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    /// <summary>The close of the package or of the window, as the tests run it.</summary>
    public enum CloseKind
    {
        Package,
        Window,
    }

    private static Task<bool> CloseAsync(MainWindowViewModel vm, CloseKind kind) =>
        (kind == CloseKind.Package ? vm.ConfirmClosePackageAsync() : vm.PrepareWindowCloseAsync())
            .WaitAsync(TimeSpan.FromSeconds(30));

    [Theory]
    [InlineData(CloseKind.Package)]
    [InlineData(CloseKind.Window)]
    public async Task Close_EditDuringTheSaveAsPicker_Cancel_SavesNothingAndKeepsTheEdits(CloseKind kind)
    {
        // Before the fix no prompt asked: the package was saved, the saved file replaced the view, and the edits were
        // lost while the close went on.
        var vm = await NewPackageWithCommittedEditAsync();
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);
        EditWhileThePickerIsOpen(vm, SavedPath);

        var closes = await CloseAsync(vm, kind);

        _dialogs.CommitPrompts.Should().ContainSingle("Save As asks about the edits made while its picker was open");
        closes.Should().BeFalse("Cancel stops the close");
        File.Exists(SavedPath).Should().BeFalse("Cancel saves nothing");
        vm.PackagePath.Should().BeEmpty("the new package stays open");
        vm.IsPackageDirty.Should().BeTrue();
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        EditorValue(vm).Should().Be("during the picker");
    }

    [Theory]
    [InlineData(CloseKind.Package)]
    [InlineData(CloseKind.Window)]
    public async Task Close_EditDuringTheSaveAsPicker_Commit_SavesTheEdits(CloseKind kind)
    {
        var vm = await NewPackageWithCommittedEditAsync();
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        EditWhileThePickerIsOpen(vm, SavedPath);

        var closes = await CloseAsync(vm, kind);

        _dialogs.CommitPrompts.Should().ContainSingle();
        closes.Should().BeTrue();
        vm.PackagePath.Should().Be(SavedPath);
        (await PackageValueAsync(vm)).Should().Be("during the picker", "the committed edits are in the saved file");
    }

    [Theory]
    [InlineData(CloseKind.Package)]
    [InlineData(CloseKind.Window)]
    public async Task Close_EditDuringTheSaveAsPicker_Discard_SavesWithoutTheEdits(CloseKind kind)
    {
        var vm = await NewPackageWithCommittedEditAsync();
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        EditWhileThePickerIsOpen(vm, SavedPath);

        var closes = await CloseAsync(vm, kind);

        _dialogs.CommitPrompts.Should().ContainSingle();
        closes.Should().BeTrue();
        vm.PackagePath.Should().Be(SavedPath);
        (await PackageValueAsync(vm)).Should().Be("committed", "the user discarded the edits");
    }

    [Theory]
    [InlineData(CloseKind.Package)]
    [InlineData(CloseKind.Window)]
    public async Task Close_EditDuringTheSaveAsPicker_PickerCancelled_KeepsTheEditsAndStops(CloseKind kind)
    {
        // A cancelled picker saves nothing and clears nothing, so the edits stay with no prompt.
        var vm = await NewPackageWithCommittedEditAsync();
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        EditWhileThePickerIsOpen(vm, path: null);

        var closes = await CloseAsync(vm, kind);

        _dialogs.CommitPrompts.Should().BeEmpty();
        closes.Should().BeFalse("a cancelled picker stops the close");
        vm.HasOpenPackage.Should().BeTrue();
        vm.IsPackageDirty.Should().BeTrue();
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        EditorValue(vm).Should().Be("during the picker");
    }

    [Theory]
    [InlineData(CloseKind.Package)]
    [InlineData(CloseKind.Window)]
    public async Task Close_EditDuringTheSavePrompt_SaveAsAsksAboutIt(CloseKind kind)
    {
        // The save prompt is open before the picker. Edits made then were not asked about either, and Save As cleared
        // them in the same way.
        var vm = await NewPackageWithCommittedEditAsync();
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);
        _dialogs.SavePaths.Enqueue(SavedPath);
        _dialogs.WhileSavePromptIsShown = () =>
        {
            EditStringTable(vm, "during the save prompt");
            return Task.CompletedTask;
        };

        var closes = await CloseAsync(vm, kind);

        _dialogs.CommitPrompts.Should().ContainSingle();
        closes.Should().BeFalse();
        File.Exists(SavedPath).Should().BeFalse();
        vm.IsResourceDirty.Should().BeTrue();
        EditorValue(vm).Should().Be("during the save prompt");
    }

    [Fact]
    public async Task SaveAsFromTheMenu_EditDuringThePicker_Cancel_SavesNothingAndKeepsTheEdits()
    {
        var vm = await NewPackageWithCommittedEditAsync();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);
        EditWhileThePickerIsOpen(vm, SavedPath);

        await vm.SaveAsCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().ContainSingle("no edits before the picker, so only Save As after it asks");
        File.Exists(SavedPath).Should().BeFalse();
        vm.PackagePath.Should().BeEmpty();
        vm.IsResourceDirty.Should().BeTrue();
        EditorValue(vm).Should().Be("during the picker");
    }

    [Fact]
    public async Task SaveAsFromTheMenu_EditDuringThePicker_Commit_SavesTheEdits()
    {
        var vm = await NewPackageWithCommittedEditAsync();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        EditWhileThePickerIsOpen(vm, SavedPath);

        await vm.SaveAsCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.PackagePath.Should().Be(SavedPath);
        vm.IsPackageDirty.Should().BeFalse();
        (await PackageValueAsync(vm)).Should().Be("during the picker");
    }

    [Fact]
    public async Task SaveFromTheMenu_OfANewPackage_EditDuringThePicker_Cancel_SavesNothingAndKeepsTheEdits()
    {
        // Save of a package with no file runs Save As, with the same picker.
        var vm = await NewPackageWithCommittedEditAsync();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);
        EditWhileThePickerIsOpen(vm, SavedPath);

        await vm.SaveCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().ContainSingle();
        File.Exists(SavedPath).Should().BeFalse();
        vm.IsResourceDirty.Should().BeTrue();
        EditorValue(vm).Should().Be("during the picker");
    }

    [Fact]
    public async Task SaveAsFromTheMenu_NoEditDuringThePicker_AsksNothingAfterIt()
    {
        var vm = await NewPackageWithCommittedEditAsync();
        _dialogs.SavePaths.Enqueue(SavedPath);

        await vm.SaveAsCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().BeEmpty();
        vm.PackagePath.Should().Be(SavedPath);
        (await PackageValueAsync(vm)).Should().Be("committed");
    }

    [Fact]
    public async Task SaveAsFromTheMenu_DiscardAfterThePicker_EditOfAnotherRowDuringTheReload_AsksAboutIt()
    {
        // Discard at the prompt after the picker loads the resource again, and that read awaits. Edits that the user
        // makes in another row during the read were not asked about. Before the fix Save As went on, and the saved
        // file replaced the view with those edits in it.
        var vm = await NewPackageWithCommittedEditAsync(withSecondTable: true);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the edits made while the picker was open
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel); // the edits made during the reload
        EditWhileThePickerIsOpen(vm, SavedPath);
        EditTheSecondTableDuringTheNextRead(vm);

        await vm.SaveAsCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().HaveCount(2, "Save As asks again about the edits made during the reload");
        File.Exists(SavedPath).Should().BeFalse("Cancel saves nothing");
        vm.PackagePath.Should().BeEmpty();
        vm.SelectedResource!.Key.Should().Be(SecondKey);
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        EditorValue(vm).Should().Be("during the reload");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveFromTheMenu_DiscardBeforeThePicker_EditOfAnotherRowDuringTheReload_AsksAfterThePicker(bool saveAs)
    {
        // The same read, after Discard at the prompt of the menu command, before the picker. The command must not
        // pass the edits that the editor holds after that read as the edits that its prompt asked about.
        var vm = await NewPackageWithCommittedEditAsync(withSecondTable: true);
        EditStringTable(vm, "before the save");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the prompt of the menu command
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel); // the edits made during the reload
        _dialogs.SavePaths.Enqueue(SavedPath);
        EditTheSecondTableDuringTheNextRead(vm);

        await (saveAs ? vm.SaveAsCommand : vm.SaveCommand).ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().HaveCount(2, "Save As asks about the edits made during the reload");
        File.Exists(SavedPath).Should().BeFalse("Cancel saves nothing");
        vm.SelectedResource!.Key.Should().Be(SecondKey);
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        EditorValue(vm).Should().Be("during the reload");
    }

    [Fact]
    public async Task SaveAsFromTheMenu_EditsThatNoCommandCanWrite_CommitAfterThePicker_AsksOnceAndSaves()
    {
        // The view of a resource that cannot be parsed has no editor and no wrapper. It raises no edit signal, so the
        // window cannot mark it as changed, and the test sets the flag itself. Commit finds nothing that it can write
        // (CommitResult.NothingToCommit) and leaves the flag. Save As must take that for an answer: it must not ask the
        // same question again with no end.
        var vm = await NewPackageWithCommittedEditAsync(withDamagedTable: true);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.SavePaths.Enqueue(SavedPath);
        _dialogs.WhileSavePathPickerIsShown = async () =>
        {
            vm.SelectedResource = vm.Resources.First(r => r.Key == DamagedKey);
            await vm.PendingSelectionTask;
            vm.CurrentEditorViewModel.Should().NotBeAssignableTo<IResourceEditorViewModel>();
            vm.IsResourceDirty = true;
        };

        await vm.SaveAsCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.CommitPrompts.Should().ContainSingle("Commit left the edits, and they were asked about");
        vm.PackagePath.Should().Be(SavedPath, "Save As goes on after the answer");
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveFromTheMenu_EditsThatNoCommandCanWrite_CommitBeforeThePicker_DoesNotAskAgainAfterIt(bool saveAs)
    {
        // The prompt of the menu command asked about these edits, and Commit left them (see the test above). The
        // command passes them to Save As as asked about, so the prompt after the picker does not ask a second time.
        var vm = await NewPackageWithCommittedEditAsync(withDamagedTable: true);
        vm.SelectedResource = vm.Resources.First(r => r.Key == DamagedKey);
        await vm.PendingSelectionTask;
        vm.IsResourceDirty = true;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.SavePaths.Enqueue(SavedPath);

        await (saveAs ? vm.SaveAsCommand : vm.SaveCommand).ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.CommitPrompts.Should().ContainSingle("only the prompt of the menu command asks");
        vm.PackagePath.Should().Be(SavedPath);
    }

    /// <summary>
    /// While the first commit prompt is open, the user selects the table that cannot be parsed. The question of the
    /// selection change gets Discard, which drops the edits of the first prompt, and the user marks the new view as
    /// changed. The answer Discard to the first prompt is then for edits that are gone, so the prompt asks about the
    /// new edits, and Commit leaves them (CommitResult.NothingToCommit). Queue: the first prompt, the selection change,
    /// the question about the new edits.
    /// </summary>
    private void EndTheEditsAndMakeEditsThatNoCommandCanWriteWhileThePromptIsOpen(MainWindowViewModel vm)
    {
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the first prompt, about the string table
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the selection change
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the question about the new edits
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            vm.SelectedResource = vm.Resources.First(r => r.Key == DamagedKey);
            await vm.PendingSelectionTask;
            vm.CurrentEditorViewModel.Should().NotBeAssignableTo<IResourceEditorViewModel>();
            vm.IsResourceDirty = true;
        };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveFromTheMenu_TheEditsEndWhileThePromptIsOpen_ThePromptAsksAboutTheNewEdits_SaveAsDoesNotAskAgain(
        bool saveAs)
    {
        // Issue #246: the edits that were asked about are the ones that the prompt reports (ResolvedEdits.EditsLeft),
        // here the edits of its question about the new edits. A rule that compares the edits before the first prompt
        // with the edits after it would find other edits and ask a fourth time after the picker.
        var vm = await NewPackageWithCommittedEditAsync(withDamagedTable: true);
        EditStringTable(vm, "edited");
        EndTheEditsAndMakeEditsThatNoCommandCanWriteWhileThePromptIsOpen(vm);
        _dialogs.SavePaths.Enqueue(SavedPath);

        await (saveAs ? vm.SaveAsCommand : vm.SaveCommand).ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.CommitPrompts.Should().HaveCount(3, "Save As does not ask again about the edits that Commit left");
        vm.PackagePath.Should().Be(SavedPath);
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Theory]
    [InlineData(CloseKind.Package)]
    [InlineData(CloseKind.Window)]
    public async Task Close_TheEditsEndWhileThePromptIsOpen_ThePromptAsksAboutTheNewEdits_SavesAndCloses(
        CloseKind kind)
    {
        // As above, for the close (StoppableRun.EditsAsked): the edits that Commit left were asked about, so Save As
        // does not ask again and the close does not stop for them.
        var vm = await NewPackageWithCommittedEditAsync(withDamagedTable: true);
        EditStringTable(vm, "edited");
        EndTheEditsAndMakeEditsThatNoCommandCanWriteWhileThePromptIsOpen(vm);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Save);
        _dialogs.SavePaths.Enqueue(SavedPath);

        var closes = await CloseAsync(vm, kind);

        _dialogs.CommitPrompts.Should().HaveCount(3, "Save As does not ask again about the edits that Commit left");
        closes.Should().BeTrue();
        File.Exists(SavedPath).Should().BeTrue();
    }

    [Fact]
    public async Task SaveAsFromTheMenu_ChangedFlagWithNoLoadedResource_SavesWithNoPrompt()
    {
        // The flag for uncommitted edits with no loaded resource: no prompt can name such edits, and the prompt method
        // returns at once, with no await. It reports them as left in the editor, which ends the loop of Save As. The
        // window cannot make this state, so the test sets the flag itself.
        var vm = await NewPackageWithCommittedEditAsync();
        _dialogs.SavePaths.Enqueue(SavedPath);
        _dialogs.WhileSavePathPickerIsShown = async () =>
        {
            vm.SelectedResource = null;
            await vm.PendingSelectionTask;
            vm.IsResourceDirty = true;
        };

        // On a thread pool thread: nothing awaits on this path, so a loop that does not end would spin inside
        // ExecuteAsync and never return a task. The wait can then end and name this test.
        await Task.Run(() => vm.SaveAsCommand.ExecuteAsync(null)).WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.CommitPrompts.Should().BeEmpty();
        vm.PackagePath.Should().Be(SavedPath);
    }

    [Fact]
    public async Task SaveAsFromTheMenu_PackageClosedWhileThePromptAfterThePickerIsOpen_KeepsTheStatusOfTheClose()
    {
        // The prompt after the picker is an await too. A close of the package while it is open takes the edits with
        // it, and Save As then stops with no status of its own: a text about the file picker would be wrong, and it
        // would hide the status of the close.
        var vm = await NewPackageWithCommittedEditAsync();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        EditWhileThePickerIsOpen(vm, SavedPath);
        string? statusOfTheClose = null;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the commit prompt of the close
            _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
            await vm.ClosePackageCommand.ExecuteAsync(null);
            statusOfTheClose = vm.StatusMessage;
        };

        await vm.SaveAsCommand.ExecuteAsync(null);

        vm.HasOpenPackage.Should().BeFalse();
        File.Exists(SavedPath).Should().BeFalse("the package of the picker is gone, so nothing is saved");
        statusOfTheClose.Should().NotBeNull("the close ran while the prompt was open");
        vm.StatusMessage.Should().Be(statusOfTheClose, "Save As sets no status after the package is gone");
    }

    // Issue #245. The auto-save of an import into a package with no file is a Save As, which clears the editor. It
    // runs under the busy state of the import, where no commit prompt can run. Before #242 it saved and the edits went
    // with the editor; after #242 it refused, and the import stopped after the first source package. Now the import
    // asks at its start, before it imports anything, with the busy state released for the questions: the auto-save
    // question, then the commit prompt.

    private static readonly ResourceKey SecondSourceKey = new(0x220557DA, 0, 0x5555);

    /// <summary>Two source packages: <see cref="OtherKey"/> and <see cref="SecondSourceKey"/>.</summary>
    private async Task<IReadOnlyList<string>> CreateTwoSourcePackagesAsync() =>
        [await CreateSourcePackageAsync("source1.package"),
            await CreateSourcePackageAsync("source2.package", SecondSourceKey)];

    private static async Task<List<ResourceKey>> KeysOnDiskAsync(string path)
    {
        await using var package = await DbpfPackage.OpenAsync(path);
        return [.. package.Resources.Where(e => !e.IsDeleted).Select(e => e.Key)];
    }

    /// <summary>
    /// What the window looked like when the auto-save question was shown: how many commit prompts came before it, and
    /// whether the busy state was held.
    /// </summary>
    private readonly List<(int CommitPromptsBefore, bool Busy)> _autoSaveQuestions = [];

    /// <summary>Records each auto-save question in <see cref="_autoSaveQuestions"/> and answers it.</summary>
    private void AnswerTheAutoSaveQuestion(MainWindowViewModel vm, YesNoCancelResult answer)
    {
        _ops.YesNoCancelAnswer = answer;
        _ops.WhileYesNoCancelIsShown = () =>
        {
            _autoSaveQuestions.Add((_dialogs.CommitPrompts.Count, vm.IsBusy));
            return Task.CompletedTask;
        };
    }

    [Theory]
    [InlineData(CommitPromptResult.Commit, "before the import")]
    [InlineData(CommitPromptResult.Discard, "committed")]
    public async Task MergeWithAutoSave_IntoANewPackageWithUncommittedEdits_AsksFirstAndImportsAndSavesEverySource(
        CommitPromptResult answer, string savedValue)
    {
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the import");
        _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
        AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.Yes);
        _dialogs.CommitAnswers.Enqueue(answer);
        _dialogs.SavePaths.Enqueue(SavedPath);

        await vm.MergePackagesCommand.ExecuteAsync(null);

        _autoSaveQuestions.Should().Equal([(0, false)],
            "the import asks once, before the commit prompt, with the busy state released");
        _ops.Calls.IndexOf(nameof(IResourceOpsDialogService.ShowImportBatchAsync)).Should()
            .BeLessThan(_ops.Calls.IndexOf(nameof(IResourceOpsDialogService.AskYesNoCancelAsync)),
                "the Import Batch dialog comes first, as in legacy");
        _dialogs.CommitPrompts.Should().ContainSingle();
        _dialogs.SavePathRequests.Should().ContainSingle("the first auto-save is a Save As, the second a save");
        _ops.Messages.Should().BeEmpty("the import ran to its end");
        vm.IsBusy.Should().BeFalse();
        vm.PackagePath.Should().Be(SavedPath);
        vm.IsPackageDirty.Should().BeFalse();
        (await KeysOnDiskAsync(SavedPath)).Should().Contain([StblKey, OtherKey, SecondSourceKey],
            "every source package was imported and saved");
        (await PackageValueAsync(vm)).Should().Be(savedValue);
    }

    [Fact]
    public async Task MergeWithAutoSave_IntoANewPackageWithUncommittedEdits_CancelAtTheCommitPrompt_ImportsNothing()
    {
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the import");
        _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
        AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.Yes);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);

        await vm.MergePackagesCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().ContainSingle();
        _dialogs.SavePathRequests.Should().BeEmpty();
        vm.Resources.Should().NotContain(r => r.Key == OtherKey || r.Key == SecondSourceKey, "nothing was imported");
        vm.PackagePath.Should().BeEmpty();
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        EditorValue(vm).Should().Be("before the import");
        _ops.Messages.Should().BeEmpty();
        vm.StatusMessage.Should().Be(ImportCancelledAtTheCommitPrompt,
            "the status says why nothing was imported, and does not keep an older text");
        vm.IsBusy.Should().BeFalse();
    }

    /// <summary>The status after Cancel at the commit prompt before an import of packages.</summary>
    private const string ImportCancelledAtTheCommitPrompt = "Import not started. The commit prompt was cancelled";

    [Fact]
    public async Task MergeWithAutoSave_IntoANewPackageWithUncommittedEdits_NoAutoSave_AsksNoCommitPromptAndImportsAll()
    {
        // No Save As runs, so the editor is not cleared, and a commit prompt would ask for nothing.
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the import");
        _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
        AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.No);

        await vm.MergePackagesCommand.ExecuteAsync(null);

        _autoSaveQuestions.Should().ContainSingle("the import does not ask a second time under the busy state");
        _dialogs.CommitPrompts.Should().BeEmpty();
        _dialogs.SavePathRequests.Should().BeEmpty();
        vm.Resources.Should().Contain(r => r.Key == OtherKey).And.Contain(r => r.Key == SecondSourceKey);
        vm.PackagePath.Should().BeEmpty();
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        EditorValue(vm).Should().Be("before the import");
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task MergeWithAutoSave_IntoANewPackageWithUncommittedEdits_CancelAtTheAutoSaveQuestion_ImportsNothing()
    {
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the import");
        _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
        AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.Cancel);

        await vm.MergePackagesCommand.ExecuteAsync(null);

        _autoSaveQuestions.Should().ContainSingle();
        _dialogs.CommitPrompts.Should().BeEmpty();
        vm.Resources.Should().NotContain(r => r.Key == OtherKey || r.Key == SecondSourceKey);
        vm.IsResourceDirty.Should().BeTrue();
        EditorValue(vm).Should().Be("before the import");
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task MergeWithAutoSave_IntoAPackageWithAFileAndUncommittedEdits_AsksAsBeforeUnderTheBusyState()
    {
        // The auto-save of a package with a file is a save, which does not clear the editor: no early question, no
        // commit prompt, and the edits stay uncommitted.
        var vm = await NewPackageWithCommittedEditAsync();
        _dialogs.SavePaths.Enqueue(SavedPath);
        await vm.SaveAsCommand.ExecuteAsync(null);
        vm.PackagePath.Should().Be(SavedPath);
        await SelectStringTableAsync(vm);
        EditStringTable(vm, "before the import");
        _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
        AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.Yes);

        await vm.MergePackagesCommand.ExecuteAsync(null);

        _autoSaveQuestions.Should().Equal([(0, true)], "the import asks under its busy state, as before");
        _dialogs.CommitPrompts.Should().BeEmpty();
        (await KeysOnDiskAsync(SavedPath)).Should().Contain([OtherKey, SecondSourceKey]);
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        EditorValue(vm).Should().Be("before the import");
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task ImportDbcWithAutoSaveAlways_IntoANewPackageWithUncommittedEdits_Commit_ImportsAndSavesEverySource()
    {
        var setting = SettingsService.Instance.Settings.PromptDbcAutosave;
        try
        {
            // The setting off: the state is Always, so only the commit prompt comes.
            SettingsService.Instance.Settings.PromptDbcAutosave = false;
            var vm = await NewPackageWithCommittedEditAsync();
            EditStringTable(vm, "before the import");
            _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
            AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.Cancel);
            _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
            _dialogs.SavePaths.Enqueue(SavedPath);

            await vm.ImportDbcCommand.ExecuteAsync(null);

            _autoSaveQuestions.Should().BeEmpty();
            _dialogs.CommitPrompts.Should().ContainSingle();
            vm.PackagePath.Should().Be(SavedPath);
            (await KeysOnDiskAsync(SavedPath)).Should().Contain([StblKey, OtherKey, SecondSourceKey]);
            (await PackageValueAsync(vm)).Should().Be("before the import");
            vm.IsBusy.Should().BeFalse();
        }
        finally
        {
            SettingsService.Instance.Settings.PromptDbcAutosave = setting;
        }
    }

    /// <summary>The commands that import packages and can auto-save.</summary>
    public enum PackageImportCommand
    {
        ImportFromPackage,
        ReplaceFromPackages,
        BatchImport,
        DroppedPackage,
    }

    [Theory]
    [InlineData(PackageImportCommand.ImportFromPackage)]
    [InlineData(PackageImportCommand.ReplaceFromPackages)]
    [InlineData(PackageImportCommand.BatchImport)]
    [InlineData(PackageImportCommand.DroppedPackage)]
    public async Task EveryImportOfPackagesWithAutoSave_IntoANewPackageWithUncommittedEdits_Commit_SavesWithTheEdit(
        PackageImportCommand command)
    {
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the import");
        var sources = await CreateTwoSourcePackagesAsync();
        AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.Yes);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.SavePaths.Enqueue(SavedPath);

        switch (command)
        {
            case PackageImportCommand.ImportFromPackage:
                _ops.Packages.Enqueue(sources);
                await vm.ImportFromPackageCommand.ExecuteAsync(null);
                break;
            case PackageImportCommand.ReplaceFromPackages:
                // The selection is the string table, which the sources do not hold: nothing is replaced, and the
                // auto-save still runs after each source package (as in legacy, Import.cs lines 164-195 and 485-488).
                _ops.Packages.Enqueue(sources);
                await vm.ReplaceFromPackagesCommand.ExecuteAsync(null);
                break;
            case PackageImportCommand.BatchImport:
                await vm.ImportBatchFilesAsync(sources, "Batch Import");
                break;
            case PackageImportCommand.DroppedPackage:
                await vm.ImportDroppedFilesAsync([sources[0]]);
                break;
        }

        _autoSaveQuestions.Should().Equal([(0, false)]);
        _dialogs.CommitPrompts.Should().ContainSingle();
        _ops.Messages.Should().BeEmpty("the import ran to its end");
        vm.PackagePath.Should().Be(SavedPath);
        vm.IsPackageDirty.Should().BeFalse();
        var keys = await KeysOnDiskAsync(SavedPath);
        if (command != PackageImportCommand.ReplaceFromPackages) keys.Should().Contain(OtherKey);
        if (command is PackageImportCommand.ImportFromPackage or PackageImportCommand.BatchImport)
        {
            keys.Should().Contain(SecondSourceKey);
        }
        (await PackageValueAsync(vm)).Should().Be("before the import");
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task MergeWithAutoSave_IntoANewPackage_EditsThatNoCommandCanWrite_Commit_ImportsAndSaves()
    {
        // Commit leaves these edits (CommitResult.NothingToCommit), and the prompt reports them as asked about. The
        // auto-save takes that token: without it, Save As refused again after the first source package.
        var vm = await NewPackageWithCommittedEditAsync(withDamagedTable: true);
        vm.SelectedResource = vm.Resources.First(r => r.Key == DamagedKey);
        await vm.PendingSelectionTask;
        vm.CurrentEditorViewModel.Should().NotBeAssignableTo<IResourceEditorViewModel>();
        vm.IsResourceDirty = true;
        _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
        AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.Yes);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.SavePaths.Enqueue(SavedPath);

        await vm.MergePackagesCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.CommitPrompts.Should().ContainSingle("Commit left the edits, and they were asked about");
        _ops.Messages.Should().BeEmpty();
        vm.PackagePath.Should().Be(SavedPath);
        (await KeysOnDiskAsync(SavedPath)).Should().Contain([OtherKey, SecondSourceKey]);
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task MergeWithAutoSave_DiscardThenAnEditOfAnotherRowDuringTheReload_AsksAgainBeforeTheImport()
    {
        // Discard loads the resource again, and that read awaits. Edits made in another row meanwhile were not asked
        // about, and the auto-save would refuse for them: the import asks again before it starts. Cancel then stops it
        // before it imports anything.
        var vm = await NewPackageWithCommittedEditAsync(withSecondTable: true);
        EditStringTable(vm, "before the import");
        _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
        AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.Yes);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);
        EditTheSecondTableDuringTheNextRead(vm);

        await vm.MergePackagesCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().HaveCount(2);
        _dialogs.SavePathRequests.Should().BeEmpty();
        vm.Resources.Should().NotContain(r => r.Key == OtherKey || r.Key == SecondSourceKey, "nothing was imported");
        vm.SelectedResource!.Key.Should().Be(SecondKey);
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        EditorValue(vm).Should().Be("during the reload");
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task MergeWithAutoSave_PackageClosedWhileTheCommitPromptIsOpen_DoesNotImport()
    {
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the import");
        _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
        AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.Yes);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the commit prompt of the close
            _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
            await vm.ClosePackageCommand.ExecuteAsync(null);
        };

        await vm.MergePackagesCommand.ExecuteAsync(null);

        vm.HasOpenPackage.Should().BeFalse();
        _dialogs.SavePathRequests.Should().BeEmpty();
        File.Exists(SavedPath).Should().BeFalse();
        _ops.Messages.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Import stopped: the package is no longer open",
            "the same status as when the package goes while the auto-save question is open");
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task MergeWithAutoSave_PackageReplacedWhileTheAutoSaveQuestionIsOpen_DoesNotImport()
    {
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the import");
        _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        _ops.WhileYesNoCancelIsShown = async () =>
        {
            _ops.WhileYesNoCancelIsShown = null;
            _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the commit prompt of the close
            _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
            await vm.NewPackageCommand.ExecuteAsync(null);
        };

        await vm.MergePackagesCommand.ExecuteAsync(null);

        vm.HasOpenPackage.Should().BeTrue("the new package of the other command is open");
        vm.Resources.Should().BeEmpty("nothing was imported into the new package");
        _dialogs.CommitPrompts.Should().ContainSingle("only the close asked");
        _dialogs.SavePathRequests.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Import stopped: the package is no longer open");
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task MergeWithAutoSave_EditDuringThePickerOfTheAutoSave_RefusesTheSaveAndKeepsTheEdits()
    {
        // The window disables the editor while the import holds the busy state, so a user cannot do this. The view
        // model still must not open a commit prompt there: the prompt and the commit refuse under the busy state, and
        // the report of the import would then give the busy state as the reason.
        var vm = await NewPackageWithCommittedEditAsync();
        _ops.Packages.Enqueue([await CreateSourcePackageAsync()]);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes; // auto-save after each package
        EditWhileThePickerIsOpen(vm, SavedPath);

        await vm.MergePackagesCommand.ExecuteAsync(null);

        _dialogs.SavePathRequests.Should().ContainSingle("the editor had no edits before the picker");
        _dialogs.CommitPrompts.Should().BeEmpty("no commit prompt can run under the busy state of the import");
        File.Exists(SavedPath).Should().BeFalse();
        vm.PackagePath.Should().BeEmpty();
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        EditorValue(vm).Should().Be("during the picker");
        _ops.Messages.Should().ContainSingle().Which.Should()
            .Contain("the auto-save did not save the package")
            .And.Contain(MainWindowViewModel.OwnerSaveRefusedForUncommittedEdits);
        vm.IsBusy.Should().BeFalse();
    }

    // The review of issue #245: the same answer to the same question means the same thing, the holder of the import
    // keeps its identity across the questions (BusyOperation.Suspend and TryResume), and each stop says why.

    /// <summary>A loose resource file (not a package) for a Batch Import, with a TGIN name.</summary>
    private static readonly ResourceKey LooseKey = new(0x220557DA, 0, 0x6666);

    /// <summary>The two source packages of <see cref="CreateTwoSourcePackagesAsync"/> and a loose resource file.</summary>
    private async Task<IReadOnlyList<string>> CreateBatchWithPackagesAndALooseFileAsync()
    {
        var loose = "/batch/" + Tgin.From(LooseKey).ToFileName();
        var table = new StblResource(LooseKey, ReadOnlyMemory<byte>.Empty);
        table.Add(0x00000004, "loose");
        _fileSystem.SetupFile(loose, table.Data.ToArray());
        return [.. await CreateTwoSourcePackagesAsync(), loose];
    }

    [Fact]
    public async Task BatchImport_IntoANewPackageWithUncommittedEdits_CancelAtTheAutoSaveQuestion_ImportsTheLooseFiles()
    {
        // Cancel at the auto-save question skips the source packages, and the other files are imported, as when the
        // question is asked under the busy state (legacy Import.cs lines 336-337 and 696-712). Before, the early
        // question ended the whole command.
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the import");
        AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.Cancel);

        await vm.ImportBatchFilesAsync(await CreateBatchWithPackagesAndALooseFileAsync(), "Batch Import");

        _autoSaveQuestions.Should().Equal([(0, false)], "the question is asked with the busy state released");
        _dialogs.CommitPrompts.Should().BeEmpty();
        vm.Resources.Should().Contain(r => r.Key == LooseKey, "the loose file is imported");
        vm.Resources.Should().NotContain(r => r.Key == OtherKey || r.Key == SecondSourceKey,
            "the source packages are skipped");
        vm.StatusMessage.Should().Be("Imported 1 of 1 file(s)");
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        EditorValue(vm).Should().Be("before the import");
        _ops.Messages.Should().BeEmpty();
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task BatchImport_IntoANewPackageWithUncommittedEdits_CancelAtTheCommitPrompt_ImportsNothing()
    {
        // Cancel at the commit prompt means "do not do this": no source package and no loose file is imported.
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the import");
        AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.Yes);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);

        await vm.ImportBatchFilesAsync(await CreateBatchWithPackagesAndALooseFileAsync(), "Batch Import");

        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.Resources.Should().NotContain(r => r.Key == LooseKey || r.Key == OtherKey || r.Key == SecondSourceKey);
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        EditorValue(vm).Should().Be("before the import");
        _ops.Messages.Should().BeEmpty();
        vm.StatusMessage.Should().Be(ImportCancelledAtTheCommitPrompt);
        vm.IsBusy.Should().BeFalse();
    }

    /// <summary>The commands of <see cref="EveryImportOfPackages_CancelAtTheCommitPrompt_ImportsNothing"/>.</summary>
    public enum NotStartedImportCommand
    {
        ImportFromPackage,
        ReplaceFromPackages,
        DroppedPackage,
        PastedPackage,
    }

    [Theory]
    [InlineData(NotStartedImportCommand.ImportFromPackage)]
    [InlineData(NotStartedImportCommand.ReplaceFromPackages)]
    [InlineData(NotStartedImportCommand.DroppedPackage)]
    [InlineData(NotStartedImportCommand.PastedPackage)]
    public async Task EveryImportOfPackages_CancelAtTheCommitPrompt_ImportsNothing(NotStartedImportCommand command)
    {
        // Each command tests for ImportEnd.NotStarted after the questions, and ends there. Merge Packages and Batch
        // Import have their own tests above. In these commands only the end of the holder and
        // ReportPackageImportEndAsync come after that test, and that method throws for a result that did not start
        // (issue #248). So this theory fails for a command that leaves out the test, and it pins the behavior of the
        // whole command (the status, nothing imported, the edits kept, no report). In Batch Import (its loose files)
        // and Import DBC (its clean up) a write comes after the test, where the gate throws for the released holder.
        // The dropped package and the pasted package (one file) both run ImportSingleFileAsync: they differ in the
        // route to it, not in the test of NotStarted that comes after the import.
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the import");
        var sources = await CreateTwoSourcePackagesAsync();
        AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.Yes);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);

        switch (command)
        {
            case NotStartedImportCommand.ImportFromPackage:
                _ops.Packages.Enqueue(sources);
                await vm.ImportFromPackageCommand.ExecuteAsync(null);
                break;
            case NotStartedImportCommand.ReplaceFromPackages:
                _ops.Packages.Enqueue(sources);
                await vm.ReplaceFromPackagesCommand.ExecuteAsync(null);
                break;
            case NotStartedImportCommand.DroppedPackage:
                await vm.ImportDroppedFilesAsync([sources[0]]);
                break;
            case NotStartedImportCommand.PastedPackage:
                _clipboard.Files = [sources[0]];
                await vm.PasteResourceCommand.ExecuteAsync(null);
                break;
        }

        _autoSaveQuestions.Should().Equal([(0, false)]);
        _dialogs.CommitPrompts.Should().ContainSingle();
        _dialogs.SavePathRequests.Should().BeEmpty();
        vm.Resources.Should().NotContain(r => r.Key == OtherKey || r.Key == SecondSourceKey, "nothing was imported");
        vm.PackagePath.Should().BeEmpty();
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        EditorValue(vm).Should().Be("before the import");
        _ops.Messages.Should().BeEmpty("the command ends with no report");
        vm.StatusMessage.Should().Be(ImportCancelledAtTheCommitPrompt);
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task ImportDbc_IntoANewPackageWithUncommittedEdits_CancelAtTheCommitPrompt_ImportsNothing_NoCleanUp()
    {
        var setting = SettingsService.Instance.Settings.PromptDbcAutosave;
        try
        {
            // The setting off: the state is Always, so only the commit prompt comes.
            SettingsService.Instance.Settings.PromptDbcAutosave = false;
            var vm = await NewPackageWithCommittedEditAsync();

            // A Sims3Pack manifest, which the clean up deletes: it stays if the clean up does not run.
            var manifest = vm.NewResourceForOutsideChange(new ResourceKey(0x73E93EEB, 0, 0x1), new byte[] { 1 },
                ImportDuplicateHandling.Allow, compress: false, replacing: null)!.Entry;
            EditStringTable(vm, "before the import");
            _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
            _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);

            await vm.ImportDbcCommand.ExecuteAsync(null);

            _dialogs.CommitPrompts.Should().ContainSingle();
            _dialogs.SavePathRequests.Should().BeEmpty();
            vm.Resources.Should().NotContain(r => r.Key == OtherKey || r.Key == SecondSourceKey, "nothing was imported");
            manifest.IsDeleted.Should().BeFalse("the clean up did not run");
            vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
            EditorValue(vm).Should().Be("before the import");
            _ops.Messages.Should().BeEmpty("the command ends with no report");
            vm.StatusMessage.Should().Be(ImportCancelledAtTheCommitPrompt);
            vm.IsBusy.Should().BeFalse();
        }
        finally
        {
            SettingsService.Instance.Settings.PromptDbcAutosave = setting;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BatchImport_StopBeforeTheQuestions_AsksNothing_ImportsNothing_AndReportsTheStop(bool withFile)
    {
        // This tests the rule of the view model: a Stop pressed before the import, at any await before it, ends it
        // before its questions. The test stops the holder inside the mocked Import Batch dialog, which the real dialog
        // does not allow (it is modal, and Stop is not offered while a dialog of the holder waits for an answer, issue
        // #319); the place where a user can press Stop before the import is the folder walk.
        // Before, the questions disposed the holder and took a new one, and the stop was lost: the import asked and
        // ran. A package with a file asks nothing either now, and both report the stop the same way.
        var vm = await NewPackageWithCommittedEditAsync();
        if (withFile)
        {
            _dialogs.SavePaths.Enqueue(SavedPath);
            await vm.SaveAsCommand.ExecuteAsync(null);
            vm.PackagePath.Should().Be(SavedPath);
            await SelectStringTableAsync(vm);
        }
        EditStringTable(vm, "before the import");
        AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.Yes);
        _ops.WhileImportBatchIsShown = () =>
        {
            vm.CanStopBusy.Should().BeFalse("no Stop while the dialog waits for an answer");
            vm.BusyStateForTesting.Holder!.RequestStop();
            return Task.CompletedTask;
        };

        await vm.ImportBatchFilesAsync(await CreateBatchWithPackagesAndALooseFileAsync(), "Batch Import");

        _autoSaveQuestions.Should().BeEmpty("an import that was stopped asks nothing");
        _dialogs.CommitPrompts.Should().BeEmpty();
        vm.Resources.Should().NotContain(r => r.Key == LooseKey || r.Key == OtherKey || r.Key == SecondSourceKey);
        vm.LastStopReport.Should().Be(
            new StopReport(0, 2, StopUnit.SourcePackagesImported, new StopPackageState.NotChanged()) { OtherFilesNotImported = 1 });
        _ops.Messages.Should().BeEmpty("the import did not change the package");
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task MergeWithAutoSave_AnotherOperationTakesTheBusyStateWhileTheQuestionIsOpen_ImportsNothing_NoHolderLeaks()
    {
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the import");
        _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        MainWindowViewModel.BusyOperation? other = null;
        _ops.WhileYesNoCancelIsShown = () =>
        {
            // The import released the busy state for its question, so another operation can take it.
            vm.IsBusy.Should().BeFalse();
            other = vm.TryBeginBusy("Duplicating", "resources");
            other.Should().NotBeNull();
            return Task.CompletedTask;
        };

        await vm.MergePackagesCommand.ExecuteAsync(null);

        vm.Resources.Should().NotContain(r => r.Key == OtherKey || r.Key == SecondSourceKey, "nothing was imported");
        _dialogs.CommitPrompts.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Import not started. Duplicating. Wait, or press Stop.");
        vm.IsBusy.Should().BeTrue("the end of the import does not release the state of the other operation");
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");

        other!.Dispose();
        vm.IsBusy.Should().BeFalse("no holder of the import is left");
        using (var next = vm.TryBeginBusy("Importing"))
        {
            next.Should().NotBeNull("the busy state is free after the other operation ended");
        }
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task MergeWithAutoSave_TheEditsEndWhileTheCommitPromptIsOpen_Commit_TheStatusSaysThatTheImportDidNotStart()
    {
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the import");
        _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
        AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.Yes);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            // The busy state is released, so the commit of the editor runs and ends the edits.
            vm.CommitCommand.Execute(null);
            vm.IsResourceDirty.Should().BeFalse();
            return Task.CompletedTask;
        };

        await vm.MergePackagesCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Import not started. "
            + "Nothing committed: the changes were already committed or dropped while the prompt was open");
        vm.Resources.Should().NotContain(r => r.Key == OtherKey || r.Key == SecondSourceKey, "nothing was imported");
        _dialogs.SavePathRequests.Should().BeEmpty();
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task MergeWithAutoSave_DiscardAndTheReloadFails_TheStatusSaysThatNothingWasImported()
    {
        // The reload after Discard is the one of a save, but nothing was saved and "Save again" is the wrong action:
        // the import has its own text.
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the import");
        _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
        AnswerTheAutoSaveQuestion(vm, YesNoCancelResult.Yes);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            _viewFactoryFailure = new InvalidOperationException("the view cannot be made");
            return Task.CompletedTask;
        };

        await vm.MergePackagesCommand.ExecuteAsync(null);
        _viewFactoryFailure = null;

        vm.StatusMessage.Should().Be("Import not started. The changes to the resource were discarded, but it could "
            + "not be loaded again: the view cannot be made. Run the import again.");
        vm.Resources.Should().NotContain(r => r.Key == OtherKey || r.Key == SecondSourceKey, "nothing was imported");
        vm.IsResourceDirty.Should().BeFalse("the edits were discarded");
        _dialogs.SavePathRequests.Should().BeEmpty();
        vm.IsBusy.Should().BeFalse();
    }

    // The second review of issue #245: the commands that wait for the busy state wake while the questions of the
    // import are open, and the window can close then.

    /// <summary>A string table with the key <see cref="StblKey"/> that holds <paramref name="value"/>.</summary>
    private static byte[] StringTable(string value)
    {
        var table = new StblResource(StblKey, ReadOnlyMemory<byte>.Empty);
        table.Add(0x00000001, value);
        return table.Data.ToArray();
    }

    [Theory]
    [InlineData(CommitPromptResult.Discard)]
    [InlineData(CommitPromptResult.Commit)]
    public async Task MergeWithAutoSave_AHelperCommitWaitsForTheImport_ItAsksWhileTheQuestionIsOpen_NoEditsAreLost(
        CommitPromptResult importAnswer)
    {
        // A helper ends while the import holds the busy state. Its commit waits for the state, wakes when the import
        // releases it for its questions, and asks about the edits in the editor while the auto-save question is open.
        // The import then asks about the same edits, while the prompt of the helper is still open. The prompt of the
        // helper is answered first: Commit writes the edits, and the data of the helper replaces them. The prompt of
        // the import is answered second and finds that its edits ended: Discard drops nothing and the import goes on,
        // Commit commits nothing and the import does not start (as a save does after such a Commit).
        var vm = await NewPackageWithCommittedEditAsync();
        var result = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clipboard = new GatedHelperClipboard(result.Task);
        vm.Clipboard = clipboard;
        var helper = vm.ExecuteHelperAsync(new HelperInstance(
            new HelperDefinition { Id = "test", Label = "Test helper", Command = "sh", Arguments = "-c \"exit 0\"" },
            StblKey.ResourceType, 0, 1));
        await clipboard.WaitUntilTheHelperRunsAsync(helper, () => vm.StatusMessage);
        EditStringTable(vm, "before the import");

        _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the helper: commit the data of the program
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the helper: commit the edits in the editor
        _dialogs.CommitAnswers.Enqueue(importAnswer); // the import: the same edits
        _dialogs.SavePaths.Enqueue(SavedPath);

        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var helperPromptShown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answerTheHelperPrompt = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var busyAtTheHelperPrompt = true;
        var helperStatus = string.Empty;
        vm.WaitingForBusyForTesting = () =>
        {
            // The commit of the helper waits for the import. Its next prompt is the one about the edits.
            _dialogs.WhileCommitPromptIsShown = async () =>
            {
                busyAtTheHelperPrompt = vm.IsBusy;
                _dialogs.WhileCommitPromptIsShown = async () =>
                {
                    // The prompt of the import is open: the prompt of the helper is answered now, and the helper ends
                    // before the prompt of the import is answered.
                    answerTheHelperPrompt.SetResult();
                    await helper.WaitAsync(TimeSpan.FromSeconds(30));
                    helperStatus = vm.StatusMessage;
                };
                helperPromptShown.SetResult();
                await answerTheHelperPrompt.Task.WaitAsync(TimeSpan.FromSeconds(30));
            };
            waiting.TrySetResult();
        };
        _ops.WhileImportBatchIsShown = async () =>
        {
            // The helper ends while the import holds the busy state.
            result.SetResult(StringTable("from the helper"));
            await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30));
            helper.IsCompleted.Should().BeFalse("the commit of the helper waits for the import");
        };
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        _ops.WhileYesNoCancelIsShown = async () =>
        {
            // The import released the busy state for its question: the waiting commit goes on and asks.
            await helperPromptShown.Task.WaitAsync(TimeSpan.FromSeconds(30));
            _autoSaveQuestions.Add((_dialogs.CommitPrompts.Count, vm.IsBusy));
        };

        await vm.MergePackagesCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));
        await helper.WaitAsync(TimeSpan.FromSeconds(30));

        busyAtTheHelperPrompt.Should().BeFalse("the helper asks while the import has released the busy state");
        _autoSaveQuestions.Should().Equal([(2, false)],
            "the prompt of the helper was open while the auto-save question was open");
        _dialogs.CommitQuestions.Should().Equal(
            CommitQuestion.ExternalChanges, CommitQuestion.EditorEdits, CommitQuestion.EditorEdits);
        _dialogs.CommitPrompts.Skip(1).Should().OnlyContain(name => name == _dialogs.CommitPrompts[1],
            "both prompts asked about the same edits");
        helperStatus.Should().Be("Resource updated by Test helper");
        vm.IsBusy.Should().BeFalse();
        vm.IsResourceDirty.Should().BeFalse("no edits are left, and none were dropped with no prompt");
        if (importAnswer == CommitPromptResult.Discard)
        {
            vm.StatusMessage.Should().Be("Imported 2 resource(s)");
            vm.PackagePath.Should().Be(SavedPath);
            (await KeysOnDiskAsync(SavedPath)).Should().Contain([StblKey, OtherKey, SecondSourceKey]);
        }
        else
        {
            vm.StatusMessage.Should().Be("Import not started. "
                + "Nothing committed: the changes were already committed or dropped while the prompt was open");
            vm.PackagePath.Should().BeEmpty();
            vm.Resources.Should().NotContain(r => r.Key == OtherKey || r.Key == SecondSourceKey);
        }
        var live = vm.Resources.Where(r => r.Key == StblKey && !r.IsDeleted).Should().ContainSingle().Subject;
        vm.SelectedResource = null;
        await vm.PendingSelectionTask;
        vm.SelectedResource = live;
        await vm.PendingSelectionTask;
        EditorValue(vm).Should().Be("from the helper",
            "the edits were committed first, and the data of the helper replaced them, as the user chose");
        if (importAnswer == CommitPromptResult.Commit)
        {
            // The package has no file: the replaced entry is still listed, marked deleted, with the committed edits.
            vm.Resources.Should().ContainSingle(r => r.Key == StblKey && r.IsDeleted);
        }
    }

    /// <summary>How the window ends while a question of the import is open.</summary>
    public enum WindowEnd
    {
        /// <summary>The close of the window (it asks about the edits and the save), then the dispose.</summary>
        CloseThenDispose,

        /// <summary>The dispose of the view model alone.</summary>
        Dispose,
    }

    [Theory]
    [InlineData(WindowEnd.CloseThenDispose)]
    [InlineData(WindowEnd.Dispose)]
    public async Task MergeWithAutoSave_TheWindowEndsWhileTheQuestionIsOpen_TheCloseIsNotRefused_NothingIsImported(
        WindowEnd end)
    {
        // The import released the busy state for its question, so the close of the window is not refused (it is
        // refused while an operation holds the state). After the answer the import finds the package gone: it does
        // not start, nothing throws, and no busy state is left.
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the import");
        _ops.Packages.Enqueue(await CreateTwoSourcePackagesAsync());
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        bool? closed = null;
        var busyAtTheClose = true;
        _ops.WhileYesNoCancelIsShown = async () =>
        {
            _ops.WhileYesNoCancelIsShown = null;
            busyAtTheClose = vm.IsBusy;
            if (end == WindowEnd.CloseThenDispose)
            {
                _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the commit prompt of the close
                _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
                closed = await vm.PrepareWindowCloseAsync().WaitAsync(TimeSpan.FromSeconds(30));
            }
            await vm.DisposeAsync();
        };

        var act = () => vm.MergePackagesCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));

        await act.Should().NotThrowAsync();
        busyAtTheClose.Should().BeFalse();
        if (end == WindowEnd.CloseThenDispose) closed.Should().BeTrue("the close of the window is not refused");
        vm.HasOpenPackage.Should().BeFalse();
        vm.IsBusy.Should().BeFalse("no busy state is left");
        vm.CanStopBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Import stopped: the package is no longer open");
        _dialogs.SavePathRequests.Should().BeEmpty();
        File.Exists(SavedPath).Should().BeFalse();
        _ops.Messages.Should().BeEmpty();
        using (var next = vm.TryBeginBusy("Importing"))
        {
            next.Should().NotBeNull("no holder of the import is left");
        }
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task SaveUnderABusyHolder_NewPackageWithUncommittedEdits_RefusesBeforeThePickerAndKeepsTheEdits()
    {
        // The last guard of issue #245 (RefuseUnaskedEditsInOwnerSave): a save that runs as a phase of a holder, with
        // no commit prompt that asked about the edits, refuses before the file picker of its Save As, because the
        // reopen of the saved file would clear the editor.
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the save");

        bool saved;
        using (var busy = vm.TryBeginBusy("Importing", "packages")!)
        {
            saved = await vm.SaveCurrentPackageAsync(busy);
            vm.StatusMessage.Should().Be(MainWindowViewModel.OwnerSaveRefusedForUncommittedEdits);
        }

        saved.Should().BeFalse();
        _dialogs.SavePathRequests.Should().BeEmpty("the save refuses before its file picker");
        _dialogs.CommitPrompts.Should().BeEmpty();
        vm.PackagePath.Should().BeEmpty();
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        EditorValue(vm).Should().Be("before the save");
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task MergeWithAutoSave_IntoANewPackageWithNoUncommittedEdits_Saves()
    {
        var vm = await NewPackageWithCommittedEditAsync();
        _ops.Packages.Enqueue([await CreateSourcePackageAsync()]);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        _dialogs.SavePaths.Enqueue(SavedPath);

        await vm.MergePackagesCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().BeEmpty();
        vm.PackagePath.Should().Be(SavedPath);
        vm.IsPackageDirty.Should().BeFalse();
        vm.Resources.Should().Contain(r => r.Key == OtherKey);
        (await PackageValueAsync(vm)).Should().Be("committed");
    }

    [Fact]
    public async Task SaveCopyAs_EditDuringThePicker_KeepsTheEdits()
    {
        // Save Copy As does not open the copy, so it does not clear the editor: the edits stay with no prompt, and the
        // copy has no uncommitted edits, as in legacy (MainForm.cs lines 903-928).
        var vm = await NewPackageWithCommittedEditAsync();
        var copyPath = Path.Combine(_tempDir, "copy.package");
        EditWhileThePickerIsOpen(vm, copyPath);

        await vm.SaveCopyAsCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().BeEmpty();
        File.Exists(copyPath).Should().BeTrue();
        vm.PackagePath.Should().BeEmpty();
        vm.IsResourceDirty.Should().BeTrue();
        EditorValue(vm).Should().Be("during the picker");
    }
}
