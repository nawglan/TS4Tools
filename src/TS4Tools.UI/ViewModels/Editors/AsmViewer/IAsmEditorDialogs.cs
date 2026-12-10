// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and cannot edit it.
// The questions of the state machine editor are a TS4Tools addition.

using TS4Tools.Wrappers;

namespace TS4Tools.UI.ViewModels.Editors.AsmViewer;

/// <summary>What a new state needs: its name, the actor that plays the clip, and the clip.</summary>
public sealed record AsmNewState(string Name, string Actor, string Clip);

/// <summary>What a new selector needs: the parameter and its values.</summary>
public sealed record AsmNewSelector(string Parameter, IReadOnlyList<string> Values);

/// <summary>What a new choice needs: its value, the choice to copy (or null), and its clip (or null).</summary>
public sealed record AsmNewChoice(string Value, string? Like, string? Clip);

/// <summary>What a new actor needs: its name and type.</summary>
public sealed record AsmNewActor(string Name, string Type);

/// <summary>What a new parameter needs: its name, type, labels and default.</summary>
public sealed record AsmNewParameter(string Name, string Type, IReadOnlyList<string> Labels, string? Default);

/// <summary>The answer to the question on close of a window with edits that are not saved.</summary>
public enum AsmCloseAnswer
{
    Save,
    Discard,
    Cancel,
}

/// <summary>The answer when the resource changed outside the editor since it was read.</summary>
public enum AsmConflictAnswer
{
    Overwrite,
    SaveAsOverride,
    Cancel,
}

/// <summary>
/// The questions of the editor. The window gives dialogs; a test gives fixed answers. Null means that the user
/// cancelled.
/// </summary>
public interface IAsmEditorDialogs
{
    /// <summary>Asks for a name.</summary>
    /// <param name="taken">The names that the answer cannot be: those of the items of the same kind.</param>
    Task<string?> AskNameAsync(string title, string label, string initial, IReadOnlyCollection<string> taken);

    Task<AsmNewState?> AskNewStateAsync(IReadOnlyList<string> actors);

    Task<(string Name, bool WithConnections)?> AskCloneAsync(string source);

    /// <summary>Asks for one of <paramref name="states"/>, for example the target of "Connect to…".</summary>
    Task<string?> AskStateAsync(string title, IReadOnlyList<string> states);

    Task<AsmNewSelector?> AskNewSelectorAsync(IReadOnlyList<AsmParameter> parameters);

    Task<AsmNewChoice?> AskNewChoiceAsync(AsmSelector selector);

    /// <summary>
    /// Asks for one of <paramref name="clips"/>: the clip that an edit replaces (Replace clip, or Set clip and Add
    /// choice on a choice that plays several clips).
    /// </summary>
    Task<string?> AskClipToReplaceAsync(string title, IReadOnlyList<string> clips);

    /// <summary>Shows the clip picker. The view model makes the picker with the clips that it knows.</summary>
    Task<string?> PickClipAsync(AsmClipPickerViewModel picker);

    Task<AsmNewActor?> AskNewActorAsync();

    Task<AsmNewParameter?> AskNewParameterAsync();

    Task<bool> ConfirmAsync(string text);

    /// <summary>Shows the errors that the document did not have when it was opened. True: save anyway.</summary>
    Task<bool> ConfirmSaveWithErrorsAsync(IReadOnlyList<string> newErrors);

    Task<AsmCloseAnswer> AskCloseAsync();

    Task<AsmConflictAnswer> AskConflictAsync();

    Task<string?> PickOverridePackageAsync();

    Task ShowMessageAsync(string text);
}
