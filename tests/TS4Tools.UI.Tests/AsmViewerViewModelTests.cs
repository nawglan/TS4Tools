using Avalonia.Media.Imaging;
using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Hashing;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for <see cref="AsmViewerViewModel"/>: the diagram nodes, the inspector of the selected state, the problems
/// and the clip check.
/// </summary>
public sealed class AsmViewerViewModelTests
{
    // The fixture of AsmSelectorTests (TS4Tools.Wrappers.Tests).
    internal const string Machine = """
        <?xml version="1.0" encoding="utf-8"?>
        <ASM name="Test_Wave">
          <Actor name="x" type="Sim" />
          <Parameter name="x:age" type="enum" labels="child,teen,adult" default="adult" />
          <Parameter name="x:mood" type="enum" labels="happy,sad" default="happy" />
          <State name="Wave" type="public" />
          <State name="Bow" type="public" />
          <Connection from="entry" to="Wave" />
          <Connection from="Wave" to="Bow" />
          <Connection from="Bow" to="exit" />
          <State name="Wave" type="public">
            <description />
            <ParameterSelector parameter="x:age" unique_id="3">
              <Choice value="child">
                <Controller target="x" controller="@ClipController(clip=c_wave_x, loop_count=#1)" unique_id="1">
                  <TransitionClassList>
                    <Transition transition_class_name="Default" />
                  </TransitionClassList>
                </Controller>
              </Choice>
              <Choice value="adult">
                <RandomSelector repeatweight="1" unique_id="4">
                  <Choice weight="1" avoidRepeat="False">
                    <Controller target="x" controller="@ClipController(clip=a_wave_x, loop_count=#1)" unique_id="2" />
                  </Choice>
                  <Choice weight="2" avoidRepeat="False">
                    <Reference target="1" />
                  </Choice>
                </RandomSelector>
              </Choice>
            </ParameterSelector>
          </State>
          <State name="Bow" type="public">
            <description />
            <Controller target="x" controller="@ClipController(clip=a_bow_x, loop_count=#1)" unique_id="5">
              <TransitionClassList>
                <Transition transition_class_name="Default" />
              </TransitionClassList>
            </Controller>
          </State>
        </ASM>
        """;

    private static ulong Id(string name) => FnvHash.Fnv64Lower(name);

    // By default, every clip of the fixture is in the package, so that the clip check adds no problem.
    private static readonly AsmClipIndex AllClips = new([Id("c_wave_x"), Id("a_wave_x"), Id("a_bow_x"), Id("a_bow2_x")], new Dictionary<ulong, string>());

    private static AsmViewerViewModel Open(string xml, IPreviewClipboard? clipboard = null, AsmClipIndex? clips = null, ulong? instance = null) =>
        new(AsmDocument.Parse(Encoding.UTF8.GetBytes(xml)), "02D5DF13:00000000:0123456789ABCDEF", clips ?? AllClips, instance, clipboard);

    /// <summary>An item and all items below it.</summary>
    private static IEnumerable<AsmTreeItemViewModel> Flatten(IEnumerable<AsmTreeItemViewModel> items) =>
        items.SelectMany(i => new[] { i }.Concat(Flatten(i.Children)));

    private sealed class FakeClipboard : IPreviewClipboard
    {
        public string? Text { get; private set; }

        public Task SetTextAsync(string text)
        {
            Text = text;
            return Task.CompletedTask;
        }

        public Task SetBitmapAsync(Bitmap bitmap) => throw new NotSupportedException();
    }

    [Fact]
    public void Nodes_AreEntryTheStatesAndExit_WithTheirClips()
    {
        var vm = Open(Machine);
        vm.Title.Should().Be("State machine: Test_Wave  (02D5DF13:00000000:0123456789ABCDEF)");
        vm.Nodes.Select(n => (n.Name, n.Kind)).Should().Equal(
            ("entry", AsmNodeKind.Entry), ("Wave", AsmNodeKind.State), ("Bow", AsmNodeKind.State), ("exit", AsmNodeKind.Exit));
        vm.Nodes[1].Lines.Should().Equal("Wave", "c_wave_x", "a_wave_x");
        vm.Connections.Select(c => (c.From, c.To)).Should().Equal(("entry", "Wave"), ("Wave", "Bow"), ("Bow", "exit"));
        vm.CanvasWidth.Should().BeGreaterThan(vm.Nodes[^1].X);
    }

