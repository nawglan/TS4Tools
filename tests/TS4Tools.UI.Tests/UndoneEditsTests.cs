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
/// Issue #254: the changed state of the loaded resource follows its data. An edit that the user undoes by hand (point
/// 1), a second Apply that goes back to the stored text (point 2), and an edit that is set back in an editor that
/// writes into the wrapper at once leave no change: no commit prompt asks about them, and a Commit writes nothing and
/// does not mark the package changed. Edits that were made while the resource was superseded become a change when the
/// resource is restored (point 3).
/// </summary>
/// <remarks>
/// Legacy has no counterpart for any of this: resourceIsDirty is set by each IResource.ResourceChanged
/// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 700-705) and cleared only by a load (line 2669) and a commit
/// (line 3071), and controlPanel1_CommitClick (lines 3060-3073) writes whatever the wrapper holds. The test oracle is
/// therefore the data: a resource whose data to commit equals the data of its package entry has no uncommitted
/// change, and every other resource keeps its change.
/// </remarks>
public sealed class UndoneEditsTests : IAsyncDisposable
{
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 0x3333);
    private static readonly ResourceKey StblKey = new(0x220557DA, 0, 0x1111);
    private static readonly ResourceKey OtherTextKey = new(0x03B33DDF, 0, 0x4444);

    // Plain text, so that the editor shows it as stored (no pretty-printed XML view).
    private const string StoredText = "original text";

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-undone-edits-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly List<MainWindowViewModel> _viewModels = [];
    private DbpfPackage? _package;

    public UndoneEditsTests() => Directory.CreateDirectory(_tempDir);

    public async ValueTask DisposeAsync()
    {
        foreach (var vm in _viewModels) await vm.DisposeAsync();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private async Task<string> CreatePackageFileAsync()
    {
        var path = Path.Combine(_tempDir, "test.package");
        await using var package = DbpfPackage.CreateNew();
        package.AddResource(TextKey, new TextResource(TextKey, ReadOnlyMemory<byte>.Empty) { Text = StoredText }.Data);
        package.AddResource(OtherTextKey, new TextResource(OtherTextKey, ReadOnlyMemory<byte>.Empty) { Text = "other" }.Data);
        var stbl = new StblResource(StblKey, ReadOnlyMemory<byte>.Empty);
        stbl.Add(1, "Hello");
        package.AddResource(StblKey, stbl.Data);
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    private async Task<MainWindowViewModel> OpenAsync()
    {
        var path = await CreatePackageFileAsync();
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
        vm.SelectedResource = vm.Resources.First(r => r.Key == key && !r.IsDeleted);
        await vm.PendingSelectionTask;
    }

    private static async Task<TextEditorViewModel> SelectTheTextAsync(MainWindowViewModel vm)
    {
        await SelectAsync(vm, TextKey);
        return vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject;
    }

    private static async Task<StblEditorViewModel> SelectTheStblAsync(MainWindowViewModel vm)
    {
        await SelectAsync(vm, StblKey);
        return vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
    }

    /// <summary>The text of the text resource in the open package.</summary>
    private async Task<string> PackageTextAsync() =>
        new TextResource(TextKey, await _package!.GetResourceDataAsync(_package.Find(TextKey)!)).Text;

    /// <summary>The value of the STBL entry in the open package.</summary>
    private async Task<string> PackageStblValueAsync() =>
        new StblResource(StblKey, await _package!.GetResourceDataAsync(_package.Find(StblKey)!))[1];

    /// <summary>The resource has no uncommitted change: Commit cannot run, and nothing is unsaved.</summary>
    private static void HasNoUncommittedChange(MainWindowViewModel vm)
    {
        vm.IsResourceDirty.Should().BeFalse();
        vm.CanCommit.Should().BeFalse();
        vm.CommitCommand.CanExecute(null).Should().BeFalse();
        vm.HasUnsavedChanges.Should().BeFalse();
    }

    // ---- Point 1: the text editor ----

    [Fact]
    public async Task TypeAndDelete_InTheTextEditor_LeavesNoChange_AndASelectionChangeAsksNothing()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);

        editor.Text = StoredText + "x";
        vm.IsResourceDirty.Should().BeTrue();
        editor.Text = StoredText;

        HasNoUncommittedChange(vm);
        await SelectAsync(vm, StblKey);
        _dialogs.CommitPrompts.Should().BeEmpty("the text is the stored text again");
        vm.IsPackageDirty.Should().BeFalse();
        (await PackageTextAsync()).Should().Be(StoredText);
    }

    [Fact]
    public async Task TypeDeleteAndTypeAgain_IsChangedAgain_AndAsks()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);
        editor.Text = StoredText + "x";
        editor.Text = StoredText;

        editor.Text = "typed again";

        vm.IsResourceDirty.Should().BeTrue();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        await SelectAsync(vm, StblKey);
        _dialogs.CommitPrompts.Should().ContainSingle();
        (await PackageTextAsync()).Should().Be("typed again");
    }

    [Fact]
    public async Task ApplyThenTypeBackToTheAppliedText_StaysChanged()
    {
        // The buffer holds no edits, but the wrapper holds the applied text, which the package entry does not.
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);
        editor.Text = "applied";
        editor.ApplyChangesCommand.Execute(null);

        editor.Text = "appliedx";
        editor.Text = "applied";

        editor.IsModified.Should().BeFalse();
        vm.IsResourceDirty.Should().BeTrue();
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        await SelectAsync(vm, StblKey);
        _dialogs.CommitPrompts.Should().ContainSingle();
        (await PackageTextAsync()).Should().Be("applied");
    }

    // ---- Point 2: a second Apply that goes back to the stored text ----

    [Fact]
    public async Task ApplyThenApplyOfTheStoredText_EndsTheChangeAtOnce()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);
        editor.Text = "applied";
        editor.ApplyChangesCommand.Execute(null);
        vm.IsResourceDirty.Should().BeTrue();

        editor.Text = StoredText;
        editor.ApplyChangesCommand.Execute(null);

        HasNoUncommittedChange(vm);
        await SelectAsync(vm, StblKey);
        _dialogs.CommitPrompts.Should().BeEmpty("the wrapper holds the stored text");
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task ApplyThenApplyOfTheStoredText_ThenEditAndRevert_HasNoChange()
    {
        // The comparison also ends the record of the wrapper edit: a later Revert goes back to the stored text.
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);
        editor.Text = "applied";
        editor.ApplyChangesCommand.Execute(null);
        editor.Text = StoredText;
        editor.ApplyChangesCommand.Execute(null);

        editor.Text = "typed";
        vm.IsResourceDirty.Should().BeTrue();
        editor.RevertChangesCommand.Execute(null);

        HasNoUncommittedChange(vm);
    }

    [Fact]
    public async Task ApplyAfterACommit_ThenApplyOfTheCommittedText_EndsTheChange()
    {
        // The comparison is with the data that the commit wrote into the entry, not with the data of the load.
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);
        editor.Text = "committed";
        vm.CommitCommand.Execute(null);
        vm.IsPackageDirty.Should().BeTrue();

        editor.Text = "applied";
        editor.ApplyChangesCommand.Execute(null);
        vm.IsResourceDirty.Should().BeTrue();
        editor.Text = "committed";
        editor.ApplyChangesCommand.Execute(null);

        vm.IsResourceDirty.Should().BeFalse();
        vm.CommitCommand.CanExecute(null).Should().BeFalse();
        await SelectAsync(vm, StblKey);
        _dialogs.CommitPrompts.Should().BeEmpty();
    }

    // ---- Editors that write into the wrapper at once ----

    [Fact]
    public async Task StblValueSetAndSetBack_ASelectionChangeAsksNothing()
    {
        var vm = await OpenAsync();
        var stbl = await SelectTheStblAsync(vm);

        stbl.Entries.Single().Value = "changed";
        stbl.Entries.Single().Value = "Hello";
        vm.IsResourceDirty.Should().BeTrue("the wrapper reported two changes, and nothing compares the data on each one");

        await SelectAsync(vm, TextKey);

        _dialogs.CommitPrompts.Should().BeEmpty("the wrapper holds the stored data");
        vm.IsResourceDirty.Should().BeFalse();
        vm.IsPackageDirty.Should().BeFalse();
        vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>();
    }

    [Fact]
    public async Task StblValueSetAndSetBack_CommitWritesNothing_AndSaysSo()
    {
        var vm = await OpenAsync();
        var stbl = await SelectTheStblAsync(vm);
        stbl.Entries.Single().Value = "changed";
        stbl.Entries.Single().Value = "Hello";
        vm.CommitCommand.CanExecute(null).Should().BeTrue();

        vm.CommitCommand.Execute(null);

        HasNoUncommittedChange(vm);
        vm.IsPackageDirty.Should().BeFalse("the commit wrote nothing");
        vm.StatusMessage.Should().Be("No changes to commit: the data is the same as the data in the package");
        _package!.IsDirty.Should().BeFalse("the entry was not replaced");
    }

    [Fact]
    public async Task StblValueSetAndSetBack_SaveAsksNothing()
    {
        var vm = await OpenAsync();
        var stbl = await SelectTheStblAsync(vm);
        stbl.Entries.Single().Value = "changed";
        stbl.Entries.Single().Value = "Hello";

        await vm.SaveCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().BeEmpty();
        vm.IsResourceDirty.Should().BeFalse();
    }

    [Fact]
    public async Task StblRealEdit_StillAsks_AndCommits()
    {
        var vm = await OpenAsync();
        var stbl = await SelectTheStblAsync(vm);
        stbl.Entries.Single().Value = "changed";

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        await SelectAsync(vm, TextKey);

        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.IsPackageDirty.Should().BeTrue();
        (await PackageStblValueAsync()).Should().Be("changed");
    }

    [Fact]
    public async Task StblRealEdit_CommitCommand_SaysCommitted()
    {
        var vm = await OpenAsync();
        var stbl = await SelectTheStblAsync(vm);
        stbl.Entries.Single().Value = "changed";

        vm.CommitCommand.Execute(null);

        vm.StatusMessage.Should().Be("Changes committed");
        vm.IsPackageDirty.Should().BeTrue();
        (await PackageStblValueAsync()).Should().Be("changed");
    }

    [Fact]
    public async Task PropertyGridValueSetAndSetBack_ASelectionChangeAsksNothing()
    {
        var vm = await OpenAsync();
        await SelectTheTextAsync(vm);
        vm.TogglePropertyGridCommand.Execute(null);
        var text = vm.CurrentPropertyGrid!.Properties.Single(p => p.Name == nameof(TextResource.Text));

        text.Value = "from grid";
        text.Value = StoredText;
        vm.IsResourceDirty.Should().BeTrue();

        await SelectAsync(vm, StblKey);

        _dialogs.CommitPrompts.Should().BeEmpty();
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task CancelAtThePrompt_KeepsTheBufferAsTyped()
    {
        // The test of the data before the prompt must not write the buffer into the wrapper (GetData does).
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);
        var wrapper = vm.CurrentResourceWrapper.Should().BeOfType<TextResource>().Subject;
        editor.Text = "typed";

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);
        await SelectAsync(vm, StblKey);

        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.CurrentEditorViewModel.Should().BeSameAs(editor);
        editor.Text.Should().Be("typed");
        editor.IsModified.Should().BeTrue();
        wrapper.Text.Should().Be(StoredText, "the buffer was not applied");
        vm.IsResourceDirty.Should().BeTrue();
    }

    /// <summary>
    /// Opens a package whose only resource (<paramref name="key"/>, <paramref name="data"/>) is stored with a damaged
    /// zlib stream (a wrong Adler-32 trailer), and loads it.
    /// </summary>
    private async Task<MainWindowViewModel> OpenDamagedAsync(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        var path = Path.Combine(_tempDir, "damaged.package");
        uint end;
        await using (var source = DbpfPackage.CreateNew())
        {
            source.SetCompression(source.AddResource(key, data)!, 0x5A42);
            await source.SaveAsAsync(path);
        }
        await using (var check = await DbpfPackage.OpenAsync(path))
        {
            var entry = check.Find(key)!;
            entry.FileSize.Should().BeLessThan(entry.MemorySize, "the fixture must be stored compressed");
            end = entry.ChunkOffset + entry.FileSize;
        }
        var bytes = await File.ReadAllBytesAsync(path);
        bytes[end - 1] ^= 0x5A; // the last byte of the Adler-32 trailer
        await File.WriteAllBytesAsync(path, bytes);
        _fileSystem.SetupFile(path, []);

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

        vm.SelectedResource = vm.Resources.Single();
        await vm.PendingSelectionTask;
        vm.SelectedResourceInfo.Should().Contain("Damaged zlib stream");
        return vm;
    }

    [Fact]
    public async Task DamagedStoredStream_ValueSetAndSetBack_StaysChanged_AndTheCommitWrites()
    {
        // Data read from a damaged zlib stream is not the entry's data as a save keeps it: a commit stores it with a
        // correct checksum. An edit of the wrapper of such a resource keeps the behavior from before issue #254.
        var key = new ResourceKey(0x220557DA, 0, 0x7777);
        var stbl = new StblResource(key, ReadOnlyMemory<byte>.Empty);
        stbl.Add(1, new string('A', 400));
        var vm = await OpenDamagedAsync(key, stbl.Data);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>().Subject;
        editor.Entries.Single().Value = "changed";
        editor.Entries.Single().Value = new string('A', 400);

        vm.CommitCommand.Execute(null);

        vm.StatusMessage.Should().Be("Changes committed");
        vm.IsPackageDirty.Should().BeTrue();
    }

    [Fact]
    public async Task DamagedStoredStream_TextTypedBack_EndsTheChange_ButAnApplyOfTheStoredTextStaysChanged()
    {
        // An edit that is only in the buffer of the text editor needs no stored data to end: the buffer shows the
        // wrapper's text again. An Apply writes into the wrapper, and then only a commit ends the change.
        var key = new ResourceKey(0x03B33DDF, 0, 0x7777);
        var stored = new string('A', 400);
        var vm = await OpenDamagedAsync(key, new TextResource(key, ReadOnlyMemory<byte>.Empty) { Text = stored }.Data);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject;

        editor.Text = stored + "x";
        vm.IsResourceDirty.Should().BeTrue();
        editor.Text = stored;
        HasNoUncommittedChange(vm);

        editor.Text = "applied";
        editor.ApplyChangesCommand.Execute(null);
        editor.Text = stored;
        editor.ApplyChangesCommand.Execute(null);
        vm.IsResourceDirty.Should().BeTrue("there is no stored data to compare with");

        vm.CommitCommand.Execute(null);

        vm.StatusMessage.Should().Be("Changes committed");
        vm.IsPackageDirty.Should().BeTrue();
        new TextResource(key, await _package!.GetResourceDataAsync(_package.Find(key)!)).Text.Should().Be(stored);
    }

    // ---- A prompt that is open while the change ends ----

    [Fact]
    public async Task PromptOpen_StblValueSetBack_TheCommitWritesNothing()
    {
        var vm = await OpenAsync();
        var stbl = await SelectTheStblAsync(vm);
        stbl.Entries.Single().Value = "changed";

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            stbl.Entries.Single().Value = "Hello";
            return Task.CompletedTask;
        };
        await SelectAsync(vm, TextKey);

        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.IsPackageDirty.Should().BeFalse("the data to commit was the stored data when the answer came");
        vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>("the selection change went on");
    }

    [Fact]
    public async Task PromptOpen_TextTypedBack_TheEditsEndedAndNothingIsCommitted()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);
        editor.Text = StoredText + "x";

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            editor.Text = StoredText;
            return Task.CompletedTask;
        };
        await SelectAsync(vm, StblKey);

        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.IsPackageDirty.Should().BeFalse();
        (await PackageTextAsync()).Should().Be(StoredText);
        vm.StatusMessage.Should().Be(
            "Nothing committed: the changes were already committed or dropped while the prompt was open",
            "the user dropped the edits by hand (only code and tests reach this: the prompt is a modal dialog)");
    }

    [Fact]
    public async Task PromptOfASave_ValueSetBackWhileOpen_TheSaveGoesOn()
    {
        var vm = await OpenAsync();
        var stbl = await SelectTheStblAsync(vm);
        stbl.Entries.Single().Value = "changed";

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            stbl.Entries.Single().Value = "Hello";
            return Task.CompletedTask;
        };
        await vm.SaveCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.IsResourceDirty.Should().BeFalse();
        vm.IsPackageDirty.Should().BeFalse("the commit wrote nothing, and the save went on");
        (await PackageStblValueAsync()).Should().Be("Hello");
    }

    // ---- A comparison that cannot be made keeps the change ----

    /// <summary>A buffered editor whose data cannot be serialized, as a wrapper that refuses its edited state.</summary>
    private sealed class ThrowingEditor(IResource wrapper) : IBufferedEditorViewModel
    {
        public event EventHandler? ContentChanged;
        public event EventHandler? PendingEditsEnded;

        public bool HasPendingEdits { get; set; }

        public bool Throw { get; set; }

        public ReadOnlyMemory<byte> GetData() =>
            Throw ? throw new InvalidOperationException("cannot serialize") : wrapper.Data;

        public void RaiseWrapperChange() => ContentChanged?.Invoke(wrapper, EventArgs.Empty);

        public void RaisePendingEditsEnded() => PendingEditsEnded?.Invoke(this, EventArgs.Empty);
    }

    [Fact]
    public async Task DataThatCannotBeSerialized_StaysChanged_AndTheSelectionChangeAsks()
    {
        var vm = await OpenAsync();
        ThrowingEditor? editor = null;
        vm.ViewerSelectionForTesting = selection => selection.Wrapper is TextResource text && text.Key == TextKey
            ? selection with { EditorViewModel = editor = new ThrowingEditor(text) }
            : selection;
        await SelectAsync(vm, TextKey);
        editor!.Throw = true;
        editor.RaiseWrapperChange();
        vm.IsResourceDirty.Should().BeTrue();

        editor.RaisePendingEditsEnded();
        vm.IsResourceDirty.Should().BeTrue("the data could not be compared");

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);
        await SelectAsync(vm, StblKey);

        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.IsResourceDirty.Should().BeTrue();
    }

    // ---- Point 3: edits made while the resource was superseded ----

    /// <summary>Replaces the text resource with a new one (Add with Replace) and loads the superseded row.</summary>
    private async Task<TextEditorViewModel> SelectTheSupersededTextAsync(MainWindowViewModel vm)
    {
        await SelectAsync(vm, StblKey);
        _ops.OnResourceDetails = d =>
        {
            d.SetKey(TextKey);
            d.Settings.Replace = true;
            return true;
        };
        await vm.AddResourceCommand.ExecuteAsync(null);
        await vm.PendingSelectionTask;
        var row = vm.Resources.Single(r => r.Key == TextKey && r.IsDeleted);
        vm.SelectedResource = row;
        await vm.PendingSelectionTask;
        return vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject;
    }

    [Fact]
    public async Task SupersededResource_ApplyThenRestore_IsChanged_AndASelectionChangeAsks()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheSupersededTextAsync(vm);
        editor.Text = "applied";
        editor.ApplyChangesCommand.Execute(null);
        vm.IsResourceDirty.Should().BeFalse("edits of a superseded resource never become committable");

        vm.ToggleDeletedCommand.Execute(null);

        vm.SelectedResource!.IsDeleted.Should().BeFalse("the toggle restored the row");
        vm.CurrentEditorViewModel.Should().BeSameAs(editor, "the restore does not load the row again");
        vm.IsResourceDirty.Should().BeTrue("the wrapper holds the applied text");
        vm.CommitCommand.CanExecute(null).Should().BeTrue();

        var restored = vm.SelectedResource!.Entry!;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        await SelectAsync(vm, OtherTextKey);
        _dialogs.CommitPrompts.Should().ContainSingle();
        new TextResource(TextKey, await _package!.GetResourceDataAsync(restored)).Text.Should().Be("applied");
    }

    [Fact]
    public async Task SupersededResource_TypedThenRestore_IsChanged_AndASelectionChangeAsks()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheSupersededTextAsync(vm);
        editor.Text = "typed";
        vm.IsResourceDirty.Should().BeFalse();

        vm.ToggleDeletedCommand.Execute(null);

        vm.IsResourceDirty.Should().BeTrue("the buffer holds the typed text");
        editor.Text = "typed more";
        vm.IsResourceDirty.Should().BeTrue();

        var restored = vm.SelectedResource!.Entry!;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        await SelectAsync(vm, OtherTextKey);
        _dialogs.CommitPrompts.Should().ContainSingle();
        new TextResource(TextKey, await _package!.GetResourceDataAsync(restored)).Text.Should().Be("typed more");
    }

    [Fact]
    public async Task SupersededResource_TypedThenRestoreThenTypedBack_HasNoChange()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheSupersededTextAsync(vm);
        editor.Text = "typed";
        vm.ToggleDeletedCommand.Execute(null);
        vm.IsResourceDirty.Should().BeTrue();

        editor.Text = StoredText;

        vm.IsResourceDirty.Should().BeFalse();
        await SelectAsync(vm, OtherTextKey);
        _dialogs.CommitPrompts.Should().BeEmpty();
    }

    [Fact]
    public async Task SupersededResource_ApplyThenApplyOfTheStoredTextThenRestore_IsNotChanged()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheSupersededTextAsync(vm);
        editor.Text = "applied";
        editor.ApplyChangesCommand.Execute(null);
        editor.Text = StoredText;
        editor.ApplyChangesCommand.Execute(null);

        vm.ToggleDeletedCommand.Execute(null);

        vm.IsResourceDirty.Should().BeFalse("the wrapper holds the stored text");
        editor.Text = "typed";
        editor.RevertChangesCommand.Execute(null);
        vm.IsResourceDirty.Should().BeFalse("the earlier Apply is no change of the wrapper any more");
    }

    [Fact]
    public async Task SupersededResource_ApplyThenNewKey_IsChanged()
    {
        // A new key ends the superseded state too (the resource that replaced it no longer has its key).
        var vm = await OpenAsync();
        var editor = await SelectTheSupersededTextAsync(vm);
        editor.Text = "applied";
        editor.ApplyChangesCommand.Execute(null);
        vm.IsResourceDirty.Should().BeFalse();

        _ops.OnResourceDetails = d =>
        {
            d.SetKey(new ResourceKey(TextKey.ResourceType, 0, 0x5555));
            return true;
        };
        await vm.ResourceDetailsCommand.ExecuteAsync(null);

        vm.CurrentEditorViewModel.Should().BeSameAs(editor);
        vm.IsResourceDirty.Should().BeTrue("the wrapper holds the applied text");
        vm.CommitCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task SupersededResource_NoEditsThenRestore_IsNotChanged()
    {
        var vm = await OpenAsync();
        await SelectTheSupersededTextAsync(vm);

        vm.ToggleDeletedCommand.Execute(null);

        vm.IsResourceDirty.Should().BeFalse();
        vm.CommitCommand.CanExecute(null).Should().BeFalse();
    }
}
