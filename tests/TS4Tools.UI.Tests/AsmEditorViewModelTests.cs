// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it tests the edit commands of the state machine viewer, which legacy does not have.

using AwesomeAssertions;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Hashing;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the edit commands of <see cref="AsmViewerViewModel"/>: each command with its status text and the view
/// after it, undo and redo, the tuning of a rename, and the view-only mode.
/// </summary>
public sealed class AsmEditorViewModelTests
{
    private static readonly ulong Instance = AsmDocument.InstanceOf("Test_Wave");

    private static readonly string Tuning = $"""
        <?xml version="1.0" encoding="utf-8"?>
        <I c="AnimationElement" i="animation" m="animation.animation_element" n="Test:Wave" s="17">
          <T n="asm_key">02D5DF13:00000000:{Instance:X16}</T>
          <L n="begin_states"><T>Wave</T></L>
        </I>
        """;

    private const string GameQuestion = "The tuning of the game is not read. Game tuning that names 'Wave' will not follow. Go on?";

    private static ulong Id(string name) => FnvHash.Fnv64Lower(name);

    private static readonly AsmClipIndex AllClips =
        new([Id("c_wave_x"), Id("a_wave_x"), Id("a_bow_x"), Id("a_nod_x")], new Dictionary<ulong, string>());

    private static AsmTuningFile ReadTuning() =>
        AsmTuningFile.TryRead("pkg:tuning", new ResourceKey(0x62E94D38, 0, 0x1234), Encoding.UTF8.GetBytes(Tuning))!;

