// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and cannot edit it.
// The edit commands of the state machine viewer, with undo and redo, are a TS4Tools addition.

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.UI.Services;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.ViewModels.Editors.AsmViewer;

/// <summary>
/// The edit commands. Each one runs one library operation (the one that <c>ts4tools asm</c> runs for the same edit)
/// through <see cref="AsmEditSession.Apply"/>, says what changed in the words of the command line, and builds the view
/// again.
/// </summary>
public sealed partial class AsmViewerViewModel
{
    /// <summary>The text when a rename comes before the read of the tuning ended.</summary>
    public const string TuningNotReadText = "The tuning of the package is still being read. Try again in a moment.";

    private readonly IAsmSaveTarget? _saveTarget;

    // True while the session runs an edit, an undo or a redo: the view is built again after it, not on each event.
    private bool _editing;

    /// <summary>True when the document (or its tuning) differs from the bytes at open or at the last save.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    private bool _isModified;

    /// <summary>The selected line of the diagram. Delete removes it before it removes a selected state.</summary>
    [ObservableProperty]
    private AsmConnectionViewModel? _selectedConnection;

    /// <summary>
    /// The questions of the editor. The window sets its dialogs here when <see cref="HasDialogs"/> is false; a view-only
    /// view model never asks.
    /// </summary>
    public IAsmEditorDialogs Dialogs { get; set; }

    /// <summary>False while <see cref="Dialogs"/> is the default that asks nothing and answers "cancel".</summary>
    public bool HasDialogs => Dialogs is not NoDialogs;

    /// <summary>
    /// The clip names of the open package, which the main window reads from its clip resources. With the clips of the
    /// state machine, they are the known clips of the clip picker. Null: the clips of the state machine only.
    /// </summary>
    public Func<Task<IReadOnlyList<string>>>? PackageClipNames { get; init; }

    /// <summary>True when the edit commands can run.</summary>
    public bool IsEditable { get; }

    /// <summary>Why a view model that could save is for viewing only, or null.</summary>
    public string? ViewOnlyReason { get; }

    public bool CanUndo => IsEditable && _session!.CanUndo;

    public bool CanRedo => IsEditable && _session!.CanRedo;

    /// <summary>True when the state machine is in a game package: a save goes into an override package.</summary>
    public bool IsGamePackage => _saveTarget?.Kind == AsmPackageKind.Game;

    /// <summary>The text of <see cref="TuningNote"/> until the read of the tuning of the package ends.</summary>
    public const string TuningBeingReadText = "The tuning of the package is being read.";

    /// <summary>The text of <see cref="TuningNote"/> for a game package, whose tuning the window does not read.</summary>
    public const string GameTuningNotCheckedText =
        "The tuning of the game is not checked: game tuning that names a state or an actor does not follow a rename or a remove.";

    /// <summary>True when the read of the tuning of the package ended (at once for a game package). False without a session.</summary>
    public bool TuningRead => _session?.TuningRead ?? false;

    /// <summary>
    /// A line about the tuning that stands beside the note of the problems: for a game package, that its tuning is not
    /// checked; else, while the tuning is being read, that it is. Null otherwise, and for a viewer without a session.
    /// </summary>
    public string? TuningNote => _session is null ? null
        : IsGamePackage ? GameTuningNotCheckedText
        : !_session.TuningRead ? TuningBeingReadText
        : TuningReadFailed ? TuningReadFailedText
        : null;

    /// <summary>The text of <see cref="TuningNote"/> when the read of the tuning of the package failed.</summary>
    public const string TuningReadFailedText =
        "The tuning of the package was not read: tuning that names a state or an actor does not follow a rename or a remove. Open the editor again to read it.";

    /// <summary>
    /// True when the read of the tuning of the package failed or was stopped (<see cref="MarkTuningReadFailed"/>):
    /// the session holds no tuning, so a rename or a remove of a state or an actor asks first, as in a game package.
    /// </summary>
    public bool TuningReadFailed { get; private set; }

