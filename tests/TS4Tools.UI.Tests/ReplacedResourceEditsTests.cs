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
/// Issue #238 point 1: a command that adds a resource with the key of the resource that is loaded with uncommitted
/// edits, with the duplicate handling Replace, marks that resource deleted (NewResource, SupersedeEntry). The edits
/// must never be committed into the entry that the next save drops, with no message.
/// <list type="bullet">
/// <item>Add Resource asks about the edits before it marks the resource deleted, with the question of every change from
/// outside the editor. Commit writes the edits, and the new resource then replaces them, as Replace Resource does.
/// Discard drops them. Cancel stops the command: nothing is added, and the edits stay.</item>
/// <item>An import holds the busy state, where no commit is possible, so the edits are dropped when the resource is
/// replaced, and one message names the resource after the operation, as the merge of names into the name map
/// does.</item>
/// <item>The drop is in SupersedeEntry, which every replace passes: a direct NewResource with Replace drops the edits
/// with no help from its caller.</item>
/// </list>
/// </summary>
/// <remarks>
/// Legacy behaviour (the defect): legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1454-1482 (ResourceAdd) and
/// lines 1716-1742 (NewResource deletes the resource with the key), then the new row is selected, which asks "Commit
/// changes to ...?" (lines 2609-2642) after the old entry is marked deleted. The imports
/// (legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 779-827, ImportFile and ImportStream, and lines 463-471,
/// the package import) do the same through NewResource.
/// </remarks>
public sealed class ReplacedResourceEditsTests : IAsyncDisposable
{
    private static readonly ResourceKey StblKey = new(0x220557DA, 0, 0x1111);
    private static readonly ResourceKey OtherKey = new(0x220557DA, 0, 0x2222);

    /// <summary>The message after an operation dropped the edits of the first string table, which has no name.</summary>
    private const string ReplacedEditsDroppedMessage =
        "A new resource replaced TGI 220557DA-00000000-0000000000001111. The uncommitted changes to it in the editor were dropped. " +
        "TGI 220557DA-00000000-0000000000001111 is marked deleted: edit the new resource.";

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-replaced-edits-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly List<MainWindowViewModel> _viewModels = [];

    /// <summary>
    /// The "UI thread" of the tests that check what is open while a message is shown: the import looks for its files
    /// off the UI thread (GitHub issue 204), and on this context it then goes on on one thread, as on the real UI thread.
    /// </summary>
    private readonly SingleThreadSynchronizationContext _ui = new();

    /// <summary>The package of the last view model that <see cref="OpenAsync"/> made.</summary>
    private DbpfPackage? _package;

    public ReplacedResourceEditsTests() => Directory.CreateDirectory(_tempDir);