    [Fact]
    public void SelectState_FillsTheInspector()
    {
        var vm = Open(Machine);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.SelectStateCommand.Execute("Wave");

        changed.Should().Contain([nameof(vm.SelectedNode), nameof(vm.StateHeader), nameof(vm.ActorsText),
            nameof(vm.ConnectionsFrom), nameof(vm.ConnectionsTo), nameof(vm.Tree)]);
        vm.SelectedNode!.Name.Should().Be("Wave");
        vm.Nodes.Single(n => n.IsSelected).Name.Should().Be("Wave");
        vm.StateHeader.Should().StartWith("State: Wave").And.Contain("type=public");
        vm.ActorsText.Should().Be("Actors: x");
        vm.ConnectionsFrom.Should().Equal("entry");
        vm.ConnectionsTo.Should().Equal("Bow");
        var selector = vm.Tree.Should().ContainSingle().Subject;
        selector.Text.Should().Be("ParameterSelector x:age  (id 3)");
        selector.Children.Select(c => c.Text).Should().Equal("child", "adult");
        var controller = selector.Children[0].Children.Single();
        controller.Text.Should().Be("x: clip c_wave_x");
        controller.SharedText.Should().Be("shared by 1");
        var random = selector.Children[1].Children.Single();
        random.Children.Select(c => c.Text).Should().Equal("weight 1", "weight 2");
        random.Children[1].Children.Single().Text.Should().Be("→ reference to 1 (controller, clip c_wave_x)");

        vm.SelectStateCommand.Execute(null);
        vm.SelectedNode.Should().BeNull();
        vm.Nodes.Should().OnlyContain(n => !n.IsSelected);
        vm.Tree.Should().BeEmpty();
    }

    [Fact]
    public void GoToReference_SelectsTheTarget_AlsoInAnotherState()
    {
        // 'Bow' gets a Reference to the RandomSelector of 'Wave'.
        var vm = Open(Machine.Replace("<State name=\"Bow\" type=\"public\">", "<State name=\"Bow\" type=\"public\"><Reference target=\"4\" />", StringComparison.Ordinal));
        vm.SelectStateCommand.Execute("Bow");
        var reference = vm.Tree.Single(i => i.Kind == AsmTreeItemKind.Reference);
        reference.Text.Should().Be("→ reference to 4 (RandomSelector)");

        vm.GoToReferenceCommand.Execute(reference);

        vm.SelectedNode!.Name.Should().Be("Wave");
        Flatten(vm.Tree).Single(i => i.IsSelected).Text.Should().Be("RandomSelector  (id 4)");
        Flatten(vm.Tree).Single(i => i.IsSelected).SharedText.Should().Be("shared by 1");
    }

    [Fact]
    public void AReferenceWithNoTarget_OrACycle_IsShownAsSuch()
    {
        var none = Open(Machine.Replace("<Reference target=\"1\" />", "<Reference target=\"99\" />", StringComparison.Ordinal));
        none.SelectStateCommand.Execute("Wave");
        var missing = Flatten(none.Tree).Single(i => i.Kind == AsmTreeItemKind.Reference);
        missing.Text.Should().Be("→ reference to 99 (target not found)");
        none.GoToReferenceCommand.Execute(missing);
        none.SelectedNode!.Name.Should().Be("Wave", "a click on a reference without a target does nothing");

        var cycle = Open(Machine.Replace("<Reference target=\"1\" />", "<Reference target=\"4\" />", StringComparison.Ordinal));
        cycle.SelectStateCommand.Execute("Wave");
        Flatten(cycle.Tree).Single(i => i.Kind == AsmTreeItemKind.Reference).Text.Should().Be("→ reference to 4 (RandomSelector)");
        Flatten(cycle.Tree).Single(i => i.Text.StartsWith("RandomSelector", StringComparison.Ordinal)).SharedText.Should().BeNull("a cycle is not sharing");
    }

    [Fact]
    public void Problems_MarkTheirStates_AndSelectThem()
    {
        // An undeclared parameter is an error (ASM031) in 'Wave'; a connection to a missing state is an error with no state.
        var vm = Open(Machine.Replace("parameter=\"x:age\"", "parameter=\"x:nope\"", StringComparison.Ordinal)
            .Replace("<Connection from=\"Bow\" to=\"exit\" />", "<Connection from=\"Bow\" to=\"Gone\" />", StringComparison.Ordinal));
        vm.Nodes.Single(n => n.Name == "Wave").Mark.Should().Be(AsmNodeMark.Error);
        vm.Nodes.Single(n => n.Name == "Bow").Mark.Should().Be(AsmNodeMark.None);
        vm.Nodes.Single(n => n.Name == "Gone").Kind.Should().Be(AsmNodeKind.NotDeclared);
        vm.ProblemsNote.Should().Be("Clips are checked in this package and in the installed game.");
        vm.GameScanEnded.Should().BeTrue("the index had the game at the start");
        var inState = vm.Problems.Single(p => p.Rule == "ASM031");
        inState.StateText.Should().Be("state Wave");

        vm.SelectProblemCommand.Execute(inState);
        vm.SelectedNode!.Name.Should().Be("Wave");
        vm.SelectProblemCommand.Execute(vm.Problems.Single(p => p.Rule == "ASM010"));
        vm.SelectedNode!.Name.Should().Be("Wave", "a problem without a state keeps the selection");
        vm.HasNoProblems.Should().BeFalse();

        // The fixture itself has no problem: every clip is in the package and no instance is given (no ASM060).
        var clean = Open(Machine);
        clean.Problems.Should().BeEmpty();
        clean.HasNoProblems.Should().BeTrue();
    }