    /// <summary>The read of the tuning of the package failed or was stopped: see <see cref="TuningReadFailed"/>.</summary>
    public void MarkTuningReadFailed()
    {
        TuningReadFailed = true;
        OnPropertyChanged(nameof(TuningReadFailed));
        OnPropertyChanged(nameof(TuningNote));
    }

    // True when the tuning that names this state machine is not held: a game package, or a read that failed.
    private bool TuningNotChecked => IsGamePackage || TuningReadFailed;

    // The holds that are in force, oldest first. Each close that holds the edits has its own token.
    private readonly List<(object Token, string Reason)> _holds = [];

    /// <summary>
    /// Why the edits are held (the reason of the newest hold), or null. While the main window closes the package or
    /// the application after this editor answered its question on close, no edit, undo, redo or save may change the
    /// editor: the close would drop it with no question (the window does not ask when its owner closes).
    /// </summary>
    public string? EditsHeldReason => _holds.Count > 0 ? _holds[^1].Reason : null;

    /// <summary>True while at least one hold of <see cref="HoldEdits"/> is in force.</summary>
    public bool EditsHeld => _holds.Count > 0;

    /// <summary>For tests: where a save goes.</summary>
    internal IAsmSaveTarget? SaveTargetForTesting => _saveTarget;

    /// <summary>
    /// Holds the edits: each edit, undo, redo and save refuses and shows <paramref name="reason"/> in the status line
    /// until each hold is released. Holds count: two closes that run at the same time each take their own.
    /// </summary>
    /// <returns>The token of this hold, for <see cref="ReleaseEdits"/>.</returns>
    public object HoldEdits(string reason)
    {
        ArgumentException.ThrowIfNullOrEmpty(reason);
        var token = new object();
        _holds.Add((token, reason));
        OnHoldsChanged();
        return token;
    }