    public async ValueTask DisposeAsync()
    {
        foreach (var vm in _viewModels) await vm.DisposeAsync();
        _ui.Dispose();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>
    /// The status of <paramref name="vm"/>, read on <see cref="_ui"/> after the work that runs there now: the message
    /// opens at the end of the busy state, and the stop report sets its status in the same turn, after it.
    /// </summary>
    private async Task<string> StatusAfterThisTurnAsync(MainWindowViewModel vm)
    {
        var status = "";
        await _ui.InvokeAsync(() => status = vm.StatusMessage);
        return status;
    }

    private static byte[] StringTable(string value, ResourceKey? key = null)
    {
        var stbl = new StblResource(key ?? StblKey, ReadOnlyMemory<byte>.Empty);
        stbl.Add(0x00000001, value);
        return stbl.Data.ToArray();
    }

    /// <summary>
    /// A package with two string tables ("Hello" and "Second"). With <paramref name="secondTableWithTheSameKey"/>, the
    /// second one has the key of the first one, so that the DBC clean up replaces both with one merged table.
    /// </summary>
    private async Task<string> CreatePackageFileAsync(bool secondTableWithTheSameKey = false, string name = "test.package",
        string first = "Hello")
    {
        var path = Path.Combine(_tempDir, name);
        await using var package = DbpfPackage.CreateNew();
        package.AddResource(StblKey, StringTable(first));
        package.AddResource(secondTableWithTheSameKey ? StblKey : OtherKey, StringTable("Second"), rejectDuplicates: false);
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

    /// <summary>Selects the first string table and edits its value to "edited", with no commit.</summary>
    private static async Task<ResourceItemViewModel> EditTheFirstStringTableAsync(MainWindowViewModel vm)
    {
        await SelectAsync(vm, StblKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = "edited";
        vm.IsResourceDirty.Should().BeTrue();
        return vm.SelectedResource!;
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

    /// <summary>The new live row with the key of the first string table.</summary>
    private static ResourceItemViewModel NewRow(MainWindowViewModel vm) =>
        vm.Resources.Single(r => r.Key == StblKey && !r.IsDeleted);

    /// <summary>The Resource Details dialog of Add Resource gives the key of the first string table, with Replace.</summary>
    private void AddWithTheKeyOfTheFirstTable(bool replace = true) => _ops.OnResourceDetails = d =>
    {
        d.SetKey(StblKey);
        d.Settings.Replace = replace;
        return true;
    };

    // Add Resource: it asks before it marks the resource deleted.

    [Fact]
    public async Task AddResource_ReplacesTheResourceWithEdits_Commit_AsksBeforeTheMark_AndTheNewResourceReplacesTheEdits()
    {
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        var row = await EditTheFirstStringTableAsync(vm);
        AddWithTheKeyOfTheFirstTable();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        bool? markedDeletedAtThePrompt = null;
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            markedDeletedAtThePrompt = row.IsDeleted;
            return Task.CompletedTask;
        };

        await vm.AddResourceCommand.ExecuteAsync(null);
        await vm.PendingSelectionTask;

        _dialogs.CommitPrompts.Should().ContainSingle();
        markedDeletedAtThePrompt.Should().BeFalse("the edits must not go into an entry that is marked deleted");
        row.IsDeleted.Should().BeTrue("the new resource replaced the resource, as in legacy");
        (await StringTableValueAsync(row.Entry!)).Should().Be("edited", "the commit went into the entry before it was replaced");
        vm.StatusMessage.Should().Be("Added resource: String Table (STBL)");
        var newRow = NewRow(vm);
        vm.SelectedResource.Should().BeSameAs(newRow);
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Which.Entries.Should().BeEmpty();
        vm.IsResourceDirty.Should().BeFalse();
        _ops.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task AddResource_ReplacesTheResourceWithEdits_Discard_DropsThem_AndTheNewRowIsLoaded()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        AddWithTheKeyOfTheFirstTable();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);

        await vm.AddResourceCommand.ExecuteAsync(null);
        await vm.PendingSelectionTask;

        _dialogs.CommitPrompts.Should().ContainSingle("the selection of the new row asks nothing");
        row.IsDeleted.Should().BeTrue();
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello", "the edits were discarded");
        vm.StatusMessage.Should().Be("Added resource: String Table (STBL)");
        vm.SelectedResource.Should().BeSameAs(NewRow(vm));
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Which.Entries.Should().BeEmpty();
        vm.IsResourceDirty.Should().BeFalse();
    }

    [Fact]
    public async Task AddResource_ReplacesTheResourceWithEdits_Cancel_AddsNothing_AndTheEditsStay()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        AddWithTheKeyOfTheFirstTable();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);

        await vm.AddResourceCommand.ExecuteAsync(null);
        await vm.PendingSelectionTask;

        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.StatusMessage.Should().Be("Resource not added: the commit prompt was cancelled");
        vm.Resources.Should().HaveCount(2, "nothing was added");
        row.IsDeleted.Should().BeFalse();
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello");
        vm.SelectedResource.Should().BeSameAs(row);
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>()
            .Which.Entries.Single().Value.Should().Be("edited");
        vm.IsResourceDirty.Should().BeTrue("the edits stay in the editor");
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task AddResource_ReplacesAResourceWithNoEdits_DoesNotAsk()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        AddWithTheKeyOfTheFirstTable();

        await vm.AddResourceCommand.ExecuteAsync(null);
        await vm.PendingSelectionTask;

        _dialogs.CommitPrompts.Should().BeEmpty();
        row.IsDeleted.Should().BeTrue();
        vm.StatusMessage.Should().Be("Added resource: String Table (STBL)");
        vm.SelectedResource.Should().BeSameAs(NewRow(vm));
    }

