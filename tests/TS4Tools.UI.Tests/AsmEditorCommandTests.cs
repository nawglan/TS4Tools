using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;
using TS4Tools.Wrappers;
using Xunit;
using FakeDialogs = TS4Tools.UI.Tests.AsmEditorViewModelTests.FakeDialogs;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the state machine editor in the main window: when the window opens for editing, the read of the tuning
/// and of the clip names, the save into the open package and as an override, and the question before a close.
/// </summary>
public sealed class AsmEditorCommandTests : IAsyncDisposable
{
    private static readonly ResourceKey AsmKey = new(AsmDocument.TypeId, 0, AsmEditorViewModelTests.Instance);
    private static readonly ResourceKey OtherAsmKey = new(AsmDocument.TypeId, 0, 0x5555);
    private static readonly ResourceKey TuningKey = new(0x03B33DDF, 0, 0x1234);
    private static readonly ResourceKey ClipKey = new(AsmDocument.ClipTypeId, 0, AsmDocument.InstanceOf("c_wave_x"));

    private static readonly string Tuning = $"""
        <?xml version="1.0" encoding="utf-8"?>
        <I c="AnimationElement" i="animation" m="animation.animation_element" n="Test:Wave" s="17">
          <T n="asm_key">02D5DF13:00000000:{AsmEditorViewModelTests.Instance:X16}</T>
          <L n="begin_states"><T>Wave</T></L>
          <T n="actor_name">x</T>
        </I>
        """;

    private readonly string _temp = Path.Combine(Path.GetTempPath(), $"ts4tools-asm-editor-{Guid.NewGuid():N}");
    private readonly FakeDialogService _dialogs = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly List<AsmViewerViewModel> _opened = [];
    private readonly Dictionary<AsmViewerViewModel, FakeDialogs> _editorDialogs = [];
    private DbpfPackage _package = DbpfPackage.CreateNew();
    private MainWindowViewModel? _vm;

    public async ValueTask DisposeAsync()
    {
        if (_vm != null) await _vm.DisposeAsync();
        await _package.DisposeAsync();
        if (Directory.Exists(_temp)) Directory.Delete(_temp, recursive: true);
    }