    /// <summary>Ends the hold of <paramref name="token"/>. The edits stay held while another hold is in force.</summary>
    public void ReleaseEdits(object token)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (_holds.RemoveAll(h => ReferenceEquals(h.Token, token)) > 0)
            OnHoldsChanged();
    }

    private void OnHoldsChanged()
    {
        OnPropertyChanged(nameof(EditsHeldReason));
        OnPropertyChanged(nameof(EditsHeld));
    }

    /// <summary>
    /// True when an edit, an undo or a redo must not run, because a close holds the edits or a save runs: the status
    /// line then says why. Each command that changes the document calls this before its first question, so that the
    /// user does not answer for nothing, and <see cref="ApplyAsync"/> calls it again, because a save or a close can
    /// start while a question is open. A save calls <see cref="RefuseSave"/>.
    /// </summary>
    private bool RefuseEdit()
    {
        if ((EditsHeldReason ?? (IsSaving ? SaveRunningText : null)) is not { } reason)
            return false;
        StatusText = reason;
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (!CanUndo || RefuseEdit())
            return;
        string? selected = SelectedNode?.Name;
        RunInSession(_session!.Undo);
        BuildView(keepTreeOf: selected);
        StatusText = "Undone.";
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        if (!CanRedo || RefuseEdit())
            return;
        string? selected = SelectedNode?.Name;
        RunInSession(_session!.Redo);
        BuildView(keepTreeOf: selected);
        StatusText = "Redone.";
    }

    /// <summary>Asks for a target state and adds a connection from <paramref name="from"/> (or the selected state) to it.</summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task AddConnectionAsync(string? from)
    {
        from ??= SelectedNode?.Name;
        if (string.IsNullOrEmpty(from))
            return;
        var targets = Nodes.Where(n => n.Kind is AsmNodeKind.State or AsmNodeKind.Exit).Select(n => n.Name).ToList();
        if (RefuseEdit())
            return;
        if (await Dialogs.AskStateAsync("Connect to…", targets) is not { Length: > 0 } to)
            return;
        await ConnectAsync((from, to));
    }

    /// <summary>Adds a connection, for example at the end of a drag from one box to another.</summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task ConnectAsync((string From, string To) connection)
    {
        var (from, to) = connection;
        if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to))
            return;
        await ApplyAsync((document, _) =>
        {
            document.AddConnection(from, to);
            return $"added connection '{from}' -> '{to}'";
        });
    }

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task RemoveConnectionAsync(AsmConnectionViewModel? connection)
    {
        if (connection is null)
            return;
        string from = connection.From, to = connection.To;
        await ApplyAsync((document, _) =>
            string.Create(CultureInfo.InvariantCulture, $"removed {document.RemoveConnection(from, to)} connection(s) '{from}' -> '{to}'"));
    }

    /// <summary>Asks for a name, an actor and a clip, adds the state, and selects it.</summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task AddStateAsync()
    {
        var actors = CurrentDocument.Actors.Select(a => a.Name).ToList();
        if (RefuseEdit())
            return;
        if (await Dialogs.AskNewStateAsync(actors) is not { } state)
            return;
        if (state.Name.Length == 0 || state.Actor.Length == 0 || state.Clip.Length == 0)
        {
            await RefuseAsync("The name, the actor and the clip cannot be empty.");
            return;
        }
        await ApplyAsync((document, _) =>
        {
            document.AddState(state.Name, state.Actor, state.Clip);
            return $"added state '{state.Name}' (actor '{state.Actor}', clip '{state.Clip}') with 0 connection(s)";
        }, select: state.Name);
    }

    /// <summary>Asks for a name and whether to copy the connections, clones the state, and selects the copy.</summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task CloneStateAsync(string? name)
    {
        if (string.IsNullOrEmpty(name) || RefuseEdit() || await Dialogs.AskCloneAsync(name) is not { } answer)
            return;
        if (answer.Name.Length == 0)
        {
            await RefuseAsync("The name cannot be empty.");
            return;
        }
        await ApplyAsync((document, _) =>
        {
            int connections = document.CloneState(name, answer.Name, answer.WithConnections);
            return string.Create(CultureInfo.InvariantCulture,
                $"cloned state '{name}' as '{answer.Name}' with {connections} connection(s), 0 clip(s) swapped, 0 attribute(s) set");
        }, select: answer.Name);
    }

    /// <summary>
    /// Renames a state in the document and in the tuning that names it, as one step. It waits for the read of the
    /// tuning: before it ends, it says so and changes nothing.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private Task RenameStateAsync(string? name) =>
        RenameAsync("state", [.. Nodes.Select(n => n.Name)], name, (document, from, to) => document.RenameState(from, to), (tuning, id, from, to) => tuning.RenameState(id, from, to));

    /// <summary>Removes a state and its connections. It asks first when the tuning is not held (a game package, or a read of the tuning that failed).</summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private Task RemoveStateAsync(string? name) =>
        string.IsNullOrEmpty(name) ? Task.CompletedTask : RemoveStateAfterAsync(name, TuningNotChecked ? TuningQuestion(name) : null);

    /// <summary>Removes the selected connection; without one, the selected state after a question.</summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task DeleteSelectionAsync()
    {
        if (SelectedConnection is { } connection)
        {
            await RemoveConnectionAsync(connection);
            return;
        }
        if (SelectedNode is { Kind: AsmNodeKind.State, Name: var name })
            await RemoveStateAfterAsync(name, TuningNotChecked ? TuningQuestion(name) : $"Remove state '{name}'?");
    }

    private async Task RemoveStateAfterAsync(string name, string? question)
    {
        if (RefuseEdit() || (question is not null && !await Dialogs.ConfirmAsync(question)))
            return;
        await ApplyAsync((document, _) =>
            string.Create(CultureInfo.InvariantCulture, $"removed state '{name}' with {document.RemoveState(name)} connection(s)"));
    }

    /// <summary>
    /// Asks for a clip and sets it: on a choice with set-choice-clip, on a controller outside a choice with
    /// set-controller-clip. A choice that plays several clips (<see cref="AsmDocument.ClipsOfChoice"/>: also those of
    /// a controller of another actor, and those behind a <c>Reference</c>) first asks which one to replace.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task SetClipAsync(AsmTreeItemViewModel? item)
    {
        if (!IsEditable || item is not { CanSetClip: true } || StateOf(item) is not { } state || RefuseEdit())
            return;
        var element = item.Element;
        bool isChoice = item.Kind == AsmTreeItemKind.Choice;
        string? current = AsmDocument.ReadController(element).Clip;
        string? oldClip = null;
        if (isChoice)
        {
            var clips = ClipsOfChoice(state, element.Parent, () => ChoiceName(element));
            if (clips.Count > 1)
            {
                if (await Dialogs.AskClipToReplaceAsync(ClipToReplaceTitle, clips) is not { Length: > 0 } chosen)
                    return;
                oldClip = chosen;
            }
            current = oldClip ?? (clips is [var only] ? only : null);
        }
        if (await Dialogs.PickClipAsync(await CreateClipPickerAsync(current)) is not { Length: > 0 } clip)
            return;
        if (isChoice)
        {
            await ApplyAsync((document, _) =>
            {
                string selector = SelectorName(document, state, element.Parent!);
                string choice = ChoiceName(element);
                var edit = document.SetChoiceClip(state, selector, choice, clip, oldClip);
                return string.Create(CultureInfo.InvariantCulture,
                    $"state '{state}': choice '{choice}' plays '{clip}' in {edit.Controllers} controller(s)") + CopiesText(edit.Copies);
            });
            return;
        }
        await ApplyAsync((document, _) =>
        {
            string controller = ControllerName(document, state, element);
            var edit = document.SetControllerClip(state, controller, clip);
            return string.Create(CultureInfo.InvariantCulture,
                $"state '{state}': controller '{controller}' plays '{clip}' in {edit.Controllers} controller(s)") + CopiesText(edit.Copies);
        });
    }

    /// <summary>The title of the question for the clip that Set clip or Add choice replaces.</summary>
    private const string ClipToReplaceTitle = "Clip to replace";

    /// <summary>
    /// The clips that a choice of a selector plays (<see cref="AsmDocument.ClipsOfChoice"/>), or none when the choice is
    /// not found: the edit then gives the message of the library.
    /// </summary>
    /// <param name="state">The state that holds the selector.</param>
    /// <param name="selector">The element of the selector.</param>
    /// <param name="choice">Gives the name of the choice for the library; it can throw for an item that is not in the document.</param>
    private IReadOnlyList<string> ClipsOfChoice(string state, XElement? selector, Func<string> choice)
    {
        try
        {
            if (selector is null)
                return [];
            return CurrentDocument.ClipsOfChoice(state, SelectorName(CurrentDocument, state, selector), choice());
        }
        catch (AsmEditException)
        {
            return [];
        }
    }

    /// <summary>
    /// Asks for a clip that the document (or <paramref name="state"/>) plays and for a new clip, and plays the new one
    /// in each controller of that place that plays the old one: <c>replace-clip</c> (with <c>--state</c>).
    /// </summary>
    /// <param name="state">The state, or null for the whole document.</param>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task ReplaceClipAsync(string? state)
    {
        if (!IsEditable || RefuseEdit())
            return;
        IReadOnlyList<string> clips;
        try
        {
            clips = state is null
                ? CurrentDocument.ClipNames
                : [.. CurrentDocument.ControllersOf(state).Where(c => c.Controller.HasClipName).Select(c => c.Controller.Clip!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)];
        }
        catch (AsmEditException ex)
        {
            await RefuseAsync(ErrorText.Of(ex));
            return;
        }
        if (clips.Count == 0)
        {
            await RefuseAsync(state is null ? "The state machine plays no clip name." : $"State '{state}' plays no clip name.");
            return;
        }
        if (await Dialogs.AskClipToReplaceAsync("Replace clip", clips) is not { Length: > 0 } oldClip
            || await Dialogs.PickClipAsync(await CreateClipPickerAsync(oldClip)) is not { Length: > 0 } newClip)
            return;
        await ApplyAsync((document, _) => string.Create(CultureInfo.InvariantCulture,
            $"clip '{oldClip}' -> '{newClip}' in {document.ReplaceClip(oldClip, newClip, state)} controller(s)"));
    }

    /// <summary>A clip picker over the clips of the state machine and of the open package (<see cref="PackageClipNames"/>).</summary>
    /// <param name="current">The clip that the item plays now, or null.</param>
    public async Task<AsmClipPickerViewModel> CreateClipPickerAsync(string? current)
    {
        IReadOnlyList<string> package = PackageClipNames is { } names ? await names() : [];
        return new AsmClipPickerViewModel([.. CurrentDocument.ClipNames, .. package], _clips, current);
    }

    /// <summary>Asks for a parameter and its values, and puts the content of the state (or the selected one) into a selector.</summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task AddSelectorAsync(string? state)
    {
        state ??= SelectedNode?.Name;
        if (!IsEditable || string.IsNullOrEmpty(state) || RefuseEdit() || await Dialogs.AskNewSelectorAsync(CurrentDocument.Parameters) is not { } answer)
            return;
        // The library refuses an empty parameter with an ArgumentException, which is not a message for the user.
        if (answer.Parameter.Length == 0)
        {
            await RefuseAsync("The parameter cannot be empty.");
            return;
        }
        await ApplyAsync((document, _) => string.Create(CultureInfo.InvariantCulture,
            $"state '{state}': added a ParameterSelector on '{answer.Parameter}' with {document.AddSelector(state, answer.Parameter, answer.Values)} choice(s)"));
    }

    /// <summary>
    /// Asks for a value, the choice to copy and a clip, and adds the choice to the selector. With a clip, a copied choice
    /// that plays several clips first asks which one the clip replaces.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task AddChoiceAsync(AsmTreeItemViewModel? selector)
    {
        if (!IsEditable || selector is not { CanAddChoice: true } || StateOf(selector) is not { } state || RefuseEdit())
            return;
        var element = selector.Element;
        if (CurrentDocument.SelectorsOf(state).FirstOrDefault(s => s.Element == element) is not { } info
            || await Dialogs.AskNewChoiceAsync(info) is not { } answer)
            return;
        // As on the command line, a new choice has a value: the parameter value, or the weight in a RandomSelector.
        if (answer.Value.Length == 0)
        {
            await RefuseAsync("The value cannot be empty.");
            return;
        }
        string? like = string.IsNullOrEmpty(answer.Like) ? null : answer.Like;
        string? clip = string.IsNullOrEmpty(answer.Clip) ? null : answer.Clip;
        string? oldClip = null;
        if (clip is not null)
        {
            // The library copies the last choice when no choice is named.
            string copied = like ?? string.Create(CultureInfo.InvariantCulture, $"#{element.Elements("Choice").Count()}");
            var clips = ClipsOfChoice(state, element, () => copied);
            if (clips.Count > 1)
            {
                if (await Dialogs.AskClipToReplaceAsync(ClipToReplaceTitle, clips) is not { Length: > 0 } chosen)
                    return;
                oldClip = chosen;
            }
        }
        await ApplyAsync((document, _) =>
        {
            var edit = document.AddChoice(state, SelectorName(document, state, element), answer.Value, like, clip, oldClip);
            string what = string.Create(CultureInfo.InvariantCulture, $"state '{state}': added choice '{answer.Value}' (#{edit.Choice})");
            if (clip is not null)
                what += string.Create(CultureInfo.InvariantCulture, $", clip '{clip}' in {edit.Controllers} controller(s)");
            return what + CopiesText(edit.Copies);
        });
    }

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task RemoveChoiceAsync(AsmTreeItemViewModel? choice)
    {
        if (!IsEditable || choice is not { CanRemove: true } || StateOf(choice) is not { } state)
            return;
        var element = choice.Element;
        await ApplyAsync((document, _) =>
        {
            string name = ChoiceName(element);
            document.RemoveChoice(state, SelectorName(document, state, element.Parent!), name);
            return $"state '{state}': removed choice '{name}'";
        });
    }

    /// <summary>Gives a choice its own copy of the content that it plays through a <c>Reference</c>.</summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task UnshareChoiceAsync(AsmTreeItemViewModel? choice)
    {
        if (!IsEditable || choice is not { CanUnshare: true } || StateOf(choice) is not { } state)
            return;
        var element = choice.Element;
        await ApplyAsync((document, _) =>
        {
            string name = ChoiceName(element);
            int copies = document.UnshareChoice(state, SelectorName(document, state, element.Parent!), name);
            return $"state '{state}': choice '{name}' has its own content" + CopiesText(copies);
        });
    }

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task AddActorAsync()
    {
        if (!IsEditable || RefuseEdit() || await Dialogs.AskNewActorAsync() is not { } actor)
            return;
        await ApplyAsync((document, _) =>
        {
            document.AddActor(actor.Name, actor.Type);
            return $"added actor '{actor.Name}' ({actor.Type})";
        });
    }

    /// <summary>Renames an actor in the document and in the tuning that names it, as one step, as a rename of a state does.</summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private Task RenameActorAsync(string? name) =>
        RenameAsync("actor", [.. Actors.Select(a => a.Name)], name, (document, from, to) => document.RenameActor(from, to), (tuning, id, from, to) => tuning.RenameActor(id, from, to));

    /// <summary>Removes an actor that nothing uses. It asks first when the tuning is not held (a game package, or a read of the tuning that failed).</summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task RemoveActorAsync(string? name)
    {
        if (!IsEditable || string.IsNullOrEmpty(name))
            return;
        if (RefuseEdit())
            return;
        if (TuningNotChecked && !await Dialogs.ConfirmAsync(TuningQuestion(name)))
            return;
        await ApplyAsync((document, _) =>
        {
            document.RemoveActor(name);
            return $"removed actor '{name}'";
        });
    }

    /// <summary>Asks for a name, a type, labels and a default, and adds the parameter.</summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task AddParameterAsync()
    {
        if (!IsEditable || RefuseEdit() || await Dialogs.AskNewParameterAsync() is not { } answer)
            return;
        var labels = answer.Labels.Count > 0 ? answer.Labels : null;
        string? defaultValue = string.IsNullOrEmpty(answer.Default) ? null : answer.Default;
        await ApplyAsync((document, _) =>
        {
            document.AddParameter(answer.Name, answer.Type, labels, defaultValue);
            var parameter = document.Parameters.Last(p => p.Name == answer.Name);
            string what = $"added parameter '{answer.Name}' ({answer.Type}";
            if (answer.Type == "enum")
                what += $": {string.Join(", ", parameter.Labels!)}";
            return what + (parameter.Default is { } shown ? $"; default {shown})" : ")");
        });
    }

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task RemoveParameterAsync(string? name)
    {
        if (!IsEditable || string.IsNullOrEmpty(name))
            return;
        await ApplyAsync((document, _) =>
        {
            document.RemoveParameter(name);
            return $"removed parameter '{name}'";
        });
    }

    /// <summary>
    /// Renames a state or an actor in the document and in the tuning that names it, as one step. It waits for the
    /// read of the tuning: before it ends, it says so and changes nothing. It asks first when the tuning is not held (a game package, or a read of the tuning that failed).
    /// </summary>
    /// <param name="what"><c>state</c> or <c>actor</c>, for the title and the status text.</param>
    private async Task RenameAsync(string what, IReadOnlyCollection<string> taken, string? name, Func<AsmDocument, string, string, int> inDocument,
        Func<AsmTuningFile, ulong, string, string, int> inTuning)
    {
        if (!IsEditable || string.IsNullOrEmpty(name))
            return;
        if (RefuseEdit())
            return;
        if (!_session!.TuningRead)
        {
            await RefuseAsync(TuningNotReadText);
            return;
        }
        if (TuningNotChecked && !await Dialogs.ConfirmAsync(TuningQuestion(name)))
            return;
        if (await Dialogs.AskNameAsync($"Rename {what}", "New name", name, taken) is not { } newName)
            return;
        // The library refuses an empty name with an ArgumentException, which is not a message for the user.
        if (newName.Length == 0)
        {
            await RefuseAsync("The name cannot be empty.");
            return;
        }
        ulong? instance = _session.Instance;
        bool state = what == "state";
        await ApplyAsync((document, tuning) =>
        {
            int attributes = inDocument(document, name, newName);
            int values = instance is { } id ? tuning.Sum(t => inTuning(t, id, name, newName)) : 0;
            string text = string.Create(CultureInfo.InvariantCulture, $"{what} '{name}' -> '{newName}' in {attributes} attribute(s)");
            return values > 0 ? text + string.Create(CultureInfo.InvariantCulture, $", {values} tuning value(s)") : text;
        }, select: state ? newName : null, renamedFrom: state ? name : null);
    }

    /// <summary>The part of a status text that gives the copies of shared content, as on the command line.</summary>
    private static string CopiesText(int copies) =>
        copies == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $", {copies} Reference(s) replaced by a copy of the shared content");

    /// <summary>The name of the state that holds the element of a tree item.</summary>
    private static string? StateOf(AsmTreeItemViewModel item) => (string?)item.Element.Ancestors("State").LastOrDefault()?.Attribute("name");

    /// <summary>
    /// The name of a selector for the library: its <c>unique_id</c> when no other selector of the state has it, else
    /// <c>#n</c>. Read again from <see cref="AsmDocument.SelectorsOf"/>, because a number changes with an edit.
    /// </summary>
    private static string SelectorName(AsmDocument document, string state, XElement element)
    {
        var selectors = document.SelectorsOf(state);
        var selector = selectors.FirstOrDefault(s => s.Element == element) ?? throw new AsmEditException(NotInDocumentText);
        return selector.Id is { Length: > 0 } id && !id.StartsWith('#')
            && selectors.Count(s => (string?)s.Element.Attribute("unique_id") == id || (string?)s.Element.Attribute("id") == id) == 1
            ? id
            : string.Create(CultureInfo.InvariantCulture, $"#{selector.Index}");
    }

    /// <summary>The name of a choice for the library: its value when no other choice of the selector has it, else <c>#n</c>.</summary>
    private static string ChoiceName(XElement choice)
    {
        var choices = choice.Parent?.Elements("Choice").ToList() ?? throw new AsmEditException(NotInDocumentText);
        return (string?)choice.Attribute("value") is { Length: > 0 } value && !value.StartsWith('#')
            && choices.Count(c => (string?)c.Attribute("value") == value) == 1
            ? value
            : string.Create(CultureInfo.InvariantCulture, $"#{choices.IndexOf(choice) + 1}");
    }

    /// <summary>The name of a controller for the library: its <c>unique_id</c> when no other controller of the state has it, else <c>#n</c>.</summary>
    private static string ControllerName(AsmDocument document, string state, XElement element)
    {
        var controllers = document.ControllersOf(state);
        var controller = controllers.FirstOrDefault(c => c.Element == element) ?? throw new AsmEditException(NotInDocumentText);
        return controller.Id is { Length: > 0 } id && !id.StartsWith('#') && controllers.Count(c => c.Id == id) == 1
            ? id
            : string.Create(CultureInfo.InvariantCulture, $"#{controller.Index}");
    }

    private const string NotInDocumentText = "The item is not in the state machine any more.";

    private string TuningQuestion(string name) => IsGamePackage
        ? $"The tuning of the game is not read. Game tuning that names '{name}' will not follow. Go on?"
        : $"The tuning of the package was not read. Tuning that names '{name}' will not follow. Go on?";

    /// <summary>
    /// Runs one edit in the session and builds the view again. A refused edit shows its message and changes nothing.
    /// </summary>
    /// <param name="edit">The library call or calls. It returns the status text.</param>
    /// <param name="select">The state that the edit made, to select it; null keeps the selected state.</param>
    /// <param name="renamedFrom">The old name of a renamed state, whose content tree keeps its open items.</param>
    private async Task ApplyAsync(Func<AsmDocument, IReadOnlyList<AsmTuningFile>, string> edit, string? select = null, string? renamedFrom = null)
    {
        // A command that is called directly (not through the button) on a view model for viewing only.
        if (!IsEditable || RefuseEdit())
            return;
        string? selected = SelectedNode?.Name;
        AsmEditOutcome outcome;
        try
        {
            outcome = RunInSession(() => _session!.Apply(edit));
        }
        catch
        {
            // The session loaded the stored bytes again: the view must show that document.
            BuildView(keepTreeOf: selected);
            throw;
        }
        StatusText = outcome.Message;
        if (!outcome.Ok)
        {
            BuildView(keepTreeOf: selected);
            await Dialogs.ShowMessageAsync(outcome.Message);
            return;
        }
        BuildView(select, select is null ? selected : renamedFrom);
    }

    private void RunInSession(Action action) => RunInSession(() =>
    {
        action();
        return true;
    });

    private T RunInSession<T>(Func<T> action)
    {
        _editing = true;
        try
        {
            return action();
        }
        finally
        {
            _editing = false;
        }
    }

    private async Task RefuseAsync(string text)
    {
        StatusText = text;
        await Dialogs.ShowMessageAsync(text);
    }

    private void OnSessionChanged(object? sender, EventArgs e)
    {
        UpdateEditState();
        OnPropertyChanged(nameof(TuningRead));
        OnPropertyChanged(nameof(TuningNote));
        // The read of the tuning ended, or a save: the problems of the tuning can change. After an edit, the view is
        // built again by the edit.
        if (!_editing)
            RefreshProblems();
    }

    private void UpdateEditState()
    {
        IsModified = _session!.IsModified;
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The questions of a view-only view model: it asks nothing, so each answer is "cancel".</summary>
    private sealed class NoDialogs : IAsmEditorDialogs
    {
        public static readonly NoDialogs Instance = new();

        public Task<string?> AskNameAsync(string title, string label, string initial, IReadOnlyCollection<string> taken) => Task.FromResult<string?>(null);

        public Task<AsmNewState?> AskNewStateAsync(IReadOnlyList<string> actors) => Task.FromResult<AsmNewState?>(null);

        public Task<(string Name, bool WithConnections)?> AskCloneAsync(string source) =>
            Task.FromResult<(string Name, bool WithConnections)?>(null);

        public Task<string?> AskStateAsync(string title, IReadOnlyList<string> states) => Task.FromResult<string?>(null);

        public Task<AsmNewSelector?> AskNewSelectorAsync(IReadOnlyList<AsmParameter> parameters) => Task.FromResult<AsmNewSelector?>(null);

        public Task<AsmNewChoice?> AskNewChoiceAsync(AsmSelector selector) => Task.FromResult<AsmNewChoice?>(null);

        public Task<string?> AskClipToReplaceAsync(string title, IReadOnlyList<string> clips) => Task.FromResult<string?>(null);

        public Task<string?> PickClipAsync(AsmClipPickerViewModel picker) => Task.FromResult<string?>(null);

        public Task<AsmNewActor?> AskNewActorAsync() => Task.FromResult<AsmNewActor?>(null);

        public Task<AsmNewParameter?> AskNewParameterAsync() => Task.FromResult<AsmNewParameter?>(null);

        public Task<bool> ConfirmAsync(string text) => Task.FromResult(false);

        public Task<bool> ConfirmSaveWithErrorsAsync(IReadOnlyList<string> newErrors) => Task.FromResult(false);

        public Task<AsmCloseAnswer> AskCloseAsync() => Task.FromResult(AsmCloseAnswer.Cancel);

        public Task<AsmConflictAnswer> AskConflictAsync() => Task.FromResult(AsmConflictAnswer.Cancel);

        public Task<string?> PickOverridePackageAsync() => Task.FromResult<string?>(null);

        public Task ShowMessageAsync(string text) => Task.CompletedTask;
    }
}
