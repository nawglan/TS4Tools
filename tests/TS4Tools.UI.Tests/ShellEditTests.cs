using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Privacy;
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

    private static async Task<(MainWindowViewModel Vm, MockFileSystemService Fs, FakeClipboardService Clipboard)> CreateAsync(AppSettings? settings = null, IProcessLauncher? launcher = null, FakeDialogService? dialogs = null, TimeProvider? clock = null)
    {
        var fs = new MockFileSystemService();
        var clipboard = new FakeClipboardService();
        var vm = new MainWindowViewModel(fs, dialogs ?? new FakeDialogService(), model => new Border { DataContext = model })
        {
            ShellSettings = settings ?? new AppSettings(),
            Clipboard = clipboard,
            ProcessLauncher = launcher ?? new FakeLauncher(),
            Clock = clock ?? TimeProvider.System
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

        clipboard.TextsSet.Should().ContainSingle().Which.TrimEnd().Should().Be("two");
    }

    [Fact]
    public async Task CopyPreview_WithoutSelection_CopiesTheWholePreviewText()
    {
        var (vm, _, clipboard) = await CreateAsync();
        vm.SelectedTextFinder = _ => null;
        await SelectAsync(vm, TextKey);

        await vm.CopyPreviewCommand.ExecuteAsync(null);

        clipboard.TextsSet.Should().ContainSingle().Which.Should().Contain("line one").And.Contain("line two");
    }

    [Fact]
    public async Task CopyPreview_ForStbl_CopiesKeyValueLines()
    {
        var (vm, _, clipboard) = await CreateAsync();
        vm.SelectedTextFinder = _ => null;
        await SelectAsync(vm, StblKey);

        await vm.CopyPreviewCommand.ExecuteAsync(null);

        clipboard.TextsSet.Should().ContainSingle().Which.Should().Contain("0x0000000000000010: Hello");
    }

    [Fact]
    public async Task CopyPreview_WithNoPreview_CopiesNothing()
    {
        var (vm, _, clipboard) = await CreateAsync();

        await vm.CopyPreviewCommand.ExecuteAsync(null);

        clipboard.TextsSet.Should().BeEmpty();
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

    /// <summary>A fake profile folder above the temp folder of <see cref="MockFileSystemService"/> (GitHub issue 176).</summary>
    private static readonly PathRedactor TmpIsTheProfile = new("/tmp", null, PathRules.Unix);

    [Fact]
    public async Task OpenInTextEditor_EditorBelowTheProfileFailsToStart_StatusHidesTheProfile()
    {
        var launcher = new FakeLauncher((_, _) => throw new InvalidOperationException("cannot start /tmp/bin/editor"));
        var (vm, _, _) = await CreateAsync(new AppSettings { TextEditorCommand = "/tmp/bin/editor" }, launcher);
        await SelectAsync(vm, TextKey);

        using (ErrorText.UseRedactor(TmpIsTheProfile))
        {
            await vm.OpenInTextEditorCommand.ExecuteAsync(null);
            await vm.LastTextEditorSession;
        }

        vm.StatusMessage.Should().Be("Application failed to start: ~/bin/editor (cannot start ~/bin/editor)");
    }

    /// <summary>
    /// A fake profile folder and a Documents folder outside it: the Documents folder of
    /// <see cref="MockFileSystemService"/>, where the folder of kept edits is.
    /// </summary>
    private static readonly PathRedactor MockDocuments = new("/home/someone", "/mock/documents", PathRules.Current);

    [Fact]
    public async Task EditInTextEditor_TheEditedFileCannotBeRead_KeptPathHidesTheDocumentsFolder()
    {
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

        using (ErrorText.UseRedactor(MockDocuments))
        {
            await vm.EditInTextEditorCommand.ExecuteAsync(null);
        }

        // Issue #179: the file of the editor is in the folder of kept edits below Documents, and the status that
        // names the kept file hides the Documents folder.
        Path.GetDirectoryName(editorFile).Should().Be(
            Path.GetDirectoryName(Path.Combine("/mock/documents", "TS4Tools", "Edits", "x")));
        vm.StatusMessage.Should().Be(
            $"Text editor error: the file is in use. The edited data was kept: {{Documents}}{editorFile!["/mock/documents".Length..]}. {ExternalEditFolder.KeptFileHint}");
        mockFs.BeforeReadBytes = null;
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

        vm.StatusMessage.Should().Be("Text editor changes not committed. The changes were dropped.");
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
            $"Text editor changes not committed: the package is no longer open. The edited data was kept: {kept}. {ExternalEditFolder.KeptFileHint}");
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
        var launcher = new FakeLauncher(async (_, args) => await fs!.WriteAllBytesAsync(args, new byte[] { 7, 7, 7 }));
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
            $"Hex editor changes not applied: the resource is no longer in the open package. The edited data was kept: {kept}. {ExternalEditFolder.KeptFileHint}");
    }

    [Fact]
    public async Task HexEditor_ChangeAppliedWhileTheWindowCloses_TheWindowStaysOpen()
    {
        // Issue #160 for the hex editor: its change is applied with no prompt. Applied during the last await of the
        // window close (the save of the settings), it was not saved, and the window closed with no prompt.
        // The editor is open when the close starts, so the close asks about it first (issue #324), and the answer is
        // "Close anyway". The test waits for the start of the editor: without the wait, the close could run before
        // the editor was open, and then no question came (issue #357).
        var editor = new HeldEditor();
        var (vm, _, _, ops) = await CreateWithHeldEditorsAsync(new([editor]));
        await SelectAsync(vm, TextKey);
        vm.HasUnsavedChanges.Should().BeFalse();
        var hex = vm.ExecuteHexEditorAsync();
        await editor.FileAsync();
        ops.ChoiceAnswer = MainWindowViewModel.CloseAnywayAnswer;
        vm.SaveSettingsAsync = async () =>
        {
            editor.Exit.SetResult([7, 7, 7]);
            await hex.WaitAsync(TimeSpan.FromSeconds(30));
        };

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse("the change of the hex editor is not saved");
        ops.Choices.Should().ContainSingle("the close asked about the open hex editor one time");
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
        var launcher = new FakeLauncher(async (_, args) => await fs!.WriteAllBytesAsync(args, new byte[] { 7, 7, 7 }));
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
            await fs!.WriteAllBytesAsync(args, new byte[] { 7, 7, 7 });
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
        vm.StatusMessage.Should().Be($"Text editor error: the file is in use. The edited data was kept: {editorFile}. {ExternalEditFolder.KeptFileHint}");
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
        vm.StatusMessage.Should().Be($"Hex editor error: the file is in use. The edited data was kept: {editorFile}. {ExternalEditFolder.KeptFileHint}");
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

    /// <summary>
    /// Runs the hex editor on a resource; the editor changes its file and the user opens a new package meanwhile,
    /// so the edit is read but not applied.
    /// </summary>
    private static async Task<(MainWindowViewModel Vm, MockFileSystemService Fs, List<string> EditorFiles)>
        HexEditThatIsNotAppliedAsync(byte[] edited, Action<MainWindowViewModel, MockFileSystemService> arrange)
    {
        MainWindowViewModel? viewModel = null;
        MockFileSystemService? fs = null;
        var files = new List<string>();
        var launcher = new FakeLauncher(async (_, args) =>
        {
            files.Add(args);
            await fs!.WriteAllBytesAsync(args, edited);
            await viewModel!.NewPackageCommand.ExecuteAsync(null);
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { HexEditorCommand = "hexed" }, launcher);
        viewModel = vm;
        fs = mockFs;
        await SelectAsync(vm, TextKey);
        arrange(vm, mockFs);
        await vm.ExecuteHexEditorAsync();
        return (vm, mockFs, files);
    }

    [Fact]
    public async Task HexEditor_NotApplied_KeepsTheFileOfTheEditorItself()
    {
        // The file of the editor is the edit: it is kept under its own name, and no copy is written.
        byte[] edited = [7, 7, 7];
        var (vm, fs, files) = await HexEditThatIsNotAppliedAsync(edited, (_, _) => { });

        fs.SingleFileWith(edited).Should().Be(files.Should().ContainSingle().Subject);
        vm.StatusMessage.Should().Be(
            $"Hex editor changes not applied: the resource is no longer in the open package. The edited data was kept: {files[0]}. {ExternalEditFolder.KeptFileHint}");
    }

    [Fact]
    public async Task HexEditor_NotApplied_TheFileOfTheEditorIsGone_WritesTheEditedDataToANewFile()
    {
        // The editor removed its file after the edit was read. The data that was read goes to a new file.
        byte[] edited = [7, 7, 7];
        var (vm, fs, files) = await HexEditThatIsNotAppliedAsync(edited, (_, mockFs) =>
            mockFs.BeforeReadBytes = path =>
            {
                mockFs.DeleteFile(path);
                return Task.CompletedTask;
            });

        var kept = fs.SingleFileWith(edited);
        kept.Should().NotBe(files[0]);
        vm.StatusMessage.Should().Be(
            $"Hex editor changes not applied: the resource is no longer in the open package. The edited data was kept: {kept}. {ExternalEditFolder.KeptFileHint}");
    }

    [Fact]
    public async Task HexEditor_NotApplied_TheFileIsGoneAndTheNewFileCannotBeWritten_SaysThatTheDataIsNotKept()
    {
        byte[] edited = [7, 7, 7];
        var (vm, fs, _) = await HexEditThatIsNotAppliedAsync(edited, (_, mockFs) =>
            mockFs.BeforeReadBytes = path =>
            {
                mockFs.DeleteFile(path);
                mockFs.FailWriteBytes = _ => true;
                return Task.CompletedTask;
            });

        fs.WrittenFiles.Should().BeEmpty();
        vm.StatusMessage.Should().Be(
            "Hex editor changes not applied: the resource is no longer in the open package. The edited data could not be kept");
    }

    [Fact]
    public async Task HexEditor_NotApplied_WindowClosedWhileTheEditedDataIsWrittenToANewFile_TheCloseIsRefused()
    {
        // The edit stays pending until its data is kept: a close during the write of the new file could end the
        // program before the only copy is on disk.
        byte[] edited = [7, 7, 7];
        bool? canClose = null;
        var (vm, fs, _) = await HexEditThatIsNotAppliedAsync(edited, (viewModel, mockFs) =>
            mockFs.BeforeReadBytes = path =>
            {
                mockFs.DeleteFile(path);
                mockFs.BeforeWriteBytes = async _ => canClose = await viewModel.PrepareWindowCloseAsync();
                return Task.CompletedTask;
            });

        canClose.Should().BeFalse("the edited data is not kept yet");

        // The refused close set the status during the write, so the path is in a message of its own.
        vm.StatusMessage.Should().Be(
            $"Changes from an external program were not applied. The edited data was kept: {fs.SingleFileWith(edited)}. {ExternalEditFolder.KeptFileHint}");
    }

    [Fact]
    public async Task HexEditor_NotApplied_StatusChangedWhileTheNewFileIsWritten_ThePathGetsItsOwnMessage()
    {
        // Another operation sets the status while the new file is written. The path must not land on the end of
        // that message.
        byte[] edited = [7, 7, 7];
        var (vm, fs, _) = await HexEditThatIsNotAppliedAsync(edited, (viewModel, mockFs) =>
            mockFs.BeforeReadBytes = path =>
            {
                mockFs.DeleteFile(path);
                mockFs.BeforeWriteBytes = _ =>
                {
                    viewModel.StatusMessage = "Loaded 12 resources";
                    return Task.CompletedTask;
                };
                return Task.CompletedTask;
            });

        vm.StatusMessage.Should().Be(
            $"Changes from an external program were not applied. The edited data was kept: {fs.SingleFileWith(edited)}. {ExternalEditFolder.KeptFileHint}");
    }

    [Fact]
    public async Task EditInTextEditor_TheFileOfTheEditorIsGone_SaysThatTheDataIsNotKept()
    {
        // The edit could not be read and the file is not there: the status must not name a file that is gone.
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            await fs!.WriteAllBytesAsync(args, "<I n=\"edited\"/>"u8.ToArray());
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher);
        fs = mockFs;
        mockFs.BeforeReadBytes = path =>
        {
            mockFs.DeleteFile(path);
            throw new IOException("the file is gone");
        };
        await SelectAsync(vm, TextKey);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        mockFs.WrittenFiles.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Text editor error: the file is gone. The edited data could not be kept");
    }

    [Fact]
    public async Task HexEditor_IgnoreTimestamp_UnchangedFileCannotBeRead_KeepsTheFile_AndDoesNotCallItAnEdit()
    {
        // With the setting to ignore the timestamp, the file is read also when its timestamp did not change. A
        // read that fails then keeps the file, because it can hold an edit, but the status does not say that it
        // does.
        string? editorFile = null;
        var launcher = new FakeLauncher((_, args) =>
        {
            editorFile = args;
            return Task.CompletedTask;
        });
        var (vm, mockFs, _) = await CreateAsync(
            new AppSettings { HexEditorCommand = "hexed", HexEditorIgnoreTimestamp = true }, launcher);
        mockFs.BeforeReadBytes = _ => throw new IOException("the file is in use");
        await SelectAsync(vm, TextKey);

        await vm.ExecuteHexEditorAsync();

        mockFs.WrittenFiles.Should().ContainKey(editorFile!);
        vm.StatusMessage.Should().Be(
            $"Hex editor error: the file is in use. The file of the editor was kept, because it can hold changes: {editorFile}. Find it later with Tools > Open Kept Edits Folder");
    }

    [Fact]
    public async Task HexEditor_IgnoreTimestamp_UnchangedFileIsGone_DoesNotSayThatAnEditIsLost()
    {
        // Issue #179: the file is not known to hold an edit (the timestamp did not change). When it is gone, the
        // status must not say that edited data could not be kept.
        var launcher = new FakeLauncher();
        var (vm, mockFs, _) = await CreateAsync(
            new AppSettings { HexEditorCommand = "hexed", HexEditorIgnoreTimestamp = true }, launcher);
        mockFs.BeforeReadBytes = path =>
        {
            mockFs.DeleteFile(path);
            throw new IOException("the file is gone");
        };
        await SelectAsync(vm, TextKey);

        await vm.ExecuteHexEditorAsync();

        mockFs.WrittenFiles.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Hex editor error: the file is gone");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HexEditor_TheEditorRemovedItsFile_SaysSo_AndDoesNotSayThatAnEditIsLost(bool ignoreTimestamp)
    {
        // Issue #179, the usual case: the file is gone when the editor ends. A missing file has another write
        // time than the written file, so before the fix it counted as an edit, the read failed, and the status
        // ended with "The edited data could not be kept".
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher((_, args) =>
        {
            fs!.DeleteFile(args);
            return Task.CompletedTask;
        });
        var (vm, mockFs, _) = await CreateAsync(
            new AppSettings { HexEditorCommand = "hexed", HexEditorIgnoreTimestamp = ignoreTimestamp }, launcher);
        fs = mockFs;
        await SelectAsync(vm, TextKey);

        await vm.ExecuteHexEditorAsync();

        vm.StatusMessage.Should().Be("Hex editor closed. Its file is gone, so no changes were read");
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task EditInTextEditor_TheEditorRemovedItsFile_SaysSo_AndDoesNotAskForACommit()
    {
        MockFileSystemService? fs = null;
        var dialogs = new FakeDialogService();
        var launcher = new FakeLauncher((_, args) =>
        {
            fs!.DeleteFile(args);
            return Task.CompletedTask;
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher, dialogs);
        fs = mockFs;
        await SelectAsync(vm, TextKey);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        dialogs.CommitPrompts.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Text editor closed. Its file is gone, so no changes were read");
    }

    [Fact]
    public async Task HexEditor_IgnoreTimestamp_UnchangedData_EndsWithNoChanges_AndDoesNotChangeThePackage()
    {
        // Issue #179: with the setting to ignore the timestamp, the file is read also when the editor changed
        // nothing. Data that is the data that was written is no edit: the run ends as for a timestamp that did
        // not change. Before the fix the data was written to the package, which then counted as changed, and a
        // run whose data could not be applied kept one more file and called it an edit.
        var (vm, mockFs, _) = await CreateAsync(
            new AppSettings { HexEditorCommand = "hexed", HexEditorIgnoreTimestamp = true }, new FakeLauncher());
        await SelectAsync(vm, TextKey);

        await vm.ExecuteHexEditorAsync();

        vm.StatusMessage.Should().Be("Hex editor closed (no changes)");
        vm.IsPackageDirty.Should().BeFalse();
        mockFs.WrittenFiles.Should().BeEmpty("the file of the editor holds no edit");
    }

    [Fact]
    public async Task HexEditor_IgnoreTimestamp_UnchangedData_PackageReplacedMeanwhile_KeepsNoFile()
    {
        MainWindowViewModel? viewModel = null;
        var launcher = new FakeLauncher(async (_, _) => await viewModel!.NewPackageCommand.ExecuteAsync(null));
        var (vm, mockFs, _) = await CreateAsync(
            new AppSettings { HexEditorCommand = "hexed", HexEditorIgnoreTimestamp = true }, launcher);
        viewModel = vm;
        await SelectAsync(vm, TextKey);

        await vm.ExecuteHexEditorAsync();

        mockFs.WrittenFiles.Should().BeEmpty("the file holds the data that was written for the editor");
        vm.StatusMessage.Should().Be("Hex editor closed (no changes)");
    }

    [Fact]
    public async Task EditInTextEditor_IgnoreTimestamp_UnchangedData_EndsWithNoChanges_AndDoesNotAskForACommit()
    {
        var dialogs = new FakeDialogService();
        var (vm, mockFs, _) = await CreateAsync(
            new AppSettings { TextEditorCommand = "ed", TextEditorIgnoreTimestamp = true }, new FakeLauncher(), dialogs);
        await SelectAsync(vm, TextKey);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        dialogs.CommitPrompts.Should().BeEmpty("there is nothing to commit");
        vm.StatusMessage.Should().Be("Text editor closed (no changes)");
        vm.IsPackageDirty.Should().BeFalse();
        mockFs.WrittenFiles.Should().BeEmpty("the file of the editor holds no edit");
    }

    [Fact]
    public async Task EditInTextEditor_TimestampChangedAndDataTheSame_EndsWithNoChanges()
    {
        // An editor that saves without a change gives the file a new timestamp. The data decides.
        MockFileSystemService? fs = null;
        var dialogs = new FakeDialogService();
        var launcher = new FakeLauncher((_, args) =>
        {
            fs!.SetupLastWriteTime(args, fs.GetLastWriteTimeUtc(args).AddSeconds(5));
            return Task.CompletedTask;
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher, dialogs);
        fs = mockFs;
        await SelectAsync(vm, TextKey);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        dialogs.CommitPrompts.Should().BeEmpty("there is nothing to commit");
        vm.StatusMessage.Should().Be("Text editor closed (no changes)");
        mockFs.WrittenFiles.Should().BeEmpty();
    }

    [Fact]
    public async Task EditInTextEditor_EditorSavesWhileTheCommitPromptIsOpen_Cancel_KeepsTheFileWithThatEdit()
    {
        // An editor that still holds its file can save again while the commit prompt is open. The file is the
        // edit, so the last step must not delete it because of data that was read before the prompt.
        byte[] first = "<I n=\"first\"/>"u8.ToArray();
        byte[] second = "<I n=\"second\"/>"u8.ToArray();
        MockFileSystemService? fs = null;
        string? editorFile = null;
        var dialogs = new FakeDialogService();
        var launcher = new FakeLauncher(async (_, args) =>
        {
            editorFile = args;
            await fs!.WriteAllBytesAsync(args, first);
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher, dialogs);
        fs = mockFs;
        dialogs.WhileCommitPromptIsShown = () => mockFs.WriteAllBytesAsync(editorFile!, second);
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);
        await SelectAsync(vm, TextKey);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        mockFs.SingleFileWith(second).Should().Be(editorFile);
        vm.StatusMessage.Should().EndWith($". The edited data was kept: {editorFile}. {ExternalEditFolder.KeptFileHint}");
    }

    [Fact]
    public async Task HexEditor_IgnoreTimestamp_ChangedDataNotApplied_StillKeepsTheFile()
    {
        // The other side of the comparison: an editor that changes the data and keeps the timestamp.
        byte[] edited = [7, 7, 7];
        MainWindowViewModel? viewModel = null;
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            var written = fs!.GetLastWriteTimeUtc(args);
            await fs.WriteAllBytesAsync(args, edited);
            fs.SetupLastWriteTime(args, written);
            await viewModel!.NewPackageCommand.ExecuteAsync(null);
        });
        var (vm, mockFs, _) = await CreateAsync(
            new AppSettings { HexEditorCommand = "hexed", HexEditorIgnoreTimestamp = true }, launcher);
        viewModel = vm;
        fs = mockFs;
        await SelectAsync(vm, TextKey);

        await vm.ExecuteHexEditorAsync();

        var kept = mockFs.SingleFileWith(edited);
        vm.StatusMessage.Should().Be(
            $"Hex editor changes not applied: the resource is no longer in the open package. The edited data was kept: {kept}. {ExternalEditFolder.KeptFileHint}");
    }

    [Fact]
    public async Task EditInTextEditor_TheFileForTheEditorCannotBeWritten_ReportsAndLeavesNoFile()
    {
        // The write of the file for the editor is inside the try block, as in the hex editor: a write that fails
        // gives the status of the editor and leaves no file behind.
        var launcher = new FakeLauncher();
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher);
        mockFs.FailWriteBytes = _ => true;
        await SelectAsync(vm, TextKey);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        launcher.Runs.Should().BeEmpty();
        vm.StatusMessage.Should().StartWith("Text editor error: Mock write failure: ");
        mockFs.WrittenFiles.Should().BeEmpty();
        (await vm.ConfirmClosePackageAsync()).Should().BeTrue("nothing is pending");
    }

    [Fact]
    public async Task HexEditor_TheDeleteOfTheEditorFileFails_TheFileIsDeletedWhenTheViewModelIsDisposed()
    {
        // The editor still holds its file when the run ends, so the delete does nothing. Every run has its own
        // file name, so no later run removes the file: the view model deletes it again when it is disposed.
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { HexEditorCommand = "hexed" }, new FakeLauncher());
        mockFs.FailDelete = _ => true;
        await SelectAsync(vm, TextKey);
        await vm.ExecuteHexEditorAsync();
        vm.StatusMessage.Should().Be("Hex editor closed (no changes)");
        mockFs.WrittenFiles.Should().ContainSingle("the delete failed");

        mockFs.FailDelete = null;
        await vm.DisposeAsync();

        mockFs.WrittenFiles.Should().BeEmpty();
    }

    [Fact]
    public async Task HexEditor_TheDeleteOfTheEditorFileFails_AndTheEditorSavesLater_TheFileStaysAtDispose()
    {
        // Issue #179: an editor that still holds its file (a single-instance editor, for example) can save an edit
        // after the "no changes" check. The file then holds an edit, so the delete at dispose leaves it.
        string? editorFile = null;
        var launcher = new FakeLauncher((_, args) =>
        {
            editorFile = args;
            return Task.CompletedTask;
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { HexEditorCommand = "hexed" }, launcher);
        mockFs.FailDelete = _ => true;
        await SelectAsync(vm, TextKey);
        await vm.ExecuteHexEditorAsync();
        vm.StatusMessage.Should().Be("Hex editor closed (no changes)");
        byte[] savedLater = [4, 2];
        await mockFs.WriteAllBytesAsync(editorFile!, savedLater);
        mockFs.SetupLastWriteTime(editorFile!, mockFs.GetLastWriteTimeUtc(editorFile!).AddSeconds(5));

        mockFs.FailDelete = null;
        await vm.DisposeAsync();

        mockFs.SingleFileWith(savedLater).Should().Be(editorFile);
    }

    [Fact]
    public async Task HexEditor_TheDeleteFails_AndTheWriteTimeCannotBeRead_TheRunStillEnds_AndTheFileStays()
    {
        // The read of the write time can throw. It runs in the last step of the edit and at dispose, where an
        // exception would replace the status of the edit or stop the close of the package.
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { HexEditorCommand = "hexed" }, new FakeLauncher());
        // The time fails from the delete on: the reads before it (the stamp of the written file and the comparison
        // after the editor) belong to the run itself.
        mockFs.FailDelete = _ =>
        {
            mockFs.LastWriteTimeFailure = new UnauthorizedAccessException("no access");
            return true;
        };
        await SelectAsync(vm, TextKey);

        await vm.ExecuteHexEditorAsync();

        vm.StatusMessage.Should().Be("Hex editor closed (no changes)");
        mockFs.FailDelete = null;
        await vm.DisposeAsync();
        mockFs.WrittenFiles.Should().ContainSingle("a file whose write time is not known is not deleted");
    }

    [Fact]
    public async Task Dispose_TheWriteTimeOfALeftoverFileCannotBeRead_StillEnds_AndTheFileStays()
    {
        // The delete after the run fails with a readable write time, so the file is one that dispose deletes.
        // At dispose the read of the time throws: dispose must still end, and the file is not deleted.
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { HexEditorCommand = "hexed" }, new FakeLauncher());
        mockFs.FailDelete = _ => true;
        await SelectAsync(vm, TextKey);
        await vm.ExecuteHexEditorAsync();
        vm.StatusMessage.Should().Be("Hex editor closed (no changes)");
        mockFs.WrittenFiles.Should().ContainSingle("the delete failed");
        mockFs.FailDelete = null;
        mockFs.LastWriteTimeFailure = new UnauthorizedAccessException("no access");

        await vm.DisposeAsync();

        mockFs.WrittenFiles.Should().ContainSingle("a file whose write time is not known is not deleted");
    }

    [Fact]
    public async Task ExternalEdits_TheFileNamesTakeTheTimeFromTheClockOfTheViewModel()
    {
        // The file of an editor takes its time from the clock of the view model. The kept copy of helper data
        // does too (BusyStateTests, HelperCommit_AnotherPackageWasOpenedWhileTheHelperRan_...).
        var clock = new ManualClock { UtcNow = new DateTimeOffset(2031, 2, 3, 4, 5, 6, 7, TimeSpan.Zero) };
        string? editorFile = null;
        var launcher = new FakeLauncher((_, args) =>
        {
            editorFile = args;
            return Task.CompletedTask;
        });
        var (vm, _, _) = await CreateAsync(new AppSettings { HexEditorCommand = "hexed" }, launcher, clock: clock);
        await SelectAsync(vm, TextKey);

        await vm.ExecuteHexEditorAsync();

        // The file name only: the separator before it differs between systems.
        Path.GetFileName(editorFile).Should().MatchRegex(
            "^S4_03B33DDF_00000000_0000000000003333_20310203-040506-007Z_[0-9a-f]{8}\\.bin$");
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

    // Issue #179, review of the edit runner: the setting to ignore the timestamp is read after the editor ended, from
    // the live settings, as before the runner. The Settings window can change it while the editor runs.

    [Fact]
    public async Task EditInTextEditor_IgnoreTimestampTurnedOnWhileTheEditorRuns_TheEditIsCommitted()
    {
        var edited = "<I n=\"edited\"/>"u8.ToArray();
        var settings = new AppSettings { TextEditorCommand = "ed" };
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            var written = fs!.GetLastWriteTimeUtc(args);
            await fs.WriteAllBytesAsync(args, edited);
            fs.SetupLastWriteTime(args, written);
            settings.TextEditorIgnoreTimestamp = true;
        });
        var dialogs = new FakeDialogService();
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var (vm, mockFs, _) = await CreateAsync(settings, launcher, dialogs);
        fs = mockFs;
        await SelectAsync(vm, TextKey);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        dialogs.CommitPrompts.Should().ContainSingle();
        vm.StatusMessage.Should().Be("Resource updated from text editor");
        (await LiveDataAsync(vm, TextKey)).Should().Equal(edited);
    }

    [Fact]
    public async Task HexEditor_IgnoreTimestampTurnedOnWhileTheEditorRuns_TheEditIsApplied()
    {
        byte[] edited = [7, 7, 7];
        var settings = new AppSettings { HexEditorCommand = "hexed" };
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            var written = fs!.GetLastWriteTimeUtc(args);
            await fs.WriteAllBytesAsync(args, edited);
            fs.SetupLastWriteTime(args, written);
            settings.HexEditorIgnoreTimestamp = true;
        });
        var (vm, mockFs, _) = await CreateAsync(settings, launcher);
        fs = mockFs;
        await SelectAsync(vm, TextKey);

        await vm.ExecuteHexEditorAsync();

        vm.StatusMessage.Should().Be("Resource updated from hex editor");
        (await LiveDataAsync(vm, TextKey)).Should().Equal(edited);
    }

    // Issue #179: the "not applied" state of an edit is cleared in the write. Code after the commit that throws then
    // does not make the edit count as kept: the data is in the package.

    [Fact]
    public async Task EditInTextEditor_CodeAfterTheCommitThrows_TheEditIsInThePackage_AndNoCopyIsKept()
    {
        var edited = "<I n=\"edited\"/>"u8.ToArray();
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            await Task.Delay(5);
            await fs!.WriteAllBytesAsync(args, edited);
        });
        var dialogs = new FakeDialogService();
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher, dialogs);
        fs = mockFs;
        await SelectAsync(vm, TextKey);
        vm.OutsideChangeWrittenForTesting = () => throw new InvalidOperationException("after the commit");

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Text editor error: after the commit");
        (await LiveDataAsync(vm, TextKey)).Should().Equal(edited);
        mockFs.WrittenFiles.Should().BeEmpty("the edit is in the package, so its file is deleted and no copy is kept");
    }

    [Fact]
    public async Task Helper_CodeAfterTheCommitThrows_TheEditIsInThePackage_AndNoCopyIsKept()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        byte[] edited = [7, 7, 7];
        var dialogs = new FakeDialogService();
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var (vm, mockFs, clipboard) = await CreateAsync(dialogs: dialogs);
        clipboard.HelperResult = edited;
        await SelectAsync(vm, TextKey);
        vm.OutsideChangeWrittenForTesting = () => throw new InvalidOperationException("after the commit");

        await vm.ExecuteHelperAsync(new HelperInstance(
            new HelperDefinition { Id = "test", Label = "Test helper", Command = "sh", Arguments = "-c \"exit 0\"" },
            TextKey.ResourceType, TextKey.ResourceGroup, TextKey.Instance));

        vm.StatusMessage.Should().Be("Helper error: after the commit");
        (await LiveDataAsync(vm, TextKey)).Should().Equal(edited);
        mockFs.WrittenFiles.Should().BeEmpty("the edit is in the package, so no copy is kept");
    }

    // Issue #179: a step of the apply that throws before the commit. The edit is kept with its file, the pending count
    // returns to zero, and another edit can start.

    [Fact]
    public async Task EditInTextEditor_ApplyStepThrowsBeforeTheCommit_KeepsTheFile_AndAnotherEditCanStart()
    {
        var edited = "<I n=\"edited\"/>"u8.ToArray();
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            await Task.Delay(5);
            await fs!.WriteAllBytesAsync(args, edited);
        });
        var dialogs = new FakeDialogService();
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher, dialogs);
        fs = mockFs;
        await SelectAsync(vm, TextKey);
        vm.OutsideChangeStartingForTesting = () => throw new InvalidOperationException("before the commit");

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        const string Marker = "Text editor error: before the commit. The edited data was kept: ";
        vm.StatusMessage.Should().StartWith(Marker).And.EndWith($". {ExternalEditFolder.KeptFileHint}");
        mockFs.WrittenFiles[vm.StatusMessage[Marker.Length..^(ExternalEditFolder.KeptFileHint.Length + 2)]].Should().Equal(edited);
        vm.ExternalEditsPendingForTesting.Should().Be(0);
        vm.IsPackageDirty.Should().BeFalse();

        vm.OutsideChangeStartingForTesting = null;
        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Resource updated from text editor");
        vm.ExternalEditsPendingForTesting.Should().Be(0);
    }

    [Fact]
    public async Task HexEditor_ApplyStepThrowsBeforeTheCommit_KeepsTheFile_AndAnotherEditCanStart()
    {
        byte[] edited = [7, 7, 7];
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) =>
        {
            await Task.Delay(5);
            await fs!.WriteAllBytesAsync(args, edited);
        });
        var (vm, mockFs, _) = await CreateAsync(new AppSettings { HexEditorCommand = "hexed" }, launcher);
        fs = mockFs;
        await SelectAsync(vm, TextKey);
        vm.OutsideChangeStartingForTesting = () => throw new InvalidOperationException("before the commit");

        await vm.ExecuteHexEditorAsync();

        const string Marker = "Hex editor error: before the commit. The edited data was kept: ";
        vm.StatusMessage.Should().StartWith(Marker).And.EndWith($". {ExternalEditFolder.KeptFileHint}");
        mockFs.WrittenFiles[vm.StatusMessage[Marker.Length..^(ExternalEditFolder.KeptFileHint.Length + 2)]].Should().Equal(edited);
        vm.ExternalEditsPendingForTesting.Should().Be(0);
        vm.IsPackageDirty.Should().BeFalse();

        vm.OutsideChangeStartingForTesting = null;
        await vm.ExecuteHexEditorAsync();

        vm.StatusMessage.Should().Be("Resource updated from hex editor");
        vm.ExternalEditsPendingForTesting.Should().Be(0);
    }

    /// <summary>The data of the live entry of <paramref name="key"/> in the open package.</summary>
    private static async Task<byte[]> LiveDataAsync(MainWindowViewModel vm, ResourceKey key)
    {
        var package = vm.CurrentPackageForTesting!;
        var entry = package.FindAll(e => e.Key == key && !e.IsDeleted).Should().ContainSingle().Subject;
        return (await package.GetResourceDataAsync(entry)).ToArray();
    }

    // Issue #324: the window closes while an external editor is still open.

    /// <summary>
    /// One run of an editor that stays open until the test ends it. <see cref="Started"/> gets the path of the file
    /// of the editor; <see cref="Exit"/> takes the data that the editor saves, or null for no change.
    /// </summary>
    /// <remarks>
    /// A test with more than one held editor ends one editor and awaits its run before it ends the next one. The view
    /// model belongs to the UI thread, which runs the last steps of the edits one after the other. These tests have
    /// no UI thread, and <see cref="Exit"/> runs its continuations on the thread pool: editors that exit together run
    /// those steps on several threads at the same moment, and they change collections of the view model that have no
    /// lock.
    /// </remarks>
    private sealed class HeldEditor
    {
        public TaskCompletionSource<string> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<byte[]?> Exit { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task RunAsync(string arguments, MockFileSystemService fs)
        {
            var path = arguments.Trim('"');
            Started.TrySetResult(path);
            if (await Exit.Task is { } data) await fs.WriteAllBytesAsync(path, data);
        }

        /// <summary>The path of the file, once the editor started.</summary>
        public Task<string> FileAsync() => Started.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }

    /// <summary>
    /// A view model with both editors set, whose launcher runs the held editors of <paramref name="editors"/> in
    /// order, and scripted choice questions.
    /// </summary>
    private static async Task<(MainWindowViewModel Vm, MockFileSystemService Fs, FakeDialogService Dialogs, FakeResourceOpsDialogService Ops)>
        CreateWithHeldEditorsAsync(Queue<HeldEditor> editors)
    {
        MockFileSystemService? fs = null;
        var launcher = new FakeLauncher(async (_, args) => await editors.Dequeue().RunAsync(args, fs!));
        var dialogs = new FakeDialogService();
        var (vm, mockFs, _) = await CreateAsync(
            new AppSettings { TextEditorCommand = "ed", HexEditorCommand = "hexed" }, launcher, dialogs);
        fs = mockFs;
        var ops = new FakeResourceOpsDialogService { ChoiceAnswer = MainWindowViewModel.KeepOpenAnswer };
        vm.ResourceOpsDialogs = ops;
        return (vm, mockFs, dialogs, ops);
    }

    /// <summary>The name of a row as the question and the commit prompt give it.</summary>
    private static string DisplayName(MainWindowViewModel vm, ResourceKey key)
    {
        var item = vm.Resources.Single(r => r.Key == key);
        return !string.IsNullOrEmpty(item.ShownName)
            ? item.ShownName
            : $"TGI {key.ResourceType:X8}-{key.ResourceGroup:X8}-{key.Instance:X16}";
    }

    /// <summary>Makes the package dirty with a hex edit of the string table that ends at once.</summary>
    private static async Task MakeDirtyWithHexEditAsync(MainWindowViewModel vm, Queue<HeldEditor> editors)
    {
        var done = new HeldEditor();
        done.Exit.SetResult([9, 9, 9]);
        editors.Enqueue(done);
        await SelectAsync(vm, StblKey);
        await vm.ExecuteHexEditorAsync();
        vm.StatusMessage.Should().Be("Resource updated from hex editor");
        vm.IsPackageDirty.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EditorRunning_WindowClose_AsksAndNamesTheProgramTheResourceAndTheFile_KeepOpenRefuses(bool hex)
    {
        var editor = new HeldEditor();
        var (vm, _, _, ops) = await CreateWithHeldEditorsAsync(new([editor]));
        await SelectAsync(vm, TextKey);
        var run = hex ? vm.ExecuteHexEditorAsync() : vm.EditInTextEditorCommand.ExecuteAsync(null);
        var file = await editor.FileAsync();
        vm.ExternalProgramsRunningForTesting.Should().Be(1);

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse("the user kept the window open");
        var program = hex ? "Hex editor" : "Text editor";
        var question = ops.Choices.Should().ContainSingle().Subject;
        question.Title.Should().Be(MainWindowViewModel.CloseWhileProgramRunsTitle);
        question.Options.Should().Equal("_Close anyway", "_Keep open");
        question.Message.Should().Contain($"{program} for {DisplayName(vm, TextKey)}: {TS4Tools.UI.ErrorText.Redact(file)}")
            .And.Contain("does not apply the changes")
            .And.Contain(" The file stays where it is, and you can import it later. Find it later with Tools > Open Kept "
                + "Edits Folder.\n\nTo apply the changes", "the question names the way back to the file (issue #377)");
        vm.StatusMessage.Should().Be($"The window stays open. Still open: {program} for {DisplayName(vm, TextKey)}");

        editor.Exit.SetResult(null);
        await run;
        vm.ExternalProgramsRunningForTesting.Should().Be(0);
    }

    // Issue #358: the window closes while an external editor is being started (the file of the editor is written).

    /// <summary>Holds the write of the file of the editor; <see cref="Reached"/> says that the write waits.</summary>
    private sealed class HeldFileWrite
    {
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task HoldAsync(string path)
        {
            Reached.TrySetResult();
            await Release.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EditorIsBeingStarted_WindowClose_IsRefusedWithNoQuestion_AndTheNextCloseAfterTheStartAsks(bool hex)
    {
        var editor = new HeldEditor();
        var (vm, fs, _, ops) = await CreateWithHeldEditorsAsync(new([editor]));
        await SelectAsync(vm, TextKey);
        var held = new HeldFileWrite();
        fs.BeforeWriteBytes = held.HoldAsync;
        var run = hex ? vm.ExecuteHexEditorAsync() : vm.EditInTextEditorCommand.ExecuteAsync(null);
        await held.Reached.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        var program = hex ? "Hex editor" : "Text editor";
        vm.ExternalProgramsStartingForTesting.Should().Be(1);
        vm.ExternalProgramsRunningForTesting.Should().Be(0);

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse("the editor is being started");
        ops.Choices.Should().BeEmpty("the editor is not open yet, so the question would name a program that is not open");
        vm.StatusMessage.Should().Be(
            $"The window stays open. An external program is being started: {program} for {DisplayName(vm, TextKey)}. Try again.");

        held.Release.SetResult();
        await editor.FileAsync();
        vm.ExternalProgramsStartingForTesting.Should().Be(0);
        vm.ExternalProgramsRunningForTesting.Should().Be(1);
        vm.StatusMessage.Should().Be(
            $"The window stays open. An external program is being started: {program} for {DisplayName(vm, TextKey)}. Try again.",
            "the start of the editor does not replace the reason that the window stayed open");
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse("the user kept the window open");
        ops.Choices.Should().ContainSingle("the editor is open now, so the close asks");

        editor.Exit.SetResult(null);
        await run;
        vm.ExternalProgramsStartingForTesting.Should().Be(0);
        vm.ExternalProgramsRunningForTesting.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EditorIsBeingStarted_TheWriteOfTheFileFails_NothingStaysBeingStarted(bool hex)
    {
        var (vm, fs, _, ops) = await CreateWithHeldEditorsAsync(new());
        await SelectAsync(vm, TextKey);
        fs.FailWriteBytes = _ => true;

        await (hex ? vm.ExecuteHexEditorAsync() : vm.EditInTextEditorCommand.ExecuteAsync(null));

        fs.FailWriteBytes = null;
        vm.ExternalProgramsStartingForTesting.Should().Be(0);
        vm.ExternalProgramsRunningForTesting.Should().Be(0);
        (await vm.PrepareWindowCloseAsync()).Should().BeTrue("no program is being started or open");
        ops.Choices.Should().BeEmpty();
    }

    [Fact]
    public async Task EditorDoesNotStart_NothingStaysOpenOrBeingStarted()
    {
        var launcher = new FakeLauncher((_, _) => throw new InvalidOperationException("no such program"));
        var (vm, _, _) = await CreateAsync(new AppSettings { TextEditorCommand = "ed" }, launcher);
        var ops = new FakeResourceOpsDialogService { ChoiceAnswer = MainWindowViewModel.KeepOpenAnswer };
        vm.ResourceOpsDialogs = ops;
        await SelectAsync(vm, TextKey);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        vm.ExternalProgramsStartingForTesting.Should().Be(0);
        vm.ExternalProgramsRunningForTesting.Should().Be(0);
        (await vm.PrepareWindowCloseAsync()).Should().BeTrue("no program is being started or open");
        ops.Choices.Should().BeEmpty();
    }

    [Fact]
    public async Task EditorStartsDuringTheClose_TheCloseIsRefusedAsBeingStarted()
    {
        var editor = new HeldEditor();
        var (vm, fs, _, ops) = await CreateWithHeldEditorsAsync(new([editor]));
        await SelectAsync(vm, TextKey);
        var held = new HeldFileWrite();
        Task? run = null;
        vm.SaveSettingsAsync = async () =>
        {
            // An editor starts during a later await of the close, and its write of the file is held.
            fs.BeforeWriteBytes = held.HoldAsync;
            run = vm.EditInTextEditorCommand.ExecuteAsync(null);
            await held.Reached.Task.WaitAsync(TimeSpan.FromSeconds(30));
        };

        var canClose = await vm.PrepareWindowCloseAsync();

        vm.SaveSettingsAsync = MainWindowViewModel.NoSettingsSave;
        canClose.Should().BeFalse("an editor is being started");
        ops.Choices.Should().BeEmpty();
        vm.StatusMessage.Should().Be(
            $"The window stays open. An external program is being started: Text editor for {DisplayName(vm, TextKey)}. Try again.");

        held.Release.SetResult();
        await editor.FileAsync();
        editor.Exit.SetResult(null);
        await run!;
        vm.ExternalProgramsStartingForTesting.Should().Be(0);
    }

    [Fact]
    public async Task EditorRunning_CloseAnyway_TheWindowCloses()
    {
        var editor = new HeldEditor();
        var (vm, _, _, ops) = await CreateWithHeldEditorsAsync(new([editor]));
        await SelectAsync(vm, TextKey);
        var run = vm.EditInTextEditorCommand.ExecuteAsync(null);
        await editor.FileAsync();
        ops.ChoiceAnswer = MainWindowViewModel.CloseAnywayAnswer;

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeTrue("the user chose to close, and nothing is unsaved");
        ops.Choices.Should().ContainSingle();

        editor.Exit.SetResult(null);
        await run;
    }

    [Fact]
    public async Task EditorRunning_TheQuestionThrows_TheWindowStaysOpen()
    {
        var editor = new HeldEditor();
        var (vm, _, _, ops) = await CreateWithHeldEditorsAsync(new([editor]));
        await SelectAsync(vm, TextKey);
        var run = vm.EditInTextEditorCommand.ExecuteAsync(null);
        await editor.FileAsync();
        ops.ChoiceFailure = new InvalidOperationException("no dialog");

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse();
        vm.StatusMessage.Should().Be(
            $"The window stays open. Still open: Text editor for {DisplayName(vm, TextKey)} (The question failed: no dialog)");

        editor.Exit.SetResult(null);
        await run;
    }

    [Fact]
    public async Task EditorRunning_CloseAnyway_ThenCancelAtTheSaveQuestion_TheEditIsAppliedWhenTheEditorExits()
    {
        var editors = new Queue<HeldEditor>();
        var (vm, _, dialogs, ops) = await CreateWithHeldEditorsAsync(editors);
        await MakeDirtyWithHexEditAsync(vm, editors);
        var editor = new HeldEditor();
        editors.Enqueue(editor);
        await SelectAsync(vm, TextKey);
        var run = vm.EditInTextEditorCommand.ExecuteAsync(null);
        await editor.FileAsync();
        ops.ChoiceAnswer = MainWindowViewModel.CloseAnywayAnswer;
        dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse("the user cancelled at the save question");
        var edited = "<I n=\"edited\"/>"u8.ToArray();
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        editor.Exit.SetResult(edited);
        await run;

        vm.StatusMessage.Should().Be("Resource updated from text editor");
        (await LiveDataAsync(vm, TextKey)).Should().Equal(edited);
        vm.ExternalProgramsRunningForTesting.Should().Be(0);
    }

    [Fact]
    public async Task EditorRunning_CloseAnyway_ThenTheCloseStops_ASecondCloseAsksAgain()
    {
        var editors = new Queue<HeldEditor>();
        var (vm, _, dialogs, ops) = await CreateWithHeldEditorsAsync(editors);
        await MakeDirtyWithHexEditAsync(vm, editors);
        var editor = new HeldEditor();
        editors.Enqueue(editor);
        await SelectAsync(vm, TextKey);
        var run = vm.EditInTextEditorCommand.ExecuteAsync(null);
        await editor.FileAsync();
        ops.ChoiceAnswers.Enqueue(MainWindowViewModel.CloseAnywayAnswer);
        dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse("the second close got Keep open");
        ops.Choices.Should().HaveCount(2, "the answer of the first close is not kept for the next one");

        editor.Exit.SetResult(null);
        await run;
    }

    [Fact]
    public async Task ProgramStartsDuringTheClose_TheCloseIsRefused_AndTheNextCloseAsksAgain()
    {
        var first = new HeldEditor();
        var second = new HeldEditor();
        var (vm, _, _, ops) = await CreateWithHeldEditorsAsync(new([first, second]));
        await SelectAsync(vm, TextKey);
        var firstRun = vm.EditInTextEditorCommand.ExecuteAsync(null);
        await first.FileAsync();
        ops.ChoiceAnswers.Enqueue(MainWindowViewModel.CloseAnywayAnswer);
        Task? secondRun = null;
        vm.SaveSettingsAsync = async () =>
        {
            await SelectAsync(vm, StblKey);
            secondRun = vm.ExecuteHexEditorAsync();
            await second.FileAsync();
        };

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse("a program that the question did not name started");
        vm.StatusMessage.Should().Be(
            $"The window stays open. An external program started while the window was closing: Hex editor for {DisplayName(vm, StblKey)}. Try again.");

        vm.SaveSettingsAsync = MainWindowViewModel.NoSettingsSave;
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse("the next close asks again, and gets Keep open");
        ops.Choices.Should().HaveCount(2);
        ops.Choices[1].Message.Should().Contain("Text editor for").And.Contain("Hex editor for")
            .And.Contain(" The files stay where they are, and you can import them later. Find them later with Tools > "
                + "Open Kept Edits Folder.\n\nTo apply the changes");

        // One editor at a time, as HeldEditor says.
        first.Exit.SetResult(null);
        await firstRun;
        second.Exit.SetResult(null);
        await secondRun!;
    }

    [Fact]
    public async Task EditorRunning_ASecondCloseRequestWhileTheQuestionIsOpen_AsksNothing()
    {
        var editor = new HeldEditor();
        var (vm, _, _, ops) = await CreateWithHeldEditorsAsync(new([editor]));
        await SelectAsync(vm, TextKey);
        var run = vm.EditInTextEditorCommand.ExecuteAsync(null);
        await editor.FileAsync();
        ops.ChoiceAnswer = MainWindowViewModel.CloseAnywayAnswer;
        bool? secondClose = null;
        ops.WhileChoiceIsShown = async () =>
        {
            await vm.RefuseCloseRequestDuringCloseAsync();
            secondClose = await vm.PrepareWindowCloseAsync();
        };

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeTrue("the first close got Close anyway");
        secondClose.Should().BeFalse("one question at a time");
        ops.Choices.Should().ContainSingle();

        editor.Exit.SetResult(null);
        await run;
    }

    [Fact]
    public async Task EditorExited_TheRecordIsGone_TheNextCloseDoesNotAsk()
    {
        var editor = new HeldEditor();
        var (vm, _, _, ops) = await CreateWithHeldEditorsAsync(new([editor]));
        await SelectAsync(vm, TextKey);
        var run = vm.EditInTextEditorCommand.ExecuteAsync(null);
        await editor.FileAsync();
        editor.Exit.SetResult(null);
        await run;

        vm.ExternalProgramsRunningForTesting.Should().Be(0);
        (await vm.PrepareWindowCloseAsync()).Should().BeTrue();
        ops.Choices.Should().BeEmpty();
    }

    [Fact]
    public async Task EditorFailsToStart_NothingStaysRecorded()
    {
        var launcher = new FakeLauncher((_, _) => throw new InvalidOperationException("no such editor"));
        var (vm, _, _) = await CreateAsync(new AppSettings { HexEditorCommand = "missing" }, launcher);
        await SelectAsync(vm, TextKey);

        await vm.ExecuteHexEditorAsync();

        vm.ExternalProgramsRunningForTesting.Should().Be(0);
    }

    [Fact]
    public async Task ManyEditorsRunning_TheQuestionListsFiveAndCountsTheRest()
    {
        var editors = Enumerable.Range(0, 7).Select(_ => new HeldEditor()).ToList();
        var (vm, _, _, ops) = await CreateWithHeldEditorsAsync(new(editors));
        await SelectAsync(vm, TextKey);
        var runs = new List<Task>();
        foreach (var editor in editors)
        {
            runs.Add(vm.ExecuteHexEditorAsync());
            await editor.FileAsync();
        }

        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();

        var message = ops.Choices.Should().ContainSingle().Subject.Message;
        message.Split("Hex editor for").Length.Should().Be(6, "five programs are listed");
        message.Should().Contain("and 2 more");
        vm.StatusMessage.Should().EndWith(", and 6 more");

        // One editor at a time, as HeldEditor says. Seven editors that exited together made this test fail now and
        // then with an IndexOutOfRangeException from a set of the view model.
        foreach (var (editor, run) in editors.Zip(runs))
        {
            editor.Exit.SetResult(null);
            await run;
        }
    }

    // Issue #324, review: a program that exits while the question is open.

    [Fact]
    public async Task EditorExitsDuringTheQuestion_KeepOpen_TheStatusOfTheEditStays()
    {
        var editor = new HeldEditor();
        var (vm, _, dialogs, ops) = await CreateWithHeldEditorsAsync(new([editor]));
        await SelectAsync(vm, TextKey);
        var run = vm.EditInTextEditorCommand.ExecuteAsync(null);
        await editor.FileAsync();
        ops.WhileChoiceIsShown = async () =>
        {
            // The user saves in the editor, closes it, and answers Cancel at the commit prompt: the data is kept.
            dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);
            editor.Exit.SetResult("<I n=\"edited\"/>"u8.ToArray());
            await run;
        };

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse("the user kept the window open");
        vm.ExternalProgramsRunningForTesting.Should().Be(0);
        vm.StatusMessage.Should().StartWith("Text editor changes not committed")
            .And.Contain("The edited data was kept: ")
            .And.NotContain("Still open");
    }

    [Fact]
    public async Task EditorExitsDuringAQuestionThatFails_TheStatusDoesNotSayThatItIsOpen()
    {
        var editor = new HeldEditor();
        var (vm, _, _, ops) = await CreateWithHeldEditorsAsync(new([editor]));
        await SelectAsync(vm, TextKey);
        var run = vm.EditInTextEditorCommand.ExecuteAsync(null);
        await editor.FileAsync();
        ops.ChoiceFailure = new InvalidOperationException("no dialog");
        ops.WhileChoiceIsShown = async () =>
        {
            editor.Exit.SetResult(null);
            await run;
        };

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse();
        vm.StatusMessage.Should().Be("The window stays open. The question failed: no dialog");
    }

    [Fact]
    public async Task OneOfTwoEditorsExitsDuringTheQuestion_KeepOpen_TheStatusNamesOnlyTheOneThatIsOpen()
    {
        var text = new HeldEditor();
        var hex = new HeldEditor();
        var (vm, _, _, ops) = await CreateWithHeldEditorsAsync(new([text, hex]));
        await SelectAsync(vm, TextKey);
        var textRun = vm.EditInTextEditorCommand.ExecuteAsync(null);
        await text.FileAsync();
        await SelectAsync(vm, StblKey);
        var hexRun = vm.ExecuteHexEditorAsync();
        await hex.FileAsync();
        ops.WhileChoiceIsShown = async () =>
        {
            text.Exit.SetResult(null);
            await textRun;
        };

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse();
        ops.Choices.Should().ContainSingle().Which.Message.Should().Contain("Text editor for").And.Contain("Hex editor for");
        // The status of the text editor run, set while the question was open, follows the names.
        vm.StatusMessage.Should().Be($"The window stays open. Still open: Hex editor for {DisplayName(vm, StblKey)}. "
            + "Text editor closed (no changes)");

        hex.Exit.SetResult(null);
        await hexRun;
    }

    [Fact]
    public async Task EditorExitsDuringTheQuestion_CloseAnyway_TheWindowStaysOpen_ThenTheAppliedEditGetsTheSaveQuestion()
    {
        var editor = new HeldEditor();
        var (vm, _, dialogs, ops) = await CreateWithHeldEditorsAsync(new([editor]));
        await SelectAsync(vm, TextKey);
        var name = DisplayName(vm, TextKey);
        var run = vm.EditInTextEditorCommand.ExecuteAsync(null);
        await editor.FileAsync();
        var edited = "<I n=\"edited\"/>"u8.ToArray();
        ops.ChoiceAnswer = MainWindowViewModel.CloseAnywayAnswer;
        ops.WhileChoiceIsShown = async () =>
        {
            dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
            editor.Exit.SetResult(edited);
            await run;
        };
        dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse("the answer was about a program that closed while the question was open");
        dialogs.SavePromptCount.Should().Be(0);
        vm.StatusMessage.Should().Be(
            $"The window stays open, because Text editor for {name} closed while the question was open. "
            + "Close the window again. Resource updated from text editor");
        (await LiveDataAsync(vm, TextKey)).Should().Equal(edited);

        var secondClose = await vm.PrepareWindowCloseAsync();

        secondClose.Should().BeFalse("the user cancelled at the save question of the applied edit");
        ops.Choices.Should().ContainSingle("no program is open at the second close");
        dialogs.SavePromptCount.Should().Be(1);
    }

    [Fact]
    public async Task OneOfTwoEditorsExitsDuringTheQuestion_CloseAnyway_TheWindowStaysOpen()
    {
        var text = new HeldEditor();
        var hex = new HeldEditor();
        var (vm, _, _, ops) = await CreateWithHeldEditorsAsync(new([text, hex]));
        await SelectAsync(vm, TextKey);
        var textRun = vm.EditInTextEditorCommand.ExecuteAsync(null);
        await text.FileAsync();
        await SelectAsync(vm, StblKey);
        var hexRun = vm.ExecuteHexEditorAsync();
        await hex.FileAsync();
        ops.ChoiceAnswer = MainWindowViewModel.CloseAnywayAnswer;
        ops.WhileChoiceIsShown = async () =>
        {
            text.Exit.SetResult(null);
            await textRun;
        };

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse("one of the programs that the question named closed while it was open");
        vm.StatusMessage.Should().StartWith(
            $"The window stays open, because Text editor for {DisplayName(vm, TextKey)} closed while the question was open. "
            + "Close the window again.");
        vm.ExternalProgramsRunningForTesting.Should().Be(1);

        (await vm.PrepareWindowCloseAsync()).Should().BeTrue("the next close asks about the hex editor, and gets Close anyway");
        ops.Choices.Should().HaveCount(2);
        ops.Choices[1].Message.Should().Contain("Hex editor for").And.NotContain("Text editor for");

        hex.Exit.SetResult(null);
        await hexRun;
    }

    [Fact]
    public async Task EditorExitsDuringTheQuestion_CommitPromptStillOpen_CloseAnyway_TheStatusSaysTheEditIsPending()
    {
        var editor = new HeldEditor();
        var (vm, _, dialogs, ops) = await CreateWithHeldEditorsAsync(new([editor]));
        await SelectAsync(vm, TextKey);
        var run = vm.EditInTextEditorCommand.ExecuteAsync(null);
        await editor.FileAsync();
        var edited = "<I n=\"edited\"/>"u8.ToArray();
        var promptShown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var promptAnswered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ops.ChoiceAnswer = MainWindowViewModel.CloseAnywayAnswer;
        ops.WhileChoiceIsShown = async () =>
        {
            // The user saves in the editor and closes it. The commit prompt opens, and the user answers the close
            // question first.
            dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
            dialogs.WhileCommitPromptIsShown = () =>
            {
                promptShown.SetResult();
                return promptAnswered.Task;
            };
            editor.Exit.SetResult(edited);
            await promptShown.Task.WaitAsync(TimeSpan.FromSeconds(30));
        };

        var canClose = await vm.PrepareWindowCloseAsync();

        canClose.Should().BeFalse("the edit of the editor is not applied yet");
        vm.ExternalEditsPendingForTesting.Should().BePositive();
        vm.StatusMessage.Should().Be(
            "Changes from an external program are not applied yet. Answer the commit prompt or wait, then try again.");

        promptAnswered.SetResult();
        await run;
        vm.ExternalEditsPendingForTesting.Should().Be(0);
        (await LiveDataAsync(vm, TextKey)).Should().Equal(edited);
    }
}
