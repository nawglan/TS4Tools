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
/// <item>An import holds the busy state, where no commit is possible, so it drops the edits and a message says so, as
/// the merge of names into the name map does.</item>
/// </list>
/// </summary>
/// <remarks>
/// Legacy behaviour (the defect): legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1454-1482 (ResourceAdd) and
/// lines 1710-1735 (NewResource deletes the resource with the key), then the new row is selected, which asks "Commit
/// changes to ...?" (lines 2609-2642) after the old entry is marked deleted. The imports
/// (legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 763-826) do the same through NewResource.
/// </remarks>
public sealed class ReplacedResourceEditsTests : IAsyncDisposable
{
    private static readonly ResourceKey StblKey = new(0x220557DA, 0, 0x1111);
    private static readonly ResourceKey OtherKey = new(0x220557DA, 0, 0x2222);

    private const string ReplacedEditsDroppedMessage =
        "A resource that had uncommitted changes in the editor was replaced. The changes were dropped.";

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-replaced-edits-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly List<MainWindowViewModel> _viewModels = [];

    /// <summary>The package of the last view model that <see cref="OpenAsync"/> made.</summary>
    private DbpfPackage? _package;

    public ReplacedResourceEditsTests() => Directory.CreateDirectory(_tempDir);

    public async ValueTask DisposeAsync()
    {
        foreach (var vm in _viewModels) await vm.DisposeAsync();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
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

    // The imports hold the busy state: they drop the edits, and a message says so. The edits are never committed into
    // the entry that is marked deleted.

    /// <summary>A file named with the key of the first string table, which holds "imported".</summary>
    private string ImportFile()
    {
        var file = "/import/" + Tgin.From(StblKey).ToFileName();
        _fileSystem.SetupFile(file, StringTable("imported"));
        return file;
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

        await vm.ImportSingleFileAsync(file, "test");
        prompt.SetResult(); // a prompt, if one is open, is answered after the import released the busy state
        await vm.PendingSelectionTask;

        row.IsDeleted.Should().BeTrue("the import replaced the resource, as in legacy");
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello", "the edits are not committed into the deleted entry");
        _dialogs.CommitPrompts.Should().BeEmpty("the edits were dropped before the selection moved");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(ReplacedEditsDroppedMessage);
        vm.StatusMessage.Should().Be($"Imported {StringTable("imported").Length:N0} bytes");
        TheEditorShows(vm, NewRow(vm), "imported");
    }

    [Fact]
    public async Task ImportBatchFiles_Replace_TheSelectedResourceWithEdits_DropsThem_WithAMessage_AndLoadsItAgain()
    {
        // The batch does not select the new row: the replaced row stays selected and shows its data, with no edits.
        // Before the fix the edits stayed, and a later commit wrote them into the deleted entry.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        var file = ImportFile();

        await vm.ImportBatchFilesAsync([file], "test");

        row.IsDeleted.Should().BeTrue();
        _ops.Messages.Should().ContainSingle().Which.Should().Be(ReplacedEditsDroppedMessage);
        vm.StatusMessage.Should().Be("Imported 1 of 1 file(s)");
        TheEditorShows(vm, row, "Hello");
        (await StringTableValueAsync(NewRow(vm).Entry!)).Should().Be("imported");
    }

    [Fact]
    public async Task MergePackages_Replace_TheSelectedResourceWithEdits_DropsThem_WithAMessage()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        var source = await CreatePackageFileAsync(name: "source.package", first: "from the source");
        _ops.Packages.Enqueue([source]);

        await vm.MergePackagesCommand.ExecuteAsync(null);

        row.IsDeleted.Should().BeTrue();
        _ops.Messages.Should().ContainSingle().Which.Should().Be(ReplacedEditsDroppedMessage);
        vm.StatusMessage.Should().Be("Imported 2 resource(s)");
        TheEditorShows(vm, row, "Hello");
        (await StringTableValueAsync(NewRow(vm).Entry!)).Should().Be("from the source");
    }

    [Fact]
    public async Task ReplaceFromPackages_TheSelectedResourceWithEdits_DropsThem_WithAMessage()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        var source = await CreatePackageFileAsync(name: "source.package", first: "from the source");
        _ops.Packages.Enqueue([source]);

        await vm.ReplaceFromPackagesCommand.ExecuteAsync(null);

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

        await vm.CleanUpDbcCommand.ExecuteAsync(null);

        row.IsDeleted.Should().BeTrue("the merged table replaced it");
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello");
        _ops.Messages.Should().Contain(ReplacedEditsDroppedMessage);
        TheEditorShows(vm, row, "Hello");
    }

    [Fact]
    public async Task ImportBatchFiles_Replace_TheResourceWithEditsWhileItsSelectionPromptIsOpen_NothingIsCommitted()
    {
        // The resource is loaded with edits, and the commit prompt of a selection change away from it is open (the
        // import was started from a picker that was open before). The import empties the editor area and loads
        // nothing under its busy state; the answer Commit then finds no edits.
        var vm = await OpenAsync(await CreatePackageFileAsync());
        var row = await EditTheFirstStringTableAsync(vm);
        var file = ImportFile();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.WhileCommitPromptIsShown = () => vm.ImportBatchFilesAsync([file], "test");

        await SelectAsync(vm, OtherKey);

        row.IsDeleted.Should().BeTrue();
        (await StringTableValueAsync(row.Entry!)).Should().Be("Hello", "the edits are not committed into the deleted entry");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(ReplacedEditsDroppedMessage);
        vm.StatusMessage.Should().Be(
            "Nothing committed: the changes were already committed or dropped while the prompt was open");
        vm.SelectedResource!.Key.Should().Be(OtherKey);
        vm.IsResourceDirty.Should().BeFalse();
    }

    [Fact]
    public async Task ImportBatchFiles_Replace_AResourceWithNoEdits_ShowsNoMessage()
    {
        var vm = await OpenAsync(await CreatePackageFileAsync());
        await SelectAsync(vm, StblKey);
        var row = vm.SelectedResource!;

        await vm.ImportBatchFilesAsync([ImportFile()], "test");

        row.IsDeleted.Should().BeTrue();
        _ops.Messages.Should().BeEmpty();
        vm.StatusMessage.Should().Be("Imported 1 of 1 file(s)");
    }
}