    [Fact]
    public void ARepeatedConnection_IsOneLine()
    {
        var vm = Open(Machine.Replace("<Connection from=\"Wave\" to=\"Bow\" />", "<Connection from=\"Wave\" to=\"Bow\" /><Connection from=\"Wave\" to=\"Bow\" />", StringComparison.Ordinal));
        vm.Connections.Select(c => (c.From, c.To)).Should().Equal(("entry", "Wave"), ("Wave", "Bow"), ("Bow", "exit"));
    }

    [Fact]
    public void AWeightOutsideARandomSelector_IsAPlainChoice()
    {
        var vm = Open(Machine.Replace("<Choice value=\"child\">", "<Choice weight=\"3\">", StringComparison.Ordinal));
        vm.SelectStateCommand.Execute("Wave");
        vm.Tree.Single().Children.Select(c => c.Text).Should().Equal("choice", "adult");
    }

    [Fact]
    public void AStateMachineWithoutAState_ShowsEntryAndExit()
    {
        var vm = Open("<?xml version=\"1.0\" encoding=\"utf-8\"?><ASM name=\"Empty\"></ASM>");
        vm.Nodes.Select(n => n.Kind).Should().Equal(AsmNodeKind.Entry, AsmNodeKind.Exit);
        vm.Connections.Should().BeEmpty();
        vm.SelectStateCommand.Execute("entry");
        vm.StateHeader.Should().Be("entry");
        vm.Tree.Should().BeEmpty();
    }

    [Fact]
    public void AStateWithTwoBodies_IsOneNode_WithBothBodiesInTheTree()
    {
        var vm = Open(Machine.Replace("</ASM>", "<State name=\"Bow\" type=\"public\"><Controller target=\"x\" controller=\"@ClipController(clip=a_bow2_x)\" unique_id=\"8\" /></State></ASM>", StringComparison.Ordinal));
        vm.Nodes.Count(n => n.Name == "Bow").Should().Be(1);
        vm.SelectStateCommand.Execute("Bow");
        vm.Tree.Select(i => i.Text).Should().Equal("State body 1", "State body 2");
        vm.Tree[1].Children.Single().Text.Should().Be("x: clip a_bow2_x");
    }

    [Fact]
    public void AVeryLongName_IsCutInTheBox_AndFullInTheToolTip()
    {
        string name = new('n', 200);
        var vm = Open(Machine.Replace("\"Bow\"", $"\"{name}\"", StringComparison.Ordinal));
        var node = vm.Nodes.Single(n => n.Name == name);
        node.Lines[0].Should().HaveLength(AsmViewerViewModel.MaxLineLength).And.EndWith("…");
        node.Width.Should().BeLessThanOrEqualTo((40 * 7.5) + 24);
        node.ToolTip.Should().Contain(name);
    }

    [Fact]
    public void AControllerWithoutAClipName_ShowsItsExpression()
    {
        var vm = Open(Machine.Replace("@ClipController(clip=a_bow_x, loop_count=#1)", "@ClipController(clip={x:clipParam})", StringComparison.Ordinal));
        vm.SelectStateCommand.Execute("Bow");
        vm.Tree.Single().Text.Should().Be("x: @ClipController(clip={x:clipParam})");
    }

    [Fact]
    public async Task CopyMermaid_PutsTheGraphTextOnTheClipboard_AndZoomHasLimits()
    {
        var clipboard = new FakeClipboard();
        var vm = Open(Machine, clipboard);
        await vm.CopyMermaidCommand.ExecuteAsync(null);
        clipboard.Text.Should().Be(AsmGraph.ToMermaid(AsmDocument.Parse(Encoding.UTF8.GetBytes(Machine))));
        vm.StatusText.Should().Be("Copied the diagram as Mermaid text.");

        vm.ZoomInCommand.Execute(null);
        vm.Zoom.Should().Be(1.25);
        vm.ZoomResetCommand.Execute(null);
        vm.Zoom.Should().Be(1.0);
        for (int i = 0; i < 40; i++) vm.ZoomOutCommand.Execute(null);
        vm.Zoom.Should().Be(0.25);
    }

