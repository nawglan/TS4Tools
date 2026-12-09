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

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the State Machine Viewer command of the main window: when it applies, which bytes it shows, the clip
/// check of the package and of the game, and that it changes nothing.
/// </summary>
public sealed class AsmViewerCommandTests : IAsyncDisposable
{
    private static readonly ResourceKey AsmKey = new(AsmDocument.TypeId, 0, AsmDocument.InstanceOf("Test_Wave"));
    private static readonly ResourceKey ClipKey = new(AsmDocument.ClipTypeId, 0, AsmDocument.InstanceOf("c_wave_x"));
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 0x3333);

    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly List<AsmViewerViewModel> _opened = [];
    private readonly DbpfPackage _package = DbpfPackage.CreateNew();
    private MainWindowViewModel? _vm;

    public async ValueTask DisposeAsync()
    {
        if (_vm != null) await _vm.DisposeAsync();
    }

    private async Task<MainWindowViewModel> OpenAsync(Func<Task<AsmGameScan>>? gameClips = null)
    {
        _package.AddResource(AsmKey, Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine));
        _package.AddResource(ClipKey, new byte[] { 1, 2, 3 });
        _package.AddResource(TextKey, Encoding.UTF8.GetBytes("<I n=\"x\"/>"));
        _vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), model => new Border { DataContext = model })
        {
            ResourceOpsDialogs = _ops,
            AsmViewerOpener = viewModel =>
            {
                _opened.Add(viewModel);
                return true;
            },
            // The default is a game that has none of the clips of the fixture.
            AsmGameClipsSource = gameClips ?? (() => Task.FromResult(
                AsmGameScan.Found(new Dictionary<ulong, string> { [AsmDocument.InstanceOf("some_game_clip_x")] = "Data" }))),
        };
        await _vm.AttachPackageAsync(_package, "");
        return _vm;
    }

    private static async Task SelectAsync(MainWindowViewModel vm, ResourceKey key)
    {
        vm.SelectedResource = vm.Resources.First(r => r.Key == key);
        await vm.PendingSelectionTask;
    }

    private async Task<byte[]> EntryBytesAsync(ResourceKey key) =>
        (await _package.GetResourceDataAsync(_package.Find(key)!)).ToArray();

    [Fact]
    public async Task CanOpenAsmViewer_IsTrueOnlyForAStateMachine()
    {
        var vm = await OpenAsync();

        await SelectAsync(vm, AsmKey);
        vm.CanOpenAsmViewer.Should().BeTrue();
        vm.HasViewerTools.Should().BeTrue("the command is in the Viewer Tools menu");

        await SelectAsync(vm, TextKey);
        vm.CanOpenAsmViewer.Should().BeFalse();
    }

    [Fact]
    public async Task OpenAsmViewer_ShowsTheStateMachine()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, AsmKey);

        await vm.OpenAsmViewerCommand.ExecuteAsync(null);

        var viewer = _opened.Should().ContainSingle().Subject;
        viewer.Nodes.Select(n => n.Name).Should().Equal("entry", "Wave", "Bow", "exit");
        viewer.Title.Should().Be($"State machine: Test_Wave  ({vm.SelectedResource!.DisplayKey})");
        viewer.Problems.Should().NotContain(p => p.Rule == "ASM060", "the instance is the hash of the name");
    }

    [Fact]
    public async Task OpenAsmViewer_PassesTheInstanceOfTheKey_SoThatAnInstanceThatIsNotTheHashOfTheNameIsANote()
    {
        var otherKey = new ResourceKey(AsmDocument.TypeId, 0, 0x1234_5678UL);
        otherKey.Instance.Should().NotBe(AsmDocument.InstanceOf("Test_Wave"));
        _package.AddResource(otherKey, Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine));
        var vm = await OpenAsync();
        await SelectAsync(vm, otherKey);

        await vm.OpenAsmViewerCommand.ExecuteAsync(null);

        _opened.Should().ContainSingle().Which.Problems.Should().ContainSingle(p => p.Rule == "ASM060");
    }

    [Fact]
    public async Task OpenAsmViewer_UsesTextThatIsNotCommitted_AndDoesNotCommit()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, AsmKey);
        var stored = await EntryBytesAsync(AsmKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject;
        editor.Text = editor.Text.Replace("\"Bow\"", "\"Bend\"", StringComparison.Ordinal);
        var edited = editor.Text;
        var before = (vm.IsResourceDirty, vm.IsPackageDirty, editor.HasPendingEdits);
        before.HasPendingEdits.Should().BeTrue();

        await vm.OpenAsmViewerCommand.ExecuteAsync(null);

        _opened.Should().ContainSingle().Which.Nodes.Select(n => n.Name).Should().Contain("Bend").And.NotContain("Bow");
        (vm.IsResourceDirty, vm.IsPackageDirty, editor.HasPendingEdits).Should().Be(before);
        editor.Text.Should().Be(edited);
        (await EntryBytesAsync(AsmKey)).Should().Equal(stored);
    }

    [Fact]
    public async Task OpenAsmViewer_ChecksTheClipsOfThePackage_AndTakesTheGameClipsWhenTheScanEnds()
    {
        var scan = new TaskCompletionSource<AsmGameScan>(TaskCreationOptions.RunContinuationsAsynchronously);
        var vm = await OpenAsync(() => scan.Task);
        await SelectAsync(vm, AsmKey);

        await vm.OpenAsmViewerCommand.ExecuteAsync(null);

        var viewer = _opened.Should().ContainSingle().Subject;
        viewer.GameScanEnded.Should().BeFalse();
        viewer.Problems.Should().NotContain(p => p.Rule == "ASM041" && p.Message.Contains("c_wave_x", StringComparison.Ordinal));
        viewer.Problems.Should().Contain(p => p.Rule == "ASM041" && p.Message.Contains("a_wave_x", StringComparison.Ordinal),
            "the clip is not in the package, and the game is not checked yet");

        scan.SetResult(AsmGameScan.Found(
            new Dictionary<ulong, string> { [AsmDocument.InstanceOf("a_wave_x")] = "EP01" }, "/games/The Sims 4", 12, 1));
        await vm.AsmGameClipsTask;

        viewer.GameScanEnded.Should().BeTrue();
        viewer.ProblemsNote.Should().Be(
            "Clips are checked in this package and in the installed game. Game folder: /games/The Sims 4 (12 package files, 1 clip, 1 file not readable).");
        viewer.Problems.Should().NotContain(p => p.Message.Contains("a_wave_x", StringComparison.Ordinal), "the game has the clip");
    }

    [Fact]
    public async Task OpenAsmViewer_WhenTheScanThrows_TheNoteSaysThatTheScanFailed()
    {
        var scan = new TaskCompletionSource<AsmGameScan>(TaskCreationOptions.RunContinuationsAsynchronously);
        var vm = await OpenAsync(() => scan.Task);
        await SelectAsync(vm, AsmKey);
        await vm.OpenAsmViewerCommand.ExecuteAsync(null);

        scan.SetException(new IOException("disk gone"));
        await vm.AsmGameClipsTask;

        var viewer = _opened.Should().ContainSingle().Subject;
        viewer.GameScanEnded.Should().BeTrue();
        viewer.ProblemsNote.Should().Be(
            "The scan of the installed game failed (disk gone), so clips are checked in this package only. Make sure that the game folder is readable, then open the viewer again.");
    }

    [Fact]
    public async Task OpenAsmViewer_WithTextThatDoesNotParse_ShowsAnError_AndOpensNoWindow()
    {
        var vm = await OpenAsync();
        await SelectAsync(vm, AsmKey);
        var editor = vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Subject;
        editor.Text = "<ASM name=\"x\"><State";
        var before = (vm.IsResourceDirty, vm.IsPackageDirty);

        await vm.OpenAsmViewerCommand.ExecuteAsync(null);

        _opened.Should().BeEmpty();
        _ops.Messages.Should().ContainSingle().Which.Should().StartWith("The state machine cannot be shown:");
        (vm.IsResourceDirty, vm.IsPackageDirty).Should().Be(before);
    }
}
