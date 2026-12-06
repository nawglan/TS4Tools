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
/// Issue #252: Revert in the text editor drops the edits of its buffer. When the buffer was the only source of the
/// uncommitted changes, the resource has no change after the Revert: Commit is disabled, and no command asks "Commit
/// changes to ...?". When the wrapper holds a change that is not committed (Apply, the property grid), the resource
/// stays changed: Revert goes back to the wrapper's text, not to the package's text.
/// </summary>
/// <remarks>
/// Legacy has no counterpart: its text control is read-only (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs
/// lines 474-534, TextControl), and resourceIsDirty is set by each IResource.ResourceChanged
/// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 700-705) and cleared only by a load (line 2669), a commit
/// (line 3071), a replace from outside (line 1685) and a cancelled grid dialog that then reloads the resource
/// (lines 3008-3030). The test oracle is therefore the data: a resource whose wrapper and package entry hold the same
/// data has no uncommitted change.
/// </remarks>
public sealed class RevertedEditsTests : IAsyncDisposable
{
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 0x3333);
    private static readonly ResourceKey StblKey = new(0x220557DA, 0, 0x1111);
    private static readonly ResourceKey XmlKey = new(0x03B33DDF, 0, 0x5555);

    // Single-line XML, so that the editor shows it pretty-printed (the PrettyPrintXml setting is on by default).
    private const string StoredXml = "<I c=\"Aspiration\" n=\"x\" s=\"1\"><T n=\"display_name\">0xE48E6A4E</T></I>";

    // Plain text, so that the editor shows it as stored (no pretty-printed XML view).
    private const string StoredText = "original text";

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-reverted-edits-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly List<MainWindowViewModel> _viewModels = [];
    private DbpfPackage? _package;

    public RevertedEditsTests() => Directory.CreateDirectory(_tempDir);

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
        package.AddResource(XmlKey, new TextResource(XmlKey, ReadOnlyMemory<byte>.Empty) { Text = StoredXml }.Data);
        var stbl = new StblResource(StblKey, ReadOnlyMemory<byte>.Empty);
        stbl.Add(1, "Hello");
        package.AddResource(StblKey, stbl.Data);
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    private MainWindowViewModel NewViewModel()
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, model => new Border { DataContext = model })
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ShellSettings = new AppSettings(),
        };
        _viewModels.Add(vm);
        return vm;
    }

    private async Task<MainWindowViewModel> OpenAsync()
    {
        var path = await CreatePackageFileAsync();
        var vm = NewViewModel();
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

    private static TextEditorViewModel TextEditor(MainWindowViewModel vm) =>
        vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject;

    private static async Task<TextEditorViewModel> SelectTheTextAsync(MainWindowViewModel vm)
    {
        await SelectAsync(vm, TextKey);
        return TextEditor(vm);
    }

    /// <summary>The text of the text resource in the open package.</summary>
    private async Task<string> PackageTextAsync() =>
        new TextResource(TextKey, await _package!.GetResourceDataAsync(_package.Find(TextKey)!)).Text;

    /// <summary>The resource has no uncommitted change: Commit cannot run, and nothing is unsaved.</summary>
    private static void HasNoUncommittedChange(MainWindowViewModel vm)
    {
        vm.IsResourceDirty.Should().BeFalse();
        vm.CanCommit.Should().BeFalse();
        vm.CommitCommand.CanExecute(null).Should().BeFalse();
        vm.HasUnsavedChanges.Should().BeFalse();
    }

    [Fact]
    public async Task EditThenRevert_ClearsTheChange_AndASelectionChangeAsksNothing()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);

        editor.Text = "typed";
        vm.IsResourceDirty.Should().BeTrue();
        editor.RevertChangesCommand.Execute(null);

        editor.Text.Should().Be(StoredText);
        HasNoUncommittedChange(vm);
        await SelectAsync(vm, StblKey);
        _dialogs.CommitPrompts.Should().BeEmpty("the text is the stored text again");
        vm.CurrentEditorViewModel.Should().BeOfType<StblEditorViewModel>();
        vm.IsPackageDirty.Should().BeFalse();
        (await PackageTextAsync()).Should().Be(StoredText);
    }

    [Fact]
    public async Task EditThenRevert_NewPackageAsksNothing()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);

        editor.Text = "typed";
        editor.RevertChangesCommand.Execute(null);
        await vm.NewPackageCommand.ExecuteAsync(null);

        _dialogs.CommitPrompts.Should().BeEmpty();
        _dialogs.SavePromptCount.Should().Be(0, "the package has no change either");
        vm.PackagePath.Should().BeEmpty("the new package replaced the open one");
    }

    [Fact]
    public async Task EditTypedBackByHand_ClearsTheChange_AndASelectionChangeAsksNothing()
    {
        // A character typed and deleted ends the edits of the buffer at once (issue #254): no change is left, as after
        // a Revert.
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);

        editor.Text = StoredText + "x";
        vm.IsResourceDirty.Should().BeTrue();
        editor.Text = StoredText;

        HasNoUncommittedChange(vm);
        await SelectAsync(vm, StblKey);
        _dialogs.CommitPrompts.Should().BeEmpty("the buffer shows the stored text again");
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task EditOfLayoutWhitespaceInThePrettyViewThenApply_ClearsTheChange_AndASelectionChangeAsksNothing()
    {
        // The buffer still differs from the text that the editor showed, so only the Apply ends its edits. The Apply
        // writes the collapsed text, which is the stored text: the wrapper reports nothing, and the end of the edits
        // leaves no change (issue #252).
        var vm = await OpenAsync();
        await SelectAsync(vm, XmlKey);
        var editor = TextEditor(vm);
        editor.IsPrettyPrinted.Should().BeTrue("the test needs the pretty view");
        var pretty = editor.Text;
        pretty.Should().Contain("\n  <T");

        editor.Text = pretty.Replace("\n  <T", "\n      <T", StringComparison.Ordinal);
        editor.IsModified.Should().BeTrue();
        vm.IsResourceDirty.Should().BeTrue();

        editor.ApplyChangesCommand.Execute(null);

        editor.Text.Should().Be(pretty, "the editor shows the stored text again");
        HasNoUncommittedChange(vm);
        await SelectAsync(vm, StblKey);
        _dialogs.CommitPrompts.Should().BeEmpty("the wrapper holds the stored text");
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task EditThenApply_StaysChanged()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);

        editor.Text = "applied";
        editor.ApplyChangesCommand.Execute(null);

        vm.IsResourceDirty.Should().BeTrue("the applied text is in the wrapper, not in the package");
        vm.CommitCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task EditApplyThenApplyOfTheSameTextAgain_StaysChanged()
    {
        // The second Apply writes nothing, but the first one did: the wrapper differs from the package entry.
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);
        editor.Text = "applied";
        editor.ApplyChangesCommand.Execute(null);

        editor.Text = "appliedx";
        editor.Text = "applied";
        editor.ApplyChangesCommand.Execute(null);

        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.Execute(null);
        (await PackageTextAsync()).Should().Be("applied");
    }

    [Fact]
    public async Task EditApplyEditAgainThenRevert_StaysChanged_AndTheCommitStoresTheAppliedText()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);

        editor.Text = "applied";
        editor.ApplyChangesCommand.Execute(null);
        editor.Text = "typed after apply";
        editor.RevertChangesCommand.Execute(null);

        editor.Text.Should().Be("applied", "Revert goes back to the wrapper's text");
        vm.IsResourceDirty.Should().BeTrue("the applied text is not committed");
        vm.CommitCommand.CanExecute(null).Should().BeTrue();

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        await SelectAsync(vm, StblKey);

        _dialogs.CommitPrompts.Should().ContainSingle();
        (await PackageTextAsync()).Should().Be("applied");
    }

    [Fact]
    public async Task PropertyGridEditThenTextEditThenRevert_StaysChanged()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);
        vm.TogglePropertyGridCommand.Execute(null);
        vm.CurrentPropertyGrid!.Properties.Single(p => p.Name == nameof(TextResource.Text)).Value = "from grid";

        editor.Text = "typed";
        editor.RevertChangesCommand.Execute(null);

        editor.Text.Should().Be("from grid", "Revert shows the wrapper's text, which holds the grid edit");
        vm.IsResourceDirty.Should().BeTrue("the grid edit is not committed");
        vm.CommitCommand.Execute(null);
        (await PackageTextAsync()).Should().Be("from grid");
    }

    [Fact]
    public async Task WrapperChangeThenTextEditThenRevert_StaysChanged()
    {
        // A change that the wrapper reports, as an import or a helper does, with no text edit before it.
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);
        var wrapper = vm.CurrentResourceWrapper.Should().BeOfType<TextResource>().Subject;
        wrapper.HasBom = !wrapper.HasBom;
        vm.IsResourceDirty.Should().BeTrue();

        editor.Text = "typed";
        editor.RevertChangesCommand.Execute(null);

        vm.IsResourceDirty.Should().BeTrue();
    }

    [Fact]
    public async Task EditRevertEditAgain_IsChangedAgain_AndTheCommitStoresTheNewText()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);

        editor.Text = "typed";
        editor.RevertChangesCommand.Execute(null);
        editor.Text = "typed again";

        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.CanExecute(null).Should().BeTrue();
        vm.CommitCommand.Execute(null);

        vm.IsResourceDirty.Should().BeFalse();
        vm.IsPackageDirty.Should().BeTrue();
        (await PackageTextAsync()).Should().Be("typed again");
    }

    [Fact]
    public async Task EditCommitThenEditAndRevert_ClearsTheChange()
    {
        // The commit writes the buffer into the wrapper itself (GetData), and the wrapper reports that write. The
        // commit must end the record of the write after it, not before: the entry holds the wrapper's data then.
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);
        editor.Text = "committed";
        vm.CommitCommand.Execute(null);
        (await PackageTextAsync()).Should().Be("committed");
        vm.IsResourceDirty.Should().BeFalse();

        editor.Text = "typed";
        vm.IsResourceDirty.Should().BeTrue("the first edit after a commit is reported");
        editor.RevertChangesCommand.Execute(null);

        editor.Text.Should().Be("committed");
        vm.IsResourceDirty.Should().BeFalse("the wrapper holds the committed text");
        await SelectAsync(vm, StblKey);
        _dialogs.CommitPrompts.Should().BeEmpty();
    }

    [Fact]
    public async Task EditApplyCommitThenEditAndRevert_ClearsTheChange()
    {
        // After the commit the wrapper and the package entry hold the same text again, so the earlier Apply is no
        // reason to keep the resource changed.
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);
        editor.Text = "applied";
        editor.ApplyChangesCommand.Execute(null);
        vm.CommitCommand.Execute(null);

        editor.Text = "typed";
        editor.RevertChangesCommand.Execute(null);

        editor.Text.Should().Be("applied");
        vm.IsResourceDirty.Should().BeFalse();
        vm.CommitCommand.CanExecute(null).Should().BeFalse();
        await SelectAsync(vm, StblKey);
        _dialogs.CommitPrompts.Should().BeEmpty();
    }

    [Fact]
    public async Task BomToggleThenRevert_RestoresTheBom_AndClearsTheChange()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);
        var storedBom = editor.HasBom;

        editor.HasBom = !storedBom;
        vm.IsResourceDirty.Should().BeTrue();
        editor.RevertChangesCommand.Execute(null);

        editor.HasBom.Should().Be(storedBom, "Revert takes the BOM flag from the wrapper");
        HasNoUncommittedChange(vm);
        await SelectAsync(vm, StblKey);
        _dialogs.CommitPrompts.Should().BeEmpty();
    }

    [Fact]
    public async Task EditThenRevert_TheEditStateChanges_SoATokenTakenBeforeIsNotTheEditsAfter()
    {
        // OnIsResourceDirtyChanged counts the end of the edits: a prompt that was open across the revert sees that
        // the edits it asked about ended, and new edits after it are not the ones it asked about.
        var vm = await OpenAsync();
        var editor = await SelectTheTextAsync(vm);
        editor.Text = "typed";

        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        _dialogs.WhileCommitPromptIsShown = () =>
        {
            editor.RevertChangesCommand.Execute(null);
            return Task.CompletedTask;
        };
        await SelectAsync(vm, StblKey);

        _dialogs.CommitPrompts.Should().ContainSingle();
        vm.IsPackageDirty.Should().BeFalse("the edits that the prompt asked about ended before the answer");
        (await PackageTextAsync()).Should().Be(StoredText);
    }

    [Fact]
    public async Task ReadOnlyPackage_EditThenRevert_ChangesNothing()
    {
        var path = await CreatePackageFileAsync();
        var vm = NewViewModel();
        await vm.OpenBookmarkCommand.ExecuteAsync("0:" + path);
        vm.IsReadOnly.Should().BeTrue();
        var editor = await SelectTheTextAsync(vm);

        editor.Text = "typed";
        editor.RevertChangesCommand.Execute(null);

        editor.Text.Should().Be(StoredText);
        HasNoUncommittedChange(vm);
        await SelectAsync(vm, StblKey);
        _dialogs.CommitPrompts.Should().BeEmpty();
    }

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
        return TextEditor(vm);
    }

    [Fact]
    public async Task SupersededResource_EditThenRevert_ChangesNothing()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheSupersededTextAsync(vm);
        var packageWasDirty = vm.IsPackageDirty;

        editor.Text = "typed";
        vm.IsResourceDirty.Should().BeFalse("edits of a superseded resource never become committable");
        editor.RevertChangesCommand.Execute(null);

        editor.Text.Should().Be(StoredText);
        vm.IsResourceDirty.Should().BeFalse();
        vm.IsPackageDirty.Should().Be(packageWasDirty);
        await SelectAsync(vm, StblKey);
        _dialogs.CommitPrompts.Should().BeEmpty();
    }

    [Fact]
    public async Task SupersededResource_ApplyThenRestoreThenEditAndRevert_StaysChanged_AndTheCommitStoresTheAppliedText()
    {
        // The Apply changes the wrapper while the edits cannot become committable. The restore keeps the editor
        // loaded, so the wrapper still holds the applied text, and a Revert after it goes back to that text, not to
        // the stored text. The change of the wrapper must count although the resource was not dirty when it came.
        var vm = await OpenAsync();
        var editor = await SelectTheSupersededTextAsync(vm);
        editor.Text = "applied";
        editor.ApplyChangesCommand.Execute(null);
        vm.IsResourceDirty.Should().BeFalse("edits of a superseded resource never become committable");

        vm.ToggleDeletedCommand.Execute(null);
        vm.SelectedResource!.IsDeleted.Should().BeFalse("the toggle restored the row");
        vm.CurrentEditorViewModel.Should().BeSameAs(editor, "the restore does not load the row again");
        editor.Text = "typed after the restore";
        vm.IsResourceDirty.Should().BeTrue();
        editor.RevertChangesCommand.Execute(null);

        editor.Text.Should().Be("applied");
        vm.IsResourceDirty.Should().BeTrue("the wrapper holds the applied text, and the package entry does not");
        var restored = vm.SelectedResource!.Entry!;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        await SelectAsync(vm, StblKey);
        _dialogs.CommitPrompts.Should().ContainSingle();
        new TextResource(TextKey, await _package!.GetResourceDataAsync(restored)).Text.Should().Be("applied");
    }

    // The rules of IBufferedEditorViewModel, with an editor that can break them.

    /// <summary>A buffered editor whose signals and state the test sets.</summary>
    private sealed class FakeBufferedEditor(IResource wrapper) : IBufferedEditorViewModel
    {
        public event EventHandler? ContentChanged;
        public event EventHandler? PendingEditsEnded;

        public bool HasPendingEdits { get; set; }

        /// <summary>Data that <see cref="GetData"/> returns in place of the wrapper's, or null.</summary>
        public ReadOnlyMemory<byte>? Data { get; set; }

        public ReadOnlyMemory<byte> GetData() => Data ?? wrapper.Data;

        public void RaiseContentChanged(object? sender = null)
        {
            HasPendingEdits = true;
            ContentChanged?.Invoke(sender ?? this, EventArgs.Empty);
        }

        public void RaisePendingEditsEnded() => PendingEditsEnded?.Invoke(this, EventArgs.Empty);
    }

    private async Task<(MainWindowViewModel Vm, FakeBufferedEditor Editor)> OpenWithFakeEditorAsync()
    {
        var vm = await OpenAsync();
        FakeBufferedEditor? editor = null;
        vm.ViewerSelectionForTesting = selection =>
            selection.Wrapper is TextResource text ? selection with { EditorViewModel = editor = new FakeBufferedEditor(text) } : selection;
        await SelectAsync(vm, TextKey);
        vm.CurrentEditorViewModel.Should().BeSameAs(editor);
        return (vm, editor!);
    }

    [Fact]
    public async Task PendingEditsEnded_WhileTheBufferHoldsEdits_KeepsTheChange()
    {
        // "The end signal is only for an empty buffer": the main window does not trust the signal alone. It asks the
        // editor.
        var (vm, editor) = await OpenWithFakeEditorAsync();
        editor.RaiseContentChanged();
        vm.IsResourceDirty.Should().BeTrue();

        editor.RaisePendingEditsEnded();
        vm.IsResourceDirty.Should().BeTrue("the buffer still holds edits");

        editor.HasPendingEdits = false;
        editor.RaisePendingEditsEnded();
        vm.IsResourceDirty.Should().BeFalse("now the buffer holds none, and the wrapper was not changed");
    }

    [Fact]
    public async Task ContentChanged_WithASenderThatIsNotTheLoadedEditor_CountsAsAChangeOfTheWrapper()
    {
        // Only a signal that the loaded editor sends itself is an edit of its buffer. Another sender, also
        // another buffered editor, is on the safe side: its edit stays after the buffer edits ended. The data to commit
        // differs from the stored data here: data that equals it ends the change whatever the sender was (issue #254).
        var (vm, editor) = await OpenWithFakeEditorAsync();
        var other = new FakeBufferedEditor(vm.CurrentResourceWrapper.Should().BeAssignableTo<IResource>().Subject);
        editor.Data = new byte[] { 1, 2, 3 };

        editor.RaiseContentChanged(sender: other);
        vm.IsResourceDirty.Should().BeTrue();
        editor.HasPendingEdits = false;
        editor.RaisePendingEditsEnded();

        vm.IsResourceDirty.Should().BeTrue();
    }
}
