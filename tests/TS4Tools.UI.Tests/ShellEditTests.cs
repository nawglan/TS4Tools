using Avalonia.Controls;
using Avalonia.Media.Imaging;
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
/// Tests for the Edit menu preview actions: copy, open in the text editor and edit with the text editor.
/// </summary>
/// <remarks>
/// Legacy behaviour under test: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1030-1092 (CanCopy, EditCopy),
/// lines 1165-1253 (CanOte, EditOte, p_Exited) and lines 3095-3172 (TextEdit).
/// </remarks>
public sealed class ShellEditTests
{
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 0x3333);
    private static readonly ResourceKey StblKey = new(0x220557DA, 0, 0x1111);

    private sealed class FakeClipboard : IPreviewClipboard
    {
        public List<string> Texts { get; } = [];

        public List<Bitmap> Bitmaps { get; } = [];

        public Task SetTextAsync(string text)
        {
            Texts.Add(text);
            return Task.CompletedTask;
        }

        public Task SetBitmapAsync(Bitmap bitmap)
        {
            Bitmaps.Add(bitmap);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeLauncher(Func<string, string, Task>? onRun = null) : IProcessLauncher
    {
        public List<(string Command, string Arguments)> Runs { get; } = [];

        public Task<int> RunAsync(string command, string arguments, CancellationToken cancellationToken = default)
        {
            Runs.Add((command, arguments));
            return onRun == null ? Task.FromResult(0) : onRun(command, arguments).ContinueWith(_ => 0, TaskScheduler.Default);
        }
    }

    private static DbpfPackage CreatePackage()
    {
        var package = DbpfPackage.CreateNew();
        var text = new TextResource(TextKey, ReadOnlyMemory<byte>.Empty) { Text = "line one\nline two" };
        package.AddResource(TextKey, text.Data);
        var stbl = new StblResource(StblKey, ReadOnlyMemory<byte>.Empty);
        stbl.Add(0x10, "Hello");
        package.AddResource(StblKey, stbl.Data);
        return package;
    }

    private static async Task<(MainWindowViewModel Vm, MockFileSystemService Fs, FakeClipboard Clipboard)> CreateAsync(AppSettings? settings = null, IProcessLauncher? launcher = null, FakeDialogService? dialogs = null)
    {
        var fs = new MockFileSystemService();
        var clipboard = new FakeClipboard();
        var vm = new MainWindowViewModel(fs, dialogs ?? new FakeDialogService(), model => new Border { DataContext = model })
        {
            ShellSettings = settings ?? new AppSettings(),
            PreviewClipboard = clipboard,
            ProcessLauncher = launcher ?? new FakeLauncher()
        };
        await vm.AttachPackageAsync(CreatePackage(), "");
        return (vm, fs, clipboard);
    }

    private static async Task SelectAsync(MainWindowViewModel vm, ResourceKey key)
    {
        vm.SelectedResource = vm.Resources.Single(r => r.Key == key);
        await vm.PendingSelectionTask;
    }

    [Fact]
    public async Task CanCopyPreview_OnlyForTextOrImagePreviews()
    {
        var (vm, _, _) = await CreateAsync();
        vm.CanCopyPreview.Should().BeFalse("nothing is selected");

        await SelectAsync(vm, TextKey);
        vm.CanCopyPreview.Should().BeTrue();

        vm.OnAutoModeChanged(0);
        await Task.Delay(100);
        vm.CanCopyPreview.Should().BeFalse("auto off shows no preview");
    }

    [Fact]
    public async Task CopyPreview_CopiesTheSelectedText()
    {
        var (vm, _, clipboard) = await CreateAsync();
        vm.SelectedTextFinder = _ => "two";
        await SelectAsync(vm, TextKey);

        await vm.CopyPreviewCommand.ExecuteAsync(null);

        clipboard.Texts.Should().ContainSingle().Which.TrimEnd().Should().Be("two");
    }

    [Fact]
    public async Task CopyPreview_WithoutSelection_CopiesTheWholePreviewText()
    {
        var (vm, _, clipboard) = await CreateAsync();
        vm.SelectedTextFinder = _ => null;
        await SelectAsync(vm, TextKey);

        await vm.CopyPreviewCommand.ExecuteAsync(null);

        clipboard.Texts.Should().ContainSingle().Which.Should().Contain("line one").And.Contain("line two");
    }

    [Fact]
    public async Task CopyPreview_ForStbl_CopiesKeyValueLines()
    {
        var (vm, _, clipboard) = await CreateAsync();
        vm.SelectedTextFinder = _ => null;
        await SelectAsync(vm, StblKey);

        await vm.CopyPreviewCommand.ExecuteAsync(null);

        clipboard.Texts.Should().ContainSingle().Which.Should().Contain("0x0000000000000010: Hello");
    }

    [Fact]
    public async Task CopyPreview_WithNoPreview_CopiesNothing()
    {
        var (vm, _, clipboard) = await CreateAsync();

        await vm.CopyPreviewCommand.ExecuteAsync(null);

        clipboard.Texts.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Nothing to copy");
    }

    [Fact]
    public async Task OpenInTextEditor_RequiresAConfiguredEditorAndTextPreview()
    {
        var (vm, _, _) = await CreateAsync(new AppSettings { TextEditorCommand = null });
        await SelectAsync(vm, TextKey);
        vm.HasTextEditor.Should().BeFalse();
        vm.CanOpenInTextEditor.Should().BeFalse();

        vm.ShellSettings.TextEditorCommand = "gedit";
        vm.LoadShellSettings();
        vm.CanOpenInTextEditor.Should().BeTrue();
    }

    [Fact]
    public async Task OpenInTextEditor_WritesPreviewTextToATempFile_RunsTheEditorAndCleansUp()
    {
        string? contentSeenByEditor = null;
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher((_, args) =>
        {
            contentSeenByEditor = fs!.WrittenTextFiles[args.Trim('"')];
            return Task.CompletedTask;
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "my-editor", TextEditorWantsQuotes = true }, launcher);
        fs = mockFs;
        await SelectAsync(vm, TextKey);

        await vm.OpenInTextEditorCommand.ExecuteAsync(null);
        await vm.LastTextEditorSession;

        launcher.Runs.Should().ContainSingle();
        launcher.Runs[0].Command.Should().Be("my-editor");
        launcher.Runs[0].Arguments.Should().StartWith("\"/tmp/mock").And.EndWith(".txt\"");
        contentSeenByEditor.Should().Contain("line one").And.Contain("line two");
        mockFs.OperationLog.Should().Contain(l => l.StartsWith("DeleteFile", StringComparison.Ordinal) && l.Contains(".txt", StringComparison.Ordinal));
    }

    [Fact]
    public async Task OpenInTextEditor_EditorFailsToStart_ReportsAndStillCleansUp()
    {
        var launcher = new FakeLauncher((_, _) => throw new InvalidOperationException("no such editor"));
        var (vm, fs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "missing-editor" }, launcher);
        await SelectAsync(vm, TextKey);

        await vm.OpenInTextEditorCommand.ExecuteAsync(null);
        await vm.LastTextEditorSession;

        vm.StatusMessage.Should().Contain("failed to start");
        fs.OperationLog.Should().Contain(l => l.StartsWith("DeleteFile", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EditInTextEditor_ImportsTheChangedFile()
    {
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            await Task.Delay(5);
            await fs!.WriteAllBytesAsync(args, "<I n=\"edited\"/>"u8.ToArray());
        });
        var dialogs = new FakeDialogService();
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher, dialogs);
        fs = mockFs;
        await SelectAsync(vm, TextKey);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        // Legacy AfterEdit asks before replacing the resource
        dialogs.CommitPrompts.Should().ContainSingle();
        vm.StatusMessage.Should().Be("Resource updated from text editor");
        vm.IsPackageDirty.Should().BeTrue();
        launcher.Runs.Should().ContainSingle().Which.Command.Should().Be("ed");
    }

    [Fact]
    public async Task EditInTextEditor_CommitDeclined_KeepsTheResource()
    {
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            await Task.Delay(5);
            await fs!.WriteAllBytesAsync(args, "<I n=\"edited\"/>"u8.ToArray());
        });
        var dialogs = new FakeDialogService();
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher, dialogs);
        fs = mockFs;
        await SelectAsync(vm, TextKey);
        var rows = vm.Resources.Count;

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Text editor changes not committed");
        vm.Resources.Should().HaveCount(rows);
        vm.Resources.Should().OnlyContain(r => !r.IsDeleted);
    }

    [Fact]
    public async Task EditInTextEditor_UnchangedFile_LeavesThePackageAlone()
    {
        var (vm, _, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" });
        await SelectAsync(vm, TextKey);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Text editor closed (no changes)");
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task EditInTextEditor_AnotherPackageOpenedWhileTheEditorRan_DoesNotCommit_AndKeepsTheEditedData()
    {
        // Issue #160: the editor runs outside the busy state, so the user can open another package before it ends.
        // The edit must not go into that package, and the edited file is the only copy of the edit: before the fix
        // it was deleted.
        var edited = "<I n=\"edited\"/>"u8.ToArray();
        MainWindowViewModel? viewModel = null;
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            await fs!.WriteAllBytesAsync(args, edited);
            await viewModel!.NewPackageCommand.ExecuteAsync(null);
        });
        var dialogs = new FakeDialogService();
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher, dialogs);
        viewModel = vm;
        fs = mockFs;
        await SelectAsync(vm, TextKey);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        dialogs.CommitPrompts.Should().BeEmpty("there is nothing to commit to");
        vm.Resources.Should().BeEmpty("the new package is not changed");
        var kept = mockFs.SingleFileWith(edited);
        vm.StatusMessage.Should().Be(
            $"Text editor changes not committed: the package is no longer open. The edited data was kept: {kept}");
    }

    [Fact]
    public async Task EditInTextEditor_Committed_DeletesTheTemporaryFile()
    {
        var edited = "<I n=\"edited\"/>"u8.ToArray();
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) => await fs!.WriteAllBytesAsync(args, edited));
        var dialogs = new FakeDialogService();
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher, dialogs);
        fs = mockFs;
        await SelectAsync(vm, TextKey);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Resource updated from text editor");
        mockFs.WrittenFiles.Values.Where(f => f.AsSpan().SequenceEqual(edited)).Should().BeEmpty("no copy is kept");
    }

    [Fact]
    public async Task HexEditor_ChangedFile_ReplacesTheResource_AndDeletesTheTemporaryFile()
    {
        // The hex editor starts through the process launcher seam, like the text editor.
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) => await fs!.WriteAllBytesAsync(args, [7, 7, 7]));
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { HexEditorCommand = "hexed" }, launcher);
        fs = mockFs;
        await SelectAsync(vm, TextKey);

        await vm.ExecuteHexEditorAsync();

        launcher.Runs.Should().ContainSingle().Which.Command.Should().Be("hexed");
        vm.StatusMessage.Should().Be("Resource updated from hex editor");
        vm.IsPackageDirty.Should().BeTrue();
        mockFs.WrittenFiles.Should().BeEmpty("the temporary file is deleted");
    }

    [Fact]
    public async Task HexEditor_AnotherPackageOpenedWhileTheEditorRan_KeepsTheEditedData()
    {
        // Issue #165: the "not applied" branch deleted the temporary file, the only copy of the edit.
        byte[] edited = [7, 7, 7];
        MainWindowViewModel? viewModel = null;
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            await fs!.WriteAllBytesAsync(args, edited);
            await viewModel!.NewPackageCommand.ExecuteAsync(null);
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { HexEditorCommand = "hexed" }, launcher);
        viewModel = vm;
        fs = mockFs;
        await SelectAsync(vm, TextKey);

        await vm.ExecuteHexEditorAsync();

        vm.Resources.Should().BeEmpty("the new package is not changed");
        var kept = mockFs.SingleFileWith(edited);
        vm.StatusMessage.Should().Be(
            $"Hex editor changes not applied: the resource is no longer in the open package. The edited data was kept: {kept}");
    }

    [Fact]
    public async Task HexEditor_ChangeAppliedWhileTheWindowCloses_TheWindowStaysOpen()
    {
        // Issue #160 for the hex editor: its change is applied with no prompt. Applied during the last await of the
        // window close (the save of the settings), it was not saved, and the window closed with no prompt.
        var exit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            await exit.Task;
            await fs!.WriteAllBytesAsync(args, [7, 7, 7]);
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { HexEditorCommand = "hexed" }, launcher);
        fs = mockFs;
        await SelectAsync(vm, TextKey);
        vm.HasUnsavedChanges.Should().BeFalse();
        var hex = vm.ExecuteHexEditorAsync();
        vm.SaveSettingsAsync = async () =>
        {
            exit.SetResult();
            await hex.WaitAsync(TimeSpan.FromSeconds(30));
        };

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse("the change of the hex editor is not saved");
        vm.IsPackageDirty.Should().BeTrue();
        vm.StatusMessage.Should().Be(
            "The package changed while it was being closed. Try again: the new changes are not saved.");
    }

    [Fact]
    public async Task HexEditor_FailsToStart_ReportsAndDeletesTheTemporaryFile()
    {
        // Issue #163: the temporary file stayed when the start of the program threw.
        var launcher = new FakeLauncher((_, _) => throw new InvalidOperationException("no such editor"));
        var (vm, fs, _) = await CreateAsync(new AppSettings { HexEditorCommand = "missing" }, launcher);
        await SelectAsync(vm, TextKey);

        await vm.ExecuteHexEditorAsync();

        vm.StatusMessage.Should().Be("Hex editor error: no such editor");
        fs.WrittenFiles.Should().BeEmpty();
    }

    [Fact]
    public async Task EditInTextEditor_TheKeptFileCannotBeWritten_KeepsTheFileOfTheEditor()
    {
        // The new file for the edit that was not committed cannot be written: the file of the editor is then the
        // only copy of the edit, and it must not be deleted.
        var edited = "<I n=\"edited\"/>"u8.ToArray();
        MainWindowViewModel? viewModel = null;
        MockFileSystemService? fs = null;
        string? editorFile = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            editorFile = args;
            await fs!.WriteAllBytesAsync(args, edited);
            await viewModel!.NewPackageCommand.ExecuteAsync(null);
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher);
        viewModel = vm;
        fs = mockFs;
        mockFs.FailWriteBytes = path => path.Contains("_edited_", StringComparison.Ordinal);
        await SelectAsync(vm, TextKey);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        mockFs.SingleFileWith(edited).Should().Be(editorFile);
        vm.StatusMessage.Should().Be(
            $"Text editor changes not committed: the package is no longer open. The edited data was kept: {editorFile}");
    }

    [Fact]
    public async Task HexEditor_TheKeptFileCannotBeWritten_KeepsTheFileOfTheEditor()
    {
        byte[] edited = [7, 7, 7];
        MainWindowViewModel? viewModel = null;
        MockFileSystemService? fs = null;
        string? editorFile = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            editorFile = args;
            await fs!.WriteAllBytesAsync(args, edited);
            await viewModel!.NewPackageCommand.ExecuteAsync(null);
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { HexEditorCommand = "hexed" }, launcher);
        viewModel = vm;
        fs = mockFs;
        mockFs.FailWriteBytes = path => path.Contains("_edited_", StringComparison.Ordinal);
        await SelectAsync(vm, TextKey);

        await vm.ExecuteHexEditorAsync();

        mockFs.SingleFileWith(edited).Should().Be(editorFile);
        vm.StatusMessage.Should().Be(
            $"Hex editor changes not applied: the resource is no longer in the open package. The edited data was kept: {editorFile}");
    }

    [Fact]
    public async Task EditInTextEditor_WindowClosedWhileTheEditedFileIsRead_TheCloseIsRefused()
    {
        // The edit is pending from the exit of the editor. Before, it was pending only from the commit prompt: a
        // close during the read of the edited file was not refused, and the edit had no package to go to.
        var edited = "<I n=\"edited\"/>"u8.ToArray();
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) => await fs!.WriteAllBytesAsync(args, edited));
        var dialogs = new FakeDialogService();
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher, dialogs);
        fs = mockFs;
        await SelectAsync(vm, TextKey);
        bool? canClose = null;
        mockFs.BeforeReadBytes = async _ => canClose = await vm.PrepareWindowCloseAsync();

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        canClose.Should().BeFalse("the editor ended and its edit is not committed yet");
        vm.StatusMessage.Should().Be("Resource updated from text editor");
        vm.IsPackageDirty.Should().BeTrue();
    }

    [Fact]
    public async Task HexEditor_WindowClosedWhileTheEditedFileIsRead_TheCloseIsRefused()
    {
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) => await fs!.WriteAllBytesAsync(args, [7, 7, 7]));
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { HexEditorCommand = "hexed" }, launcher);
        fs = mockFs;
        await SelectAsync(vm, TextKey);
        bool? canClose = null;
        mockFs.BeforeReadBytes = async _ => canClose = await vm.PrepareWindowCloseAsync();

        await vm.ExecuteHexEditorAsync();

        canClose.Should().BeFalse("the editor ended and its change is not applied yet");
        vm.StatusMessage.Should().Be("Resource updated from hex editor");
        vm.IsPackageDirty.Should().BeTrue();
    }

    [Fact]
    public async Task ClosePackage_HexChangeAppliedWhileTheSavePromptIsOpen_DontSave_ThePackageStaysOpen()
    {
        // The package has unsaved changes already, so the change of the hex editor does not turn the dirty flag
        // on: the close finds it by the count of the changes. "Don't save" was answered for the changes from
        // before, so the package must stay open.
        var exit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            await exit.Task;
            await fs!.WriteAllBytesAsync(args, [7, 7, 7]);
        });
        var dialogs = new FakeDialogService();
        dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { HexEditorCommand = "hexed" }, launcher, dialogs);
        fs = mockFs;
        await SelectAsync(vm, TextKey);
        vm.ToggleCompressedCommand.Execute(null);
        vm.IsPackageDirty.Should().BeTrue();
        var hex = vm.ExecuteHexEditorAsync();
        dialogs.WhileSavePromptIsShown = async () =>
        {
            exit.SetResult();
            await hex.WaitAsync(TimeSpan.FromSeconds(30));
        };

        await vm.ClosePackageCommand.ExecuteAsync(null);

        vm.Resources.Should().NotBeEmpty("the close is refused: the answer did not cover the change");
        vm.IsPackageDirty.Should().BeTrue();
        vm.StatusMessage.Should().Be(
            "The package changed while it was being closed. Try again: the new changes are not saved.");
    }

    [Fact]
    public async Task EditInTextEditor_TheEditedFileCannotBeRead_KeepsTheFileOfTheEditor()
    {
        // The read of the edited file fails (another program still holds it). The edit is then only in that file:
        // it must not be deleted, and the status gives its path.
        var edited = "<I n=\"edited\"/>"u8.ToArray();
        MockFileSystemService? fs = null;
        string? editorFile = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            editorFile = args;
            await fs!.WriteAllBytesAsync(args, edited);
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher);
        fs = mockFs;
        mockFs.BeforeReadBytes = _ => throw new IOException("the file is in use");
        await SelectAsync(vm, TextKey);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        mockFs.SingleFileWith(edited).Should().Be(editorFile);
        vm.StatusMessage.Should().Be($"Text editor error: the file is in use. The edited data was kept: {editorFile}");
        vm.IsPackageDirty.Should().BeFalse();
        mockFs.BeforeReadBytes = null;
        (await vm.ConfirmClosePackageAsync()).Should().BeTrue("the failed edit is not pending");
    }

    [Fact]
    public async Task HexEditor_TheEditedFileCannotBeRead_KeepsTheFileOfTheEditor()
    {
        byte[] edited = [7, 7, 7];
        MockFileSystemService? fs = null;
        string? editorFile = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            editorFile = args;
            await fs!.WriteAllBytesAsync(args, edited);
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { HexEditorCommand = "hexed" }, launcher);
        fs = mockFs;
        mockFs.BeforeReadBytes = _ => throw new IOException("the file is in use");
        await SelectAsync(vm, TextKey);

        await vm.ExecuteHexEditorAsync();

        mockFs.SingleFileWith(edited).Should().Be(editorFile);
        vm.StatusMessage.Should().Be($"Hex editor error: the file is in use. The edited data was kept: {editorFile}");
        vm.IsPackageDirty.Should().BeFalse();
        mockFs.BeforeReadBytes = null;
        (await vm.ConfirmClosePackageAsync()).Should().BeTrue("the failed edit is not pending");
    }

    [Fact]
    public async Task EditInTextEditor_AfterAKeptEditorFile_TheNextEditOfTheResourceDoesNotWriteOverIt()
    {
        // The read of the first edit fails, so the file of the editor is kept as the only copy. The user edits the
        // same resource again: that run must use another file.
        var edited = "<I n=\"edited\"/>"u8.ToArray();
        MockFileSystemService? fs = null;
        var files = new List<string>();
        var launcher = new FakeLauncher(async (_, args) =>
        {
            files.Add(args);
            if (files.Count == 1) await fs!.WriteAllBytesAsync(args, edited);
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher);
        fs = mockFs;
        mockFs.BeforeReadBytes = _ => throw new IOException("the file is in use");
        await SelectAsync(vm, TextKey);
        await vm.EditInTextEditorCommand.ExecuteAsync(null);
        mockFs.BeforeReadBytes = null;

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        files.Should().HaveCount(2).And.OnlyHaveUniqueItems();
        vm.StatusMessage.Should().Be("Text editor closed (no changes)");
        mockFs.SingleFileWith(edited).Should().Be(files[0], "the first edit is still in its file");
        mockFs.WrittenFiles.Should().NotContainKey(files[1], "the file of the second run is deleted");
    }

    [Fact]
    public async Task HexEditor_AfterAKeptEditorFile_TheNextEditOfTheResourceDoesNotWriteOverIt()
    {
        byte[] edited = [7, 7, 7];
        MockFileSystemService? fs = null;
        var files = new List<string>();
        var launcher = new FakeLauncher(async (_, args) =>
        {
            files.Add(args);
            if (files.Count == 1) await fs!.WriteAllBytesAsync(args, edited);
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { HexEditorCommand = "hexed" }, launcher);
        fs = mockFs;
        mockFs.BeforeReadBytes = _ => throw new IOException("the file is in use");
        await SelectAsync(vm, TextKey);
        await vm.ExecuteHexEditorAsync();
        mockFs.BeforeReadBytes = null;

        await vm.ExecuteHexEditorAsync();

        files.Should().HaveCount(2).And.OnlyHaveUniqueItems();
        vm.StatusMessage.Should().Be("Hex editor closed (no changes)");
        mockFs.SingleFileWith(edited).Should().Be(files[0], "the first edit is still in its file");
        mockFs.WrittenFiles.Should().NotContainKey(files[1], "the file of the second run is deleted");
    }

    [Fact]
    public void PreviewText_ForTheTextBasedModels()
    {
        MainWindowViewModel.GetPreviewTextFor(null).Should().BeNull();
        MainWindowViewModel.GetPreviewTextFor(new object()).Should().BeNull();

        var hex = new HexViewerViewModel();
        hex.LoadData(new byte[] { 0xAB });
        MainWindowViewModel.GetPreviewTextFor(hex).Should().Contain("AB");
    }
}
