// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and cannot edit it.
// The dialogs of the state machine editor are a TS4Tools addition.

using Avalonia.Controls;
using Avalonia.Platform.Storage;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.Views.Viewers;

/// <summary>
/// The questions of the state machine editor as dialogs owned by its window: <see cref="AsmInputDialog"/> for what an
/// edit needs, <see cref="AsmClipPickerDialog"/> for a clip, the message dialog of the application for a question,
/// and the save picker of the system for an override package.
/// </summary>
public sealed class AsmEditorDialogs : IAsmEditorDialogs
{
    private const string Title = "State machine editor";

    private static readonly FilePickerFileType PackageFileType = new("Sims 4 Package") { Patterns = ["*.package"] };

    private readonly Window _owner;
    private readonly AsmViewerViewModel _viewModel;

    /// <param name="owner">The window of the editor, which owns each dialog.</param>
    /// <param name="viewModel">The editor, for the names that exist and the clips that the picker lists.</param>
    public AsmEditorDialogs(Window owner, AsmViewerViewModel viewModel)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    }

    private IReadOnlyCollection<string> StateNames => [.. _viewModel.Nodes.Select(n => n.Name)];

    /// <inheritdoc />
    /// <remarks>The view model asks <c>Rename actor</c> or <c>Rename state</c>: the new name cannot be one of those names.</remarks>
    public async Task<string?> AskNameAsync(string title, string label, string initial)
    {
        IReadOnlyCollection<string> taken = title.EndsWith("actor", StringComparison.Ordinal)
            ? [.. _viewModel.Actors.Select(a => a.Name)]
            : StateNames;
        var values = await AskAsync(title, new AsmInputField(label, AsmInputKind.Name, initial) { Taken = taken });
        return values?[0];
    }

    /// <inheritdoc />
    public async Task<AsmNewState?> AskNewStateAsync(IReadOnlyList<string> actors)
    {
        var values = await AskAsync("New state",
            new AsmInputField("Name", AsmInputKind.Name) { Taken = StateNames },
            new AsmInputField("Actor that plays the clip", AsmInputKind.Choice) { Options = actors },
            new AsmInputField("Clip", AsmInputKind.Clip));
        return values is null ? null : new AsmNewState(values[0], values[1], values[2]);
    }

    /// <inheritdoc />
    public async Task<(string Name, bool WithConnections)?> AskCloneAsync(string source)
    {
        var values = await AskAsync($"Clone state '{source}'",
            new AsmInputField("Name of the copy", AsmInputKind.Name) { Taken = StateNames },
            new AsmInputField("Copy the connections", AsmInputKind.Check, "true"));
        return values is null ? null : (values[0], values[1] == "true");
    }

    /// <inheritdoc />
    public async Task<string?> AskStateAsync(string title, IReadOnlyList<string> states)
    {
        if (states.Count == 0)
            return null;
        var values = await AskAsync(title, new AsmInputField("State", AsmInputKind.Choice) { Options = states });
        return values?[0];
    }

    /// <inheritdoc />
    public async Task<AsmNewSelector?> AskNewSelectorAsync(IReadOnlyList<AsmParameter> parameters)
    {
        if (parameters.Count == 0)
        {
            await ShowMessageAsync("The state machine has no parameter. Add one first with \"+ Parameter\".");
            return null;
        }
        var values = await AskAsync("Add selector",
            new AsmInputField("Parameter", AsmInputKind.Choice) { Options = [.. parameters.Select(p => p.Name)] },
            new AsmInputField("Values", AsmInputKind.List)
            {
                Optional = true,
                Hint = "One choice for each value, with commas between the values. Empty: one choice for each label of an enum parameter.",
            });
        return values is null ? null : new AsmNewSelector(values[0], AsmInputDialog.SplitList(values[1]));
    }

    /// <inheritdoc />
    public async Task<AsmNewChoice?> AskNewChoiceAsync(AsmSelector selector)
    {
        const string None = "(none: an empty choice)";
        bool random = selector.Kind == "RandomSelector";
        var values = await AskAsync("Add choice",
            new AsmInputField(random ? "Weight" : "Value", AsmInputKind.Text)
            {
                Hint = random ? "The weight of the choice in the random selector." : $"The value of '{selector.Parameter}' that selects the choice.",
            },
            new AsmInputField("Copy of", AsmInputKind.Choice) { Options = [None, .. selector.Choices.Select(c => ChoiceName(selector, c))] },
            new AsmInputField("Clip", AsmInputKind.Clip) { Optional = true, Hint = "Empty: the clips of the copy stay." });
        if (values is null)
            return null;
        return new AsmNewChoice(values[0], values[1] == None ? null : values[1], values[2].Length == 0 ? null : values[2]);
    }

    /// <inheritdoc />
    public async Task<string?> AskClipToReplaceAsync(string title, IReadOnlyList<string> clips)
    {
        if (clips.Count == 0)
            return null;
        var values = await AskAsync(title, new AsmInputField("Clip to replace", AsmInputKind.Choice) { Options = clips });
        return values?[0];
    }

    /// <summary>The name of a choice for the library: its value when no other choice has it, else <c>#n</c>.</summary>
    private static string ChoiceName(AsmSelector selector, AsmChoice choice) =>
        choice.Value is { Length: > 0 } value && !value.StartsWith('#') && selector.Choices.Count(c => c.Value == value) == 1
            ? value
            : string.Create(CultureInfo.InvariantCulture, $"#{choice.Index}");

    /// <inheritdoc />
    public Task<string?> PickClipAsync(AsmClipPickerViewModel picker) => new AsmClipPickerDialog(picker).PickAsync(_owner);

    /// <inheritdoc />
    public async Task<AsmNewActor?> AskNewActorAsync()
    {
        var values = await AskAsync("New actor",
            new AsmInputField("Name", AsmInputKind.Name) { Taken = [.. _viewModel.Actors.Select(a => a.Name)] },
            new AsmInputField("Type", AsmInputKind.Choice, "Sim") { Options = AsmDocument.ActorTypes });
        return values is null ? null : new AsmNewActor(values[0], values[1]);
    }

    /// <inheritdoc />
    public async Task<AsmNewParameter?> AskNewParameterAsync()
    {
        var values = await AskAsync("New parameter",
            new AsmInputField("Name", AsmInputKind.Name)
            {
                Taken = [.. _viewModel.Parameters.Select(p => p.Name)],
                Hint = "Usually actor:name, for example x:age.",
            },
            new AsmInputField("Type", AsmInputKind.Choice, "enum") { Options = AsmDocument.ParameterTypes },
            new AsmInputField("Labels", AsmInputKind.List) { Optional = true, Hint = "For an enum: the labels, with commas between them." },
            new AsmInputField("Default", AsmInputKind.Text) { Optional = true, Hint = "Empty: the first label of an enum, false for a bool." });
        return values is null
            ? null
            : new AsmNewParameter(values[0], values[1], AsmInputDialog.SplitList(values[2]), values[3].Length == 0 ? null : values[3]);
    }

    /// <inheritdoc />
    public async Task<bool> ConfirmAsync(string text) =>
        await ShowButtonsAsync(text, ["_Yes", "_No"], defaultIndex: 0, cancelIndex: 1) == 0;

    /// <inheritdoc />
    public async Task<bool> ConfirmSaveWithErrorsAsync(IReadOnlyList<string> newErrors)
    {
        string text = "The edits add errors that the state machine did not have when it was opened:\n\n"
            + string.Join("\n", newErrors.Select(e => "• " + e))
            + "\n\nThe game can fail to play a state machine with errors.";
        return await ShowButtonsAsync(text, ["Save _anyway", "Cancel"], defaultIndex: 1, cancelIndex: 1) == 0;
    }

    /// <inheritdoc />
    public async Task<AsmCloseAnswer> AskCloseAsync() =>
        await ShowButtonsAsync("The state machine has edits that are not saved. Save them?", ["_Save", "_Discard", "Cancel"],
            defaultIndex: 0, cancelIndex: 2) switch
        {
            0 => AsmCloseAnswer.Save,
            1 => AsmCloseAnswer.Discard,
            _ => AsmCloseAnswer.Cancel,
        };

    /// <inheritdoc />
    public async Task<AsmConflictAnswer> AskConflictAsync() =>
        await ShowButtonsAsync(
            "The state machine or its tuning changed in the package since this window read it (in the text editor, by a replace or a delete, or by another tool).\n\n"
            + "Overwrite that change, save the edits of this window as an override, or cancel?",
            ["_Overwrite", "Save as _override", "Cancel"], defaultIndex: 2, cancelIndex: 2) switch
        {
            0 => AsmConflictAnswer.Overwrite,
            1 => AsmConflictAnswer.SaveAsOverride,
            _ => AsmConflictAnswer.Cancel,
        };

    /// <inheritdoc />
    /// <remarks>An existing package can be chosen. The system asks nothing about it: the writer asks before it replaces a resource.</remarks>
    public async Task<string?> PickOverridePackageAsync()
    {
        var file = await _owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save as override",
            DefaultExtension = "package",
            FileTypeChoices = [PackageFileType],
            ShowOverwritePrompt = false,
        });
        return file?.TryGetLocalPath();
    }

    /// <inheritdoc />
    public Task ShowMessageAsync(string text) => ShowButtonsAsync(text, ["OK"], defaultIndex: 0, cancelIndex: 0);

    /// <summary>Shows an <see cref="AsmInputDialog"/>. A clip field opens the clip picker over the input dialog.</summary>
    private Task<IReadOnlyList<string>?> AskAsync(string title, params AsmInputField[] fields)
    {
        AsmInputDialog? dialog = null;
        dialog = new AsmInputDialog(title, fields, async current =>
            await new AsmClipPickerDialog(await _viewModel.CreateClipPickerAsync(current.Length == 0 ? null : current)).PickAsync(dialog!));
        return dialog.AskAsync(_owner);
    }

    private async Task<int> ShowButtonsAsync(string text, string[] labels, int defaultIndex, int cancelIndex)
    {
        var (dialog, result) = ResourceOpsDialogService.BuildButtonsDialog(text, Title, labels, defaultIndex, cancelIndex);
        await dialog.ShowDialog(_owner);
        return result();
    }
}
