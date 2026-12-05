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

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-save-as-picker-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly List<MainWindowViewModel> _viewModels = [];

    public SaveAsPickerEditsTests() => Directory.CreateDirectory(_tempDir);

    public async ValueTask DisposeAsync()
    {
        foreach (var vm in _viewModels) await vm.DisposeAsync();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private string SavedPath => Path.Combine(_tempDir, "saved.package");

    /// <summary>
    /// A new package (no file) with a string table whose value "committed" is committed, so that the package has
    /// unsaved changes and the editor has no uncommitted edits. The string table stays loaded.
    /// </summary>
    private async Task<MainWindowViewModel> NewPackageWithCommittedEditAsync()
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, model => new Border { DataContext = model })
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ShellSettings = new AppSettings(),
        };
        _viewModels.Add(vm);

        var package = DbpfPackage.CreateNew();
        var stbl = new StblResource(StblKey, ReadOnlyMemory<byte>.Empty);
        stbl.Add(0x00000001, "Hello");
        package.AddResource(StblKey, stbl.Data);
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
    public async Task SaveAsFromTheMenu_PackageClosedWhileThePromptAfterThePickerIsOpen_KeepsTheStatusOfTheClose()
    {
        // The prompt after the picker is an await too. A close of the package while it is open takes the edits with
        // it, and Save As then stops with no status of its own: a text about the file picker would be wrong, and it
        // would hide the status of the close.
        var vm = await NewPackageWithCommittedEditAsync();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        EditWhileThePickerIsOpen(vm, SavedPath);
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the commit prompt of the close
            _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
            await vm.ClosePackageCommand.ExecuteAsync(null);
        };

        await vm.SaveAsCommand.ExecuteAsync(null);

        vm.HasOpenPackage.Should().BeFalse();
        File.Exists(SavedPath).Should().BeFalse("the package of the picker is gone, so nothing is saved");
        vm.StatusMessage.Should().NotContain("file picker", "the package changed while the prompt was open");
        vm.StatusMessage.Should().NotStartWith("Not saved");
    }

    [Fact]
    public async Task MergeWithAutoSave_IntoANewPackageWithUncommittedEdits_RefusesTheSaveAndKeepsTheEdits()
    {
        // The auto-save of an import into a package with no file is a Save As, which clears the editor. It runs under
        // the busy state of the import, where no commit prompt can run, and the import did not ask before it started.
        // Before the fix it saved, and the edits went with the editor, with no question.
        var vm = await NewPackageWithCommittedEditAsync();
        EditStringTable(vm, "before the import");
        var source = Path.Combine(_tempDir, "source.package");
        await using (var package = DbpfPackage.CreateNew())
        {
            var other = new StblResource(OtherKey, ReadOnlyMemory<byte>.Empty);
            other.Add(0x00000002, "from the source");
            package.AddResource(OtherKey, other.Data);
            await package.SaveAsAsync(source);
        }
        _fileSystem.SetupFile(source, []);
        _ops.Packages.Enqueue([source]);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes; // auto-save after each package
        _dialogs.SavePaths.Enqueue(SavedPath);

        await vm.MergePackagesCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().BeEmpty("no commit prompt can run under the busy state of the import");
        _dialogs.SavePathRequests.Should().BeEmpty("the save refuses before its file picker");
        File.Exists(SavedPath).Should().BeFalse();
        vm.PackagePath.Should().BeEmpty("the new package stays open");
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        EditorValue(vm).Should().Be("before the import");
        vm.Resources.Should().Contain(r => r.Key == OtherKey, "the imported resource stays in the package");
        _ops.Messages.Should().ContainSingle().Which.Should()
            .Contain("the auto-save did not save the package")
            .And.Contain(MainWindowViewModel.OwnerSaveRefusedForUncommittedEdits);
        vm.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task MergeWithAutoSave_IntoANewPackageWithNoUncommittedEdits_Saves()
    {
        var vm = await NewPackageWithCommittedEditAsync();
        var source = Path.Combine(_tempDir, "source.package");
        await using (var package = DbpfPackage.CreateNew())
        {
            var other = new StblResource(OtherKey, ReadOnlyMemory<byte>.Empty);
            other.Add(0x00000002, "from the source");
            package.AddResource(OtherKey, other.Data);
            await package.SaveAsAsync(source);
        }
        _fileSystem.SetupFile(source, []);
        _ops.Packages.Enqueue([source]);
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