    [Fact]
    public async Task AddResource_ReplacesAnotherResource_DoesNotAskAboutTheEditsOfTheLoadedOne()
    {
        // Only the resource that the command replaces is asked about. The selection of the new row then asks about
        // the loaded resource, which stays live, as in legacy.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, OtherKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = "edited";
        var otherRow = vm.SelectedResource!;
        AddWithTheKeyOfTheFirstTable();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit); // the selection change away from the other table
        bool? otherMarkedDeletedAtThePrompt = null;
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            otherMarkedDeletedAtThePrompt = otherRow.IsDeleted;
            return Task.CompletedTask;
        };

        await vm.AddResourceCommand.ExecuteAsync(null);
        await vm.PendingSelectionTask;

        _dialogs.CommitPrompts.Should().ContainSingle();
        otherMarkedDeletedAtThePrompt.Should().BeFalse();
        new StblResource(OtherKey, await _package!.GetResourceDataAsync(otherRow.Entry!)).Entries.Single().Value
            .Should().Be("edited");
        vm.SelectedResource.Should().BeSameAs(NewRow(vm));
    }

    [Fact]
    public async Task AddResource_RejectDuplicates_DoesNotAsk_AndTheEditsStay()
    {
        // Nothing is replaced, so nothing is asked.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        AddWithTheKeyOfTheFirstTable(replace: false);

        await vm.AddResourceCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().BeEmpty();
        vm.StatusMessage.Should().Be("A resource with that key already exists");
        row.IsDeleted.Should().BeFalse();
        vm.IsResourceDirty.Should().BeTrue();
    }

    [Theory]
    [InlineData(CommitPromptResult.Commit)]
    [InlineData(CommitPromptResult.Discard)]
    public async Task AddResource_AnotherChangeReplacesTheResourceWhileTheQuestionIsOpen_StopsAndAddsNothing(
        CommitPromptResult answer)
    {
        // The question does not block the window. An import replaces the resource while it is open: the import drops
        // the edits, and the answer then finds the resource superseded. Add Resource stops, and nothing is added.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        var file = ImportFile();
        AddWithTheKeyOfTheFirstTable();
        _dialogs.CommitAnswers.Enqueue(answer);
        _dialogs.WhileCommitPromptIsShown = () => vm.ImportBatchFilesAsync([file], "test");

        await vm.AddResourceCommand.ExecuteAsync(null);
        await vm.PendingSelectionTask;
        await vm.EditorRestoreTask;
        await vm.ReplacedEditsNoticeTask;

        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.StatusMessage.Should().Be("Resource not added: another change replaced the resource with that key");
        vm.Resources.Should().HaveCount(3, "the import added one row, and Add Resource added none");
        (await StringTableValueAsync(NewRow(vm).Entry!)).Should().Be("imported");
        row.IsDeleted.Should().BeTrue();
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello", "the edits are not committed into the deleted entry");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(ReplacedEditsDroppedMessage);
        TheEditorShows(vm, row, "Hello");
    }

    // The drop is in SupersedeEntry, which every replace passes.

    [Fact]
    public async Task NewResource_ReplaceOfTheResourceWithEdits_WithNoOtherHelp_DropsTheEdits()
    {
        // A caller that does nothing but call NewResource with Replace: the edits are dropped all the same, so a later
        // commit cannot write them into the entry that the next save drops.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);

        var added = vm.NewResourceForOutsideChange(StblKey, StringTable("new"), ImportDuplicateHandling.Replace,
            compress: false, replacing: null);

        added.Should().NotBeNull();
        added!.Entry.Should().NotBeSameAs(row.Entry, "the add made a new entry");
        added.Entry.Key.Should().Be(StblKey);
        added.Entry.IsDeleted.Should().BeFalse();
        (await StringTableValueAsync(added.Entry)).Should().Be("new", "the new entry holds the data of the add");
        vm.IsPackageDirty.Should().BeTrue("a value comes only from a complete add, which marks the package changed");
        added.EditsDroppedOf.Should().BeSameAs(row);
        row.IsDeleted.Should().BeTrue();
        vm.IsResourceDirty.Should().BeFalse("the edits were dropped");
        vm.CurrentEditorViewModel.Should().BeNull("the editor of the dropped edits is gone");
        vm.EditorContent.Should().BeNull();
        vm.SelectedResource.Should().BeSameAs(row, "the selection stays");
        vm.CommitCommand.CanExecute(null).Should().BeFalse("nothing is left to commit into the deleted entry");
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello");
        _ops.Messages.Should().BeEmpty("a caller with no busy state tells the user itself");
    }

    [Fact]
    public async Task NewResource_ReplaceOfAResourceWithAValueSetAndSetBack_DropsNothing()
    {
        // Issue #254: the data to commit is the stored data, so the replace drops no edits, and it does not say that it
        // did.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = "edited";
        editor.Entries.Single().Value = "Hello";
        vm.IsResourceDirty.Should().BeTrue("nothing compares the data on each change of the wrapper");

        var added = vm.NewResourceForOutsideChange(StblKey, StringTable("new"), ImportDuplicateHandling.Replace,
            compress: false, replacing: null);

        added.Should().NotBeNull();
        added!.EditsDroppedOf.Should().BeNull();
        row.IsDeleted.Should().BeTrue();
        vm.IsResourceDirty.Should().BeFalse();
        vm.CurrentEditorViewModel.Should().BeSameAs(editor, "the editor stays as it was, as for a resource with no edits");
    }

    [Fact]
    public async Task ImportSingleFile_Replace_TheResourceWithAValueSetAndSetBack_ShowsNoMessage()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = "edited";
        editor.Entries.Single().Value = "Hello";
        var file = ImportFile();

        await vm.ImportSingleFileAsync(file, "test");
        await vm.PendingSelectionTask;
        await vm.EditorRestoreTask;
        await vm.ReplacedEditsNoticeTask;

        _dialogs.CommitPrompts.Should().BeEmpty();
        _ops.Messages.Should().BeEmpty("no edits were dropped");
        vm.StatusMessage.Should().Be($"Imported {StringTable("imported").Length:N0} bytes");
        TheEditorShows(vm, NewRow(vm), "imported");
    }

    [Fact]
    public async Task NewResource_ReplaceOfAResourceWithNoEdits_DropsNothing()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var old = vm.Resources.First(r => r.Key == StblKey).Entry;
        vm.IsPackageDirty.Should().BeFalse();

        var added = vm.NewResourceForOutsideChange(StblKey, StringTable("new"), ImportDuplicateHandling.Replace,
            compress: false, replacing: null);
        added.Should().NotBeNull();
        added!.Entry.Should().NotBeSameAs(old, "the add made a new entry");
        added.Entry.IsDeleted.Should().BeFalse();
        old!.IsDeleted.Should().BeTrue("the add marked the replaced entry deleted");
        (await StringTableValueAsync(added.Entry)).Should().Be("new");
        vm.IsPackageDirty.Should().BeTrue("a value comes only from a complete add, which marks the package changed");

        added.EditsDroppedOf.Should().BeNull();
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>("the editor stays as it was");
    }

    // The imports hold the busy state: they drop the edits when they replace the resource, and one message names the
    // resource after the operation. The edits are never committed into the entry that is marked deleted.

    /// <summary>A file named with the key of the first string table, which holds "imported".</summary>
    private string ImportFile()
    {
        var file = "/import/" + Tgin.From(StblKey).ToFileName();
        _fileSystem.SetupFile(file, StringTable("imported"));
        return file;
    }

    /// <summary>A file named with the key of the second string table, which holds "imported too".</summary>
    private string ImportOtherFile()
    {
        var file = "/import/" + Tgin.From(OtherKey).ToFileName();
        _fileSystem.SetupFile(file, StringTable("imported too", OtherKey));
        return file;
    }

    /// <summary>
    /// Records, when the next message opens, whether the busy state is held and how many rows the list has, so that a
    /// test sees that the message comes after the operation, with the rows complete.
    /// </summary>
    private List<(bool Busy, int Rows)> RecordTheStateAtTheMessage(MainWindowViewModel vm)
    {
        var states = new List<(bool Busy, int Rows)>();
        _ops.WhileMessageIsShown = () =>
        {
            states.Add((vm.IsBusy, vm.Resources.Count));
            return Task.CompletedTask;
        };
        return states;
    }

    [Theory]
    [InlineData(CommitPromptResult.Commit)]
    [InlineData(CommitPromptResult.Discard)]
    [InlineData(CommitPromptResult.Cancel)]
    public async Task ImportSingleFile_Replace_TheResourceWithEdits_DropsThem_WithAMessage_AndSelectsTheNewRow(
        CommitPromptResult answerIfAsked)
    {
        // Before the fix the import marked the resource deleted and selected the new row. That selection asked about
        // the edits, and Commit wrote them into the entry that the next save drops, with no message.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        var file = ImportFile();
        var prompt = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _dialogs.CommitAnswers.Enqueue(answerIfAsked);
        _dialogs.WhileCommitPromptIsShown = () => prompt.Task;
        var states = RecordTheStateAtTheMessage(vm);
        var reads = 0;
        vm.ResourceReadStartingForTesting = () =>
        {
            reads++;
            return Task.CompletedTask;
        };

        await vm.ImportSingleFileAsync(file, "test");
        prompt.SetResult(); // a prompt, if one is open, is answered after the import released the busy state
        await vm.PendingSelectionTask;
        await vm.EditorRestoreTask;
        await vm.ReplacedEditsNoticeTask;

        row.IsDeleted.Should().BeTrue("the import replaced the resource, as in legacy");
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello", "the edits are not committed into the deleted entry");
        _dialogs.CommitPrompts.Should().BeEmpty("the edits were dropped before the selection moved");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(ReplacedEditsDroppedMessage);
        states.Should().Equal([(false, 3)], "the message comes after the import, with its row in the list");
        vm.StatusMessage.Should().Be($"Imported {StringTable("imported").Length:N0} bytes");
        TheEditorShows(vm, NewRow(vm), "imported");
        reads.Should().Be(1, "only the new row is loaded, not the replaced one first");
    }

    [Fact]
    public async Task ImportBatchFiles_Replace_TheSelectedResourceWithEdits_DropsThem_WithAMessage_AndLoadsItAgain()
    {
        // The batch does not select the new row. The edits are dropped at once, and the replaced row stays selected
        // with an empty editor area while the batch runs. After the batch it is loaded again and shows its data.
        // Before the fix the edits stayed, and a later commit wrote them into the deleted entry.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        string[] files = [ImportFile(), ImportOtherFile()];
        var states = RecordTheStateAtTheMessage(vm);
        (bool Dirty, object? Editor)? betweenTheFiles = null;
        vm.BetweenItemsForTesting = _ =>
        {
            betweenTheFiles = (vm.IsResourceDirty, vm.CurrentEditorViewModel);
            return Task.CompletedTask;
        };

        await vm.ImportBatchFilesAsync(files, "test");
        await vm.EditorRestoreTask;
        await vm.ReplacedEditsNoticeTask;

        betweenTheFiles.Should().Be((false, (object?)null), "the edits are dropped when the resource is replaced");
        row.IsDeleted.Should().BeTrue();
        _ops.Messages.Should().ContainSingle().Which.Should().Be(ReplacedEditsDroppedMessage);
        states.Should().Equal([(false, 4)], "one message after the batch, with every row in the list");
        vm.StatusMessage.Should().Be("Imported 2 of 2 file(s)");
        TheEditorShows(vm, row, "Hello");
        (await StringTableValueAsync(NewRow(vm).Entry!)).Should().Be("imported");
    }

    [Fact]
    public async Task ImportBatchFiles_StoppedAfterTheDrop_ShowsTheMessageOnce_AndLoadsTheRowAgain()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        string[] files = [ImportFile(), ImportOtherFile()];
        var states = RecordTheStateAtTheMessage(vm);
        vm.BetweenItemsForTesting = _ =>
        {
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ImportBatchFilesAsync(files, "test");
        await vm.EditorRestoreTask;
        await vm.ReplacedEditsNoticeTask;

        row.IsDeleted.Should().BeTrue();
        _ops.Messages.Should().ContainSingle(m => m == ReplacedEditsDroppedMessage);
        _ops.Messages[0].Should().Be(ReplacedEditsDroppedMessage, "it is shown when the busy state ends");
        states.Should().Equal([(false, 3)], "the message comes after the batch released the busy state");
        vm.StatusMessage.Should().Be("Stopped. 1 of 2 files imported.");
        TheEditorShows(vm, row, "Hello");
    }

    [Fact]
    public async Task ImportBatchFiles_TheLoadAfterTheDropFails_TheEndStatusOfTheImportStaysAndTheFailureIsAdded()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        vm.ResourceReadStartingForTesting = () => throw new InvalidOperationException("the viewer failed");

        await vm.ImportBatchFilesAsync([ImportFile(), ImportOtherFile()], "test");
        await vm.EditorRestoreTask;
        await vm.ReplacedEditsNoticeTask;

        row.IsDeleted.Should().BeTrue();
        vm.StatusMessage.Should().StartWith("Imported 2 of 2 file(s). ", "the count of the import stays");
        vm.StatusMessage.Should().Contain("the viewer failed");
    }

    [Fact]
    public async Task ImportBatchFiles_StoppedAfterTheDrop_ShowsTheStopReportOnlyAfterTheMessageIsClosed()
    {
        // The two dialogs open one at a time, in the order of the events: the stop report does not lie on top of the
        // message about the lost work.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await EditTheFirstStringTableAsync(vm);
        string[] files = [ImportFile(), ImportOtherFile()];
        vm.BetweenItemsForTesting = _ =>
        {
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };
        var shown = new TaskCompletionSource();
        var close = new TaskCompletionSource();
        _ops.WhileMessageIsShown = () =>
        {
            shown.SetResult();
            return close.Task;
        };

        var import = _ui.RunAsync(() => vm.ImportBatchFilesAsync(files, "test"));
        await shown.Task;

        _ops.Messages.Should().Equal([ReplacedEditsDroppedMessage], "the stop report waits for the open message");
        import.IsCompleted.Should().BeFalse();
        (await StatusAfterThisTurnAsync(vm)).Should().Be("Stopped. 1 of 2 files imported.");

        close.SetResult();
        await import;

        _ops.Messages.Should().HaveCount(2);
        _ops.Messages[0].Should().Be(ReplacedEditsDroppedMessage);
        _ops.Messages[1].Should().StartWith("Stopped. 1 of 2 files imported.");
    }

    [Fact]
    public async Task MergePackages_WithAutoSaveThatFails_ShowsTheSaveReportOnlyAfterTheMessageIsClosed()
    {
        // The report of a failed auto-save (ReportPackageImportSaveFailedAsync) waits for the message about the dropped
        // edits, as the stop report does.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await EditTheFirstStringTableAsync(vm);
        var source = await CreatePackageFileAsync(name: "source.package", first: "from the source");
        _ops.Packages.Enqueue([source]);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes; // auto-save after each package
        vm.SaveStartingForTesting = _ => throw new IOException("disk full");
        // The save runs on a thread pool thread, so the end of the import continues there. The message completes
        // `shown` from that thread: its continuation must not run inline, or the test would check the state before the
        // import went on to its report.
        var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var close = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.WhileMessageIsShown = () =>
        {
            shown.SetResult();
            return close.Task;
        };

        var merge = vm.MergePackagesCommand.ExecuteAsync(null);
        await shown.Task.WaitAsync(TimeSpan.FromSeconds(30)); // a merge that never shows the message must not hang the run

        // Without the wait, the import goes on to its report at once and completes. With it, the import stays open
        // until the message is closed, so a wait that ends early shows that the import is held, not that it is slow.
        await Task.WhenAny(merge, Task.Delay(TimeSpan.FromMilliseconds(300)));
        _ops.Messages.Should().Equal([ReplacedEditsDroppedMessage], "the save report waits for the open message");
        merge.IsCompleted.Should().BeFalse();
        vm.StatusMessage.Should().Be("Save error: disk full");

        close.SetResult();
        await merge;

        _ops.Messages.Should().HaveCount(2);
        _ops.Messages[0].Should().Be(ReplacedEditsDroppedMessage);
        _ops.Messages[1].Should().Contain("the auto-save did not save the package").And.Contain("Save error: disk full");
    }

    [Fact]
    public async Task ImportBatchFiles_TheMessageFailsAfterItOpened_TheTextIsAddedToTheStatusOfTheImport()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await EditTheFirstStringTableAsync(vm);
        var fail = new TaskCompletionSource();
        _ops.WhileMessageIsShown = () => fail.Task;

        await vm.ImportBatchFilesAsync([ImportFile(), ImportOtherFile()], "test");
        vm.StatusMessage.Should().Be("Imported 2 of 2 file(s)");
        fail.SetException(FakeFailures.OnPurpose(new InvalidOperationException("the dialog failed")));
        await vm.ReplacedEditsNoticeTask;

        vm.StatusMessage.Should().Be("Imported 2 of 2 file(s). " + ReplacedEditsDroppedMessage);
    }

    [Fact]
    public async Task ImportBatchFiles_StoppedAndTheMessageFails_TheStopStatusSaysThatTheEditsWereDropped()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await EditTheFirstStringTableAsync(vm);
        vm.BetweenItemsForTesting = _ =>
        {
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };
        var shown = new TaskCompletionSource();
        var fail = new TaskCompletionSource();
        _ops.WhileMessageIsShown = () =>
        {
            shown.SetResult();
            return fail.Task;
        };

        // The stop report sets its status, then waits for the message about the dropped edits before it opens.
        var import = _ui.RunAsync(() => vm.ImportBatchFilesAsync([ImportFile(), ImportOtherFile()], "test"));
        await shown.Task;
        (await StatusAfterThisTurnAsync(vm)).Should().Be("Stopped. 1 of 2 files imported.");
        fail.SetException(FakeFailures.OnPurpose(new InvalidOperationException("the dialog failed")));
        await import;
        await vm.ReplacedEditsNoticeTask;

        vm.StatusMessage.Should().Be("Stopped. 1 of 2 files imported. " + ReplacedEditsDroppedMessage);
        _ops.Messages.Should().HaveCount(2, "the stop report still opens");
        _ops.Messages[1].Should().StartWith("Stopped. 1 of 2 files imported.");
    }

    [Fact]
    public async Task ImportBatchFiles_FailsAfterTheDrop_ShowsTheMessage_AndLoadsTheRowAgain()
    {
        // An error ends the batch after the edits were dropped: the end of the busy state still tells the user.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        string[] files = [ImportFile(), ImportOtherFile()];
        vm.BetweenItemsForTesting = _ => throw new InvalidOperationException("boom");

        var act = () => vm.ImportBatchFilesAsync(files, "test");
        await act.Should().ThrowAsync<InvalidOperationException>();
        await vm.EditorRestoreTask;
        await vm.ReplacedEditsNoticeTask;

        vm.IsBusy.Should().BeFalse();
        row.IsDeleted.Should().BeTrue();
        _ops.Messages.Should().ContainSingle().Which.Should().Be(ReplacedEditsDroppedMessage);
        vm.Resources.Should().Contain(r => !r.IsDeleted && r.Key == StblKey, "the new entry has its row");
        TheEditorShows(vm, row, "Hello");
    }

    [Fact]
    public async Task MergePackages_Replace_TheSelectedResourceWithEdits_DropsThem_WithAMessage()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        var source = await CreatePackageFileAsync(name: "source.package", first: "from the source");
        _ops.Packages.Enqueue([source]);

        await vm.MergePackagesCommand.ExecuteAsync(null);
        await vm.EditorRestoreTask;
        await vm.ReplacedEditsNoticeTask;

        row.IsDeleted.Should().BeTrue();
        _ops.Messages.Should().ContainSingle().Which.Should().Be(ReplacedEditsDroppedMessage);
        vm.StatusMessage.Should().Be("Imported 2 resource(s)");
        TheEditorShows(vm, row, "Hello");
        (await StringTableValueAsync(NewRow(vm).Entry!)).Should().Be("from the source");
    }

    [Fact]
    public async Task MergePackages_WithAutoSave_TheSaveRemovesTheReplacedResource_AndNothingIsSelected()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        var source = await CreatePackageFileAsync(name: "source.package", first: "from the source");
        _ops.Packages.Enqueue([source]);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes; // auto-save after each package
        var reads = 0;
        vm.ResourceReadStartingForTesting = () =>
        {
            reads++;
            return Task.CompletedTask;
        };

        await vm.MergePackagesCommand.ExecuteAsync(null);
        await vm.PendingSelectionTask;
        await vm.EditorRestoreTask;
        await vm.ReplacedEditsNoticeTask;

        vm.IsPackageDirty.Should().BeFalse("the import saved the package");
        vm.Resources.Should().NotContain(row, "the save removed the replaced resource");
        vm.Resources.Should().ContainSingle(r => r.Key == StblKey);
        vm.SelectedResource.Should().BeNull();
        vm.CurrentEditorViewModel.Should().BeNull();
        vm.IsResourceDirty.Should().BeFalse();
        _ops.Messages.Should().ContainSingle().Which.Should().Be(ReplacedEditsDroppedMessage);
        reads.Should().Be(0, "the removed row is not loaded again");
    }

    [Theory]
    [InlineData(CommitPromptResult.Commit)]
    [InlineData(CommitPromptResult.Discard)]
    public async Task AddResource_ThePackageIsClosedWhileTheQuestionIsOpen_StopsAndAddsNothing(CommitPromptResult answer)
    {
        // The question does not block the window. Close Package runs while it is open: the close asks about the same
        // edits (Discard), and closes the package. The answer to the question of Add Resource then finds no package.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await EditTheFirstStringTableAsync(vm);
        AddWithTheKeyOfTheFirstTable();
        _dialogs.CommitAnswers.Enqueue(answer); // the question of Add Resource
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the question of the close
        _dialogs.WhileCommitPromptIsShown = () => vm.ClosePackageCommand.ExecuteAsync(null);

        await vm.AddResourceCommand.ExecuteAsync(null);
        await vm.PendingSelectionTask;
        await vm.EditorRestoreTask;

        _dialogs.CommitPrompts.Should().HaveCount(2);
        vm.StatusMessage.Should().Be(
            "Resource not added: the package was closed or another package was opened before the resource could be added");
        vm.Resources.Should().BeEmpty("the package is closed");
        vm.SelectedResource.Should().BeNull();
        await using var file = await DbpfPackage.OpenAsync(path);
        file.Resources.Should().HaveCount(2, "nothing was added or saved");
    }

    [Fact]
    public async Task ReplaceFromPackages_TheSelectedResourceWithEdits_DropsThem_WithAMessage()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        var source = await CreatePackageFileAsync(name: "source.package", first: "from the source");
        _ops.Packages.Enqueue([source]);

        await vm.ReplaceFromPackagesCommand.ExecuteAsync(null);
        await vm.EditorRestoreTask;
        await vm.ReplacedEditsNoticeTask;

        row.IsDeleted.Should().BeTrue();
        _ops.Messages.Should().ContainSingle().Which.Should().Be(ReplacedEditsDroppedMessage);
        TheEditorShows(vm, row, "Hello");
        (await StringTableValueAsync(NewRow(vm).Entry!)).Should().Be("from the source");
    }

    [Fact]
    public async Task CleanUpDbc_ReplacesTheStringTableWithEdits_DropsThem_WithAMessage()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync(secondTableWithTheSameKey: true));
        var row = await EditTheFirstStringTableAsync(vm);
        var states = RecordTheStateAtTheMessage(vm);

        await vm.CleanUpDbcCommand.ExecuteAsync(null);
        await vm.EditorRestoreTask;
        await vm.ReplacedEditsNoticeTask;

        row.IsDeleted.Should().BeTrue("the merged table replaced it");
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello");
        _ops.Messages.Should().ContainSingle(m => m == ReplacedEditsDroppedMessage);
        states.Should().Equal([(false, 3)], "one message after the clean up, with the merged table in the list");
        vm.StatusMessage.Should().Be("DBC clean up finished");
        TheEditorShows(vm, row, "Hello");
    }

    [Fact]
    public async Task ImportBatchFiles_Replace_TheResourceWithEditsWhileItsSelectionPromptIsOpen_NothingIsCommitted()
    {
        // The resource is loaded with edits, and the commit prompt of a selection change away from it is open (the
        // import was started from a picker that was open before). The import empties the editor area and loads
        // nothing; the answer Commit then finds no edits and loads the selected row.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        var file = ImportFile();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.WhileCommitPromptIsShown = () => vm.ImportBatchFilesAsync([file], "test");

        await SelectAsync(vm, OtherKey);
        await vm.EditorRestoreTask;
        await vm.ReplacedEditsNoticeTask;

        row.IsDeleted.Should().BeTrue();
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello", "the edits are not committed into the deleted entry");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(ReplacedEditsDroppedMessage);
        vm.StatusMessage.Should().Be(
            "Nothing committed: the changes were already committed or dropped while the prompt was open");
        vm.SelectedResource!.Key.Should().Be(OtherKey);
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>()
            .Which.Entries.Single().Value.Should().Be("Second");
        vm.IsResourceDirty.Should().BeFalse();
    }

    // A resource that a new one replaced (a superseded entry) takes no commit from the built-in editor: the next save
    // drops it, so a commit there would lose the edits with no word.

    /// <summary>The status after an edit of a resource that a new one replaced.</summary>
    private const string SupersededEditStatus =
        "A new resource replaced this one, and the next save drops it. Changes to it cannot be committed: edit the new resource.";

    /// <summary>The status after a commit into a resource that a new one replaced was refused.</summary>
    private const string SupersededCommitRefusedStatus =
        "Changes not committed: a new resource replaced this one, and the next save drops it. Edit the new resource.";

    /// <summary>Edits the value of the loaded string table to <paramref name="value"/>.</summary>
    private static void EditTheLoadedStringTable(MainWindowViewModel vm, string value) =>
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject.Entries.Single().Value = value;

    /// <summary>
    /// The editor holds edits of a superseded resource: they are not committable, the status says why, Commit cannot
    /// run and refuses if it is called anyway, and a save asks nothing about them.
    /// </summary>
    private async Task EditsOfTheSupersededRowCannotBeCommittedAsync(MainWindowViewModel vm, ResourceItemViewModel row)
    {
        EditTheLoadedStringTable(vm, "typed again");

        vm.IsResourceDirty.Should().BeFalse("edits of a superseded resource never become committable");
        vm.StatusMessage.Should().Be(SupersededEditStatus);
        vm.CommitCommand.CanExecute(null).Should().BeFalse();

        // The second guard: a commit that runs anyway (the command does not check CanExecute) writes nothing.
        vm.CommitCommand.Execute(null);
        vm.StatusMessage.Should().Be(SupersededCommitRefusedStatus);
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello", "nothing is committed into the superseded entry");

        await vm.SaveCommand.ExecuteAsync(null);
        _dialogs.CommitPrompts.Should().BeEmpty("the save has no edits to ask about");
        vm.Resources.Should().NotContain(row, "the save dropped the superseded resource");
    }

    [Fact]
    public async Task ImportBatchFiles_AfterTheDrop_AnEditOfTheReplacedRow_CannotBeCommitted()
    {
        // After the batch, the replaced row is loaded again beside the message. Edits typed there again must not go
        // into the entry that the next save drops.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);

        await vm.ImportBatchFilesAsync([ImportFile()], "test");
        await vm.EditorRestoreTask;
        await vm.ReplacedEditsNoticeTask;
        TheEditorShows(vm, row, "Hello");

        await EditsOfTheSupersededRowCannotBeCommittedAsync(vm, row);
    }

    [Fact]
    public async Task ImportBatchFiles_ReplacesAResourceWithNoEdits_AnEditOfItsRowLater_CannotBeCommitted()
    {
        // No edits are dropped. The user selects the struck-out row later and edits it.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, OtherKey);
        await vm.ImportBatchFilesAsync([ImportFile()], "test");
        _ops.Messages.Should().BeEmpty();
        var row = vm.Resources.Single(r => r.Key == StblKey && r.IsDeleted);
        vm.SelectedResource = row;
        await vm.PendingSelectionTask;
        TheEditorShows(vm, row, "Hello");

        await EditsOfTheSupersededRowCannotBeCommittedAsync(vm, row);
    }

    [Fact]
    public async Task ImportBatchFiles_AnEditOfTheNewRow_IsCommittable()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, OtherKey);
        await vm.ImportBatchFilesAsync([ImportFile()], "test");
        var newRow = NewRow(vm);
        vm.SelectedResource = newRow;
        await vm.PendingSelectionTask;

        EditTheLoadedStringTable(vm, "edited new");

        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.CanExecute(null).Should().BeTrue();
        vm.CommitCommand.Execute(null);
        vm.StatusMessage.Should().Be("Changes committed");
        (await StringTableValueAsync(newRow.Entry!)).Should().Be("edited new");
    }

    [Fact]
    public async Task AResourceThatTheUserMarkedDeleted_StaysCommittable()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        vm.ToggleDeletedCommand.Execute(null);
        row.IsDeleted.Should().BeTrue();

        EditTheLoadedStringTable(vm, "edited deleted");

        vm.IsResourceDirty.Should().BeTrue("the user marked it deleted: no new resource replaced it");
        vm.CommitCommand.Execute(null);
        vm.StatusMessage.Should().Be("Changes committed");
        (await StringTableValueAsync(row.Entry!)).Should().Be("edited deleted");
    }

    [Fact]
    public async Task ASupersededRowThatTheUserRestored_IsCommittableAgain()
    {
        // Restoring the row makes the mark the user's (ToggleDeleted), as for a change from outside the editor
        // (LookUpEntryToChange): the entry is no longer superseded.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, OtherKey);
        await vm.ImportBatchFilesAsync([ImportFile()], "test");
        var row = vm.Resources.Single(r => r.Key == StblKey && r.IsDeleted);
        vm.SelectedResource = row;
        await vm.PendingSelectionTask;
        vm.ToggleDeletedCommand.Execute(null);
        row.IsDeleted.Should().BeFalse();

        EditTheLoadedStringTable(vm, "edited restored");

        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.Execute(null);
        vm.StatusMessage.Should().Be("Changes committed");
        (await StringTableValueAsync(row.Entry!)).Should().Be("edited restored");
    }

    [Fact]
    public async Task EditOfASupersededRow_AfterAnotherStatusWroteOverTheText_SetsTheStatusAgain()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        await vm.ImportBatchFilesAsync([ImportFile()], "test");
        EditTheLoadedStringTable(vm, "typed once");
        vm.StatusMessage.Should().Be(SupersededEditStatus);

        vm.StatusMessage = "Copied something";
        EditTheLoadedStringTable(vm, "typed twice");

        vm.StatusMessage.Should().Be(SupersededEditStatus, "the user types, Commit stays disabled, and the status says why");
        vm.IsResourceDirty.Should().BeFalse();
    }

    [Fact]
    public async Task EditOfASupersededRow_ReplacedRestoredAndReplacedAgainInOneLoad_SetsTheStatusTheSecondTimeToo()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;
        await vm.ImportBatchFilesAsync([ImportFile()], "test");
        EditTheLoadedStringTable(vm, "typed once");
        vm.StatusMessage.Should().Be(SupersededEditStatus);
        vm.ToggleDeletedCommand.Execute(null);
        row.IsDeleted.Should().BeFalse();

        await vm.ImportBatchFilesAsync([ImportFile()], "test");
        row.IsDeleted.Should().BeTrue();
        vm.StatusMessage.Should().Be("Imported 1 of 1 file(s)");
        EditTheLoadedStringTable(vm, "typed twice");

        vm.StatusMessage.Should().Be(SupersededEditStatus);
        vm.IsResourceDirty.Should().BeFalse();
    }

    [Fact]
    public async Task ImportBatchFiles_Replace_AResourceWithNoEdits_ShowsNoMessage()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;

        await vm.ImportBatchFilesAsync([ImportFile()], "test");
        await vm.ReplacedEditsNoticeTask;

        row.IsDeleted.Should().BeTrue();
        _ops.Messages.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Imported 1 of 1 file(s)");
    }
}
