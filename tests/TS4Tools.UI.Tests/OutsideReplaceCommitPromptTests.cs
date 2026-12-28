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
/// Issue #227: a command that replaces the data of the loaded resource from outside the built-in editor (Replace
/// Resource, the hex editor, the commit of the text editor or a helper) asks about the uncommitted edits of that
/// resource before it writes. Commit writes the edits and the change writes over them, Discard drops them, and
/// Cancel stops the change. A merge of names into the name map does not ask, and says that it dropped edits.
/// </summary>
/// <remarks>
/// Legacy behaviour: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1634-1690 (ResourceReplace clears the
/// selection after the picker and the read, which asks "Commit changes to ...?" in browserWidget1_SelectedResourceChanging,
/// lines 2609-2642), lines 3217-3241 (AfterEdit adds the data of the program as a new entry and selects it at lines
/// 3232-3239, which asks the same question after the old entry is marked deleted) and BrowserWidget/BrowserWidget.cs lines 209-210 (the merge
/// of names loads the name map again with no question). Legacy replaces after Cancel. The port stops: a planned
/// difference from legacy (FindEntryAndResolveEditsAsync).
/// </remarks>
public sealed class OutsideReplaceCommitPromptTests : IAsyncDisposable
{
    private static readonly ResourceKey StblKey = new(0x220557DA, 0, 0x1111);
    private static readonly ResourceKey OtherKey = new(0x220557DA, 0, 0x2222);
    private static readonly ResourceKey TrimKey = new(PlatformTrimResource.TypeId, 0, 0x7777);
    private static readonly ResourceKey NameMapKey = new(0x0166038C, 0, 0);
    private static readonly ResourceKey DamagedKey = new(0x220557DA, 0, 0x4444);

    /// <summary>A version of the platform trim that has no known layout: its wrapper refuses to write it.</summary>
    private const string UnwritableVersion = "0x00000006";

    private const string EditsDroppedNote = ". The uncommitted changes in the editor were dropped";

    private const string EditsEndedWhilePromptOpen =
        "Nothing committed: the changes were already committed or dropped while the prompt was open";

    private const string Cancelled = ": the commit prompt was cancelled";

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-outside-prompt-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly List<MainWindowViewModel> _viewModels = [];

    /// <summary>The package of the last view model that <see cref="OpenAsync"/> made.</summary>
    private DbpfPackage? _package;