    /// <summary>The fixture: a state machine, a tuning resource that names it, and a clip of it.</summary>
    private void AddFixture(byte[]? machine = null)
    {
        _package.AddResource(AsmKey, machine ?? Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine));
        _package.AddResource(TuningKey, Encoding.UTF8.GetBytes(Tuning));
        _package.AddResource(ClipKey, ClipBytes("c_wave_x"));
    }

    /// <summary>
    /// Opens the fixture in a main window. With <paramref name="path"/> the package is written to that file and opened
    /// from it.
    /// </summary>
    /// <summary>
    /// The bytes of the file of the open package. The package holds its file open for writing, so a read must allow
    /// that: on Windows, <see cref="File.ReadAllBytesAsync(string, CancellationToken)"/> is refused.
    /// </summary>
    private static async Task<byte[]> ReadOpenFileAsync(string path)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous);
        var bytes = new byte[stream.Length];
        await stream.ReadExactlyAsync(bytes);
        return bytes;
    }

    private async Task<MainWindowViewModel> OpenAsync(string? path = null, byte[]? machine = null,
        Func<Task<IReadOnlyList<AsmTuningFile>>>? tuning = null)
    {
        AddFixture(machine);
        if (path != null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await _package.SaveAsAsync(path);
            await _package.DisposeAsync();
            _package = await DbpfPackage.OpenAsync(path, readWrite: true);
        }

        _vm = new MainWindowViewModel(new MockFileSystemService(), _dialogs, model => new Border { DataContext = model })
        {
            ResourceOpsDialogs = _ops,
            ShellSettings = new AppSettings(),
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            AsmGameLookup = () => null,
            AsmTuningSource = tuning,
            AsmViewerOpener = viewModel =>
            {
                _opened.Add(viewModel);
                if (!_editorDialogs.ContainsKey(viewModel))
                {
                    var dialogs = new FakeDialogs();
                    _editorDialogs[viewModel] = dialogs;
                    viewModel.Dialogs = dialogs;
                }
                return true;
            },
            AsmGameClipsSource = () => Task.FromResult(AsmGameScan.Found(new Dictionary<ulong, string>())),
        };
        await _vm.AttachPackageAsync(_package, path ?? "");
        return _vm;
    }

    private static async Task SelectAsync(MainWindowViewModel vm, ResourceKey key)
    {
        vm.SelectedResource = vm.Resources.First(r => r.Key == key);
        await vm.PendingSelectionTask;
    }

    /// <summary>Selects the resource, runs the command, and waits for the read of the tuning.</summary>
    private async Task<(AsmViewerViewModel Viewer, FakeDialogs Dialogs)> OpenEditorAsync(MainWindowViewModel vm, ResourceKey? key = null)
    {
        await SelectAsync(vm, key ?? AsmKey);
        await vm.OpenAsmViewerCommand.ExecuteAsync(null);
        await vm.AsmTuningTask;
        var viewer = _opened[^1];
        return (viewer, _editorDialogs[viewer]);
    }

    /// <summary>Adds the connection Bow -> Wave: an edit that needs no tuning.</summary>
    private static async Task AddConnectionAsync(AsmViewerViewModel viewer, FakeDialogs dialogs)
    {
        viewer.SelectStateCommand.Execute("Bow");
        dialogs.Answers.Enqueue("Wave");
        await viewer.AddConnectionCommand.ExecuteAsync(null);
        viewer.IsModified.Should().BeTrue();
    }

    private static async Task RenameWaveAsync(AsmViewerViewModel viewer, FakeDialogs dialogs)
    {
        dialogs.Answers.Enqueue("Greet");
        await viewer.RenameStateCommand.ExecuteAsync("Wave");
        viewer.Nodes.Select(n => n.Name).Should().Contain("Greet");
    }

    private static async Task<byte[]> EntryBytesAsync(DbpfPackage package, ResourceKey key) =>
        (await package.GetResourceDataAsync(package.Find(key)!)).ToArray();

    private static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes);

    /// <summary>A clip resource (version 14) with the name <paramref name="name"/>.</summary>
    private static byte[] ClipBytes(string name)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(14u);
        writer.Write(0u);
        writer.Write(1.0f);
        writer.Write(0f);
        writer.Write(0f);
        writer.Write(0f);
        writer.Write(1f);
        writer.Write(0f);
        writer.Write(0f);
        writer.Write(0f);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        WriteString32(writer, name);
        WriteString32(writer, "rig");
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        return stream.ToArray();
    }

    private static void WriteString32(BinaryWriter writer, string value)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(value);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }

    [Fact]
    public async Task Open_IsEditable_ForACleanResource_AndViewOnly_WithPendingTextOrAnAppliedEdit()
    {
        var vm = await OpenAsync();

        var (clean, _) = await OpenEditorAsync(vm);
        clean.IsEditable.Should().BeTrue();
        clean.ViewOnlyReason.Should().BeNull();
        vm.OpenAsmEditors.Should().Equal(clean);

        // The user closes the window: it leaves the list, and the next command makes a new window.
        vm.OnAsmEditorClosed(clean);
        vm.OpenAsmEditors.Should().BeEmpty();

        var editor = vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject;
        editor.Text = editor.Text.Replace("\"Bow\"", "\"Bend\"", StringComparison.Ordinal);
        var (pending, _) = await OpenEditorAsync(vm);
        pending.Should().NotBeSameAs(clean);
        pending.IsEditable.Should().BeFalse();
        pending.ViewOnlyReason.Should().Be("Commit or revert the change in the main window to edit here.");
        pending.Nodes.Select(n => n.Name).Should().Contain("Bend");
        vm.OpenAsmEditors.Should().BeEmpty("a window for viewing only has no edits to ask about");

        editor.ApplyChangesCommand.Execute(null);
        editor.HasPendingEdits.Should().BeFalse();
        vm.IsResourceDirty.Should().BeTrue();
        var (applied, _) = await OpenEditorAsync(vm);
        applied.IsEditable.Should().BeFalse();
        applied.ViewOnlyReason.Should().NotBeNull();
        vm.OpenAsmEditors.Should().BeEmpty();
    }

    [Fact]
    public async Task ASecondOpen_OfTheSameResource_GivesTheSameWindow()
    {
        var vm = await OpenAsync();

        var (first, _) = await OpenEditorAsync(vm);
        var (second, _) = await OpenEditorAsync(vm);

        second.Should().BeSameAs(first);
        _opened.Should().HaveCount(2, "the opener gets the open window again, to bring it to the front");
        vm.OpenAsmEditors.Should().ContainSingle();
    }

    [Fact]
    public async Task Open_ReadsTheTuningAndTheClipNames_InTheBackground()
    {
        var read = new TaskCompletionSource<IReadOnlyList<AsmTuningFile>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var vm = await OpenAsync(tuning: () => read.Task);
        await SelectAsync(vm, AsmKey);

        await vm.OpenAsmViewerCommand.ExecuteAsync(null);

        // The window is usable while the tuning is read: a rename waits for the read.
        var viewer = _opened.Should().ContainSingle().Subject;
        var dialogs = _editorDialogs[viewer];
        await viewer.RenameStateCommand.ExecuteAsync("Wave");
        dialogs.Messages.Should().Equal(AsmViewerViewModel.TuningNotReadText);
        viewer.Problems.Should().NotContain(p => p.Rule == "ASM071");

        // A tuning file that names a state that the state machine does not have, and one of another state machine.
        string missing = Tuning.Replace("<T>Wave</T>", "<T>Missing</T>", StringComparison.Ordinal);
        string other = Tuning.Replace($"{AsmEditorViewModelTests.Instance:X16}", "0000000000005555", StringComparison.Ordinal)
            .Replace("<T>Wave</T>", "<T>Gone</T>", StringComparison.Ordinal);
        read.SetResult([
            AsmTuningFile.TryRead("missing", TuningKey, Encoding.UTF8.GetBytes(missing))!,
            AsmTuningFile.TryRead("other", new ResourceKey(0x62E94D38, 0, 0x9999), Encoding.UTF8.GetBytes(other))!,
        ]);
        await vm.AsmTuningTask;

        viewer.Problems.Should().ContainSingle(p => p.Rule == "ASM071").Which.Message.Should().Contain("Missing");
        (await viewer.PackageClipNames!()).Should().Equal("c_wave_x");
    }

    [Fact]
    public async Task Open_WhenTheTuningReadFails_SetsNoTuning_AndSaysSo()
    {
        var vm = await OpenAsync(tuning: () => Task.FromException<IReadOnlyList<AsmTuningFile>>(new IOException("disk gone")));

        var (viewer, dialogs) = await OpenEditorAsync(vm);

        viewer.StatusText.Should().Be("The tuning of the package could not be read: disk gone");
        viewer.TuningReadFailed.Should().BeTrue();
        viewer.TuningNote.Should().Be(AsmViewerViewModel.TuningReadFailedText, "the note stays when the status line changes");

        // A rename is not refused (the tuning counts as read, with no file), but it asks first: no tuning follows.
        dialogs.Answers.Enqueue(true);
        dialogs.Answers.Enqueue("Greet");
        await viewer.RenameStateCommand.ExecuteAsync("Wave");
        dialogs.Messages.Should().BeEmpty("the tuning counts as read, with no file");
        dialogs.Asked.Should().HaveCount(2).And.Subject.First().Should().Contain("was not read");
        viewer.Nodes.Select(n => n.Name).Should().Contain("Greet");
        (await viewer.PackageClipNames!()).Should().Equal("c_wave_x");
    }

    [Fact]
    public async Task Save_PutsTheDocumentIntoThePackage_MarksItEdited_AndThePreviewShowsIt()
    {
        var vm = await OpenAsync();
        var (viewer, dialogs) = await OpenEditorAsync(vm);
        await AddConnectionAsync(viewer, dialogs);

        await viewer.SaveCommand.ExecuteAsync(null);
        viewer.IsModified.Should().BeFalse("the save ended with Saved");

        viewer.StatusText.Should().Be("Saved.");
        Text(await EntryBytesAsync(_package, AsmKey)).Should().Contain("<Connection from=\"Bow\" to=\"Wave\" />");
        vm.IsPackageDirty.Should().BeTrue();
        vm.IsResourceDirty.Should().BeFalse();
        vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>()
            .Which.Text.Should().Contain("<Connection from=\"Bow\" to=\"Wave\" />");
        vm.SelectedResource!.Key.Should().Be(AsmKey);
    }

    [Fact]
    public async Task Save_AfterARename_WritesTheTuningToo_AndBothOrNothing()
    {
        var vm = await OpenAsync();
        var (viewer, dialogs) = await OpenEditorAsync(vm);
        await RenameWaveAsync(viewer, dialogs);
        var machine = await EntryBytesAsync(_package, AsmKey);
        var tuning = await EntryBytesAsync(_package, TuningKey);

        // Another tool changes the tuning resource: nothing is written, the state machine neither.
        var outside = Encoding.UTF8.GetBytes(Tuning.Replace("actor_name\">x", "actor_name\">y", StringComparison.Ordinal));
        _package.ReplaceResource(_package.Find(TuningKey)!, outside);
        dialogs.Answers.Enqueue(AsmConflictAnswer.Cancel);

        await viewer.SaveCommand.ExecuteAsync(null);
        viewer.IsModified.Should().BeTrue("the edits stay");

        dialogs.Asked.Should().EndWith("conflict");
        (await EntryBytesAsync(_package, AsmKey)).Should().Equal(machine);
        (await EntryBytesAsync(_package, TuningKey)).Should().Equal(outside);

        // With the bytes that the window read, the save writes both.
        _package.ReplaceResource(_package.Find(TuningKey)!, tuning);
        await viewer.SaveCommand.ExecuteAsync(null);
        viewer.IsModified.Should().BeFalse("the save ended with Saved");

        Text(await EntryBytesAsync(_package, AsmKey)).Should().Contain("<State name=\"Greet\"");
        Text(await EntryBytesAsync(_package, TuningKey)).Should().Contain("<T>Greet</T>").And.Contain("actor_name\">x");
        vm.IsPackageDirty.Should().BeTrue();
    }

    [Fact]
    public async Task Save_AsksAboutTheUncommittedEditsOfATuningResource_AndThePreviewShowsTheSavedTuning()
    {
        var vm = await OpenAsync();
        var (viewer, dialogs) = await OpenEditorAsync(vm);
        await RenameWaveAsync(viewer, dialogs);

        // The main window shows the tuning resource, with text that is not committed.
        await SelectAsync(vm, TuningKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject;
        editor.Text = editor.Text.Replace("actor_name\">x", "actor_name\">y", StringComparison.Ordinal);
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard);

        await viewer.SaveCommand.ExecuteAsync(null);
        viewer.IsModified.Should().BeFalse("the save ended with Saved");

        _dialogs.CommitPrompts.Should().ContainSingle("the question is about the edits of the tuning resource");
        Text(await EntryBytesAsync(_package, AsmKey)).Should().Contain("<State name=\"Greet\"");
        Text(await EntryBytesAsync(_package, TuningKey)).Should().Contain("<T>Greet</T>");
        vm.SelectedResource!.Key.Should().Be(TuningKey);
        vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>()
            .Which.Text.Should().Contain("<T>Greet</T>").And.Contain("actor_name\">x");
        vm.IsResourceDirty.Should().BeFalse();
    }

    [Fact]
    public async Task Save_WhenATuningEntryWasDeletedAfterOpen_WritesNothing_AlsoWithOverwrite()
    {
        var vm = await OpenAsync();
        var (viewer, dialogs) = await OpenEditorAsync(vm);
        await RenameWaveAsync(viewer, dialogs);
        var machine = await EntryBytesAsync(_package, AsmKey);
        var tuning = await EntryBytesAsync(_package, TuningKey);
        // Its bytes stay: only the mark changes, and the next save of the package drops it.
        var tuningEntry = _package.Find(TuningKey)!;
        _package.DeleteResource(tuningEntry);
        dialogs.Answers.Enqueue(AsmConflictAnswer.Overwrite);

        await viewer.SaveCommand.ExecuteAsync(null);
        viewer.IsModified.Should().BeTrue("the edits stay");

        dialogs.Asked.Should().EndWith("conflict");
        viewer.StatusText.Should().Be("Not saved.");
        (await EntryBytesAsync(_package, AsmKey)).Should().Equal(machine);
        (await _package.GetResourceDataAsync(tuningEntry)).ToArray().Should().Equal(tuning);
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task Save_WhenTheEntryChangedOutside_IsChangedOutside_AndOverwriteWritesIt()
    {
        var vm = await OpenAsync();
        var (viewer, dialogs) = await OpenEditorAsync(vm);
        await AddConnectionAsync(viewer, dialogs);
        var bend = Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine.Replace("\"Bow\"", "\"Bend\"", StringComparison.Ordinal));
        _package.ReplaceResource(_package.Find(AsmKey)!, bend);
        dialogs.Answers.Enqueue(AsmConflictAnswer.Overwrite);

        await viewer.SaveCommand.ExecuteAsync(null);
        viewer.IsModified.Should().BeFalse("the save ended with Saved");

        dialogs.Asked.Should().Equal("Connect to…", "conflict");
        Text(await EntryBytesAsync(_package, AsmKey)).Should().Contain("<Connection from=\"Bow\" to=\"Wave\" />")
            .And.NotContain("Bend");

        // The next save compares with the bytes that this save wrote: no question.
        viewer.SelectStateCommand.Execute("Wave");
        dialogs.Answers.Enqueue("exit");
        await viewer.AddConnectionCommand.ExecuteAsync(null);
        viewer.IsModified.Should().BeTrue();
        await viewer.SaveCommand.ExecuteAsync(null);
        viewer.IsModified.Should().BeFalse("the save ended with Saved");
        dialogs.Asked.Should().Equal("Connect to…", "conflict", "Connect to…");
    }

    [Fact]
    public async Task Save_AfterThePackageWasClosed_IsPackageGone()
    {
        var vm = await OpenAsync();
        var (viewer, dialogs) = await OpenEditorAsync(vm);
        await AddConnectionAsync(viewer, dialogs);

        // Cancel at the question of the editor stops the close of the package.
        dialogs.Answers.Enqueue(AsmCloseAnswer.Cancel);
        await vm.ClosePackageCommand.ExecuteAsync(null);
        vm.HasOpenPackage.Should().BeTrue();

        dialogs.Answers.Enqueue(AsmCloseAnswer.Discard);
        await vm.ClosePackageCommand.ExecuteAsync(null);
        vm.HasOpenPackage.Should().BeFalse();
        dialogs.Asked.Should().EndWith(["close", "close"]);
        vm.OpenAsmEditors.Should().Equal(viewer);

        await viewer.SaveCommand.ExecuteAsync(null);
        viewer.IsModified.Should().BeTrue("the edits stay");
        dialogs.Messages.Should().EndWith(AsmViewerViewModel.PackageGoneText);
    }

    [Fact]
    public async Task SaveAsOverride_WritesANewPackage_WithTheDocumentAndTheChangedTuning()
    {
        var vm = await OpenAsync();
        var (viewer, dialogs) = await OpenEditorAsync(vm);
        await RenameWaveAsync(viewer, dialogs);
        var machine = await EntryBytesAsync(_package, AsmKey);
        string target = Path.Combine(_temp, "out", "override.package");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        dialogs.Answers.Enqueue(target);

        await viewer.SaveAsOverrideCommand.ExecuteAsync(null);
        viewer.IsModified.Should().BeFalse("the save ended with Saved");

        await using (var written = await DbpfPackage.OpenAsync(target))
        {
            written.Resources.Select(r => r.Key).Should().BeEquivalentTo([AsmKey, TuningKey]);
            Text(await EntryBytesAsync(written, AsmKey)).Should().Contain("<State name=\"Greet\"");
            Text(await EntryBytesAsync(written, TuningKey)).Should().Contain("<T>Greet</T>");
        }
        (await EntryBytesAsync(_package, AsmKey)).Should().Equal(machine);
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task ASecondSaveAsOverride_DoesNotAskAboutTheResourcesThatThisWindowWroteThere_ButAsksAboutAnother()
    {
        // The chosen file holds the tuning resource already, from another tool.
        string target = Path.Combine(_temp, "out", "override.package");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await using (var other = DbpfPackage.CreateNew())
        {
            other.AddResource(TuningKey, Encoding.UTF8.GetBytes(Tuning));
            await other.SaveAsAsync(target);
        }
        var vm = await OpenAsync();
        var (viewer, dialogs) = await OpenEditorAsync(vm);

        // The first save writes the state machine only, which the file does not hold: no question.
        await AddConnectionAsync(viewer, dialogs);
        dialogs.Answers.Enqueue(target);
        await viewer.SaveAsOverrideCommand.ExecuteAsync(null);
        dialogs.Asked.Should().Equal("Connect to…", "override package");
        viewer.IsModified.Should().BeFalse();

        // The second one goes to the remembered file without a question about the state machine, which this window
        // wrote there, but asks about the tuning resource, which it did not write.
        await RenameWaveAsync(viewer, dialogs);
        dialogs.Answers.Enqueue(true);
        await viewer.SaveAsOverrideCommand.ExecuteAsync(null);
        dialogs.Asked[^1].Should().Contain($"{TuningKey.ResourceType:X8}:{TuningKey.ResourceGroup:X8}:{TuningKey.Instance:X16}")
            .And.NotContain($"{AsmKey.Instance:X16}");
        viewer.IsModified.Should().BeFalse();

        // The third one asks nothing: this window wrote both.
        int asked = dialogs.Asked.Count;
        dialogs.Answers.Enqueue("Hello");
        await viewer.RenameStateCommand.ExecuteAsync("Greet");
        await viewer.SaveAsOverrideCommand.ExecuteAsync(null);
        dialogs.Asked.Should().HaveCount(asked + 1, "only the rename asked");
        viewer.IsModified.Should().BeFalse();
        await using var written = await DbpfPackage.OpenAsync(target);
        Text(await EntryBytesAsync(written, TuningKey)).Should().Contain("<T>Hello</T>");
    }

    [Fact]
    public async Task SaveAsOverride_IntoAFileThatIsNotAPackage_SaysSo_AndKeepsTheEdits()
    {
        string notes = Path.Combine(_temp, "notes.package");
        Directory.CreateDirectory(_temp);
        await File.WriteAllTextAsync(notes, "These are notes, not a package.");
        var vm = await OpenAsync();
        var (viewer, dialogs) = await OpenEditorAsync(vm);
        await AddConnectionAsync(viewer, dialogs);
        dialogs.Answers.Enqueue(notes);

        await viewer.SaveAsOverrideCommand.ExecuteAsync(null);

        dialogs.Messages.Should().Equal("This file is not a package. Choose another file.");
        viewer.IsModified.Should().BeTrue();
        (await File.ReadAllTextAsync(notes)).Should().Be("These are notes, not a package.");
    }

    [Fact]
    public async Task SaveAsOverride_IntoTheFileOfTheOpenPackage_DoesTheNormalSave()
    {
        string path = Path.Combine(_temp, "mods", "mine.package");
        var vm = await OpenAsync(path);
        var onDisk = await ReadOpenFileAsync(path);
        var (viewer, dialogs) = await OpenEditorAsync(vm);
        await AddConnectionAsync(viewer, dialogs);
        dialogs.Answers.Enqueue(path);
        string before = viewer.StatusText;
        List<string> texts = [];
        viewer.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(viewer.StatusText)) texts.Add(viewer.StatusText);
        };
        string? whileMessage = null;
        dialogs.WhileShown = _ => whileMessage = viewer.StatusText;

        await viewer.SaveAsOverrideCommand.ExecuteAsync(null);
        viewer.IsModified.Should().BeFalse("the save ended with Saved");

        dialogs.Messages.Should().ContainSingle().Which.Should().Contain("open in the main window");
        viewer.StatusText.Should().Be("Saved.", "it was the normal save, not an override");
        whileMessage.Should().Be(before, "no file is checked or written while the message is open");
        texts.Should().NotContain(AsmViewerViewModel.SavingOverrideText(path), "no override package is written");
        texts.Should().Equal(AsmViewerViewModel.CheckingOverrideText(path), before, "Saved.");
        Text(await EntryBytesAsync(_package, AsmKey)).Should().Contain("<Connection from=\"Bow\" to=\"Wave\" />");
        vm.IsPackageDirty.Should().BeTrue();
        (await ReadOpenFileAsync(path)).Should().Equal(onDisk, "the main window writes the file when the user saves");

        // The open package is not remembered as an override package: the next "Save as override" asks for a file.
        viewer.SelectStateCommand.Execute("Wave");
        dialogs.Answers.Enqueue("exit");
        await viewer.AddConnectionCommand.ExecuteAsync(null);
        dialogs.Answers.Enqueue(null);
        await viewer.SaveAsOverrideCommand.ExecuteAsync(null);
        dialogs.Asked.Should().EndWith("override package");
        viewer.IsModified.Should().BeTrue();
    }

    [Fact]
    public async Task SaveAsOverride_TheCheckWhetherTheFileIsTheOpenPackageBlocks_TheUiThreadIsFree()
    {
        // GitHub issue 316: the check reads the link target of each part of both paths, and on a share that does not
        // answer that blocks. It runs off the UI thread.
        using var ui = new SingleThreadSynchronizationContext();
        string path = Path.Combine(_temp, "mods", "mine.package");
        string target = Path.Combine(_temp, "out", "override.package");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var (vm, viewer) = await WithinAsync(ui.RunAsync(async () =>
        {
            var vm = await OpenAsync(path);
            var (viewer, dialogs) = await OpenEditorAsync(vm);
            await AddConnectionAsync(viewer, dialogs);
            dialogs.Answers.Enqueue(target);
            return (vm, viewer);
        }), "the editor opens");
        using var gate = new CallGate(AsmEditorViewModelTests.Timeout);
        vm.BeforeOverrideCheckForTesting = p =>
        {
            if (p == target) gate.Block();
        };

        var run = ui.RunAsync(() => viewer.SaveAsOverrideCommand.ExecuteAsync(null));
        try
        {
            await gate.WaitEnteredAsync("the save checks the chosen file");
            var ranOnUi = false;
            await WithinAsync(ui.RunAsync(() =>
            {
                ranOnUi = ui.IsCurrent;
                viewer.IsSaving.Should().BeTrue();
                viewer.StatusText.Should().Be(AsmViewerViewModel.CheckingOverrideText(target));
                viewer.StatusText.Should().Be("Checking override.package...", "the editor says what it waits for");
                return Task.CompletedTask;
            }), "the UI thread runs while the check blocks");
            ranOnUi.Should().BeTrue();
            gate.Thread.Should().NotBe(ui.ThreadId, "the check must not run on the UI thread");
        }
        finally
        {
            gate.Release();
        }
        await WithinAsync(run, "the save ends after the check");

        viewer.IsModified.Should().BeFalse("the save ended with Saved");
        viewer.StatusText.Should().Be("Saved as an override in override.package.");
        await using var written = await DbpfPackage.OpenAsync(target);
        written.Resources.Select(r => r.Key).Should().Contain(AsmKey);
    }

    [Fact]
    public async Task SaveAsOverride_TheWriteBlocks_TheUiThreadIsFree_AndTheStatusLineNamesTheFile()
    {
        using var ui = new SingleThreadSynchronizationContext();
        string target = Path.Combine(_temp, "out", "override.package");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var (vm, viewer) = await WithinAsync(ui.RunAsync(async () =>
        {
            var vm = await OpenAsync();
            var (viewer, dialogs) = await OpenEditorAsync(vm);
            await AddConnectionAsync(viewer, dialogs);
            dialogs.Answers.Enqueue(target);
            return (vm, viewer);
        }), "the editor opens");
        using var gate = new CallGate(AsmEditorViewModelTests.Timeout);
        vm.BeforeOverrideWriteForTesting = p =>
        {
            if (p == target) gate.Block();
        };

        var run = ui.RunAsync(() => viewer.SaveAsOverrideCommand.ExecuteAsync(null));
        try
        {
            await gate.WaitEnteredAsync("the save writes the override package");
            var ranOnUi = false;
            await WithinAsync(ui.RunAsync(() =>
            {
                ranOnUi = ui.IsCurrent;
                viewer.IsSaving.Should().BeTrue();
                viewer.StatusText.Should().Be(AsmViewerViewModel.SavingOverrideText(target));
                viewer.StatusText.Should().Be("Saving override.package...", "the editor says what it waits for");
                return Task.CompletedTask;
            }), "the UI thread runs while the write blocks");
            ranOnUi.Should().BeTrue();
            gate.Thread.Should().NotBe(ui.ThreadId, "the write must not run on the UI thread");
        }
        finally
        {
            gate.Release();
        }
        await WithinAsync(run, "the save ends after the write");

        viewer.IsModified.Should().BeFalse();
        viewer.StatusText.Should().Be("Saved as an override in override.package.");
        await using var written = await DbpfPackage.OpenAsync(target);
        written.Resources.Select(r => r.Key).Should().Contain(AsmKey);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveAsOverride_TheReplaceQuestion_ShowsNoSavingText_AndTheWriteShowsItAgainAfterAYes(bool replace)
    {
        // The writer asks from its thread before it replaces a resource that the file holds. While the question is
        // open, the status line does not say that the file is written.
        using var ui = new SingleThreadSynchronizationContext();
        string target = Path.Combine(_temp, "out", "override.package");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await using (var other = DbpfPackage.CreateNew())
        {
            other.AddResource(AsmKey, Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine));
            await other.SaveAsAsync(target);
        }
        List<string> texts = [];
        string? whileAsked = null;
        string before = "";
        var viewer = await WithinAsync(ui.RunAsync(async () =>
        {
            var vm = await OpenAsync();
            var (viewer, dialogs) = await OpenEditorAsync(vm);
            await AddConnectionAsync(viewer, dialogs);
            dialogs.Answers.Enqueue(target);
            dialogs.Answers.Enqueue(replace);
            dialogs.WhileShown = _ => whileAsked = viewer.StatusText;
            before = viewer.StatusText;
            viewer.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(viewer.StatusText)) texts.Add(viewer.StatusText);
            };
            return viewer;
        }), "the editor opens");

        await WithinAsync(ui.RunAsync(() => viewer.SaveAsOverrideCommand.ExecuteAsync(null)), "the save ends");

        whileAsked.Should().Be(before, "the question is open, and no file is written");
        string saving = AsmViewerViewModel.SavingOverrideText(target);
        string checking = AsmViewerViewModel.CheckingOverrideText(target);
        if (replace)
        {
            texts.Should().Equal(checking, saving, before, saving, "Saved as an override in override.package.");
            viewer.IsModified.Should().BeFalse();
        }
        else
        {
            texts.Should().Equal(checking, saving, before, "Not saved.");
            viewer.IsModified.Should().BeTrue("the edits stay after No");
        }
    }

    /// <summary>Awaits <paramref name="task"/>; fails the test with <paramref name="what"/> after the timeout.</summary>
    private static async Task WithinAsync(Task task, string what)
    {
        if (await Task.WhenAny(task, Task.Delay(AsmEditorViewModelTests.Timeout)) != task)
            Assert.Fail($"Timed out waiting until {what}.");
        await task;
    }

    private static async Task<T> WithinAsync<T>(Task<T> task, string what)
    {
        await WithinAsync((Task)task, what);
        return await task;
    }

    [Fact]
    public async Task ABinaryStateMachine_IsSavedAsXml()
    {
        var vm = await OpenAsync(machine: PackedXmlFixture.Encode(AsmViewerViewModelTests.Machine));
        AsmDocument.DetectForm(await EntryBytesAsync(_package, AsmKey)).Should().Be(AsmForm.BinaryData);
        var (viewer, dialogs) = await OpenEditorAsync(vm);
        // Issue #264: the bytes are not text, so the main window shows them as hex, and the window reads the entry.
        vm.CurrentEditorViewModel.Should().BeOfType<HexViewerViewModel>();
        viewer.IsEditable.Should().BeTrue();
        await AddConnectionAsync(viewer, dialogs);

        await viewer.SaveCommand.ExecuteAsync(null);
        viewer.IsModified.Should().BeFalse("the save ended with Saved");

        var saved = await EntryBytesAsync(_package, AsmKey);
        AsmDocument.DetectForm(saved).Should().Be(AsmForm.Xml);
        Text(saved).Should().Contain("<Connection from=\"Bow\" to=\"Wave\" />");
    }

    [Fact]
    public async Task APackageBelowAGameLayout_GetsTheGameKind_AndSaveGoesToAnOverride()
    {
        string game = Path.Combine(_temp, "game");
        Directory.CreateDirectory(Path.Combine(game, "Data", "Client"));
        await File.WriteAllBytesAsync(Path.Combine(game, "Data", "Client", "ClientFullBuild0.package"), []);
        string path = Path.Combine(game, "Delta", "mine.package");
        var vm = await OpenAsync(path);
        var onDisk = await ReadOpenFileAsync(path);
        var (viewer, dialogs) = await OpenEditorAsync(vm);

        viewer.IsGamePackage.Should().BeTrue();
        viewer.SaveText.Should().Be("Save as override");
        // The target itself refuses a write into a game package, and keeps the edits.
        (await viewer.SaveTargetForTesting!.SaveAsync(Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine), [], overwrite: true))
            .Should().Be(AsmSaveResult.Cancelled);
        vm.StatusMessage.Should().StartWith("State machine not saved: a game package is never changed.");
        vm.IsPackageDirty.Should().BeFalse();
        viewer.Problems.Should().NotContain(p => p.Rule == "ASM071" || p.Rule == "ASM072");
        (await viewer.PackageClipNames!()).Should().BeEmpty("the window does not read a game package");
        await AddConnectionAsync(viewer, dialogs);
        string target = Path.Combine(_temp, "out", "override.package");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        dialogs.Answers.Enqueue(target);

        await viewer.SaveCommand.ExecuteAsync(null);
        viewer.IsModified.Should().BeFalse("the save ended with Saved");

        await using (var written = await DbpfPackage.OpenAsync(target))
        {
            written.Resources.Select(r => r.Key).Should().Equal(AsmKey);
            Text(await EntryBytesAsync(written, AsmKey)).Should().Contain("<Connection from=\"Bow\" to=\"Wave\" />");
        }
        vm.IsPackageDirty.Should().BeFalse();
        (await EntryBytesAsync(_package, AsmKey)).Should().Equal(Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine));
        (await ReadOpenFileAsync(path)).Should().Equal(onDisk);
    }

    [Fact]
    public async Task ClosingTheApplication_AsksEachModifiedEditor_AndCancelStopsIt()
    {
        _package.AddResource(OtherAsmKey, Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine));
        var vm = await OpenAsync();
        var (first, firstDialogs) = await OpenEditorAsync(vm);
        var (second, secondDialogs) = await OpenEditorAsync(vm, OtherAsmKey);
        await AddConnectionAsync(first, firstDialogs);
        await AddConnectionAsync(second, secondDialogs);

        // In the order in which they were opened; Cancel stops the close before the next one is asked.
        firstDialogs.Answers.Enqueue(AsmCloseAnswer.Cancel);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        firstDialogs.Asked.Should().EndWith("close");
        secondDialogs.Asked.Should().NotContain("close");

        secondDialogs.Answers.Enqueue(AsmCloseAnswer.Cancel);
        firstDialogs.Answers.Enqueue(AsmCloseAnswer.Discard);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        secondDialogs.Asked.Should().EndWith("close");

        // Save writes into the package, and the close of the package then asks to save it.
        firstDialogs.Answers.Enqueue(AsmCloseAnswer.Discard);
        secondDialogs.Answers.Enqueue(AsmCloseAnswer.Save);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        (await vm.PrepareWindowCloseAsync()).Should().BeTrue();
        Text(await EntryBytesAsync(_package, OtherAsmKey)).Should().Contain("<Connection from=\"Bow\" to=\"Wave\" />");
        _dialogs.SavePromptCount.Should().Be(1);
    }

    [Fact]
    public async Task ClosingTheApplication_HoldsAnEditorFromItsAnswer_WhileTheNextEditorIsAsked()
    {
        _package.AddResource(OtherAsmKey, Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine));
        var vm = await OpenAsync();
        var (first, firstDialogs) = await OpenEditorAsync(vm);
        var (second, secondDialogs) = await OpenEditorAsync(vm, OtherAsmKey);
        await AddConnectionAsync(first, firstDialogs);
        await AddConnectionAsync(second, secondDialogs);

        // The first editor answers Save. While the second one is asked, an edit of the first one is refused: no
        // question would cover it. The second one is not held before its own answer, and Cancel releases the first.
        firstDialogs.Answers.Enqueue(AsmCloseAnswer.Save);
        secondDialogs.Answers.Enqueue(AsmCloseAnswer.Cancel);
        secondDialogs.WhileCloseIsAsked = async () =>
        {
            first.EditsHeld.Should().BeTrue();
            second.EditsHeld.Should().BeFalse();
            await TryRenameBowAsync(first, firstDialogs);
        };

        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();

        first.Nodes.Select(n => n.Name).Should().NotContain("Bend");
        first.IsModified.Should().BeFalse("the save of the first editor covered each of its edits");
        first.EditsHeld.Should().BeFalse();
        second.EditsHeld.Should().BeFalse();
    }

    [Fact]
    public async Task ClosingTheApplication_WaitsForAnEditorThatSaves_AlsoWithNoUnsavedMark()
    {
        var vm = await OpenAsync();
        var (viewer, dialogs) = await OpenEditorAsync(vm);
        await AddConnectionAsync(viewer, dialogs);
        string target = Path.Combine(_temp, "out", "override.package");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        dialogs.Answers.Enqueue(target);
        await viewer.SaveAsOverrideCommand.ExecuteAsync(null);
        viewer.IsModified.Should().BeFalse("the override holds the edits");

        // Another tool changed the resource, so the Save into the open package asks, and stays open at its question.
        _package.ReplaceResource(_package.Find(AsmKey)!, Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine + "\n"));
        var question = new TaskCompletionSource();
        dialogs.WhileConflictIsAsked = () => question.Task;
        dialogs.Answers.Enqueue(AsmConflictAnswer.Cancel);
        var save = viewer.SaveCommand.ExecuteAsync(null);
        viewer.IsSaving.Should().BeTrue();
        viewer.IsModified.Should().BeFalse();

        // The close waits for that save, and does not hold the editor while it saves.
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        var close = vm.PrepareWindowCloseAsync();
        close.IsCompleted.Should().BeFalse("the save of the editor still runs");
        viewer.EditsHeld.Should().BeFalse();

        question.SetResult();
        await save.WaitAsync(TimeSpan.FromSeconds(30)); // A save or a close that never ends must not hang the run.
        (await close.WaitAsync(TimeSpan.FromSeconds(30))).Should().BeTrue();
        viewer.IsSaving.Should().BeFalse();
        viewer.EditsHeld.Should().BeTrue();
        dialogs.Asked.Should().NotContain("close", "the editor has no unsaved mark");
    }

    /// <summary>Tries a rename of Bow to Bend: refused while the edits are held.</summary>
    private static async Task TryRenameBowAsync(AsmViewerViewModel viewer, FakeDialogs dialogs)
    {
        // A held editor refuses before it asks for the name, so it gets no answer: one that is left would be taken
        // for the answer to a later question.
        int asked = dialogs.Asked.Count;
        bool refused = viewer.EditsHeld || viewer.IsSaving;
        if (!refused)
            dialogs.Answers.Enqueue("Bend");
        await viewer.RenameStateCommand.ExecuteAsync("Bow");
        if (refused)
            dialogs.Asked.Should().HaveCount(asked, "a refused edit asks nothing");
    }

    [Fact]
    public async Task ClosingThePackage_HoldsTheEditorsAfterTheirAnswer_AndAStoppedCloseReleasesThem()
    {
        var vm = await OpenAsync();
        var (viewer, dialogs) = await OpenEditorAsync(vm);
        await AddConnectionAsync(viewer, dialogs);
        await viewer.SaveCommand.ExecuteAsync(null);
        vm.IsPackageDirty.Should().BeTrue();
        viewer.SelectStateCommand.Execute("Wave");
        dialogs.Answers.Enqueue("exit");
        await viewer.AddConnectionCommand.ExecuteAsync(null);
        var text = Text(await EntryBytesAsync(_package, AsmKey));

        // The editor answers Discard; while the save prompt of the close is open, its edits wait.
        dialogs.Answers.Enqueue(AsmCloseAnswer.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);
        _dialogs.WhileSavePromptIsShown = async () =>
        {
            viewer.EditsHeld.Should().BeTrue();
            await TryRenameBowAsync(viewer, dialogs);
            viewer.UndoCommand.Execute(null);
            await viewer.SaveCommand.ExecuteAsync(null);
        };

        await vm.ClosePackageCommand.ExecuteAsync(null);

        vm.HasOpenPackage.Should().BeTrue();
        viewer.Nodes.Select(n => n.Name).Should().NotContain("Bend");
        viewer.Connections.Should().Contain(c => c.From == "Wave" && c.To == "exit", "the undo was refused");
        viewer.StatusText.Should().Be(MainWindowViewModel.PackageClosingText);
        Text(await EntryBytesAsync(_package, AsmKey)).Should().Be(text, "the save was refused");

        // The close stopped: the editor is usable again.
        viewer.EditsHeld.Should().BeFalse();
        await TryRenameBowAsync(viewer, dialogs);
        viewer.Nodes.Select(n => n.Name).Should().Contain("Bend");
    }

    [Fact]
    public async Task ClosingTheApplication_HoldsTheEditorsAfterTheirAnswer_UntilTheEnd()
    {
        var vm = await OpenAsync();
        var (viewer, dialogs) = await OpenEditorAsync(vm);
        await AddConnectionAsync(viewer, dialogs);
        await viewer.SaveCommand.ExecuteAsync(null);
        viewer.SelectStateCommand.Execute("Wave");
        dialogs.Answers.Enqueue("exit");
        await viewer.AddConnectionCommand.ExecuteAsync(null);

        // A close that stops at the save prompt: the edit tried during it is refused, and the editor is usable after.
        dialogs.Answers.Enqueue(AsmCloseAnswer.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);
        _dialogs.WhileSavePromptIsShown = () => TryRenameBowAsync(viewer, dialogs);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        viewer.Nodes.Select(n => n.Name).Should().NotContain("Bend");
        viewer.EditsHeld.Should().BeFalse();

        // A close that goes on: an edit tried while the settings are saved is refused, and the editor stays held.
        dialogs.Answers.Enqueue(AsmCloseAnswer.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        vm.SaveSettingsAsync = () => TryRenameBowAsync(viewer, dialogs);
        (await vm.PrepareWindowCloseAsync()).Should().BeTrue();
        viewer.Nodes.Select(n => n.Name).Should().NotContain("Bend");
        viewer.StatusText.Should().Be(MainWindowViewModel.ApplicationClosingText);
        viewer.EditsHeld.Should().BeTrue();
    }

    [Fact]
    public async Task APackageCloseDuringAWindowClose_GivesBackOnlyItsOwnHold()
    {
        var vm = await OpenAsync();
        var (viewer, dialogs) = await OpenEditorAsync(vm);
        await AddConnectionAsync(viewer, dialogs);

        // The window close holds the editor and saves the settings; a package close runs then, holds the editor too,
        // and ends.
        dialogs.Answers.Enqueue(AsmCloseAnswer.Discard);
        dialogs.Answers.Enqueue(AsmCloseAnswer.Discard);
        vm.SaveSettingsAsync = async () =>
        {
            await vm.ClosePackageCommand.ExecuteAsync(null);
            vm.HasOpenPackage.Should().BeFalse();
            await TryRenameBowAsync(viewer, dialogs);
        };

        (await vm.PrepareWindowCloseAsync()).Should().BeTrue();

        dialogs.Asked.Should().EndWith(["close", "close"], "the refused rename asked nothing");
        viewer.Nodes.Select(n => n.Name).Should().NotContain("Bend", "the hold of the window close is still in force");
        viewer.StatusText.Should().Be(MainWindowViewModel.ApplicationClosingText);
        viewer.EditsHeld.Should().BeTrue();
    }

    [Fact]
    public async Task AWindowCloseThatStopsDuringAPackageClose_GivesBackOnlyItsOwnHold()
    {
        var vm = await OpenAsync();
        var (viewer, dialogs) = await OpenEditorAsync(vm);
        await AddConnectionAsync(viewer, dialogs);
        await viewer.SaveCommand.ExecuteAsync(null);
        vm.IsPackageDirty.Should().BeTrue();
        viewer.SelectStateCommand.Execute("Wave");
        dialogs.Answers.Enqueue("exit");
        await viewer.AddConnectionCommand.ExecuteAsync(null);

        // The package close holds the editor and shows its save prompt; a window close runs then, holds the editor
        // too, and stops at its own save prompt.
        dialogs.Answers.Enqueue(AsmCloseAnswer.Discard);
        dialogs.Answers.Enqueue(AsmCloseAnswer.Discard);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);
        _dialogs.SaveAnswers.Enqueue(SavePromptResult.Cancel);
        _dialogs.WhileSavePromptIsShown = async () =>
        {
            (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
            await TryRenameBowAsync(viewer, dialogs);
            viewer.Nodes.Select(n => n.Name).Should().NotContain("Bend", "the hold of the package close is still in force");
            viewer.StatusText.Should().Be(MainWindowViewModel.PackageClosingText);
        };

        await vm.ClosePackageCommand.ExecuteAsync(null);

        _dialogs.SavePromptCount.Should().Be(2);
        vm.HasOpenPackage.Should().BeTrue();
        viewer.EditsHeld.Should().BeFalse("both closes stopped");
        await TryRenameBowAsync(viewer, dialogs);
        viewer.Nodes.Select(n => n.Name).Should().Contain("Bend");
    }
}
