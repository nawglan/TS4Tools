using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.UI.Views.Controls;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Issue #258 in the main window: an edit of a text resource in the property grid, then an Apply or a Commit of the text
/// editor. The committed bytes keep the value that the grid wrote unless the user edited the same field in the editor.
/// </summary>
/// <remarks>
/// Legacy has no counterpart: its text control is read-only (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs
/// lines 474-534, TextControl), so only the grid edits a text. The test oracle is the data in the package after the
/// commit.
/// </remarks>
public sealed class TextEditorGridChangeCommitTests : IAsyncDisposable
{
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 0x3333);
    private static readonly ResourceKey OtherTextKey = new(0x03B33DDF, 0, 0x4444);

    private const string StoredText = "original text";

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-grid-change-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly List<MainWindowViewModel> _viewModels = [];
    private DbpfPackage? _package;

    public TextEditorGridChangeCommitTests() => Directory.CreateDirectory(_tempDir);

    public async ValueTask DisposeAsync()
    {
        foreach (var vm in _viewModels) await vm.DisposeAsync();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private async Task<MainWindowViewModel> OpenAsync()
    {
        var path = Path.Combine(_tempDir, "test.package");
        await using (var created = DbpfPackage.CreateNew())
        {
            created.AddResource(TextKey, new TextResource(TextKey, ReadOnlyMemory<byte>.Empty) { Text = StoredText }.Data);
            created.AddResource(OtherTextKey, new TextResource(OtherTextKey, ReadOnlyMemory<byte>.Empty) { Text = "other" }.Data);
            await created.SaveAsAsync(path);
        }
        _fileSystem.SetupFile(path, []); // the recent-file existence check

        var vm = new MainWindowViewModel(_fileSystem, _dialogs, model => new Border { DataContext = model })
        {
            ResourceOpsDialogs = new FakeResourceOpsDialogService(),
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

    private static async Task<TextEditorViewModel> SelectTheTextWithTheGridAsync(MainWindowViewModel vm)
    {
        vm.SelectedResource = vm.Resources.First(r => r.Key == TextKey && !r.IsDeleted);
        await vm.PendingSelectionTask;
        vm.TogglePropertyGridCommand.Execute(null);
        return vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject;
    }

    private static PropertyItem Row(MainWindowViewModel vm, string name) =>
        vm.CurrentPropertyGrid!.Properties.Single(p => p.Name == name);

    private async Task<byte[]> PackageBytesAsync() =>
        (await _package!.GetResourceDataAsync(_package.Find(TextKey)!)).ToArray();

    private static byte[] Utf8(string text, bool bom = false)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return bom ? [0xEF, 0xBB, 0xBF, .. bytes] : bytes;
    }

    [Fact]
    public async Task GridChangesText_ThenTypeApplyAndCommit_CommitsTheTypedTextOverTheGridText()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextWithTheGridAsync(vm);

        Row(vm, nameof(TextResource.Text)).Value = "from grid";
        editor.Text.Should().Be("from grid");
        editor.Text = "from grid, typed";
        editor.ApplyChangesCommand.Execute(null);
        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.Execute(null);

        (await PackageBytesAsync()).Should().Equal(Utf8("from grid, typed"));
        vm.IsResourceDirty.Should().BeFalse();
    }

    [Fact]
    public async Task GridChangesBom_ThenTypeAndCommit_CommitsTheGridBom()
    {
        // Commit reads the editor's GetData, which writes the buffer: the BOM of the grid stays.
        var vm = await OpenAsync();
        var editor = await SelectTheTextWithTheGridAsync(vm);

        Row(vm, nameof(TextResource.HasBom)).Value = "True";
        editor.HasBom.Should().BeTrue();
        editor.Text = StoredText + " typed";
        vm.CommitCommand.Execute(null);

        (await PackageBytesAsync()).Should().Equal(Utf8(StoredText + " typed", bom: true));
        vm.IsResourceDirty.Should().BeFalse();
    }

    [Fact]
    public async Task GridChangesText_WithNoEditorEdits_CommitsTheGridText()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextWithTheGridAsync(vm);

        Row(vm, nameof(TextResource.Text)).Value = "from grid";

        editor.IsModified.Should().BeFalse();
        vm.IsResourceDirty.Should().BeTrue("the wrapper differs from the entry");
        vm.CommitCommand.Execute(null);
        (await PackageBytesAsync()).Should().Equal(Utf8("from grid"));
    }

    [Fact]
    public async Task Conflict_CommitWritesTheBuffer()
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextWithTheGridAsync(vm);
        editor.Text = "typed";

        Row(vm, nameof(TextResource.Text)).Value = "from grid";

        editor.Text.Should().Be("typed");
        editor.OutsideChangeWarning.Should().NotBeNull();
        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.Execute(null);

        (await PackageBytesAsync()).Should().Equal(Utf8("typed"));
        vm.IsResourceDirty.Should().BeFalse();
        editor.OutsideChangeWarning.Should().BeNull();
    }

    // The editor subscribes to the wrapper in LoadResource, before the main window does (SetResourceEditState), so its
    // handler runs first. The outcome must not depend on that order: the second case reloads the wrapper into the
    // editor, which moves the editor's handler behind the main window's.

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GridSetsTheTextToTheBuffer_EndsTheEditorEdits_WithNoEndSignal_AndTheResourceStaysChanged(bool editorAfterMainWindow)
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextWithTheGridAsync(vm);
        if (editorAfterMainWindow) editor.LoadResource((TextResource)vm.CurrentResourceWrapper!);
        var ended = 0;
        void OnEnded(object? sender, EventArgs e) => ended++;
        editor.PendingEditsEnded += OnEnded;
        try
        {
            editor.Text = "typed";

            Row(vm, nameof(TextResource.Text)).Value = "typed";

            editor.HasPendingEdits.Should().BeFalse();
            ended.Should().Be(0, "the wrapper reports the write of the grid itself");
            vm.IsResourceDirty.Should().BeTrue("the wrapper differs from the entry");
            vm.CommitCommand.CanExecute(null).Should().BeTrue();
            vm.CommitCommand.Execute(null);

            (await PackageBytesAsync()).Should().Equal(Utf8("typed"));
            vm.IsResourceDirty.Should().BeFalse();
        }
        finally
        {
            editor.PendingEditsEnded -= OnEnded;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GridSetsTheStoredText_AfterTheUserTypedIt_TheResourceStaysChanged_AndDoesNotFlip(bool editorAfterMainWindow)
    {
        // Load "A", the grid sets "X", the user types "A", the grid sets "A". The wrapper then holds the stored text,
        // but the resource stays changed, as after every edit in the grid: the next prompt compares the data. It must
        // not go false and true again inside the last write of the grid, in either order of the handlers.
        var vm = await OpenAsync();
        var editor = await SelectTheTextWithTheGridAsync(vm);
        if (editorAfterMainWindow) editor.LoadResource((TextResource)vm.CurrentResourceWrapper!);
        Row(vm, nameof(TextResource.Text)).Value = "X";
        editor.Text = StoredText;
        vm.IsResourceDirty.Should().BeTrue();
        var flips = new List<bool>();
        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainWindowViewModel.IsResourceDirty)) flips.Add(vm.IsResourceDirty);
        }
        vm.PropertyChanged += OnChanged;
        try
        {
            Row(vm, nameof(TextResource.Text)).Value = StoredText;

            editor.HasPendingEdits.Should().BeFalse();
            flips.Should().BeEmpty("the resource stays changed through the write of the grid");
            vm.IsResourceDirty.Should().BeTrue();
        }
        finally
        {
            vm.PropertyChanged -= OnChanged;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PendingBomEdit_GridChangesText_CommitWritesBoth(bool editorAfterMainWindow)
    {
        var vm = await OpenAsync();
        var editor = await SelectTheTextWithTheGridAsync(vm);
        if (editorAfterMainWindow) editor.LoadResource((TextResource)vm.CurrentResourceWrapper!);
        editor.HasBom = true;

        Row(vm, nameof(TextResource.Text)).Value = "from grid";

        editor.Text.Should().Be("from grid");
        editor.HasPendingEdits.Should().BeTrue();
        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.Execute(null);

        (await PackageBytesAsync()).Should().Equal(Utf8("from grid", bom: true));
        vm.IsResourceDirty.Should().BeFalse();
    }
}