    [Fact]
    public void FitZoom_ShowsTheWholeDiagram_ButKeeps100PercentAndStopsAt50Percent()
    {
        var vm = Open(Machine);
        vm.FitZoom(vm.CanvasWidth * 2, vm.CanvasHeight * 2);
        vm.Zoom.Should().Be(1.0, "a diagram that fits at 100% keeps 100%");

        vm.FitZoom(vm.CanvasWidth * 0.8, vm.CanvasHeight * 2);
        vm.Zoom.Should().BeLessThanOrEqualTo(0.8).And.BeGreaterThan(0.75);

        vm.FitZoom(vm.CanvasWidth * 0.1, vm.CanvasHeight);
        vm.Zoom.Should().Be(AsmViewerViewModel.MinFitZoom, "a larger diagram scrolls");

        vm.FitZoom(0, 0);
        vm.Zoom.Should().Be(AsmViewerViewModel.MinFitZoom, "an empty viewport changes nothing");
    }

    [Fact]
    public void TheClipCheck_IsANoteUntilTheGameScanEnds_ThenAWarningOrNoProblem()
    {
        // The package holds c_wave_x only. a_wave_x is in the game (EP01). a_bow_x is nowhere.
        var vm = Open(Machine, clips: new AsmClipIndex([Id("c_wave_x")]));
        vm.GameScanEnded.Should().BeFalse();
        vm.ProblemsNote.Should().Be("Clips are checked in this package. The check of the installed game is running.");
        vm.Problems.Where(p => p.Rule == "ASM041").Should().HaveCount(2).And.OnlyContain(p => p.Severity == AsmSeverity.Note);
        vm.Problems.Single(p => p.Message.Contains("a_bow_x", StringComparison.Ordinal)).Message.Should().Be("clip 'a_bow_x' is not in this package");
        vm.Nodes.Should().OnlyContain(n => n.Mark == AsmNodeMark.None);
        vm.SelectStateCommand.Execute("Wave");
        var gameClip = Flatten(vm.Tree).Single(i => i.Text == "x: clip a_wave_x");
        gameClip.ToolTip.Should().Be("not in this package (the game is not checked)");

        vm.SetGameScan(AsmGameScan.Found(new Dictionary<ulong, string> { [Id("a_wave_x")] = "EP01" }));

        gameClip.ToolTip.Should().Be("in the game: EP01", "the tree on show is updated");

        vm.GameScanEnded.Should().BeTrue();
        vm.ProblemsNote.Should().Be("Clips are checked in this package and in the installed game.");
        var missing = vm.Problems.Single(p => p.Rule == "ASM041");
        missing.Severity.Should().Be(AsmSeverity.Warning);
        missing.Message.Should().Be("clip 'a_bow_x' was not found in this package or in the installed game (a pack that is not installed, or another package of the mod)");
        missing.States.Should().Equal("Bow");
        vm.Nodes.Single(n => n.Name == "Bow").Mark.Should().Be(AsmNodeMark.Warning);
        vm.Nodes.Single(n => n.Name == "Bow").ToolTip.Should().Contain("warning ASM041: clip 'a_bow_x' was not found");
        vm.Nodes.Single(n => n.Name == "Wave").Mark.Should().Be(AsmNodeMark.None);

        vm.SelectStateCommand.Execute("Wave");
        Flatten(vm.Tree).Single(i => i.Text == "x: clip a_wave_x").ToolTip.Should().Be("in the game: EP01");
        Flatten(vm.Tree).Single(i => i.Text == "x: clip c_wave_x").ToolTip.Should().Be("in this package");
    }

