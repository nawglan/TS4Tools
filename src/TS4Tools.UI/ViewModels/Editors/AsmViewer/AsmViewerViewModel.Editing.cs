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

    /// <summary>The questions of the editor. The window sets its dialogs here; a view-only view model never asks.</summary>
    public IAsmEditorDialogs Dialogs { get; set; }

    /// <summary>True when the edit commands can run.</summary>
    public bool IsEditable { get; }

    /// <summary>Why a view model that could save is for viewing only, or null.</summary>
    public string? ViewOnlyReason { get; }

    public bool CanUndo => IsEditable && _session!.CanUndo;

    public bool CanRedo => IsEditable && _session!.CanRedo;

    private bool IsGamePackage => _saveTarget?.Kind == AsmPackageKind.Game;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        string? selected = SelectedNode?.Name;
        RunInSession(_session!.Undo);
        BuildView(keepTreeOf: selected);
        StatusText = "Undone.";
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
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
        if (string.IsNullOrEmpty(name) || await Dialogs.AskCloneAsync(name) is not { } answer)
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
    private async Task RenameStateAsync(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return;
        if (!_session!.TuningRead)
        {
            await RefuseAsync(TuningNotReadText);
            return;
        }
        if (IsGamePackage && !await Dialogs.ConfirmAsync(GameTuningQuestion(name)))
            return;
        if (await Dialogs.AskNameAsync("Rename state", "New name", name) is not { } newName)
            return;
        // The library refuses an empty name with an ArgumentException, which is not a message for the user.
        if (newName.Length == 0)
        {
            await RefuseAsync("The name cannot be empty.");
            return;
        }
        ulong? instance = _session.Instance;
        await ApplyAsync((document, tuning) =>
        {
            int attributes = document.RenameState(name, newName);
            int values = instance is { } id ? tuning.Sum(t => t.RenameState(id, name, newName)) : 0;
            string what = string.Create(CultureInfo.InvariantCulture, $"state '{name}' -> '{newName}' in {attributes} attribute(s)");
            return values > 0 ? what + string.Create(CultureInfo.InvariantCulture, $", {values} tuning value(s)") : what;
        }, select: newName, renamedFrom: name);
    }

    /// <summary>Removes a state and its connections. In a game package it asks first.</summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private Task RemoveStateAsync(string? name) =>
        string.IsNullOrEmpty(name) ? Task.CompletedTask : RemoveStateAfterAsync(name, IsGamePackage ? GameTuningQuestion(name) : null);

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
            await RemoveStateAfterAsync(name, IsGamePackage ? GameTuningQuestion(name) : $"Remove state '{name}'?");
    }

    private async Task RemoveStateAfterAsync(string name, string? question)
    {
        if (question is not null && !await Dialogs.ConfirmAsync(question))
            return;
        await ApplyAsync((document, _) =>
            string.Create(CultureInfo.InvariantCulture, $"removed state '{name}' with {document.RemoveState(name)} connection(s)"));
    }

    private static string GameTuningQuestion(string name) =>
        $"The tuning of the game is not read. Game tuning that names '{name}' will not follow. Go on?";

    /// <summary>
    /// Runs one edit in the session and builds the view again. A refused edit shows its message and changes nothing.
    /// </summary>
    /// <param name="edit">The library call or calls. It returns the status text.</param>
    /// <param name="select">The state that the edit made, to select it; null keeps the selected state.</param>
    /// <param name="renamedFrom">The old name of a renamed state, whose content tree keeps its open items.</param>
    private async Task ApplyAsync(Func<AsmDocument, IReadOnlyList<AsmTuningFile>, string> edit, string? select = null, string? renamedFrom = null)
    {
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

        public Task<string?> AskNameAsync(string title, string label, string initial) => Task.FromResult<string?>(null);

        public Task<AsmNewState?> AskNewStateAsync(IReadOnlyList<string> actors) => Task.FromResult<AsmNewState?>(null);

        public Task<(string Name, bool WithConnections)?> AskCloneAsync(string source) =>
            Task.FromResult<(string Name, bool WithConnections)?>(null);

        public Task<string?> AskStateAsync(string title, IReadOnlyList<string> states) => Task.FromResult<string?>(null);

        public Task<AsmNewSelector?> AskNewSelectorAsync(IReadOnlyList<AsmParameter> parameters) => Task.FromResult<AsmNewSelector?>(null);

        public Task<AsmNewChoice?> AskNewChoiceAsync(AsmSelector selector) => Task.FromResult<AsmNewChoice?>(null);

        public Task<string?> PickClipAsync(string? current) => Task.FromResult<string?>(null);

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
