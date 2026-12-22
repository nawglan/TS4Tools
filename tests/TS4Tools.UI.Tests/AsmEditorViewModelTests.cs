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
    internal static readonly ulong Instance = AsmDocument.InstanceOf("Test_Wave");

    private static readonly string Tuning = $"""
        <?xml version="1.0" encoding="utf-8"?>
        <I c="AnimationElement" i="animation" m="animation.animation_element" n="Test:Wave" s="17">
          <T n="asm_key">02D5DF13:00000000:{Instance:X16}</T>
          <L n="begin_states"><T>Wave</T></L>
          <T n="actor_name">x</T>
        </I>
        """;

    private const string GameQuestion = "The tuning of the game is not read. Game tuning that names 'Wave' will not follow. Go on?";

    private static ulong Id(string name) => FnvHash.Fnv64Lower(name);

    internal static readonly AsmClipIndex AllClips =
        new([Id("c_wave_x"), Id("a_wave_x"), Id("a_bow_x"), Id("a_nod_x")], new Dictionary<ulong, string>());

    private static AsmTuningFile ReadTuning() =>
        AsmTuningFile.TryRead("pkg:tuning", new ResourceKey(0x62E94D38, 0, 0x1234), Encoding.UTF8.GetBytes(Tuning))!;

    /// <summary>The longest wait for a save or a close of a test: one that never ends must not hang the run.</summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    /// <summary>An editable view model on the fixture. The tuning is read (empty) unless <paramref name="tuningRead"/> is false.</summary>
    private static (AsmViewerViewModel Vm, AsmEditSession Session, FakeDialogs Dialogs) Open(
        bool withTuning = false, bool tuningRead = true, AsmPackageKind kind = AsmPackageKind.Mod, FakeSaveTarget? target = null,
        Func<Task<IReadOnlyList<string>>>? packageClips = null, string? machine = null)
    {
        IReadOnlyList<AsmTuningFile>? tuning = withTuning ? [ReadTuning()] : tuningRead ? [] : null;
        var session = new AsmEditSession(Encoding.UTF8.GetBytes(machine ?? AsmViewerViewModelTests.Machine), Instance, tuning);
        var dialogs = new FakeDialogs();
        var vm = new AsmViewerViewModel(session, "02D5DF13:00000000:0123456789ABCDEF", AllClips, dialogs, target ?? new FakeSaveTarget(kind), editable: true)
        {
            PackageClipNames = packageClips,
        };
        return (vm, session, dialogs);
    }

    private static AsmTreeItemViewModel Item(AsmViewerViewModel vm, string text) => Flatten(vm.Tree).Single(i => i.Text == text);

    private static (string Name, string Detail)[] Rows(IReadOnlyList<AsmNamedItemViewModel> items) => [.. items.Select(i => (i.Name, i.Detail))];

    private static IEnumerable<AsmTreeItemViewModel> Flatten(IEnumerable<AsmTreeItemViewModel> items) =>
        items.SelectMany(i => new[] { i }.Concat(Flatten(i.Children)));

    private static (string From, string To)[] Lines(AsmViewerViewModel vm) => [.. vm.Connections.Select(c => (c.From, c.To))];

    private static string[] Names(AsmViewerViewModel vm) => [.. vm.Nodes.Select(n => n.Name)];

    /// <summary>Fixed answers in a queue, and the texts that the view model asked or showed.</summary>
    internal sealed class FakeDialogs : IAsmEditorDialogs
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

        /// <summary>The names that the last question for a name refused.</summary>
        public IReadOnlyCollection<string> NamesTaken { get; private set; } = [];

        public Task<string?> AskNameAsync(string title, string label, string initial, IReadOnlyCollection<string> taken)
        {
            NamesTaken = taken;
            return Next<string?>(title);
        }

        public Task<AsmNewState?> AskNewStateAsync(IReadOnlyList<string> actors) => Next<AsmNewState?>("new state");

        public Task<(string Name, bool WithConnections)?> AskCloneAsync(string source) => Next<(string Name, bool WithConnections)?>("clone " + source);

        public Task<string?> AskStateAsync(string title, IReadOnlyList<string> states) => Next<string?>(title);

        public Task<AsmNewSelector?> AskNewSelectorAsync(IReadOnlyList<AsmParameter> parameters) => Next<AsmNewSelector?>("new selector");

        public Task<AsmNewChoice?> AskNewChoiceAsync(AsmSelector selector) => Next<AsmNewChoice?>("new choice");

        /// <summary>The clips that the last question for the clip to replace offered.</summary>
        public IReadOnlyList<string> ClipsOffered { get; private set; } = [];

        public Task<string?> AskClipToReplaceAsync(string title, IReadOnlyList<string> clips)
        {
            ClipsOffered = clips;
            return Next<string?>(title);
        }

        /// <summary>The picker of the last "Set clip…".</summary>
        public AsmClipPickerViewModel? Picker { get; private set; }

        /// <summary>The errors of the last question before a save with new errors.</summary>
        public IReadOnlyList<string> NewErrors { get; private set; } = [];

        public Task<string?> PickClipAsync(AsmClipPickerViewModel picker)
        {
            Picker = picker;
            return Next<string?>("clip");
        }

        public Task<AsmNewActor?> AskNewActorAsync() => Next<AsmNewActor?>("new actor");

        public Task<AsmNewParameter?> AskNewParameterAsync() => Next<AsmNewParameter?>("new parameter");

        public Task<bool> ConfirmAsync(string text)
        {
            WhileShown?.Invoke(text);
            return Next<bool>(text);
        }

        /// <summary>Runs with the text of each question of ConfirmAsync and each message, while it is open.</summary>
        public Action<string>? WhileShown { get; set; }

        public Task<bool> ConfirmSaveWithErrorsAsync(IReadOnlyList<string> newErrors)
        {
            NewErrors = newErrors;
            return Next<bool>("save with errors");
        }

        /// <summary>Runs while the question on close is open, before its answer.</summary>
        public Func<Task>? WhileCloseIsAsked { get; set; }

        public async Task<AsmCloseAnswer> AskCloseAsync()
        {
            if (WhileCloseIsAsked is { } during)
                await during();
            return await Next<AsmCloseAnswer>("close");
        }

        /// <summary>Runs while the question about a change from outside is open, before its answer.</summary>
        public Func<Task>? WhileConflictIsAsked { get; set; }

        public async Task<AsmConflictAnswer> AskConflictAsync()
        {
            if (WhileConflictIsAsked is { } during)
                await during();
            return await Next<AsmConflictAnswer>("conflict");
        }

        /// <summary>Runs while the question for the override file is open, before its answer.</summary>
        public Func<Task>? WhileOverrideIsPicked { get; set; }

        public async Task<string?> PickOverridePackageAsync()
        {
            if (WhileOverrideIsPicked is { } during)
                await during();
            return await Next<string?>("override package");
        }

        public Task ShowMessageAsync(string text)
        {
            WhileShown?.Invoke(text);
            Messages.Add(text);
            return Task.CompletedTask;
        }
    }

    /// <summary>One call of the save target: <c>save</c> (with overwrite) or <c>override</c> (with the path), and what it got.</summary>
    internal sealed record SaveCall(string What, bool Overwrite, string? Path, byte[] Document, IReadOnlyList<(ResourceKey Key, byte[] Data)> Tuning);

    /// <summary>Results in a queue (Saved when it is empty), and the calls that the view model made.</summary>
    internal sealed class FakeSaveTarget(AsmPackageKind kind) : IAsmSaveTarget
    {
        public AsmPackageKind Kind => kind;

        public Queue<AsmSaveResult> Results { get; } = new();

        /// <summary>Thrown by the next SaveAsOverrideAsync, then cleared.</summary>
        public Exception? OverrideFailure { get; set; }

        /// <summary>The stages that SaveAsOverrideAsync reports, in this order, before it fails or returns.</summary>
        public List<AsmOverrideStage> OverrideStages { get; } = [];

        public List<SaveCall> Calls { get; } = [];

        /// <summary>Thrown by the next SaveAsync (after its gate), then cleared.</summary>
        public Exception? SaveFailure { get; set; }

        /// <summary>When set, SaveAsync waits for it: the save stays running until the test ends it.</summary>
        public TaskCompletionSource? Gate { get; set; }

        public async Task<AsmSaveResult> SaveAsync(byte[] document, IReadOnlyList<(ResourceKey Key, byte[] Data)> tuning, bool overwrite)
        {
            Calls.Add(new SaveCall("save", overwrite, null, document, tuning));
            if (Gate is { } gate)
                await gate.Task;
            if (SaveFailure is { } failure)
            {
                SaveFailure = null;
                throw failure;
            }
            return Results.Count > 0 ? Results.Dequeue() : AsmSaveResult.Saved;
        }

        public Task<AsmSaveResult> SaveAsOverrideAsync(string packagePath, byte[] document, IReadOnlyList<(ResourceKey Key, byte[] Data)> tuning,
            Action<AsmOverrideStage>? stage = null)
        {
            Calls.Add(new SaveCall("override", false, packagePath, document, tuning));
            foreach (var reported in OverrideStages)
                stage?.Invoke(reported);
            if (OverrideFailure is { } failure)
            {
                OverrideFailure = null;
                throw failure;
            }
            return Task.FromResult(Results.Count > 0 ? Results.Dequeue() : AsmSaveResult.Saved);
        }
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
            var choice = Flatten(vm.Tree).Single(i => i.Text == "child");
            var selector = Flatten(vm.Tree).Single(i => i.Kind == AsmTreeItemKind.Selector && i.Text.StartsWith("ParameterSelector", StringComparison.Ordinal));
            IRelayCommand[] commands = [vm.UndoCommand, vm.RedoCommand, vm.AddConnectionCommand, vm.ConnectCommand, vm.RemoveConnectionCommand,
                vm.AddStateCommand, vm.CloneStateCommand, vm.RenameStateCommand, vm.RemoveStateCommand, vm.DeleteSelectionCommand,
                vm.SetClipCommand, vm.AddSelectorCommand, vm.AddChoiceCommand, vm.RemoveChoiceCommand, vm.UnshareChoiceCommand,
                vm.AddActorCommand, vm.RenameActorCommand, vm.RemoveActorCommand, vm.AddParameterCommand, vm.RemoveParameterCommand,
                vm.SaveCommand, vm.SaveAsOverrideCommand, vm.ReplaceClipCommand, vm.ReplaceClipCommand];
            object?[] parameters = [null, null, "Wave", ("Bow", "Wave"), vm.Connections[0], null, "Wave", "Wave", "Wave", null,
                choice, "Bow", selector, choice, choice, null, "x", "x", null, "x:mood", null, null, null, "Wave"];
            commands.Zip(parameters).Should().OnlyContain(p => !p.First.CanExecute(p.Second));

            // The view shows no edit command on an item.
            Flatten(vm.Tree).Should().OnlyContain(i => !i.CanSetClip && !i.CanRemove && !i.CanUnshare && !i.CanAddChoice);
            Rows(vm.Actors).Should().Equal(("x", "Sim"));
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

    [Fact]
    public async Task ACommandCalledDirectly_OnAViewOnlyViewModel_DoesNothing()
    {
        var viewOnly = new AsmViewerViewModel(AsmDocument.Parse(Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine)), "key", AllClips);
        await viewOnly.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
        await viewOnly.RenameStateCommand.ExecuteAsync("Wave");
        await viewOnly.RenameActorCommand.ExecuteAsync("x");
        await viewOnly.SaveCommand.ExecuteAsync(null);
        Lines(viewOnly).Should().HaveCount(3);
        (await viewOnly.ConfirmCloseAsync()).Should().BeTrue();

        // A view model with a session that is for viewing only does not change it either.
        var session = new AsmEditSession(Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine), Instance, []);
        var dialogs = new FakeDialogs();
        var pending = new AsmViewerViewModel(session, "key", AllClips, dialogs, new FakeSaveTarget(AsmPackageKind.Mod), editable: false);
        byte[] before = session.DocumentBytes();
        await pending.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
        await pending.RemoveActorCommand.ExecuteAsync("x");
        session.DocumentBytes().Should().Equal(before);
        dialogs.Asked.Should().BeEmpty();
        dialogs.Messages.Should().BeEmpty();
        pending.IsModified.Should().BeFalse();
    }

    [Fact]
    public void TheTreeItems_OfferTheCommandsThatFitThem()
    {
        var (vm, _, _) = Open();
        vm.SelectStateCommand.Execute("Wave");
        var selector = Item(vm, "ParameterSelector x:age  (id 3)");
        (selector.CanAddChoice, selector.CanSetClip, selector.CanRemove, selector.CanUnshare).Should().Be((true, false, false, false));
        var child = Item(vm, "child");
        (child.CanAddChoice, child.CanSetClip, child.CanRemove, child.CanUnshare).Should().Be((false, true, true, false));
        // 'adult' plays content through a Reference below it, so it can get its own copy.
        Item(vm, "adult").CanUnshare.Should().BeTrue();
        Item(vm, "weight 2").CanUnshare.Should().BeTrue();
        Item(vm, "weight 1").CanUnshare.Should().BeFalse();
        // A controller in a choice changes through its choice.
        Item(vm, "x: clip c_wave_x").CanSetClip.Should().BeFalse();

        vm.SelectStateCommand.Execute("Bow");
        var controller = Item(vm, "x: clip a_bow_x");
        (controller.CanAddChoice, controller.CanSetClip, controller.CanRemove, controller.CanUnshare).Should().Be((false, true, false, false));
    }

    [Fact]
    public async Task SetClip_OnAChoice_AndOnAController_CallTheRightOperation()
    {
        var (vm, session, dialogs) = Open(packageClips: () => Task.FromResult<IReadOnlyList<string>>(["a_nod_x", "c_wave_x"]));
        vm.SelectStateCommand.Execute("Wave");
        dialogs.Answers.Enqueue("a_nod_x");

        await vm.SetClipCommand.ExecuteAsync(Item(vm, "child"));

        // set-choice-clip: the choice 'child' is shared with the Reference of the second random choice, which gets a copy.
        dialogs.Asked.Should().Equal("clip");
        dialogs.Picker!.Typed.Should().Be("c_wave_x");
        dialogs.Picker.Matches.Should().Equal("a_bow_x", "a_nod_x", "a_wave_x", "c_wave_x");
        vm.StatusText.Should().Be("state 'Wave': choice 'child' plays 'a_nod_x' in 1 controller(s), 1 Reference(s) replaced by a copy of the shared content");
        Item(vm, "child").Children.Single().Text.Should().Be("x: clip a_nod_x");
        vm.SelectedNode!.Name.Should().Be("Wave");

        // A choice without a value is named by its number.
        dialogs.Answers.Enqueue("a_bow_x");
        await vm.SetClipCommand.ExecuteAsync(Item(vm, "weight 1"));
        vm.StatusText.Should().Be("state 'Wave': choice '#1' plays 'a_bow_x' in 1 controller(s)");

        // set-controller-clip: a controller outside a choice, named by its unique_id.
        vm.SelectStateCommand.Execute("Bow");
        dialogs.Answers.Enqueue("a_nod_x");
        await vm.SetClipCommand.ExecuteAsync(Item(vm, "x: clip a_bow_x"));
        vm.StatusText.Should().Be("state 'Bow': controller '5' plays 'a_nod_x' in 1 controller(s)");
        vm.Nodes.Single(n => n.Name == "Bow").Lines.Should().Equal("Bow", "a_nod_x");
        Encoding.UTF8.GetString(session.DocumentBytes()).Should().Contain("clip=a_nod_x, loop_count=#1)\" unique_id=\"5\"");

        // A cancelled picker changes nothing.
        dialogs.Answers.Enqueue(null);
        await vm.SetClipCommand.ExecuteAsync(Item(vm, "x: clip a_nod_x"));
        vm.StatusText.Should().Be("state 'Bow': controller '5' plays 'a_nod_x' in 1 controller(s)");
    }

    [Fact]
    public async Task AddSelector_PutsTheContentIntoAParameterSelector()
    {
        var (vm, _, dialogs) = Open();
        vm.SelectStateCommand.Execute("Bow");
        dialogs.Answers.Enqueue(new AsmNewSelector("x:mood", []));

        await vm.AddSelectorCommand.ExecuteAsync("Bow");

        dialogs.Asked.Should().Equal("new selector");
        vm.StatusText.Should().Be("state 'Bow': added a ParameterSelector on 'x:mood' with 2 choice(s)");
        vm.Tree.Should().ContainSingle().Which.Text.Should().Be("ParameterSelector x:mood  (id 6)");
        vm.Tree[0].Children.Select(c => c.Text).Should().Equal("happy", "sad");

        dialogs.Answers.Enqueue(new AsmNewSelector("", []));
        await vm.AddSelectorCommand.ExecuteAsync("Bow");
        dialogs.Messages.Should().Equal("The parameter cannot be empty.");
    }

    [Fact]
    public async Task AddChoice_CopiesAChoice_WithItsClip()
    {
        var (vm, _, dialogs) = Open();
        vm.SelectStateCommand.Execute("Wave");
        dialogs.Answers.Enqueue(new AsmNewChoice("teen", "child", "a_nod_x"));

        await vm.AddChoiceCommand.ExecuteAsync(Item(vm, "ParameterSelector x:age  (id 3)"));

        vm.StatusText.Should().Be("state 'Wave': added choice 'teen' (#3), clip 'a_nod_x' in 1 controller(s)");
        Item(vm, "ParameterSelector x:age  (id 3)").Children.Select(c => c.Text).Should().Equal("child", "adult", "teen");
        Item(vm, "teen").Children.Single().Text.Should().Be("x: clip a_nod_x");

        dialogs.Answers.Enqueue(new AsmNewChoice("", null, null));
        await vm.AddChoiceCommand.ExecuteAsync(Item(vm, "RandomSelector  (id 4)"));
        dialogs.Messages.Should().Equal("The value cannot be empty.");
    }

    /// <summary>A two-actor state: each choice plays a clip for x and one for y.</summary>
    private const string TwoActors = """
        <?xml version="1.0" encoding="utf-8"?>
        <ASM name="Test_Wave">
          <Actor name="x" type="Sim" />
          <Actor name="y" type="Sim" />
          <Parameter name="x:age" type="enum" labels="child,teen,adult" default="adult" />
          <State name="Hug" type="public" />
          <Connection from="entry" to="Hug" />
          <Connection from="Hug" to="exit" />
          <State name="Hug" type="public">
            <ParameterSelector parameter="x:age" unique_id="3">
              <Choice value="child">
                <Controller target="x" controller="@ClipController(clip=c_hug_x, loop_count=#1)" unique_id="1" />
                <Controller target="y" controller="@ClipController(clip=c_hug_y, loop_count=#1)" unique_id="2" />
              </Choice>
              <Choice value="adult">
                <Controller target="x" controller="@ClipController(clip=a_hug_x, loop_count=#1)" unique_id="4" />
                <Controller target="y" controller="@ClipController(clip=a_hug_y, loop_count=#1)" unique_id="5" />
              </Choice>
            </ParameterSelector>
          </State>
        </ASM>
        """;

    private const string ClipToReplace = "Clip to replace";

    [Fact]
    public async Task SetClip_OnAChoiceWithTwoControllers_AsksWhichClipToReplace()
    {
        var (vm, session, dialogs) = Open(machine: TwoActors);
        vm.SelectStateCommand.Execute("Hug");
        dialogs.Answers.Enqueue("c_hug_y");
        dialogs.Answers.Enqueue("a_nod_x");

        await vm.SetClipCommand.ExecuteAsync(Item(vm, "child"));

        dialogs.Asked.Should().Equal(ClipToReplace, "clip");
        dialogs.ClipsOffered.Should().Equal("c_hug_x", "c_hug_y");
        dialogs.Picker!.Typed.Should().Be("c_hug_y", "the picker starts at the clip to replace");
        vm.StatusText.Should().Be("state 'Hug': choice 'child' plays 'a_nod_x' in 1 controller(s)");
        Item(vm, "child").Children.Select(c => c.Text).Should().Equal("x: clip c_hug_x", "y: clip a_nod_x");

        // A cancelled question changes nothing and opens no picker.
        byte[] before = session.DocumentBytes();
        dialogs.Answers.Enqueue(null);
        await vm.SetClipCommand.ExecuteAsync(Item(vm, "adult"));
        dialogs.Asked.Should().Equal(ClipToReplace, "clip", ClipToReplace);
        session.DocumentBytes().Should().Equal(before);
    }

    [Fact]
    public async Task SetClip_OnAChoiceThatPlaysThroughAReference_StartsAtThatClip_AndOnTwoClipsAsks()
    {
        var (vm, _, dialogs) = Open();
        vm.SelectStateCommand.Execute("Wave");

        // 'weight 2' plays c_wave_x only through its Reference: one clip, no question.
        dialogs.Answers.Enqueue(null);
        await vm.SetClipCommand.ExecuteAsync(Item(vm, "weight 2"));
        dialogs.Asked.Should().Equal("clip");
        dialogs.Picker!.Typed.Should().Be("c_wave_x");

        // 'adult' plays a_wave_x below it and c_wave_x through the Reference: the user names one.
        dialogs.Answers.Enqueue("a_wave_x");
        dialogs.Answers.Enqueue("a_nod_x");
        await vm.SetClipCommand.ExecuteAsync(Item(vm, "adult"));
        dialogs.ClipsOffered.Should().Equal("a_wave_x", "c_wave_x");
        vm.StatusText.Should().Be("state 'Wave': choice 'adult' plays 'a_nod_x' in 1 controller(s)");
        Item(vm, "weight 1").Children.Single().Text.Should().Be("x: clip a_nod_x");
    }

    [Fact]
    public async Task AddChoice_WithAClip_CopyingAChoiceWithTwoControllers_AsksWhichClipToReplace()
    {
        var (vm, _, dialogs) = Open(machine: TwoActors);
        vm.SelectStateCommand.Execute("Hug");
        dialogs.Answers.Enqueue(new AsmNewChoice("teen", "child", "a_nod_x"));
        dialogs.Answers.Enqueue("c_hug_y");

        await vm.AddChoiceCommand.ExecuteAsync(Item(vm, "ParameterSelector x:age  (id 3)"));

        dialogs.Asked.Should().Equal("new choice", ClipToReplace);
        dialogs.ClipsOffered.Should().Equal("c_hug_x", "c_hug_y");
        vm.StatusText.Should().Be("state 'Hug': added choice 'teen' (#3), clip 'a_nod_x' in 1 controller(s)");
        Item(vm, "teen").Children.Select(c => c.Text).Should().Equal("x: clip c_hug_x", "y: clip a_nod_x");

        // Without "Copy of", the last choice ('teen') is copied: its clips are offered. Cancel adds nothing.
        dialogs.Answers.Enqueue(new AsmNewChoice("adult2", null, "a_bow_x"));
        dialogs.Answers.Enqueue(null);
        await vm.AddChoiceCommand.ExecuteAsync(Item(vm, "ParameterSelector x:age  (id 3)"));
        dialogs.ClipsOffered.Should().Equal("c_hug_x", "a_nod_x");
        Item(vm, "ParameterSelector x:age  (id 3)").Children.Should().HaveCount(3, "a cancelled question adds nothing");

        // Without a clip, nothing more is asked.
        int asked = dialogs.Asked.Count;
        dialogs.Answers.Enqueue(new AsmNewChoice("adult2", "adult", null));
        await vm.AddChoiceCommand.ExecuteAsync(Item(vm, "ParameterSelector x:age  (id 3)"));
        dialogs.Asked.Should().HaveCount(asked + 1);
        Item(vm, "ParameterSelector x:age  (id 3)").Children.Should().HaveCount(4);
    }

    [Fact]
    public async Task ReplaceClip_InTheWholeDocument_AndInOneState()
    {
        var (vm, session, dialogs) = Open(packageClips: () => Task.FromResult<IReadOnlyList<string>>(["a_nod_x"]));
        vm.SelectStateCommand.Execute("Wave");
        dialogs.Answers.Enqueue("c_wave_x");
        dialogs.Answers.Enqueue("a_nod_x");

        await vm.ReplaceClipCommand.ExecuteAsync(null);

        // The status text is the text of `ts4tools asm replace-clip`.
        dialogs.Asked.Should().Equal("Replace clip", "clip");
        dialogs.ClipsOffered.Should().Equal("c_wave_x", "a_wave_x", "a_bow_x");
        dialogs.Picker!.Typed.Should().Be("c_wave_x");
        vm.StatusText.Should().Be("clip 'c_wave_x' -> 'a_nod_x' in 1 controller(s)");
        Encoding.UTF8.GetString(session.DocumentBytes()).Should().Contain("clip=a_nod_x, loop_count=#1)\" unique_id=\"1\"");
        vm.SelectedNode!.Name.Should().Be("Wave");
        vm.CanUndo.Should().BeTrue();

        // In one state: only the clips of that state are offered.
        dialogs.Answers.Enqueue("a_bow_x");
        dialogs.Answers.Enqueue("a_nod_x");
        await vm.ReplaceClipCommand.ExecuteAsync("Bow");
        dialogs.ClipsOffered.Should().Equal("a_bow_x");
        vm.StatusText.Should().Be("clip 'a_bow_x' -> 'a_nod_x' in 1 controller(s)");
        vm.Nodes.Single(n => n.Name == "Bow").Lines.Should().Equal("Bow", "a_nod_x");

        // A refusal of the library shows its message and changes nothing.
        byte[] before = session.DocumentBytes();
        dialogs.Answers.Enqueue("a_nod_x");
        dialogs.Answers.Enqueue("bad name");
        await vm.ReplaceClipCommand.ExecuteAsync(null);
        dialogs.Messages.Should().Equal("'bad name' is not a valid clip name");
        session.DocumentBytes().Should().Equal(before);

        // A cancelled question opens no picker.
        int asked = dialogs.Asked.Count;
        dialogs.Answers.Enqueue(null);
        await vm.ReplaceClipCommand.ExecuteAsync(null);
        dialogs.Asked.Should().HaveCount(asked + 1);
    }

    [Fact]
    public async Task ReplaceClip_RefusesWhileTheEditsAreHeld_AndWhenTheScopePlaysNoClip()
    {
        var (vm, _, dialogs) = Open();
        object hold = vm.HoldEdits("The package is closing.");
        await vm.ReplaceClipCommand.ExecuteAsync(null);
        dialogs.Asked.Should().BeEmpty();
        vm.StatusText.Should().Be("The package is closing.");
        vm.ReleaseEdits(hold);

        const string NoClip = """
            <?xml version="1.0" encoding="utf-8"?>
            <ASM name="Test_Wave">
              <Actor name="x" type="Sim" />
              <State name="Idle" type="public" />
              <Connection from="entry" to="Idle" />
              <State name="Idle" type="public">
                <description />
              </State>
            </ASM>
            """;
        var (empty, _, emptyDialogs) = Open(machine: NoClip);
        await empty.ReplaceClipCommand.ExecuteAsync(null);
        await empty.ReplaceClipCommand.ExecuteAsync("Idle");
        emptyDialogs.Asked.Should().BeEmpty();
        emptyDialogs.Messages.Should().Equal("The state machine plays no clip name.", "State 'Idle' plays no clip name.");
    }

    [Fact]
    public async Task RemoveChoice_RemovesIt_AndARefusalSaysWhy()
    {
        var (vm, _, dialogs) = Open();
        vm.SelectStateCommand.Execute("Wave");

        await vm.RemoveChoiceCommand.ExecuteAsync(Item(vm, "weight 1"));

        vm.StatusText.Should().Be("state 'Wave': removed choice '#1'");
        Item(vm, "RandomSelector  (id 4)").Children.Select(c => c.Text).Should().Equal("weight 2");

        // The Reference of the random choice points into 'child'.
        await vm.RemoveChoiceCommand.ExecuteAsync(Item(vm, "child"));
        dialogs.Messages.Should().ContainSingle().Which.Should().StartWith("a Reference in choice '#1' of selector '4' in state 'Wave' points at unique_id '1'");
        Item(vm, "ParameterSelector x:age  (id 3)").Children.Should().HaveCount(2);
    }

    [Fact]
    public async Task UnshareChoice_GivesTheChoiceItsOwnCopy()
    {
        var (vm, _, _) = Open();
        vm.SelectStateCommand.Execute("Wave");

        await vm.UnshareChoiceCommand.ExecuteAsync(Item(vm, "weight 2"));

        vm.StatusText.Should().Be("state 'Wave': choice '#2' has its own content, 1 Reference(s) replaced by a copy of the shared content");
        Flatten(vm.Tree).Should().NotContain(i => i.Kind == AsmTreeItemKind.Reference);
        Item(vm, "weight 2").CanUnshare.Should().BeFalse();
    }

    [Fact]
    public async Task AddActor_AndRemoveActor()
    {
        var (vm, _, dialogs) = Open();
        dialogs.Answers.Enqueue(new AsmNewActor("y", "Object"));

        await vm.AddActorCommand.ExecuteAsync(null);

        vm.StatusText.Should().Be("added actor 'y' (Object)");
        Rows(vm.Actors).Should().Equal(("x", "Sim"), ("y", "Object"));

        await vm.RemoveActorCommand.ExecuteAsync("y");
        dialogs.Asked.Should().Equal("new actor");
        vm.StatusText.Should().Be("removed actor 'y'");
        Rows(vm.Actors).Should().Equal(("x", "Sim"));

        await vm.RemoveActorCommand.ExecuteAsync("x");
        dialogs.Messages.Should().ContainSingle().Which.Should().StartWith("actor 'x' is used in");
    }

    [Fact]
    public async Task RemoveActor_InAGamePackage_AsksFirst()
    {
        var (vm, _, dialogs) = Open(kind: AsmPackageKind.Game);
        dialogs.Answers.Enqueue(new AsmNewActor("y", "Object"));
        await vm.AddActorCommand.ExecuteAsync(null);
        dialogs.Answers.Enqueue(false);

        await vm.RemoveActorCommand.ExecuteAsync("y");

        dialogs.Asked.Should().Equal("new actor", "The tuning of the game is not read. Game tuning that names 'y' will not follow. Go on?");
        Rows(vm.Actors).Should().HaveCount(2);
    }

    [Fact]
    public async Task RenameActor_ChangesTheDocumentAndTheTuning()
    {
        var (vm, session, dialogs) = Open(withTuning: true);
        vm.SelectStateCommand.Execute("Bow");
        dialogs.Answers.Enqueue("z");

        await vm.RenameActorCommand.ExecuteAsync("x");

        dialogs.Asked.Should().Equal("Rename actor");
        // The actor, three controllers, two parameters and one selector; and actor_name in the tuning.
        vm.StatusText.Should().Be("actor 'x' -> 'z' in 7 attribute(s), 1 tuning value(s)");
        Rows(vm.Actors).Should().Equal(("z", "Sim"));
        vm.ActorsText.Should().Be("Actors: z");
        Encoding.UTF8.GetString(session.ChangedTuning().Single().Data).Should().Contain("<T n=\"actor_name\">z</T>");
        vm.Problems.Should().NotContain(p => p.Rule == "ASM072");

        vm.UndoCommand.Execute(null);
        session.ChangedTuning().Should().BeEmpty();
    }

    [Fact]
    public async Task RenameActor_WaitsForTheTuning_AndAsksInAGamePackage()
    {
        var (vm, _, dialogs) = Open(tuningRead: false);
        await vm.RenameActorCommand.ExecuteAsync("x");
        dialogs.Messages.Should().Equal(AsmViewerViewModel.TuningNotReadText);
        dialogs.Asked.Should().BeEmpty();

        var (game, _, gameDialogs) = Open(kind: AsmPackageKind.Game);
        gameDialogs.Answers.Enqueue(false);
        await game.RenameActorCommand.ExecuteAsync("x");
        gameDialogs.Asked.Should().Equal("The tuning of the game is not read. Game tuning that names 'x' will not follow. Go on?");
        Rows(game.Actors).Should().Equal(("x", "Sim"));

        var (empty, _, emptyDialogs) = Open();
        emptyDialogs.Answers.Enqueue("");
        await empty.RenameActorCommand.ExecuteAsync("x");
        emptyDialogs.Messages.Should().Equal("The name cannot be empty.");
    }

    [Fact]
    public async Task AddParameter_AndRemoveParameter()
    {
        var (vm, _, dialogs) = Open();
        dialogs.Answers.Enqueue(new AsmNewParameter("x:size", "enum", ["small", "big"], null));

        await vm.AddParameterCommand.ExecuteAsync(null);

        vm.StatusText.Should().Be("added parameter 'x:size' (enum: small, big; default small)");
        Rows(vm.Parameters).Should().Equal(("x:age", "enum: child, teen, adult"), ("x:mood", "enum: happy, sad"), ("x:size", "enum: small, big"));

        await vm.RemoveParameterCommand.ExecuteAsync("x:mood");
        vm.StatusText.Should().Be("removed parameter 'x:mood'");
        Rows(vm.Parameters).Select(r => r.Name).Should().Equal("x:age", "x:size");

        dialogs.Answers.Enqueue(new AsmNewParameter("x:on", "bool", [], null));
        await vm.AddParameterCommand.ExecuteAsync(null);
        vm.StatusText.Should().Be("added parameter 'x:on' (bool; default false)");
        Rows(vm.Parameters)[^1].Should().Be(("x:on", "bool: true, false"));
    }

    [Fact]
    public async Task TheActorsAndParameters_FollowAnEdit()
    {
        var (vm, _, dialogs) = Open();
        Rows(vm.Actors).Should().Equal(("x", "Sim"));
        Rows(vm.Parameters).Should().Equal(("x:age", "enum: child, teen, adult"), ("x:mood", "enum: happy, sad"));
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        dialogs.Answers.Enqueue("z");

        await vm.RenameActorCommand.ExecuteAsync("x");

        changed.Should().Contain([nameof(vm.Actors), nameof(vm.Parameters)]);
        Rows(vm.Actors).Should().Equal(("z", "Sim"));
        Rows(vm.Parameters).Select(r => r.Name).Should().Equal("z:age", "z:mood");

        vm.UndoCommand.Execute(null);
        Rows(vm.Actors).Should().Equal(("x", "Sim"));
        Rows(vm.Parameters).Select(r => r.Name).Should().Equal("x:age", "x:mood");
    }

    [Fact]
    public async Task Save_IntoTheOpenPackage_MarksItSaved()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, session, _) = Open(target: target);
        await vm.ConnectCommand.ExecuteAsync(("Bow", "Wave"));

        await vm.SaveCommand.ExecuteAsync(null);

        target.Calls.Should().ContainSingle().Which.Should().Match<SaveCall>(c => c.What == "save" && !c.Overwrite);
        target.Calls[0].Document.Should().Equal(session.DocumentBytes());
        vm.StatusText.Should().Be("Saved.");
        vm.IsModified.Should().BeFalse();
        vm.Title.Should().NotEndWith("*");
        vm.CanUndo.Should().BeTrue("a save keeps the undo steps");
    }

    [Fact]
    public async Task WhileASaveRuns_EditsAreRefused_AndTheSaveMarksOnlyWhatItWrote()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod) { Gate = new TaskCompletionSource() };
        var (vm, session, dialogs) = Open(target: target);
        vm.SelectStateCommand.Execute("Bow");
        dialogs.Answers.Enqueue("Wave");
        await vm.AddConnectionCommand.ExecuteAsync(null);

        var save = vm.SaveCommand.ExecuteAsync(null);
        vm.IsSaving.Should().BeTrue();

        // An edit, an undo and a redo during the save are refused, and the status line says why. Each edit command
        // refuses before its first question: with no answer in the queue, a question would fail the test.
        int asked = dialogs.Asked.Count;
        await vm.RenameStateCommand.ExecuteAsync("Bow");
        vm.StatusText.Should().Be(AsmViewerViewModel.SaveRunningText);
        await vm.RenameActorCommand.ExecuteAsync("x");
        await vm.RemoveActorCommand.ExecuteAsync("x");
        await vm.RemoveStateCommand.ExecuteAsync("Bow");
        await vm.AddConnectionCommand.ExecuteAsync(null);
        await vm.AddStateCommand.ExecuteAsync(null);
        await vm.CloneStateCommand.ExecuteAsync("Bow");
        await vm.AddSelectorCommand.ExecuteAsync("Bow");
        await vm.AddActorCommand.ExecuteAsync(null);
        await vm.AddParameterCommand.ExecuteAsync(null);
        await vm.ReplaceClipCommand.ExecuteAsync(null);
        vm.SelectStateCommand.Execute("Wave");
        await vm.SetClipCommand.ExecuteAsync(Flatten(vm.Tree).First(i => i.CanSetClip));
        await vm.AddChoiceCommand.ExecuteAsync(Flatten(vm.Tree).First(i => i.CanAddChoice));
        dialogs.Asked.Should().HaveCount(asked, "a refused edit asks nothing");
        vm.UndoCommand.Execute(null);
        Names(vm).Should().NotContain("Bend");
        Lines(vm).Should().Contain(("Bow", "Wave"), "the undo was refused");

        target.Gate.SetResult();
        await save.WaitAsync(Timeout); // A save that never ends must not hang the run.

        vm.IsSaving.Should().BeFalse();
        vm.IsModified.Should().BeFalse();
        session.DocumentBytes().Should().Equal(target.Calls.Single().Document);
        vm.StatusText.Should().Be("Saved.");
    }

    [Fact]
    public async Task ASecondSave_AndTheQuestionOnClose_WaitForTheSaveThatRuns()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod) { Gate = new TaskCompletionSource() };
        var (vm, _, dialogs) = Open(target: target);
        vm.SelectStateCommand.Execute("Bow");
        dialogs.Answers.Enqueue("Wave");
        await vm.AddConnectionCommand.ExecuteAsync(null);

        var save = vm.SaveCommand.ExecuteAsync(null);
        var asOverride = vm.SaveAsOverrideCommand.ExecuteAsync(null);
        var close = vm.ConfirmCloseAsync();
        close.IsCompleted.Should().BeFalse("the close waits for the save");

        target.Gate.SetResult();
        await save.WaitAsync(Timeout);
        await asOverride.WaitAsync(Timeout);

        // One write, no question for an override file, and no question on close: the save left nothing to ask about.
        (await close.WaitAsync(Timeout)).Should().BeTrue();
        target.Calls.Should().ContainSingle().Which.What.Should().Be("save");
        dialogs.Asked.Should().NotContain(["override package", "close"]);
    }

    [Fact]
    public async Task TheQuestionOnClose_WaitsForASaveThatRunsWithNoUnsavedMark()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, _, dialogs) = Open(target: target);
        vm.SelectStateCommand.Execute("Bow");
        dialogs.Answers.Enqueue("Wave");
        await vm.AddConnectionCommand.ExecuteAsync(null);
        dialogs.Answers.Enqueue("/mods/override.package");
        await vm.SaveAsOverrideCommand.ExecuteAsync(null);
        vm.IsModified.Should().BeFalse("the override holds the edits, but the open package does not");

        target.Gate = new TaskCompletionSource();
        var save = vm.SaveCommand.ExecuteAsync(null);
        vm.IsSaving.Should().BeTrue();
        var close = vm.ConfirmCloseAsync();
        close.IsCompleted.Should().BeFalse("the close waits for the save");

        target.Gate.SetResult();
        await save.WaitAsync(Timeout);
        (await close.WaitAsync(Timeout)).Should().BeTrue();
        dialogs.Asked.Should().NotContain("close");
    }

    [Fact]
    public async Task ASaveThatThrows_EndsTheSaveState_AndACallThatJoinedGetsNotSaved()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod) { Gate = new TaskCompletionSource(), SaveFailure = new InvalidOperationException("boom") };
        var (vm, _, dialogs) = Open(target: target);
        vm.SelectStateCommand.Execute("Bow");
        dialogs.Answers.Enqueue("Wave");
        await vm.AddConnectionCommand.ExecuteAsync(null);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        var save = vm.SaveCommand.ExecuteAsync(null);
        vm.CanStartSave.Should().BeFalse();
        vm.SaveAsOverrideCommand.CanExecute(null).Should().BeFalse("the other save command is not available during a save");
        var joined = vm.SaveAsOverrideCommand.ExecuteAsync(null);
        vm.StatusText.Should().Be(AsmViewerViewModel.SaveRunningText);
        target.Gate.SetResult();

        await FluentActions.Awaiting(() => save.WaitAsync(Timeout)).Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
        await joined.WaitAsync(Timeout);
        vm.StatusText.Should().Be("Not saved.", "the request that joined does not leave \"A save is running\" in the status line");

        // The exception went to the first caller only, and the editor is usable again.
        vm.IsSaving.Should().BeFalse();
        vm.CanStartSave.Should().BeTrue();
        changed.Should().Contain([nameof(vm.IsSaving), nameof(vm.CanStartSave)]);
        vm.IsModified.Should().BeTrue("nothing was saved");
        target.Gate = null;
        await vm.SaveCommand.ExecuteAsync(null);
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task AHandlerThatThrowsAtTheStartOrTheEndOfASave_DoesNotLeaveTheSaveState()
    {
        var (vm, _, dialogs) = Open();
        vm.SelectStateCommand.Execute("Bow");
        dialogs.Answers.Enqueue("Wave");
        await vm.AddConnectionCommand.ExecuteAsync(null);
        bool throwAtStart = true, throwAtEnd = false;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.IsSaving) && (vm.IsSaving ? throwAtStart : throwAtEnd))
                throw new InvalidOperationException("handler");
        };

        // At the start: nothing is saved, and no save runs afterwards.
        await FluentActions.Awaiting(() => vm.SaveCommand.ExecuteAsync(null).WaitAsync(Timeout)).Should().ThrowAsync<InvalidOperationException>();
        vm.IsSaving.Should().BeFalse();
        vm.IsModified.Should().BeTrue();

        // At the end: the save itself went through, and a close does not wait for ever.
        (throwAtStart, throwAtEnd) = (false, true);
        await FluentActions.Awaiting(() => vm.SaveCommand.ExecuteAsync(null).WaitAsync(Timeout)).Should().ThrowAsync<InvalidOperationException>();
        vm.IsSaving.Should().BeFalse();
        vm.IsModified.Should().BeFalse();
        (await vm.ConfirmCloseAsync().WaitAsync(Timeout)).Should().BeTrue();
    }

    [Fact]
    public async Task ACloseThatWaitsForASave_SaysSo_AndGivesTheStatusLineBack()
    {
        var (vm, _, dialogs) = Open();
        vm.SelectStateCommand.Execute("Bow");
        dialogs.Answers.Enqueue("Wave");
        await vm.AddConnectionCommand.ExecuteAsync(null);
        string before = vm.StatusText;

        // A save as override that stays at the question for its file, and ends with no text of its own: the user
        // cancels that question.
        var picker = new TaskCompletionSource();
        dialogs.WhileOverrideIsPicked = () => picker.Task;
        var save = vm.SaveAsOverrideCommand.ExecuteAsync(null);
        var close = vm.ConfirmCloseAsync();
        vm.StatusText.Should().Be(AsmViewerViewModel.WaitingForSaveText);
        close.IsCompleted.Should().BeFalse();

        dialogs.Answers.Enqueue(null);
        dialogs.Answers.Enqueue(AsmCloseAnswer.Cancel);
        picker.SetResult();
        await save.WaitAsync(Timeout);

        (await close.WaitAsync(Timeout)).Should().BeFalse("nothing was saved, and the answer was Cancel");
        vm.StatusText.Should().Be(before, "the wait is over and the save said nothing");
    }

    [Fact]
    public async Task ACloseWaitsForASaveThatStartedWhileItsQuestionWasOpen()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod) { Gate = new TaskCompletionSource() };
        var (vm, _, dialogs) = Open(target: target);
        vm.SelectStateCommand.Execute("Bow");
        dialogs.Answers.Enqueue("Wave");
        await vm.AddConnectionCommand.ExecuteAsync(null);

        // The question on close is open. A save starts then, as the Save answer of another close starts one.
        var question = new TaskCompletionSource();
        dialogs.WhileCloseIsAsked = () => question.Task;
        var close = vm.ConfirmCloseAsync();
        var save = vm.SaveCommand.ExecuteAsync(null);
        vm.IsSaving.Should().BeTrue();

        // The answer Discard allows the close, but not while that save runs: the window would close under it.
        dialogs.Answers.Enqueue(AsmCloseAnswer.Discard);
        question.SetResult();
        close.IsCompleted.Should().BeFalse("the save still runs");

        target.Gate.SetResult();
        await save.WaitAsync(Timeout);
        (await close.WaitAsync(Timeout)).Should().BeTrue();
        vm.IsSaving.Should().BeFalse();
    }

    [Fact]
    public async Task ASaveAsOverrideThatEndsWithNoResult_SaysNotSaved()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, _, dialogs) = Open(target: target);
        vm.SelectStateCommand.Execute("Bow");
        dialogs.Answers.Enqueue("Wave");
        await vm.AddConnectionCommand.ExecuteAsync(null);
        dialogs.Answers.Enqueue("/mods/override.package");
        target.Results.Enqueue(AsmSaveResult.Cancelled);

        await vm.SaveAsOverrideCommand.ExecuteAsync(null);

        vm.StatusText.Should().Be("Not saved.");
        vm.IsModified.Should().BeTrue();
    }

    [Fact]
    public async Task WhenTheReadOfTheTuningFailed_ANoteStays_AndARenameAsksFirst()
    {
        var (vm, _, dialogs) = Open();
        vm.MarkTuningReadFailed();
        vm.TuningNote.Should().Be(AsmViewerViewModel.TuningReadFailedText);

        // The answer No changes nothing; the answer Yes goes on to the question for the name.
        dialogs.Answers.Enqueue(false);
        await vm.RenameStateCommand.ExecuteAsync("Bow");
        dialogs.Asked.Should().ContainSingle().Which.Should().Contain("was not read").And.Contain("'Bow'");
        Names(vm).Should().Contain("Bow");

        dialogs.Answers.Enqueue(true);
        dialogs.Answers.Enqueue("Bend");
        await vm.RenameStateCommand.ExecuteAsync("Bow");
        Names(vm).Should().Contain("Bend");
        dialogs.NamesTaken.Should().Contain(["Wave", "Bow"], "a rename of a state refuses the names of the states")
            .And.NotContain("x", "an actor is not a state");

        dialogs.Answers.Enqueue(true);
        dialogs.Answers.Enqueue("y");
        await vm.RenameActorCommand.ExecuteAsync("x");
        dialogs.NamesTaken.Should().Equal(["x"], "a rename of an actor refuses the names of the actors");
    }

    [Fact]
    public async Task Save_WithNewErrors_AsksFirst()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, _, dialogs) = Open(withTuning: true, target: target);
        // The tuning names 'Wave' in begin_states: ASM071 is new.
        await vm.RemoveStateCommand.ExecuteAsync("Wave");
        dialogs.Answers.Enqueue(false);

        await vm.SaveCommand.ExecuteAsync(null);

        dialogs.Asked.Should().Equal("save with errors");
        dialogs.NewErrors.Should().ContainSingle().Which.Should().StartWith("ASM071: pkg:tuning: ");
        target.Calls.Should().BeEmpty();
        vm.IsModified.Should().BeTrue();

        dialogs.Answers.Enqueue(true);
        await vm.SaveCommand.ExecuteAsync(null);
        target.Calls.Should().ContainSingle();
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task Save_WhenTheResourceChangedOutside_Asks_AndOverwritesOnlyOnThatAnswer()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, _, dialogs) = Open(target: target);
        await vm.ConnectCommand.ExecuteAsync(("Bow", "Wave"));

        target.Results.Enqueue(AsmSaveResult.ChangedOutside);
        dialogs.Answers.Enqueue(AsmConflictAnswer.Cancel);
        await vm.SaveCommand.ExecuteAsync(null);
        dialogs.Asked.Should().Equal("conflict");
        target.Calls.Should().ContainSingle().Which.Overwrite.Should().BeFalse();
        vm.StatusText.Should().Be("Not saved.");
        vm.IsModified.Should().BeTrue();

        target.Results.Enqueue(AsmSaveResult.ChangedOutside);
        dialogs.Answers.Enqueue(AsmConflictAnswer.Overwrite);
        await vm.SaveCommand.ExecuteAsync(null);
        target.Calls.Select(c => (c.What, c.Overwrite)).Should().Equal(("save", false), ("save", false), ("save", true));
        vm.StatusText.Should().Be("Saved.");
        vm.IsModified.Should().BeFalse();

        await vm.ConnectCommand.ExecuteAsync(("Wave", "exit"));
        target.Results.Enqueue(AsmSaveResult.ChangedOutside);
        dialogs.Answers.Enqueue(AsmConflictAnswer.SaveAsOverride);
        dialogs.Answers.Enqueue("/tmp/out/Override.package");
        await vm.SaveCommand.ExecuteAsync(null);
        target.Calls[^1].Should().Match<SaveCall>(c => c.What == "override" && c.Path == "/tmp/out/Override.package");
        vm.StatusText.Should().Be("Saved as an override in Override.package.");
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task Save_WhenThePackageIsGone_SaysSo_AndKeepsTheEdits()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, session, dialogs) = Open(target: target);
        await vm.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
        byte[] edited = session.DocumentBytes();
        target.Results.Enqueue(AsmSaveResult.PackageGone);

        await vm.SaveCommand.ExecuteAsync(null);

        const string Text = "The package of this state machine is not open any more. Use \"Save as override\" to keep the edits.";
        dialogs.Messages.Should().Equal(Text);
        vm.StatusText.Should().Be(Text);
        vm.IsModified.Should().BeTrue();
        session.DocumentBytes().Should().Equal(edited);
        vm.CanUndo.Should().BeTrue();
    }

    [Fact]
    public async Task Save_ForAGamePackage_SavesAsAnOverride()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Game);
        var (vm, _, dialogs) = Open(target: target);
        await vm.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
        dialogs.Answers.Enqueue("/tmp/out/My Override.package");

        await vm.SaveCommand.ExecuteAsync(null);

        dialogs.Asked.Should().Equal("override package");
        target.Calls.Should().ContainSingle().Which.Should().Match<SaveCall>(c => c.What == "override" && c.Path == "/tmp/out/My Override.package");
        vm.StatusText.Should().Be("Saved as an override in My Override.package.");
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public async Task SaveAsOverride_RemembersThePackage_AndAsksOneTime()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, _, dialogs) = Open(target: target);
        await vm.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
        dialogs.Answers.Enqueue("/tmp/out/Override.package");
        await vm.SaveAsOverrideCommand.ExecuteAsync(null);

        await vm.ConnectCommand.ExecuteAsync(("Wave", "exit"));
        await vm.SaveAsOverrideCommand.ExecuteAsync(null);

        dialogs.Asked.Should().Equal("override package");
        target.Calls.Select(c => c.Path).Should().Equal("/tmp/out/Override.package", "/tmp/out/Override.package");
        vm.IsModified.Should().BeFalse();

        // A cancelled choice of the file writes nothing.
        var (other, _, otherDialogs) = Open();
        otherDialogs.Answers.Enqueue(null);
        await other.SaveAsOverrideCommand.ExecuteAsync(null);
        other.StatusText.Should().BeEmpty();
    }

    [Fact]
    public async Task SaveAsOverride_IntoTheGameFolder_IsRefused()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, _, dialogs) = Open(target: target);
        await vm.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
        target.Results.Enqueue(AsmSaveResult.RefusedGameFolder);
        dialogs.Answers.Enqueue("/game/Data/Override.package");

        await vm.SaveAsOverrideCommand.ExecuteAsync(null);

        dialogs.Messages.Should().Equal("A package in the game folder cannot be written. Choose another file.");
        vm.IsModified.Should().BeTrue();

        // The path is forgotten: the next save asks again.
        dialogs.Answers.Enqueue("/tmp/out/Override.package");
        await vm.SaveAsOverrideCommand.ExecuteAsync(null);
        dialogs.Asked.Should().Equal("override package", "override package");
        vm.StatusText.Should().Be("Saved as an override in Override.package.");
    }

    [Fact]
    public async Task SaveAsOverride_ThatCannotWriteTheFile_ShowsWhy_AndKeepsTheEdits()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, _, dialogs) = Open(target: target);
        await vm.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
        target.OverrideFailure = new UnauthorizedAccessException("Access to the path is denied.");
        dialogs.Answers.Enqueue("/tmp/out/Override.package");

        await vm.SaveAsOverrideCommand.ExecuteAsync(null);

        dialogs.Messages.Should().Equal("Access to the path is denied.");
        vm.StatusText.Should().Be("Access to the path is denied.");
        vm.IsModified.Should().BeTrue();

        target.OverrideFailure = new IOException("The disk is full.");
        dialogs.Answers.Enqueue("/tmp/out/Override.package");
        await vm.SaveAsOverrideCommand.ExecuteAsync(null);
        dialogs.Messages.Should().Equal("Access to the path is denied.", "The disk is full.");
        dialogs.Asked.Should().Equal("override package", "override package");
        vm.IsModified.Should().BeTrue();
    }

    [Theory]
    [InlineData(AsmOverrideStage.Checking)]
    [InlineData(AsmOverrideStage.Writing)]
    public async Task SaveAsOverride_AnUnexpectedFailureDuringTheCheckOrTheWrite_DoesNotLeaveTheTextOfThatStage(AsmOverrideStage stage)
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, _, dialogs) = Open(target: target);
        await vm.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
        target.OverrideStages.Add(stage);
        target.OverrideFailure = new InvalidOperationException("unexpected");
        dialogs.Answers.Enqueue("/tmp/out/Override.package");

        var save = async () => await vm.SaveAsOverrideCommand.ExecuteAsync(null);

        (await save.Should().ThrowAsync<InvalidOperationException>()).WithMessage("unexpected");
        vm.StatusText.Should().Be("Not saved.");
        vm.IsModified.Should().BeTrue();
    }

    [Fact]
    public async Task SaveAsOverride_AnUnexpectedFailureAfterTheTextFromBeforeCameBack_KeepsThatText()
    {
        // NotWriting puts the text from before the save back (a question is open, or no override package is written).
        // A failure then must not replace it with "Not saved.": that text is for a check or a write that was cut off.
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, _, dialogs) = Open(target: target);
        await vm.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
        var before = vm.StatusText;
        target.OverrideStages.AddRange([AsmOverrideStage.Checking, AsmOverrideStage.Writing, AsmOverrideStage.NotWriting]);
        target.OverrideFailure = new InvalidOperationException("unexpected");
        dialogs.Answers.Enqueue("/tmp/out/Override.package");

        var save = async () => await vm.SaveAsOverrideCommand.ExecuteAsync(null);

        (await save.Should().ThrowAsync<InvalidOperationException>()).WithMessage("unexpected");
        vm.StatusText.Should().Be(before);
        before.Should().NotBe("Not saved.");
        vm.IsModified.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveAsOverride_IntoAFileThatIsNotAPackage_SaysSo_ForgetsThePath_AndKeepsTheEdits(bool formatException)
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, _, dialogs) = Open(target: target);
        await vm.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
        target.OverrideFailure = formatException ? new PackageFormatException("Invalid DBPF magic") : new InvalidDataException("bad header");
        dialogs.Answers.Enqueue("/tmp/out/notes.txt");

        await vm.SaveAsOverrideCommand.ExecuteAsync(null);

        dialogs.Messages.Should().Equal("This file is not a package. Choose another file.");
        vm.StatusText.Should().Be("This file is not a package. Choose another file.");
        vm.IsModified.Should().BeTrue();

        // The path is forgotten: the next save asks again.
        dialogs.Answers.Enqueue("/tmp/out/Override.package");
        await vm.SaveAsOverrideCommand.ExecuteAsync(null);
        dialogs.Asked.Should().Equal("override package", "override package");
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public void TheTuningNote_SaysWhileTheTuningIsRead_AndThatGameTuningIsNotChecked()
    {
        var (vm, session, _) = Open(tuningRead: false);
        vm.TuningRead.Should().BeFalse();
        vm.TuningNote.Should().Be("The tuning of the package is being read.");
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        session.SetTuning([]);

        vm.TuningRead.Should().BeTrue();
        vm.TuningNote.Should().BeNull();
        changed.Should().Contain([nameof(vm.TuningRead), nameof(vm.TuningNote)]);

        var (game, _, _) = Open(kind: AsmPackageKind.Game);
        game.IsGamePackage.Should().BeTrue();
        game.TuningNote.Should().Be("The tuning of the game is not checked: game tuning that names a state or an actor does not follow a rename or a remove.");

        // A viewer without a session edits nothing, so it has no note.
        new AsmViewerViewModel(AsmDocument.Parse(Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine)), "key", AllClips).TuningNote.Should().BeNull();
    }

    [Fact]
    public async Task ASave_WritesTheChangedTuningWithTheDocument()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, session, dialogs) = Open(withTuning: true, target: target);
        dialogs.Answers.Enqueue("Greet");
        await vm.RenameStateCommand.ExecuteAsync("Wave");

        await vm.SaveCommand.ExecuteAsync(null);

        var call = target.Calls.Single();
        Encoding.UTF8.GetString(call.Document).Should().Contain("<State name=\"Greet\"");
        call.Tuning.Should().ContainSingle().Which.Key.Should().Be(new ResourceKey(0x62E94D38, 0, 0x1234));
        Encoding.UTF8.GetString(call.Tuning[0].Data).Should().Contain("<T>Greet</T>");
        session.ChangedTuning().Should().BeEmpty();
        vm.IsModified.Should().BeFalse();

        // An override package gets the changed tuning too.
        dialogs.Answers.Enqueue("Hello");
        await vm.RenameStateCommand.ExecuteAsync("Greet");
        dialogs.Answers.Enqueue("/tmp/out/Override.package");
        await vm.SaveAsOverrideCommand.ExecuteAsync(null);
        Encoding.UTF8.GetString(target.Calls[^1].Tuning.Single().Data).Should().Contain("<T>Hello</T>");
    }

    [Fact]
    public async Task ASaveAsOverride_ThatTheTargetPutIntoTheOpenPackage_CountsAsTheNormalSave()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, session, dialogs) = Open(target: target);
        vm.SelectStateCommand.Execute("Bow");
        dialogs.Answers.Enqueue("Wave");
        await vm.AddConnectionCommand.ExecuteAsync(null);
        target.Results.Enqueue(AsmSaveResult.SavedIntoPackage);
        dialogs.Answers.Enqueue("/mods/open.package");

        await vm.SaveAsOverrideCommand.ExecuteAsync(null);

        vm.StatusText.Should().Be("Saved.");
        vm.IsModified.Should().BeFalse();
        session.DiffersFromPackage.Should().BeFalse("the open package holds the document now");

        // Save has nothing left to write, and the open package is not remembered as an override package.
        await vm.SaveCommand.ExecuteAsync(null);
        vm.StatusText.Should().Be("Nothing to save.");
        dialogs.Answers.Enqueue(null);
        await vm.SaveAsOverrideCommand.ExecuteAsync(null);
        dialogs.Asked.Should().Equal("Connect to…", "override package", "override package");
        target.Calls.Should().ContainSingle();
    }

    [Fact]
    public async Task ASaveIntoThePackage_AfterASaveAsOverride_WritesTheRenamedDocumentAndTuning()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, _, dialogs) = Open(withTuning: true, target: target);
        dialogs.Answers.Enqueue("Greet");
        await vm.RenameStateCommand.ExecuteAsync("Wave");
        dialogs.Answers.Enqueue("/tmp/out/Override.package");
        await vm.SaveAsOverrideCommand.ExecuteAsync(null);
        vm.IsModified.Should().BeFalse();

        await vm.SaveCommand.ExecuteAsync(null);

        var call = target.Calls[^1];
        call.What.Should().Be("save");
        Encoding.UTF8.GetString(call.Document).Should().Contain("<State name=\"Greet\"");
        Encoding.UTF8.GetString(call.Tuning.Single().Data).Should().Contain("<T>Greet</T>");
        vm.StatusText.Should().Be("Saved.");

        // Now the package has it all: a second Save writes nothing.
        await vm.SaveCommand.ExecuteAsync(null);
        target.Calls.Should().HaveCount(2);
        vm.StatusText.Should().Be("Nothing to save.");
    }

    [Fact]
    public async Task ASaveAsOverride_AfterASaveIntoThePackage_HoldsTheRenamedTuning()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, _, dialogs) = Open(withTuning: true, target: target);
        dialogs.Answers.Enqueue("Greet");
        await vm.RenameStateCommand.ExecuteAsync("Wave");
        await vm.SaveCommand.ExecuteAsync(null);

        dialogs.Answers.Enqueue("/tmp/out/Override.package");
        await vm.SaveAsOverrideCommand.ExecuteAsync(null);

        var call = target.Calls[^1];
        call.What.Should().Be("override");
        Encoding.UTF8.GetString(call.Tuning.Single().Data).Should().Contain("<T>Greet</T>");
    }

    [Fact]
    public async Task ASaveAsOverride_AfterASaveIntoThePackageAndAnUndo_CarriesTheTuningWithTheOldName()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, _, dialogs) = Open(withTuning: true, target: target);
        dialogs.Answers.Enqueue("Greet");
        await vm.RenameStateCommand.ExecuteAsync("Wave");
        await vm.SaveCommand.ExecuteAsync(null);
        vm.UndoCommand.Execute(null);

        dialogs.Answers.Enqueue("/tmp/out/Override.package");
        await vm.SaveAsOverrideCommand.ExecuteAsync(null);

        // The open package names 'Greet'; the override has 'Wave' in its document and in its tuning.
        var call = target.Calls[^1];
        call.What.Should().Be("override");
        Encoding.UTF8.GetString(call.Document).Should().Contain("<State name=\"Wave\"");
        call.Tuning.Should().ContainSingle().Which.Key.Should().Be(new ResourceKey(0x62E94D38, 0, 0x1234));
        Encoding.UTF8.GetString(call.Tuning[0].Data).Should().Contain("<T>Wave</T>");
    }

    [Fact]
    public async Task Save_WithNothingThatDiffersFromThePackage_WritesNothing()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, _, _) = Open(target: target);
        await vm.SaveCommand.ExecuteAsync(null);
        target.Calls.Should().BeEmpty();
        vm.StatusText.Should().Be("Nothing to save.");
    }

    [Fact]
    public async Task ConfirmClose_AsksOnlyWhenModified_AndStaysOpenOnCancel()
    {
        var target = new FakeSaveTarget(AsmPackageKind.Mod);
        var (vm, _, dialogs) = Open(target: target);
        (await vm.ConfirmCloseAsync()).Should().BeTrue();
        dialogs.Asked.Should().BeEmpty();

        await vm.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
        dialogs.Answers.Enqueue(AsmCloseAnswer.Cancel);
        (await vm.ConfirmCloseAsync()).Should().BeFalse();

        dialogs.Answers.Enqueue(AsmCloseAnswer.Discard);
        (await vm.ConfirmCloseAsync()).Should().BeTrue();
        target.Calls.Should().BeEmpty();

        // Save closes only when it saved.
        target.Results.Enqueue(AsmSaveResult.PackageGone);
        dialogs.Answers.Enqueue(AsmCloseAnswer.Save);
        (await vm.ConfirmCloseAsync()).Should().BeFalse();

        dialogs.Answers.Enqueue(AsmCloseAnswer.Save);
        (await vm.ConfirmCloseAsync()).Should().BeTrue();
        dialogs.Asked.Should().Equal("close", "close", "close", "close");
        vm.IsModified.Should().BeFalse();
    }
}