    [Fact]
    public void TheNote_SaysHowTheScanOfTheGameEnded()
    {
        AsmViewerViewModel New() => Open(Machine, clips: new AsmClipIndex([Id("c_wave_x")]));
        var games = new Dictionary<ulong, string> { [Id("a_wave_x")] = "EP01" };

        var found = New();
        found.SetGameScan(AsmGameScan.Found(games, "/games/The Sims 4", 3227, 0));
        found.ProblemsNote.Should().Be(
            "Clips are checked in this package and in the installed game. Game folder: /games/The Sims 4 (3227 package files, 1 clip).");

        var partial = New();
        partial.SetGameScan(AsmGameScan.Found(new Dictionary<ulong, string> { [Id("a_wave_x")] = "EP01", [Id("a_bow_x")] = "Data" }, "/games/The Sims 4", 1, 2));
        partial.ProblemsNote.Should().Be(
            "Clips are checked in this package and in the installed game. Game folder: /games/The Sims 4 (1 package file, 2 clips, 2 items not readable).");

        var notGame = New();
        notGame.SetGameScan(AsmGameScan.NotAGameFolder("/docs/The Sims 4"));
        notGame.ProblemsNote.Should().Be(
            "The game folder of the settings (/docs/The Sims 4) is not the game: it has no Data/Client/ClientFullBuild0.package. Clips are checked in this package only. Correct the game folder in the settings.");
        notGame.Problems.Where(p => p.Rule == "ASM041").Should().OnlyContain(p => p.Severity == AsmSeverity.Note,
            "a folder that is not the game does not make a missing clip a warning");

        var failed = New();
        var wrongVariable = New();
        wrongVariable.SetGameScan(AsmGameScan.NotAGameFolder("/somewhere/else", fromVariable: true));
        wrongVariable.ProblemsNote.Should().Be(
            "The folder of the variable TS4TOOLS_GAME_DIR (/somewhere/else) is not the game: it has no Data/Client/ClientFullBuild0.package. Clips are checked in this package only. Correct the variable, or set the game folder in the settings.");

        failed.SetGameScan(AsmGameScan.Failed("no clip was read from 2 package files, of which 2 could not be read", "/games/The Sims 4", 2, 2));
        failed.ProblemsNote.Should().Be(
            "The scan of the installed game failed (no clip was read from 2 package files, of which 2 could not be read), so clips are checked in this package only. Game folder: /games/The Sims 4. Make sure that the game folder and its disk are readable, then open the viewer again.");

        var noClips = New();
        noClips.SetGameScan(AsmGameScan.Failed("no package file was found below the game folder", "/games/The Sims 4"));
        noClips.ProblemsNote.Should().Be(
            "The scan of the installed game failed (no package file was found below the game folder), so clips are checked in this package only. Game folder: /games/The Sims 4. Make sure that the folder holds the full game, then open the viewer again.");

        var error = New();
        error.SetGameScan(AsmGameScan.FailedBy(new IOException("")));
        error.ProblemsNote.Should().Be(
            "The scan of the installed game failed (IOException), so clips are checked in this package only. Open the viewer again to scan again.");

        var notFull = New();
        notFull.SetGameScan(AsmGameScan.NotAFullPath("~/Games/The Sims 4"));
        notFull.ProblemsNote.Should().Be(
            "The game folder of the settings (~/Games/The Sims 4) is not a full path, so it is not used. Clips are checked in this package only. Enter the full path of the game folder in the settings (a path that starts with ~ is not a full path).");

        // A scan can come after another one, for example after a change of the game folder.
        failed.SetGameScan(AsmGameScan.Found(games, "/games/The Sims 4", 3227, 0));
        failed.ProblemsNote.Should().StartWith("Clips are checked in this package and in the installed game.");
        failed.SetGameScan(AsmGameScan.NotFound);
        failed.ProblemsNote.Should().StartWith("The installed game was not found");
        failed.GameScanEnded.Should().BeTrue();
        failed.Nodes.Should().OnlyContain(n => n.Mark == AsmNodeMark.None);
    }

    [Fact]
    public void WhenTheGameIsNotFound_TheNoteSaysSo_AndTheClipStaysANote()
    {
        var vm = Open(Machine, clips: new AsmClipIndex([Id("c_wave_x"), Id("a_wave_x")]));
        vm.SetGameScan(AsmGameScan.NotFound);
        vm.ProblemsNote.Should().Be("The installed game was not found, so clips are checked in this package only. Set the game folder in the settings.");
        vm.Problems.Single(p => p.Rule == "ASM041").Severity.Should().Be(AsmSeverity.Note);
        vm.Nodes.Should().OnlyContain(n => n.Mark == AsmNodeMark.None);
    }

    [Fact]
    public void AnInstanceThatIsNotTheHashOfTheName_IsANoteWithNoState()
    {
        var vm = Open(Machine, instance: 0x0123456789ABCDEF);
        var note = vm.Problems.Should().ContainSingle().Subject;
        note.Rule.Should().Be("ASM060");
        note.Severity.Should().Be(AsmSeverity.Note);
        note.States.Should().BeEmpty();

        Open(Machine, instance: AsmDocument.InstanceOf("Test_Wave")).Problems.Should().BeEmpty();
        Open(Machine, instance: AsmDocument.InstanceOf("Test_Wave") | 0x8000_0000_0000_0000UL).Problems.Should().BeEmpty("mods set the top bit");
    }
}