    public OutsideReplaceCommitPromptTests() => Directory.CreateDirectory(_tempDir);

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
    /// A package with two string tables ("Hello" and "Second"), a platform trim and a name map with one name. With
    /// <paramref name="secondTableWithTheSameKey"/>, the second string table has the key of the first one, so that the
    /// DBC clean up replaces both with one merged table. With <paramref name="withDamagedTable"/>, the package also
    /// holds a string table that cannot be parsed (<see cref="DamagedKey"/>): its view has no editor and no wrapper, so
    /// no command can write edits of it.
    /// </summary>
    private async Task<string> CreatePackageFileAsync(bool secondTableWithTheSameKey = false, string name = "test.package",
        bool withDamagedTable = false)
    {
        var path = Path.Combine(_tempDir, name);
        await using var package = DbpfPackage.CreateNew();
        package.AddResource(StblKey, StringTable("Hello"));
        package.AddResource(secondTableWithTheSameKey ? StblKey : OtherKey, StringTable("Second"), rejectDuplicates: false);
        package.AddResource(TrimKey, new PlatformTrimResource(TrimKey, ReadOnlyMemory<byte>.Empty).Data);
        var nameMap = new NameMapResource(NameMapKey, ReadOnlyMemory<byte>.Empty);
        nameMap.Add(0x42, "original");
        package.AddResource(NameMapKey, nameMap.Data);
        if (withDamagedTable) package.AddResource(DamagedKey, new byte[] { 1, 2, 3 });
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    private async Task<MainWindowViewModel> OpenAsync(string path, AppSettings? settings = null,
        IProcessLauncher? launcher = null)
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, model => new Border { DataContext = model })
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ShellSettings = settings ?? new AppSettings(),
        };
        _viewModels.Add(vm);
        if (launcher != null) vm.ProcessLauncher = launcher;
        var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        try
        {
            await vm.AttachPackageAsync(package, path);
        }
        catch
        {
            await package.DisposeAsync();
            throw;
        }
        _package = package;
        return vm;
    }

    private static async Task SelectAsync(MainWindowViewModel vm, ResourceKey key)
    {
        vm.SelectedResource = vm.Resources.First(r => r.Key == key);
        await vm.PendingSelectionTask;
    }

    private static void EditStringTable(MainWindowViewModel vm, string value)
    {
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = value;
        vm.IsResourceDirty.Should().BeTrue();
    }

    /// <summary>The value of the string table in <paramref name="entry"/> of the open package.</summary>
    private async Task<string> StringTableValueAsync(IResourceIndexEntry entry) =>
        new StblResource(StblKey, await _package!.GetResourceDataAsync(entry)).Entries.Single().Value;

    /// <summary>The row is selected and loaded, and the editor shows <paramref name="value"/> with no edits.</summary>
    private static void TheEditorShows(MainWindowViewModel vm, ResourceItemViewModel row, string value)
    {
        vm.SelectedResource.Should().BeSameAs(row);
        vm.SelectedResourceKey.Should().Be(row.DisplayKey);
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>()
            .Which.Entries.Single().Value.Should().Be(value);
        vm.EditorContent.Should().NotBeNull();
        vm.IsResourceDirty.Should().BeFalse();
    }

    /// <summary>The row is selected and loaded, and the editor still shows the uncommitted edit.</summary>
    private static void TheEditsStay(MainWindowViewModel vm, ResourceItemViewModel row, string value)
    {
        vm.SelectedResource.Should().BeSameAs(row);
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>()
            .Which.Entries.Single().Value.Should().Be(value);
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
    }

    /// <summary>The next Replace Resource reads <paramref name="data"/>.</summary>
    private void SetUpReplaceFile(byte[] data)
    {
        _ops.ReplaceFiles.Enqueue("/replacement.bin");
        _fileSystem.SetupFile("/replacement.bin", data);
    }

    /// <summary>A view model with the hex editor set up: the editor writes <paramref name="edited"/> to its file.
    /// The file of the editor goes to <paramref name="editorFile"/>.</summary>
    private async Task<MainWindowViewModel> OpenWithHexEditorAsync(string path, byte[] edited, Action<string> editorFile)
    {
        var launcher = new FakeLauncher(async file =>
        {
            editorFile(file);
            await _fileSystem.WriteAllBytesAsync(file, edited);
        });
        return await OpenAsync(path, new AppSettings { HexEditorCommand = "hexed" }, launcher);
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

    /// <summary>Counts the loads of resource data that the view model starts from now on.</summary>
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

    /// <summary>
    /// Starts a merge of packages that holds the busy state until <paramref name="batchDialog"/> completes (its
    /// dialog is then cancelled). The returned task ends the merge.
    /// </summary>
    private async Task<Task> StartBatchThatHoldsTheStateAsync(MainWindowViewModel vm, TaskCompletionSource batchDialog)
    {
        var source = await CreatePackageFileAsync(name: "source.package");
        _ops.Packages.Enqueue([source]);
        _ops.WhileImportBatchIsShown = () => batchDialog.Task;
        _ops.OnImportBatch = _ => false;
        var merge = vm.MergePackagesCommand.ExecuteAsync(null);
        vm.IsBusy.Should().BeTrue("the merge holds the busy state while its dialog is open");
        return merge;
    }

    private static HelperInstance Helper() => new(
        new HelperDefinition { Id = "test", Label = "Test helper", Command = "sh", Arguments = "-c \"exit 0\"" },
        StblKey.ResourceType, 0, 1);

    // Replace Resource: each answer.

    [Fact]
    public async Task ReplaceResource_DirtyResource_Commit_AsksBeforeTheWrite_AndTheReplaceWritesOverTheEdits()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        var replacement = StringTable("replaced");
        SetUpReplaceFile(replacement);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        string? dataAtThePrompt = null;
        _dialogs.WhileCommitPromptIsShown = async () => dataAtThePrompt = await StringTableValueAsync(row.Entry!);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().ContainSingle();
        dataAtThePrompt.Should().Be("Hello", "the prompt comes after the picker and the read, before the write");
        (await StringTableValueAsync(row.Entry!)).Should().Be("replaced", "the replace writes over the edits, as in legacy");
        vm.StatusMessage.Should().Be($"Replaced with {replacement.Length:N0} bytes");
        TheEditorShows(vm, row, "replaced");
        vm.IsPackageDirty.Should().BeTrue();
    }

    [Fact]
    public async Task ReplaceResource_DirtyResource_Discard_DropsTheEdits_AndReplaces()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        var replacement = StringTable("replaced");
        SetUpReplaceFile(replacement);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().ContainSingle();
        (await StringTableValueAsync(row.Entry!)).Should().Be("replaced");
        vm.StatusMessage.Should().Be($"Replaced with {replacement.Length:N0} bytes", "the user chose to drop the edits");
        TheEditorShows(vm, row, "replaced");
        vm.IsPackageDirty.Should().BeTrue();
    }

    [Fact]
    public async Task ReplaceResource_DirtyResource_Cancel_DoesNotReplace_AndTheEditsStay()
    {
        // A planned difference from legacy: legacy ResourceReplace ignores the Cancel and replaces.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        SetUpReplaceFile(StringTable("replaced"));
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().ContainSingle();
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello");
        vm.StatusMessage.Should().Be("Resource not replaced" + Cancelled);
        TheEditsStay(vm, row, "edited");
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task ReplaceResource_TheCommitFails_DoesNotReplace_AndSaysWhy()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var wrapper = await MakeUncommittableEditAsync(vm);
        var row = vm.SelectedResource!;
        var before = (await _package!.GetResourceDataAsync(row.Entry!)).ToArray();
        SetUpReplaceFile([5, 6, 7]);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().StartWith("Resource not replaced. Commit error: ");
        (await _package.GetResourceDataAsync(row.Entry!)).ToArray().Should().Equal(before);
        vm.IsResourceDirty.Should().BeTrue("the edits that could not be committed stay");
        vm.CurrentResourceWrapper.Should().BeSameAs(wrapper);
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task ReplaceResource_EditsThatNoCommandCanWrite_Commit_AsksOnceAndReplaces()
    {
        // The view of a resource that cannot be parsed has no editor and no wrapper. It raises no edit signal, so the
        // test sets the flag itself. Commit finds nothing that it can write (CommitResult.NothingToCommit) and leaves
        // the edits. The prompt reports them as asked about (ResolvedEdits.EditsLeft), as for a save and a close (issue
        // #246), so the replace goes on and does not ask the same question again.
        var vm = await OpenAsync(await CreatePackageFileAsync(withDamagedTable: true));
        await SelectAsync(vm, DamagedKey);
        var row = vm.SelectedResource!;
        vm.CurrentEditorViewModel.Should().NotBeAssignableTo<IResourceEditorViewModel>();
        vm.IsResourceDirty = true;
        var replacement = StringTable("replaced");
        SetUpReplaceFile(replacement);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await vm.ReplaceResourceCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.CommitPrompts.Should().ContainSingle("Commit left the edits, and they were asked about");
        vm.StatusMessage.Should().Be($"Replaced with {replacement.Length:N0} bytes" + EditsDroppedNote,
            "the edits that stay are dropped with the data that they were made on");
        (await _package!.GetResourceDataAsync(row.Entry!)).ToArray().Should().Equal(replacement);
    }

    // Issue #241 point 3: a change that adds a new entry drops edits that are left after the question, and the entry
    // point puts the note in the status. The command itself has no value for the drop that it could forget to read.

    [Fact]
    public async Task Helper_EditsThatNoCommandCanWrite_Commit_TheNewEntryDropsThem_AndTheStatusSaysSo()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync(withDamagedTable: true));
        await SelectAsync(vm, DamagedKey);
        var row = vm.SelectedResource!;
        vm.IsResourceDirty = true;
        vm.Clipboard = new GatedHelperClipboard(Task.FromResult<byte[]?>(StringTable("from the helper")));
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the data of the helper
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the edits: nothing can be written

        await vm.ExecuteHelperAsync(Helper()).WaitAsync(TimeSpan.FromSeconds(30));
        await vm.PendingSelectionTask;

        _dialogs.CommitPrompts.Should().HaveCount(2, "Commit left the edits, and they were asked about once");
        vm.StatusMessage.Should().Be("Resource updated by Test helper" + EditsDroppedNote,
            "the new entry dropped the edits that stayed, and the end of the change says so");
        row.IsDeleted.Should().BeTrue();
        var newRow = vm.Resources.Single(r => r.Key == DamagedKey && !r.IsDeleted);
        TheEditorShows(vm, newRow, "from the helper");
    }

    [Fact]
    public async Task AddResource_ReplacesAResourceWithEditsThatNoCommandCanWrite_Commit_TheStatusSaysThatTheyWereDropped()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync(withDamagedTable: true));
        await SelectAsync(vm, DamagedKey);
        var row = vm.SelectedResource!;
        vm.IsResourceDirty = true;
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(DamagedKey);
            d.Settings.Replace = true;
            return true;
        };
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await vm.AddResourceCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(30));
        await vm.PendingSelectionTask;

        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.StatusMessage.Should().Be("Added resource: String Table (STBL)" + EditsDroppedNote);
        row.IsDeleted.Should().BeTrue();
        vm.SelectedResource!.Key.Should().Be(DamagedKey);
        vm.SelectedResource.IsDeleted.Should().BeFalse("the new row is selected");
        vm.IsResourceDirty.Should().BeFalse();
    }

    [Fact]
    public async Task ReplaceResource_NoUncommittedEdits_DoesNotAsk()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        SetUpReplaceFile(StringTable("replaced"));

        await vm.ReplaceResourceCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().BeEmpty();
        TheEditorShows(vm, vm.SelectedResource!, "replaced");
    }

    [Fact]
    public async Task ReplaceResource_WhileTheFileIsRead_TheStatusSaysSo_AndTheReplaceReplacesIt()
    {
        // Review of GitHub issue 317: on a slow share the user picked a file and saw nothing until the replace (or its
        // question) came minutes later.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var replacement = StringTable("replaced");
        SetUpReplaceFile(replacement);
        var read = new TaskCompletionSource();
        _fileSystem.BeforeReadBytes = _ => read.Task;

        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be(MainWindowViewModel.ReadingStatus("/replacement.bin"));
        read.SetResult();
        await replace;

        vm.StatusMessage.Should().Be($"Replaced with {replacement.Length:N0} bytes");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplaceResource_TheReadFails_PutsBackTheStatusFromBefore_UnlessANewerStatusCame(bool newer)
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        SetUpReplaceFile(StringTable("replaced"));
        vm.StatusMessage = "Before the replace";
        var read = new TaskCompletionSource();
        _fileSystem.BeforeReadBytes = _ => read.Task;

        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        if (newer) vm.StatusMessage = "A newer status";
        read.SetException(new IOException("The network name is no longer available."));
        await replace;

        _ops.Messages.Should().ContainSingle().Which.Should().Contain("No changes made");
        vm.StatusMessage.Should().Be(newer ? "A newer status" : "Before the replace");
    }

    [Fact]
    public async Task ReplaceResource_AnotherResourceHasUncommittedEdits_DoesNotAsk_AndTheEditsStay()
    {
        // The replace does not touch the edits of another resource. The picker does not block the window, so the
        // user can select and edit another row while it is open.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var replaced = vm.SelectedResource!;
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.ReplaceFileGate = picker.Task;
        SetUpReplaceFile(StringTable("replaced"));
        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        await SelectAsync(vm, OtherKey);
        var other = vm.SelectedResource!;
        EditStringTable(vm, "edited");

        picker.SetResult();
        await replace;

        _dialogs.CommitPrompts.Should().BeEmpty();
        (await StringTableValueAsync(replaced.Entry!)).Should().Be("replaced");
        TheEditsStay(vm, other, "edited");
    }

    // The hex editor: each answer.

    [Fact]
    public async Task HexEditor_DirtyResource_Commit_AsksBeforeTheWrite_AndTheEditorDataWritesOverTheEdits()
    {
        var edited = StringTable("from the hex editor");
        var vm = await OpenWithHexEditorAsync(await CreatePackageFileAsync(), edited, _ => { });
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        string? dataAtThePrompt = null;
        _dialogs.WhileCommitPromptIsShown = async () => dataAtThePrompt = await StringTableValueAsync(row.Entry!);

        await vm.ExecuteHexEditorAsync();

        _dialogs.CommitPrompts.Should().ContainSingle();
        dataAtThePrompt.Should().Be("Hello", "the prompt comes after the editor ended, before the write");
        (await StringTableValueAsync(row.Entry!)).Should().Be("from the hex editor");
        vm.StatusMessage.Should().Be("Resource updated from hex editor");
        TheEditorShows(vm, row, "from the hex editor");
        _fileSystem.WrittenFiles.Values.Where(f => f.AsSpan().SequenceEqual(edited))
            .Should().BeEmpty("the edit is in the package, so no copy is kept");
    }

    [Fact]
    public async Task HexEditor_DirtyResource_Discard_DropsTheEdits_AndApplies()
    {
        var vm = await OpenWithHexEditorAsync(await CreatePackageFileAsync(), StringTable("from the hex editor"), _ => { });
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);

        await vm.ExecuteHexEditorAsync();

        (await StringTableValueAsync(row.Entry!)).Should().Be("from the hex editor");
        vm.StatusMessage.Should().Be("Resource updated from hex editor");
        TheEditorShows(vm, row, "from the hex editor");
    }

    [Fact]
    public async Task HexEditor_DirtyResource_Cancel_DoesNotApply_KeepsTheEditorFile_AndTheEditsStay()
    {
        var edited = StringTable("from the hex editor");
        string? editorFile = null;
        var vm = await OpenWithHexEditorAsync(await CreatePackageFileAsync(), edited, f => editorFile = f);
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);

        await vm.ExecuteHexEditorAsync();

        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello");
        _fileSystem.SingleFileWith(edited).Should().Be(editorFile, "the file of the editor holds the edit and is kept");
        vm.StatusMessage.Should().Be(
            $"Hex editor changes not applied{Cancelled}. The edited data was kept: {editorFile}. {ExternalEditFolder.KeptFileHint}");
        TheEditsStay(vm, row, "edited");
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task HexEditor_TheCommitFails_DoesNotApply_KeepsTheEditorFile_AndSaysWhy()
    {
        byte[] edited = [9, 9];
        string? editorFile = null;
        var vm = await OpenWithHexEditorAsync(await CreatePackageFileAsync(), edited, f => editorFile = f);
        var wrapper = await MakeUncommittableEditAsync(vm);
        var row = vm.SelectedResource!;
        var before = (await _package!.GetResourceDataAsync(row.Entry!)).ToArray();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);

        await vm.ExecuteHexEditorAsync();

        vm.StatusMessage.Should().StartWith("Hex editor changes not applied. Commit error: ")
            .And.EndWith($". The edited data was kept: {editorFile}. {ExternalEditFolder.KeptFileHint}");
        _fileSystem.SingleFileWith(edited).Should().Be(editorFile);
        (await _package.GetResourceDataAsync(row.Entry!)).ToArray().Should().Equal(before);
        vm.IsResourceDirty.Should().BeTrue();
        vm.CurrentResourceWrapper.Should().BeSameAs(wrapper);
    }

    // Changes while the prompt is open: the prompt does not block the window.

    [Fact]
    public async Task ReplaceResource_ABatchTakesTheStateWhileThePromptIsOpen_DoesNotReplace_AndTheEditsStay()
    {
        // A commit is refused under the busy state, so the replace stops, as a save does.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        SetUpReplaceFile(StringTable("replaced"));
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var batchDialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? merge = null;
        _dialogs.WhileCommitPromptIsShown = async () => merge = await StartBatchThatHoldsTheStateAsync(vm, batchDialog);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);
        var status = vm.StatusMessage;
        batchDialog.SetResult();
        await merge!.WaitAsync(TimeSpan.FromSeconds(30));

        // The batch waits for an answer in its dialog, so the refusal names no Stop (issue #319).
        status.Should().StartWith("Resource not replaced. ").And.EndWith("Answer the open dialog first");
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello");
        TheEditsStay(vm, row, "edited");
    }

    [Fact]
    public async Task HexEditor_ABatchTakesTheStateWhileThePromptIsOpen_DoesNotApply_AndKeepsTheEditorFile()
    {
        var edited = StringTable("from the hex editor");
        string? editorFile = null;
        var vm = await OpenWithHexEditorAsync(await CreatePackageFileAsync(), edited, f => editorFile = f);
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        var batchDialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? merge = null;
        _dialogs.WhileCommitPromptIsShown = async () => merge = await StartBatchThatHoldsTheStateAsync(vm, batchDialog);

        await vm.ExecuteHexEditorAsync();
        var status = vm.StatusMessage;
        batchDialog.SetResult();
        await merge!.WaitAsync(TimeSpan.FromSeconds(30));

        status.Should().StartWith("Hex editor changes not applied. ")
            .And.EndWith($"Answer the open dialog first. The edited data was kept: {editorFile}. {ExternalEditFolder.KeptFileHint}");
        _fileSystem.SingleFileWith(edited).Should().Be(editorFile);
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello");
        TheEditsStay(vm, row, "edited");
    }

    [Fact]
    public async Task ReplaceResource_ASaveRunsWhileThePromptIsOpen_WritesIntoTheEntryOfTheSavedPackage()
    {
        // The save asks about the same edits and commits them, then replaces every entry of the package. The answer
        // Discard then finds no edits left, and the replace looks the entry up again after the prompt: it must not
        // write into the entry from before the save, which the package no longer holds.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        var entryBefore = row.Entry!;
        EditStringTable(vm, "edited");
        var replacement = StringTable("replaced");
        SetUpReplaceFile(replacement);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the replace
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the save
        _dialogs.WhileCommitPromptIsShown = () => vm.SaveCommand.ExecuteAsync(null);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().HaveCount(2);
        row.Entry.Should().NotBeSameAs(entryBefore, "the save replaced the entry");
        (await StringTableValueAsync(row.Entry!)).Should().Be("replaced");
        vm.StatusMessage.Should().Be($"Replaced with {replacement.Length:N0} bytes");
        TheEditorShows(vm, row, "replaced");
        vm.IsPackageDirty.Should().BeTrue("the replace came after the save");

        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        await using var saved = await DbpfPackage.OpenAsync(path);
        new StblResource(StblKey, await saved.GetResourceDataAsync(saved.Find(StblKey)!)).Entries.Single().Value
            .Should().Be("replaced");
    }

    [Fact]
    public async Task HexEditor_ASaveRunsWhileThePromptIsOpen_WritesIntoTheEntryOfTheSavedPackage()
    {
        var vm = await OpenWithHexEditorAsync(await CreatePackageFileAsync(), StringTable("from the hex editor"), _ => { });
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        var entryBefore = row.Entry!;
        EditStringTable(vm, "edited");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the hex editor
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the save
        _dialogs.WhileCommitPromptIsShown = () => vm.SaveCommand.ExecuteAsync(null);

        await vm.ExecuteHexEditorAsync();

        row.Entry.Should().NotBeSameAs(entryBefore, "the save replaced the entry");
        (await StringTableValueAsync(row.Entry!)).Should().Be("from the hex editor");
        vm.StatusMessage.Should().Be("Resource updated from hex editor");
        TheEditorShows(vm, row, "from the hex editor");
    }

    // A command that stops after Discard emptied the editor area loads the row again.

    [Fact]
    public async Task ReplaceResource_DiscardThenTheResourceWasReplacedMeanwhile_StopsAndLoadsTheRowAgain()
    {
        // The DBC clean up runs while the prompt is open and replaces the string table with a merged one. Discard
        // empties the editor area, and the lookup after the prompt then refuses the replaced entry. A row that stays
        // selected with an empty editor would not load when it is selected again.
        var vm = await OpenAsync(await CreatePackageFileAsync(secondTableWithTheSameKey: true));
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        SetUpReplaceFile(StringTable("replaced"));
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.WhileCommitPromptIsShown = () => vm.CleanUpDbcCommand.ExecuteAsync(null);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        vm.StatusMessage.Should().Be("Resource not replaced: another change replaced it");
        row.IsDeleted.Should().BeTrue("the clean up replaced the resource");
        TheEditorShows(vm, row, "Hello");
    }

    [Fact]
    public async Task HexEditor_DiscardThenTheResourceWasReplacedMeanwhile_StopsKeepsTheFileAndLoadsTheRowAgain()
    {
        var edited = StringTable("from the hex editor");
        string? editorFile = null;
        var vm = await OpenWithHexEditorAsync(await CreatePackageFileAsync(secondTableWithTheSameKey: true), edited,
            f => editorFile = f);
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);
        _dialogs.WhileCommitPromptIsShown = () => vm.CleanUpDbcCommand.ExecuteAsync(null);

        await vm.ExecuteHexEditorAsync();
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        vm.StatusMessage.Should().Be("Hex editor changes not applied: another change replaced the resource. "
            + $"The edited data was kept: {editorFile}. {ExternalEditFolder.KeptFileHint}");
        _fileSystem.SingleFileWith(edited).Should().Be(editorFile);
        TheEditorShows(vm, row, "Hello");
    }

    // The commit prompt of a selection change away from the resource is open: the replace asks about the same edits,
    // as a save and a close do in that state.

    [Fact]
    public async Task ReplaceResource_WhileTheSelectionPromptIsOpen_CommitAtBoth_ReplacesAndTheOtherRowIsLoaded()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.ReplaceFileGate = picker.Task;
        var replacement = StringTable("replaced");
        SetUpReplaceFile(replacement);
        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        EditStringTable(vm, "edited");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the selection change
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the replace
        string? statusOfTheReplace = null;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            picker.SetResult();
            await replace.WaitAsync(TimeSpan.FromSeconds(30));
            statusOfTheReplace = vm.StatusMessage;
        };

        await SelectAsync(vm, OtherKey);

        _dialogs.CommitPrompts.Should().HaveCount(2);
        statusOfTheReplace.Should().Be($"Replaced with {replacement.Length:N0} bytes");
        (await StringTableValueAsync(row.Entry!)).Should().Be("replaced");
        vm.StatusMessage.Should().Be(EditsEndedWhilePromptOpen, "the edits that the selection prompt asked about are gone");
        TheEditorShows(vm, vm.Resources.Single(r => r.Key == OtherKey), "Second");
    }

    [Fact]
    public async Task ReplaceResource_WhileTheSelectionPromptIsOpen_CancelAtBoth_DoesNotReplace_AndTheEditsStay()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        var picker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.ReplaceFileGate = picker.Task;
        SetUpReplaceFile(StringTable("replaced"));
        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        EditStringTable(vm, "edited");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel); // the selection change
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel); // the replace
        string? statusOfTheReplace = null;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            picker.SetResult();
            await replace.WaitAsync(TimeSpan.FromSeconds(30));
            statusOfTheReplace = vm.StatusMessage;
        };

        await SelectAsync(vm, OtherKey);

        statusOfTheReplace.Should().Be("Resource not replaced" + Cancelled);
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello");
        TheEditsStay(vm, row, "edited");
    }

    // Issue #227 point 2: the commit of a helper or the text editor, with edits in the built-in editor.

    [Fact]
    public async Task Helper_BuiltInEdits_Commit_AsksBeforeTheHelperDataReplacesTheResource()
    {
        // Before the fix the helper data was added as a new entry and the old entry was marked deleted first. Then
        // the selection moved to the new row, and its commit prompt for the old row wrote the edits into the entry
        // that the next save drops, with no message (the status said only "Resource updated by Test helper").
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        vm.Clipboard = new GatedHelperClipboard(Task.FromResult<byte[]?>(StringTable("from the helper")));
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the data of the helper
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the edits in the built-in editor
        var rowsAtTheSecondPrompt = -1;
        bool? markedDeletedAtTheSecondPrompt = null;
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            _dialogs.WhileCommitPromptIsShown = () =>
            {
                rowsAtTheSecondPrompt = vm.Resources.Count;
                markedDeletedAtTheSecondPrompt = row.IsDeleted;
                return Task.CompletedTask;
            };
            return Task.CompletedTask;
        };

        await vm.ExecuteHelperAsync(Helper());
        await vm.PendingSelectionTask;

        _dialogs.CommitPrompts.Should().HaveCount(2);
        _dialogs.CommitQuestions.Should().Equal([CommitQuestion.ExternalChanges, CommitQuestion.EditorEdits],
            "the question about the data of the helper has its own text, and comes first");
        rowsAtTheSecondPrompt.Should().Be(4, "the user is asked before the data of the helper is added");
        markedDeletedAtTheSecondPrompt.Should().BeFalse("the edits must not go into an entry that is marked deleted");
        row.IsDeleted.Should().BeTrue("the data of the helper replaced the resource, as in legacy");
        (await StringTableValueAsync(row.Entry!)).Should().Be("edited", "the commit went into the entry before it was replaced");
        var newRow = vm.Resources.Single(r => r.Key == StblKey && !r.IsDeleted);
        vm.StatusMessage.Should().Be("Resource updated by Test helper");
        TheEditorShows(vm, newRow, "from the helper");

        await vm.SaveCommand.ExecuteAsync(null);
        await vm.DisposeAsync();
        await using var saved = await DbpfPackage.OpenAsync(path);
        new StblResource(StblKey, await saved.GetResourceDataAsync(saved.Find(StblKey)!)).Entries.Single().Value
            .Should().Be("from the helper");
    }

    [Fact]
    public async Task Helper_BuiltInEdits_Discard_DropsThem_AndTheNewRowIsLoaded()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        vm.Clipboard = new GatedHelperClipboard(Task.FromResult<byte[]?>(StringTable("from the helper")));
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the data of the helper
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the edits in the built-in editor

        await vm.ExecuteHelperAsync(Helper());
        await vm.PendingSelectionTask;

        _dialogs.CommitPrompts.Should().HaveCount(2, "the selection change to the new row asks nothing");
        row.IsDeleted.Should().BeTrue();
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello", "the edits were discarded");
        vm.StatusMessage.Should().Be("Resource updated by Test helper");
        TheEditorShows(vm, vm.Resources.Single(r => r.Key == StblKey && !r.IsDeleted), "from the helper");
    }

    [Fact]
    public async Task Helper_BuiltInEdits_Cancel_DoesNotCommit_KeepsTheData_AndTheEditsStay()
    {
        var helperData = StringTable("from the helper");
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        vm.Clipboard = new GatedHelperClipboard(Task.FromResult<byte[]?>(helperData));
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the data of the helper
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel); // the edits in the built-in editor

        await vm.ExecuteHelperAsync(Helper());

        var kept = _fileSystem.SingleFileWith(helperData);
        vm.StatusMessage.Should().Be($"Test helper changes not committed{Cancelled}. The edited data was kept: {kept}. {ExternalEditFolder.KeptFileHint}");
        vm.Resources.Should().HaveCount(4, "no entry was added");
        row.IsDeleted.Should().BeFalse();
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello");
        TheEditsStay(vm, row, "edited");
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task Helper_DiscardThenTheResourceWasReplacedMeanwhile_StopsKeepsTheDataAndLoadsTheRowAgain()
    {
        var helperData = StringTable("from the helper");
        var vm = await OpenAsync(await CreatePackageFileAsync(secondTableWithTheSameKey: true));
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        vm.Clipboard = new GatedHelperClipboard(Task.FromResult<byte[]?>(helperData));
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the data of the helper
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the edits in the built-in editor
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            _dialogs.WhileCommitPromptIsShown = () => vm.CleanUpDbcCommand.ExecuteAsync(null);
            return Task.CompletedTask;
        };

        await vm.ExecuteHelperAsync(Helper());
        await vm.EditorRestoreTask.WaitAsync(TimeSpan.FromSeconds(30));

        var kept = _fileSystem.SingleFileWith(helperData);
        vm.StatusMessage.Should().Be("Test helper changes not committed: another change replaced the resource. "
            + $"The edited data was kept: {kept}. {ExternalEditFolder.KeptFileHint}");
        TheEditorShows(vm, row, "Hello");
    }

    [Fact]
    public async Task TextEditor_BuiltInEdits_Cancel_DoesNotCommit_KeepsTheEditorFile_AndTheEditsStay()
    {
        var edited = StringTable("from the text editor");
        string? editorFile = null;
        var launcher = new FakeLauncher(async file =>
        {
            editorFile = file;
            await _fileSystem.WriteAllBytesAsync(file, edited);
        });
        var vm = await OpenAsync(await CreatePackageFileAsync(), new AppSettings { TextEditorCommand = "ed" }, launcher);
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the data of the text editor
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel); // the edits in the built-in editor

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        _dialogs.CommitQuestions.Should().Equal([CommitQuestion.ExternalChanges, CommitQuestion.EditorEdits],
            "the question about the data of the text editor has its own text, and comes first");
        _fileSystem.SingleFileWith(edited).Should().Be(editorFile, "the file of the editor holds the edit and is kept");
        vm.StatusMessage.Should().Be(
            $"Text editor changes not committed{Cancelled}. The edited data was kept: {editorFile}. {ExternalEditFolder.KeptFileHint}");
        vm.Resources.Should().HaveCount(4, "no entry was added");
        TheEditsStay(vm, row, "edited");
    }

    [Fact]
    public async Task TextEditor_ResourceMarkedDeleted_BuiltInEdits_Discard_ReplacesTheDataOfTheMarkedEntry()
    {
        // The branch of AfterEditAsync for a resource that the user marked deleted asks too.
        var edited = StringTable("from the text editor");
        var launcher = new FakeLauncher(async file => await _fileSystem.WriteAllBytesAsync(file, edited));
        var vm = await OpenAsync(await CreatePackageFileAsync(), new AppSettings { TextEditorCommand = "ed" }, launcher);
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        vm.ToggleDeletedCommand.Execute(null);
        EditStringTable(vm, "edited");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the data of the text editor
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the edits in the built-in editor

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().HaveCount(2);
        vm.StatusMessage.Should().Be("Resource updated from text editor"
            + ". The resource is marked deleted: restore it, or the next save drops the change");
        row.IsDeleted.Should().BeTrue();
        (await StringTableValueAsync(row.Entry!)).Should().Be("from the text editor");
        TheEditorShows(vm, row, "from the text editor");
    }

    // Issue #227 point 3: a merge of names ends as every change from outside the editor does.

    /// <summary>The name map is selected and loaded, and its only name is edited in the editor.</summary>
    private static async Task<ResourceItemViewModel> EditTheNameMapAsync(MainWindowViewModel vm)
    {
        await SelectAsync(vm, NameMapKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<NameMapEditorViewModel>().Subject;
        editor.Entries.Single().Name = "edited";
        vm.IsResourceDirty.Should().BeTrue();
        return vm.SelectedResource!;
    }

    /// <summary>Imports one thumbnail with its name, so that the import merges the name into the name map.</summary>
    private Task ImportThumbnailWithNameAsync(MainWindowViewModel vm)
    {
        _ops.OnImportBatch = batch =>
        {
            batch.Settings.UseName = true;
            return true;
        };
        return vm.ImportThumbnailsAsync([("thumb.png", new byte[] { 1 })]);
    }

    [Fact]
    public async Task Import_MergesNamesIntoTheLoadedNameMapWithEdits_SaysThatTheEditsWereDropped()
    {
        // The import holds the busy state, so no commit is possible and the merge does not ask, as in legacy. Its
        // own end status hides the note, so a message says it.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheNameMapAsync(vm);

        await ImportThumbnailWithNameAsync(vm);

        _ops.Messages.Should().ContainSingle().Which.Should().Be(MainWindowViewModel.NameMapEditsDroppedMessage);
        vm.StatusMessage.Should().Be("Imported 1 thumbnail");
        vm.SelectedResource.Should().BeSameAs(row);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<NameMapEditorViewModel>().Subject;
        editor.Entries.Select(e => e.Name).Should().BeEquivalentTo(["original", "thumb"], "the editor loaded the merged map");
        vm.IsResourceDirty.Should().BeFalse();
    }

    [Fact]
    public async Task ResourceDetails_MergesANameIntoTheLoadedNameMapWithEdits_TheStatusHasTheNote_AndAMessageSaysIt()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await EditTheNameMapAsync(vm);
        string? statusAfterTheMerge = null;
        _ops.OnResourceDetails = d =>
        {
            d.ResourceName = "named";
            d.Settings.UseName = true;
            return true;
        };
        _ops.WhileMessageIsShown = () =>
        {
            statusAfterTheMerge = vm.StatusMessage;
            return Task.CompletedTask;
        };

        await vm.ResourceDetailsCommand.ExecuteAsync(null);

        statusAfterTheMerge.Should().EndWith(EditsDroppedNote);
        _ops.Messages.Should().ContainSingle().Which.Should().Be(MainWindowViewModel.NameMapEditsDroppedMessage);
        vm.StatusMessage.Should().Be("Resource details updated", "the command sets its own status after the merge");
        vm.IsResourceDirty.Should().BeFalse();
    }

    [Fact]
    public async Task Import_MergesNamesIntoTheLoadedNameMapWithANameSetAndSetBack_SaysNothing()
    {
        // Issue #254: the data to commit is the stored data, so the merge drops no edits, and no note or message says
        // that it did.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, NameMapKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<NameMapEditorViewModel>().Subject;
        editor.Entries.Single().Name = "edited";
        editor.Entries.Single().Name = "original";
        vm.IsResourceDirty.Should().BeTrue("nothing compares the data on each change of the wrapper");

        await ImportThumbnailWithNameAsync(vm);

        _ops.Messages.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Imported 1 thumbnail");
        vm.CurrentEditorViewModel.Should().BeOfType<NameMapEditorViewModel>()
            .Which.Entries.Select(e => e.Name).Should().BeEquivalentTo(["original", "thumb"], "the editor loaded the merged map");
        vm.IsResourceDirty.Should().BeFalse();
    }

    [Fact]
    public async Task ResourceDetails_MergesANameIntoTheLoadedNameMapWithANameSetAndSetBack_TheStatusHasNoNote()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, NameMapKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<NameMapEditorViewModel>().Subject;
        editor.Entries.Single().Name = "edited";
        editor.Entries.Single().Name = "original";
        var statuses = new List<string>();
        vm.PropertyChanged += OnStatusChanged;
        void OnStatusChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainWindowViewModel.StatusMessage)) statuses.Add(vm.StatusMessage);
        }
        _ops.OnResourceDetails = d =>
        {
            d.ResourceName = "named";
            d.Settings.UseName = true;
            return true;
        };

        try
        {
            await vm.ResourceDetailsCommand.ExecuteAsync(null);
        }
        finally
        {
            vm.PropertyChanged -= OnStatusChanged;
        }

        statuses.Should().NotContain(status => status.EndsWith(EditsDroppedNote, StringComparison.Ordinal));
        _ops.Messages.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Resource details updated");
        vm.IsResourceDirty.Should().BeFalse();
    }

    [Fact]
    public async Task Import_MergesNamesIntoTheLoadedNameMapWithNoEdits_SaysNothing()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, NameMapKey);

        await ImportThumbnailWithNameAsync(vm);

        _ops.Messages.Should().BeEmpty();
        vm.CurrentEditorViewModel.Should().BeOfType<NameMapEditorViewModel>()
            .Which.Entries.Should().HaveCount(2, "the editor loaded the merged map");
    }

    [Theory]
    [InlineData(CommitPromptResult.Commit)]
    [InlineData(CommitPromptResult.Discard)]
    [InlineData(CommitPromptResult.Cancel)]
    public async Task Import_MergesNamesWhileTheSelectionPromptOfTheNameMapIsOpen_NothingIsLoadedUnderTheBusyState(
        CommitPromptResult answer)
    {
        // The case of the issue comment: the name map is loaded with edits, its commit prompt is open, and another
        // row is selected. Before the fix the merge loaded the selected row under the busy state of the import and
        // dropped the edits; after the answer, the list and the editor showed different resources.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var nameMapRow = await EditTheNameMapAsync(vm);
        var otherRow = vm.Resources.Single(r => r.Key == OtherKey);
        _dialogs.CommitAnswers.Enqueue(answer);
        var reads = CountReads(vm);
        var readsDuringTheImport = -1;
        var editorEmptied = false;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await ImportThumbnailWithNameAsync(vm);

            // Set last: an exception above would end in the status of the selection change, not in the test.
            readsDuringTheImport = reads();
            editorEmptied = vm.CurrentEditorViewModel == null;
        };

        await SelectAsync(vm, OtherKey);

        readsDuringTheImport.Should().Be(0, "nothing is loaded while the import holds the busy state");
        editorEmptied.Should().BeTrue("the editor of the name map was disposed, and the selection change loads a row");
        _ops.Messages.Should().ContainSingle("the merge dropped the edits of the name map")
            .Which.Should().Be(MainWindowViewModel.NameMapEditsDroppedMessage);
        if (answer == CommitPromptResult.Cancel)
        {
            vm.SelectedResource.Should().BeSameAs(nameMapRow);
            vm.CurrentEditorViewModel.Should().BeOfType<NameMapEditorViewModel>()
                .Which.Entries.Select(e => e.Name).Should().BeEquivalentTo(["original", "thumb"]);
            vm.IsResourceDirty.Should().BeFalse();
        }
        else
        {
            TheEditorShows(vm, otherRow, "Second");
        }

        if (answer != CommitPromptResult.Discard) vm.StatusMessage.Should().Be(EditsEndedWhilePromptOpen);
    }

    [Fact]
    public async Task AddResource_WithANameWhileTheNameMapHasEdits_AMessageSaysThatTheEditsWereDropped()
    {
        // Add Resource selects the new row before it merges the name. That selection opens the commit prompt of the
        // name map, so the merge finds the name map loaded and not selected: it empties the editor area and shows the
        // message, as when the name map is selected. The answer to the prompt then says that nothing was committed.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await EditTheNameMapAsync(vm);
        var addedKey = new ResourceKey(0x220557DA, 0, 0x3333);
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(addedKey);
            d.ResourceName = "added";
            d.Settings.UseName = true;
            return true;
        };
        var prompt = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.WhileCommitPromptIsShown = () => prompt.Task;

        await vm.AddResourceCommand.ExecuteAsync(null);
        var statusOfTheAdd = vm.StatusMessage;
        prompt.SetResult();
        await vm.PendingSelectionTask;

        _dialogs.CommitPrompts.Should().ContainSingle("the selection of the new row asks about the name map");
        statusOfTheAdd.Should().Be("Added resource: String Table (STBL)");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(MainWindowViewModel.NameMapEditsDroppedMessage);
        vm.StatusMessage.Should().Be(EditsEndedWhilePromptOpen);
        vm.SelectedResource!.Key.Should().Be(addedKey);
        vm.IsResourceDirty.Should().BeFalse();
        var nameMap = new NameMapResource(NameMapKey, await _package!.GetResourceDataAsync(_package.Find(NameMapKey)!));
        nameMap[0x42].Should().Be("original", "the edits of the name map were not committed");
        nameMap[0x3333].Should().Be("added");
    }

    // An outside change asks only about the resource that it changes. The edits that its prompt asked about can end
    // while the prompt is open; the answer then does nothing by itself, and the change decides again.

    [Theory]
    [InlineData(CommitPromptResult.Commit)]
    [InlineData(CommitPromptResult.Discard)]
    [InlineData(CommitPromptResult.Cancel)]
    public async Task ReplaceResource_AnotherRowIsLoadedAndEditedWhileThePromptIsOpen_AsksNothingAboutIt(
        CommitPromptResult answer)
    {
        // While the prompt of the replace is open, the user selects another row, answers Discard at the prompt of
        // that selection change, and edits the other row. Before the fix the answer to the prompt of the replace asked
        // about the edits of the other row, and Discard there dropped them.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var replaced = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        var replacement = StringTable("replaced");
        SetUpReplaceFile(replacement);
        _dialogs.CommitAnswers.Enqueue(answer); // the replace
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the selection change away from the resource
        ResourceItemViewModel? other = null;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await SelectAsync(vm, OtherKey);
            other = vm.SelectedResource;
            EditStringTable(vm, "other edited");
        };

        await vm.ReplaceResourceCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().HaveCount(2).And.OnlyContain(name => name == _dialogs.CommitPrompts[0],
            "both prompts are about the replaced resource");
        TheEditsStay(vm, other!, "other edited");
        if (answer == CommitPromptResult.Cancel)
        {
            vm.StatusMessage.Should().Be("Resource not replaced" + Cancelled);
            (await StringTableValueAsync(replaced.Entry!)).Should().Be("Hello");
        }
        else
        {
            vm.StatusMessage.Should().Be($"Replaced with {replacement.Length:N0} bytes");
            (await StringTableValueAsync(replaced.Entry!)).Should().Be("replaced");
        }
    }

    [Fact]
    public async Task HexEditor_AnotherRowIsLoadedAndEditedWhileThePromptIsOpen_AsksNothingAboutIt_AndApplies()
    {
        var edited = StringTable("from the hex editor");
        var vm = await OpenWithHexEditorAsync(await CreatePackageFileAsync(), edited, _ => { });
        await SelectAsync(vm, StblKey);
        var changed = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the hex editor
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the selection change away from the resource
        ResourceItemViewModel? other = null;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await SelectAsync(vm, OtherKey);
            other = vm.SelectedResource;
            EditStringTable(vm, "other edited");
        };

        await vm.ExecuteHexEditorAsync();

        _dialogs.CommitPrompts.Should().HaveCount(2).And.OnlyContain(name => name == _dialogs.CommitPrompts[0]);
        vm.StatusMessage.Should().Be("Resource updated from hex editor");
        (await StringTableValueAsync(changed.Entry!)).Should().Be("from the hex editor");
        TheEditsStay(vm, other!, "other edited");
        _fileSystem.WrittenFiles.Values.Where(f => f.AsSpan().SequenceEqual(edited))
            .Should().BeEmpty("the edit is in the package, so no copy is kept");
    }

    [Fact]
    public async Task ReplaceResource_ASaveCommitsTheEditsWhileThePromptIsOpen_CommitReplaces()
    {
        // The save asks about the same edits and commits them. The answer Commit to the prompt of the replace then
        // finds nothing left that blocks the replace: before the fix the replace stopped with a status that said
        // that the data of the resource was replaced, which did not happen.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        var replacement = StringTable("replaced");
        SetUpReplaceFile(replacement);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the replace
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the save
        _dialogs.WhileCommitPromptIsShown = () => vm.SaveCommand.ExecuteAsync(null);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().HaveCount(2);
        vm.StatusMessage.Should().Be($"Replaced with {replacement.Length:N0} bytes");
        (await StringTableValueAsync(row.Entry!)).Should().Be("replaced");
        TheEditorShows(vm, row, "replaced");
        vm.IsPackageDirty.Should().BeTrue("the replace came after the save");

        await vm.DisposeAsync();
        await using var saved = await DbpfPackage.OpenAsync(path);
        new StblResource(StblKey, await saved.GetResourceDataAsync(saved.Find(StblKey)!)).Entries.Single().Value
            .Should().Be("edited", "the save committed the edits");
    }

    [Fact]
    public async Task ReplaceResource_TheEditsEndAndTheResourceGetsNewEditsWhileThePromptIsOpen_AsksAgainAboutTheNewEdits()
    {
        // A save asks about the same edits, and Discard loads the resource again. The user edits it again before the
        // answer to the prompt of the replace. That answer is for edits that are gone, so the replace asks about the
        // new edits, which the first prompt did not show.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        SetUpReplaceFile(StringTable("replaced"));
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the replace, about the first edits
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the save
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel); // the replace again, about the new edits
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await vm.SaveCommand.ExecuteAsync(null);
            EditStringTable(vm, "edited again");
        };

        await vm.ReplaceResourceCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().HaveCount(3).And.OnlyContain(name => name == _dialogs.CommitPrompts[0]);
        vm.StatusMessage.Should().Be("Resource not replaced" + Cancelled);
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello");
        TheEditsStay(vm, row, "edited again");
    }

    [Theory]
    [InlineData(CommitPromptResult.Commit)]
    [InlineData(CommitPromptResult.Discard)]
    public async Task ReplaceResource_TheEditsEndAndABatchTakesTheStateWhileThePromptIsOpen_WaitsForTheBatchAndReplaces(
        CommitPromptResult answer)
    {
        // A save commits the edits while the prompt of the replace is open, and a batch then takes the busy state. The
        // answer is for edits that are gone, so no commit runs, and the busy state is no reason to stop: the replace
        // waits for the batch and then writes. Before the fix it stopped with the text of the busy state.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        EditStringTable(vm, "edited");
        var replacement = StringTable("replaced");
        SetUpReplaceFile(replacement);
        _dialogs.CommitAnswers.Enqueue(answer); // the replace
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the save
        MainWindowViewModel.BusyOperation? busy = null;
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await vm.SaveCommand.ExecuteAsync(null);
            busy = vm.TryBeginBusy("Importing", "packages");
        };
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.WaitingForBusyForTesting = () => waiting.TrySetResult();

        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30));

        busy.Should().NotBeNull("the batch took the busy state while the prompt was open");
        replace.IsCompleted.Should().BeFalse("the replace waits for the batch");
        (await StringTableValueAsync(row.Entry!)).Should().Be("edited", "the save committed the edits");

        busy!.Dispose();
        await replace.WaitAsync(TimeSpan.FromSeconds(30));

        _dialogs.CommitPrompts.Should().HaveCount(2);
        vm.StatusMessage.Should().Be($"Replaced with {replacement.Length:N0} bytes");
        (await StringTableValueAsync(row.Entry!)).Should().Be("replaced");
        TheEditorShows(vm, row, "replaced");
    }

    [Theory]
    [InlineData(CommitPromptResult.Cancel)]
    [InlineData(CommitPromptResult.Commit)]
    public async Task ReplaceResource_ThePackageIsClosedWhileThePromptIsOpen_SaysThatTheResourceIsGone(
        CommitPromptResult answer)
    {
        // The package of the replace is gone for every answer, so the status gives the same reason for every answer.
        // Before the fix Cancel said that the commit prompt was cancelled.
        var path = await CreatePackageFileAsync();
        var before = await File.ReadAllBytesAsync(path);
        var vm = await OpenAsync(path);
        await SelectAsync(vm, StblKey);
        EditStringTable(vm, "edited");
        SetUpReplaceFile(StringTable("replaced"));
        _dialogs.CommitAnswers.Enqueue(answer); // the replace
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the close
        _dialogs.WhileCommitPromptIsShown = () => vm.ClosePackageCommand.ExecuteAsync(null);

        await vm.ReplaceResourceCommand.ExecuteAsync(null);

        vm.HasOpenPackage.Should().BeFalse("the close ended while the prompt was open");
        vm.StatusMessage.Should().Be("Resource not replaced: it is no longer in the open package");
        (await File.ReadAllBytesAsync(path)).Should().Equal(before, "nothing was written");
    }

    // The question about the data of the program: No drops the data, and Cancel keeps it in a file. Legacy has only
    // Yes and No, and drops the data for No: a planned difference from legacy (AfterEditAsync).

    [Theory]
    [InlineData(CommitPromptResult.Cancel)]
    [InlineData(CommitPromptResult.Discard)]
    public async Task TextEditor_TheQuestionAboutItsData_CancelKeepsTheEditorFile_NoDropsIt(CommitPromptResult answer)
    {
        var edited = StringTable("from the text editor");
        string? editorFile = null;
        var launcher = new FakeLauncher(async file =>
        {
            editorFile = file;
            await _fileSystem.WriteAllBytesAsync(file, edited);
        });
        var vm = await OpenAsync(await CreatePackageFileAsync(), new AppSettings { TextEditorCommand = "ed" }, launcher);
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        _dialogs.CommitAnswers.Enqueue(answer);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        _dialogs.CommitQuestions.Should().Equal([CommitQuestion.ExternalChanges]);
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello");
        vm.Resources.Should().HaveCount(4, "no entry was added");
        if (answer == CommitPromptResult.Cancel)
        {
            _fileSystem.SingleFileWith(edited).Should().Be(editorFile, "the file of the editor holds the data and is kept");
            vm.StatusMessage.Should().Be(
                $"Text editor changes not committed{Cancelled}. The edited data was kept: {editorFile}. {ExternalEditFolder.KeptFileHint}");
        }
        else
        {
            _fileSystem.FileExists(editorFile!).Should().BeFalse("No drops the data of the text editor");
            vm.StatusMessage.Should().Be("Text editor changes not committed. The changes were dropped.");
        }
    }

    [Theory]
    [InlineData(CommitPromptResult.Cancel)]
    [InlineData(CommitPromptResult.Discard)]
    public async Task Helper_TheQuestionAboutItsData_CancelKeepsTheData_NoDropsIt(CommitPromptResult answer)
    {
        var helperData = StringTable("from the helper");
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        vm.Clipboard = new GatedHelperClipboard(Task.FromResult<byte[]?>(helperData));
        _dialogs.CommitAnswers.Enqueue(answer);

        await vm.ExecuteHelperAsync(Helper());

        _dialogs.CommitQuestions.Should().Equal([CommitQuestion.ExternalChanges]);
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello");
        vm.Resources.Should().HaveCount(4, "no entry was added");
        if (answer == CommitPromptResult.Cancel)
        {
            var kept = _fileSystem.SingleFileWith(helperData);
            vm.StatusMessage.Should().Be($"Test helper changes not committed{Cancelled}. The edited data was kept: {kept}. {ExternalEditFolder.KeptFileHint}");
        }
        else
        {
            _fileSystem.WrittenFiles.Values.Where(f => f.AsSpan().SequenceEqual(helperData))
                .Should().BeEmpty("No drops the data of the helper");
            vm.StatusMessage.Should().Be("Test helper changes not committed. The changes were dropped.");
        }
    }
}