    /// <summary>An editable view model on the fixture. The tuning is read (empty) unless <paramref name="tuningRead"/> is false.</summary>
    private static (AsmViewerViewModel Vm, AsmEditSession Session, FakeDialogs Dialogs) Open(
        bool withTuning = false, bool tuningRead = true, AsmPackageKind kind = AsmPackageKind.Mod)
    {
        IReadOnlyList<AsmTuningFile>? tuning = withTuning ? [ReadTuning()] : tuningRead ? [] : null;
        var session = new AsmEditSession(Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine), Instance, tuning);
        var dialogs = new FakeDialogs();
        var vm = new AsmViewerViewModel(session, "02D5DF13:00000000:0123456789ABCDEF", AllClips, dialogs, new FakeSaveTarget(kind), editable: true);
        return (vm, session, dialogs);
    }

    private static IEnumerable<AsmTreeItemViewModel> Flatten(IEnumerable<AsmTreeItemViewModel> items) =>
        items.SelectMany(i => new[] { i }.Concat(Flatten(i.Children)));

    private static (string From, string To)[] Lines(AsmViewerViewModel vm) => [.. vm.Connections.Select(c => (c.From, c.To))];

    private static string[] Names(AsmViewerViewModel vm) => [.. vm.Nodes.Select(n => n.Name)];

    /// <summary>Fixed answers in a queue, and the texts that the view model asked or showed.</summary>
    private sealed class FakeDialogs : IAsmEditorDialogs
    {
        public Queue<object?> Answers { get; } = new();

        public List<string> Asked { get; } = [];

        public List<string> Messages { get; } = [];

        private Task<T> Next<T>(string asked)
        {
            Asked.Add(asked);
            if (Answers.Count == 0)
                throw new InvalidOperationException($"No answer for: {asked}");
            return Task.FromResult((T)Answers.Dequeue()!);
        }

        public Task<string?> AskNameAsync(string title, string label, string initial) => Next<string?>(title);

        public Task<AsmNewState?> AskNewStateAsync(IReadOnlyList<string> actors) => Next<AsmNewState?>("new state");

        public Task<(string Name, bool WithConnections)?> AskCloneAsync(string source) => Next<(string Name, bool WithConnections)?>("clone " + source);

        public Task<string?> AskStateAsync(string title, IReadOnlyList<string> states) => Next<string?>(title);

        public Task<AsmNewSelector?> AskNewSelectorAsync(IReadOnlyList<AsmParameter> parameters) => Next<AsmNewSelector?>("new selector");

        public Task<AsmNewChoice?> AskNewChoiceAsync(AsmSelector selector) => Next<AsmNewChoice?>("new choice");

        public Task<string?> PickClipAsync(string? current) => Next<string?>("clip");

        public Task<AsmNewActor?> AskNewActorAsync() => Next<AsmNewActor?>("new actor");

        public Task<AsmNewParameter?> AskNewParameterAsync() => Next<AsmNewParameter?>("new parameter");

        public Task<bool> ConfirmAsync(string text) => Next<bool>(text);

        public Task<bool> ConfirmSaveWithErrorsAsync(IReadOnlyList<string> newErrors) => Next<bool>("save with errors");

        public Task<AsmCloseAnswer> AskCloseAsync() => Next<AsmCloseAnswer>("close");

        public Task<AsmConflictAnswer> AskConflictAsync() => Next<AsmConflictAnswer>("conflict");

        public Task<string?> PickOverridePackageAsync() => Next<string?>("override package");

        public Task ShowMessageAsync(string text)
        {
            Messages.Add(text);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeSaveTarget(AsmPackageKind kind) : IAsmSaveTarget
    {
        public AsmPackageKind Kind => kind;

        public Task<AsmSaveResult> SaveAsync(byte[] document, IReadOnlyList<(ResourceKey Key, byte[] Data)> tuning, bool overwrite) =>
            Task.FromResult(AsmSaveResult.Saved);

        public Task<AsmSaveResult> SaveAsOverrideAsync(string packagePath, byte[] document, IReadOnlyList<(ResourceKey Key, byte[] Data)> tuning) =>
            Task.FromResult(AsmSaveResult.Saved);
    }

    [Fact]
    public async Task AddConnection_AsksForTheTarget_AndRebuildsTheDiagram()
    {
        var (vm, _, dialogs) = Open();
        vm.SelectStateCommand.Execute("Bow");
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        dialogs.Answers.Enqueue("Wave");

        await vm.AddConnectionCommand.ExecuteAsync(null);

        dialogs.Asked.Should().Equal("Connect to…");
        vm.StatusText.Should().Be("added connection 'Bow' -> 'Wave'");
        Lines(vm).Should().Equal(("entry", "Wave"), ("Wave", "Bow"), ("Bow", "exit"), ("Bow", "Wave"));
        changed.Should().Contain([nameof(vm.Nodes), nameof(vm.Connections)]);
        vm.SelectedNode!.Name.Should().Be("Bow");
        vm.Nodes.Single(n => n.IsSelected).Name.Should().Be("Bow");
        vm.ConnectionsTo.Should().Equal("exit", "Wave");
        vm.IsModified.Should().BeTrue();
        vm.CanUndo.Should().BeTrue();
    }

    [Fact]
    public async Task AddConnection_ThatTheUserCancels_ChangesNothing()
    {
        var (vm, _, dialogs) = Open();
        dialogs.Answers.Enqueue(null);
        await vm.AddConnectionCommand.ExecuteAsync("Bow");
        Lines(vm).Should().HaveCount(3);
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task Connect_AddsTheConnectionOfADrag()
    {
        var (vm, _, dialogs) = Open();
        await vm.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
        dialogs.Asked.Should().BeEmpty();
        vm.StatusText.Should().Be("added connection 'Bow' -> 'Wave'");
        Lines(vm).Should().Contain(("Bow", "Wave"));
    }

    [Fact]
    public async Task RemoveConnection_RemovesTheLine()
    {
        var (vm, _, _) = Open();
        await vm.RemoveConnectionCommand.ExecuteAsync(vm.Connections.Single(c => c.From == "Wave" && c.To == "Bow"));
        vm.StatusText.Should().Be("removed 1 connection(s) 'Wave' -> 'Bow'");
        Lines(vm).Should().Equal(("entry", "Wave"), ("Bow", "exit"));
    }

    [Fact]
    public async Task AddState_AddsTheBox_AndSelectsIt()
    {
        var (vm, _, dialogs) = Open();
        vm.SelectStateCommand.Execute("Wave");
        dialogs.Answers.Enqueue(new AsmNewState("Nod", "x", "a_nod_x"));
        double width = vm.CanvasWidth;
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await vm.AddStateCommand.ExecuteAsync(null);

        vm.CanvasWidth.Should().BeGreaterThan(width, "the new box takes a place of its own");
        changed.Should().Contain(nameof(vm.CanvasWidth));
        vm.StatusText.Should().Be("added state 'Nod' (actor 'x', clip 'a_nod_x') with 0 connection(s)");
        Names(vm).Should().Equal("entry", "Wave", "Bow", "Nod", "exit");
        vm.SelectedNode!.Name.Should().Be("Nod");
        vm.Nodes.Single(n => n.Name == "Nod").Lines.Should().Equal("Nod", "a_nod_x");
    }

    [Fact]
    public async Task CloneState_AddsTheCopy_WithItsConnections_AndSelectsIt()
    {
        var (vm, _, dialogs) = Open();
        vm.SelectStateCommand.Execute("Wave");
        dialogs.Answers.Enqueue(("Wave2", true));

        await vm.CloneStateCommand.ExecuteAsync("Wave");

        dialogs.Asked.Should().Equal("clone Wave");
        vm.StatusText.Should().Be("cloned state 'Wave' as 'Wave2' with 2 connection(s), 0 clip(s) swapped, 0 attribute(s) set");
        Names(vm).Should().Equal("entry", "Wave", "Wave2", "Bow", "exit");
        Lines(vm).Should().Contain([("entry", "Wave2"), ("Wave2", "Bow")]);
        vm.SelectedNode!.Name.Should().Be("Wave2");
        vm.Tree.Should().ContainSingle().Which.Text.Should().StartWith("ParameterSelector x:age");
    }

    [Fact]
    public async Task RenameState_RenamesTheBoxAndItsLines_AndSelectsTheNewName()
    {
        var (vm, _, dialogs) = Open();
        vm.SelectStateCommand.Execute("Wave");
        dialogs.Answers.Enqueue("Greet");

        await vm.RenameStateCommand.ExecuteAsync("Wave");

        // The fixture names 'Wave' in two State elements and two connections.
        vm.StatusText.Should().Be("state 'Wave' -> 'Greet' in 4 attribute(s)");
        Names(vm).Should().Equal("entry", "Greet", "Bow", "exit");
        Lines(vm).Should().Equal(("entry", "Greet"), ("Greet", "Bow"), ("Bow", "exit"));
        vm.SelectedNode!.Name.Should().Be("Greet");
        vm.StateHeader.Should().StartWith("State: Greet");
    }

    [Fact]
    public async Task RenameState_ToAnEmptyName_IsRefusedBeforeTheLibrary()
    {
        var (vm, _, dialogs) = Open();
        dialogs.Answers.Enqueue("");
        await vm.RenameStateCommand.ExecuteAsync("Wave");
        dialogs.Messages.Should().Equal("The name cannot be empty.");
        Names(vm).Should().Contain("Wave");
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task RemoveState_RemovesTheBoxAndItsLines_AndClearsTheSelection()
    {
        var (vm, _, _) = Open();
        vm.SelectStateCommand.Execute("Bow");

        await vm.RemoveStateCommand.ExecuteAsync("Bow");

        vm.StatusText.Should().Be("removed state 'Bow' with 2 connection(s)");
        Names(vm).Should().Equal("entry", "Wave", "exit");
        Lines(vm).Should().Equal(("entry", "Wave"));
        vm.SelectedNode.Should().BeNull();
        vm.Tree.Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveState_ThatTuningNames_ShowsASM071_FromTheSession()
    {
        var (vm, _, _) = Open(withTuning: true);
        vm.Problems.Should().BeEmpty();
        await vm.RemoveStateCommand.ExecuteAsync("Wave");
        vm.Problems.Should().Contain(p => p.Rule == "ASM071" && p.Message.StartsWith("pkg:tuning: ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ARefusedEdit_ShowsTheMessage_AndChangesNothing()
    {
        var (vm, session, dialogs) = Open();
        vm.SelectStateCommand.Execute("Wave");
        byte[] before = session.DocumentBytes();

        await vm.ConnectCommand.ExecuteAsync(("Wave", "Bow"));

        dialogs.Messages.Should().Equal("connection 'Wave' -> 'Bow' exists already");
        vm.StatusText.Should().Be("connection 'Wave' -> 'Bow' exists already");
        session.DocumentBytes().Should().Equal(before);
        vm.IsModified.Should().BeFalse();
        vm.CanUndo.Should().BeFalse();
        Lines(vm).Should().Equal(("entry", "Wave"), ("Wave", "Bow"), ("Bow", "exit"));
        vm.SelectedNode!.Name.Should().Be("Wave");

        // The view follows the document of the session, which a refused edit loads again.
        var reference = Flatten(vm.Tree).Single(i => i.Kind == AsmTreeItemKind.Reference);
        vm.GoToReferenceCommand.Execute(reference);
        Flatten(vm.Tree).Single(i => i.IsSelected).Text.Should().Be("x: clip c_wave_x");
    }

    [Fact]
    public async Task UndoAndRedo_RebuildTheView()
    {
        var (vm, _, dialogs) = Open();
        vm.UndoCommand.CanExecute(null).Should().BeFalse();
        vm.RedoCommand.CanExecute(null).Should().BeFalse();
        dialogs.Answers.Enqueue(new AsmNewState("Nod", "x", "a_nod_x"));
        await vm.AddStateCommand.ExecuteAsync(null);
        vm.UndoCommand.CanExecute(null).Should().BeTrue();

        vm.UndoCommand.Execute(null);
        Names(vm).Should().Equal("entry", "Wave", "Bow", "exit");
        vm.SelectedNode.Should().BeNull("the selected state is gone");
        vm.CanUndo.Should().BeFalse();
        vm.CanRedo.Should().BeTrue();
        vm.RedoCommand.CanExecute(null).Should().BeTrue();
        vm.IsModified.Should().BeFalse();

        vm.RedoCommand.Execute(null);
        Names(vm).Should().Equal("entry", "Wave", "Bow", "Nod", "exit");
        vm.CanRedo.Should().BeFalse();
        vm.IsModified.Should().BeTrue();
        vm.SelectStateCommand.Execute("Nod");
        vm.UndoCommand.Execute(null);
        vm.SelectedNode.Should().BeNull();
    }

    [Fact]
    public async Task AfterAnEdit_TheTreeKeepsItsOpenAndSelectedItems()
    {
        var (vm, _, _) = Open();
        vm.SelectStateCommand.Execute("Wave");
        // The choice 'adult' has no unique_id: it is found again by its place. The RandomSelector has the id 4.
        Flatten(vm.Tree).Single(i => i.Text == "adult").IsExpanded = false;
        Flatten(vm.Tree).Single(i => i.Text == "RandomSelector  (id 4)").IsSelected = true;
        var oldTree = vm.Tree;

        await vm.ConnectCommand.ExecuteAsync(("Bow", "Wave"));

        vm.Tree.Should().NotBeSameAs(oldTree);
        Flatten(vm.Tree).Single(i => i.Text == "adult").IsExpanded.Should().BeFalse();
        Flatten(vm.Tree).Single(i => i.Text == "child").IsExpanded.Should().BeTrue();
        Flatten(vm.Tree).Single(i => i.IsSelected).Text.Should().Be("RandomSelector  (id 4)");

        // Undo loads the document again from bytes: the items are found by id and by place there too.
        vm.UndoCommand.Execute(null);
        Flatten(vm.Tree).Single(i => i.Text == "adult").IsExpanded.Should().BeFalse();
        Flatten(vm.Tree).Single(i => i.IsSelected).Text.Should().Be("RandomSelector  (id 4)");
    }

    [Fact]
    public void AViewOnlyViewModel_HasNoEditCommandThatCanRun()
    {
        var viewOnly = new AsmViewerViewModel(AsmDocument.Parse(Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine)), "key", AllClips);
        viewOnly.IsEditable.Should().BeFalse();
        viewOnly.ViewOnlyReason.Should().BeNull();

        var session = new AsmEditSession(Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine), Instance, []);
        var pending = new AsmViewerViewModel(session, "key", AllClips, new FakeDialogs(), new FakeSaveTarget(AsmPackageKind.Mod), editable: false);
        pending.IsEditable.Should().BeFalse();
        pending.ViewOnlyReason.Should().Be("Commit or revert the change in the main window to edit here.");

        foreach (var vm in new[] { viewOnly, pending })
        {
            vm.SelectStateCommand.Execute("Wave");
            IRelayCommand[] commands = [vm.UndoCommand, vm.RedoCommand, vm.AddConnectionCommand, vm.ConnectCommand, vm.RemoveConnectionCommand,
                vm.AddStateCommand, vm.CloneStateCommand, vm.RenameStateCommand, vm.RemoveStateCommand, vm.DeleteSelectionCommand];
            object?[] parameters = [null, null, "Wave", ("Bow", "Wave"), vm.Connections[0], null, "Wave", "Wave", "Wave", null];
            commands.Zip(parameters).Should().OnlyContain(p => !p.First.CanExecute(p.Second));
        }

        Open().Vm.IsEditable.Should().BeTrue();
        Open().Vm.ViewOnlyReason.Should().BeNull();
    }

    [Fact]
    public async Task RenameState_WithTuning_ChangesBoth_AndAddsNoASM071()
    {
        var (vm, session, dialogs) = Open(withTuning: true);
        dialogs.Answers.Enqueue("Greet");

        await vm.RenameStateCommand.ExecuteAsync("Wave");

        vm.StatusText.Should().Be("state 'Wave' -> 'Greet' in 4 attribute(s), 1 tuning value(s)");
        session.ChangedTuning().Should().ContainSingle();
        Encoding.UTF8.GetString(session.ChangedTuning()[0].Data).Should().Contain("<T>Greet</T>");
        vm.Problems.Should().NotContain(p => p.Rule == "ASM071");

        vm.UndoCommand.Execute(null);
        session.ChangedTuning().Should().BeEmpty();
        vm.Problems.Should().BeEmpty();
    }

    [Fact]
    public async Task RenameState_BeforeTheTuningIsRead_Waits()
    {
        var (vm, session, dialogs) = Open(tuningRead: false);

        await vm.RenameStateCommand.ExecuteAsync("Wave");

        dialogs.Messages.Should().Equal("The tuning of the package is still being read. Try again in a moment.");
        dialogs.Asked.Should().BeEmpty("no name is asked before the tuning is read");
        Names(vm).Should().Contain("Wave");
        vm.IsModified.Should().BeFalse();

        session.SetTuning([ReadTuning()]);
        dialogs.Answers.Enqueue("Greet");
        await vm.RenameStateCommand.ExecuteAsync("Wave");
        vm.StatusText.Should().Be("state 'Wave' -> 'Greet' in 4 attribute(s), 1 tuning value(s)");
    }

    [Fact]
    public async Task RenameState_InAGamePackage_AsksFirst_AndCancelChangesNothing()
    {
        var (vm, _, dialogs) = Open(kind: AsmPackageKind.Game);
        dialogs.Answers.Enqueue(false);
        await vm.RenameStateCommand.ExecuteAsync("Wave");
        dialogs.Asked.Should().Equal(GameQuestion);
        Names(vm).Should().Contain("Wave");
        vm.IsModified.Should().BeFalse();

        dialogs.Answers.Enqueue(false);
        await vm.RemoveStateCommand.ExecuteAsync("Wave");
        dialogs.Asked.Should().Equal(GameQuestion, GameQuestion);
        Names(vm).Should().Contain("Wave");

        dialogs.Answers.Enqueue(true);
        dialogs.Answers.Enqueue("Greet");
        await vm.RenameStateCommand.ExecuteAsync("Wave");
        Names(vm).Should().Contain("Greet");

        // A mod package does not ask.
        var (mod, _, modDialogs) = Open();
        modDialogs.Answers.Enqueue("Greet");
        await mod.RenameStateCommand.ExecuteAsync("Wave");
        modDialogs.Asked.Should().Equal("Rename state");
    }

    [Fact]
    public async Task TheTitle_HasAStar_WhileTheDocumentIsModified()
    {
        var (vm, _, _) = Open();
        const string Plain = "State machine: Test_Wave  (02D5DF13:00000000:0123456789ABCDEF)";
        vm.Title.Should().Be(Plain);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await vm.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
        vm.Title.Should().Be(Plain + " *");
        changed.Should().Contain([nameof(vm.Title), nameof(vm.IsModified), nameof(vm.CanUndo)]);

        vm.UndoCommand.Execute(null);
        vm.Title.Should().Be(Plain);
    }

    [Fact]
    public async Task DeleteSelection_RemovesTheSelectedConnection_ElseAsksAndRemovesTheState()
    {
        var (vm, _, dialogs) = Open();
        vm.SelectStateCommand.Execute("Bow");
        vm.SelectedConnection = vm.Connections.Single(c => c.From == "Wave" && c.To == "Bow");

        await vm.DeleteSelectionCommand.ExecuteAsync(null);

        dialogs.Asked.Should().BeEmpty();
        vm.StatusText.Should().Be("removed 1 connection(s) 'Wave' -> 'Bow'");
        vm.SelectedConnection.Should().BeNull();
        vm.SelectedNode!.Name.Should().Be("Bow");

        // No connection is selected: the selected state, after a question.
        dialogs.Answers.Enqueue(false);
        await vm.DeleteSelectionCommand.ExecuteAsync(null);
        dialogs.Asked.Should().Equal("Remove state 'Bow'?");
        Names(vm).Should().Contain("Bow");

        dialogs.Answers.Enqueue(true);
        await vm.DeleteSelectionCommand.ExecuteAsync(null);
        vm.StatusText.Should().Be("removed state 'Bow' with 1 connection(s)");
        Names(vm).Should().Equal("entry", "Wave", "exit");
        vm.SelectedNode.Should().BeNull();
    }

    [Fact]
    public void SelectingAState_ClearsTheSelectedConnection()
    {
        var (vm, _, _) = Open();
        vm.SelectedConnection = vm.Connections[0];
        vm.SelectStateCommand.Execute("Wave");
        vm.SelectedConnection.Should().BeNull();
    }
}
