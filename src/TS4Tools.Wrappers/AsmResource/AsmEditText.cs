// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: legacy shows a state machine as text and has no edit commands. The status
// texts of the edits were string literals in src/TS4Tools.Cli/Commands/AsmCommand.cs (EditAsync) and in
// src/TS4Tools.UI/ViewModels/Editors/AsmViewer/AsmViewerViewModel.Editing.cs. They are here now, so that the command
// line and the state machine editor say the same thing about the same edit.

namespace TS4Tools.Wrappers;

/// <summary>
/// The status text of each edit of a state machine, built from the arguments and the result of the library edit. The
/// command line writes it as <c>&lt;source&gt;: changed: &lt;text&gt;</c> and the state machine editor shows it in
/// its status line. The texts are documented in <c>docs/agent-guide.md</c>, so a change here is a change of the
/// documented output. Numbers use the invariant culture.
/// </summary>
public static class AsmEditText
{
    /// <summary>The text of <see cref="AsmDocument.RenameState"/>.</summary>
    /// <param name="from">The old name.</param>
    /// <param name="to">The new name.</param>
    /// <param name="attributes">The result of the edit: the number of attributes that changed.</param>
    public static string RenameState(string from, string to, int attributes) =>
        string.Create(CultureInfo.InvariantCulture, $"state '{from}' -> '{to}' in {attributes} attribute(s)");

    /// <summary>The text of <see cref="AsmDocument.RenameActor"/>.</summary>
    /// <param name="from">The old name.</param>
    /// <param name="to">The new name.</param>
    /// <param name="attributes">The result of the edit: the number of attributes that changed.</param>
    public static string RenameActor(string from, string to, int attributes) =>
        string.Create(CultureInfo.InvariantCulture, $"actor '{from}' -> '{to}' in {attributes} attribute(s)");

    /// <summary>
    /// What the state machine editor adds to the text of a rename when tuning values changed too: the sum over the
    /// tuning files, at the end of the same line. Nothing for 0. The command line writes
    /// <see cref="RenameTuningValues"/> on one line for each tuning file instead.
    /// </summary>
    /// <param name="values">The number of tuning values that changed.</param>
    public static string TuningValuesSuffix(int values) =>
        values == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $", {values} tuning value(s)");

    /// <summary>The text that the command line writes for one tuning file that a rename changed.</summary>
    /// <param name="count">The number of values that changed in the file.</param>
    /// <param name="from">The old name.</param>
    /// <param name="to">The new name.</param>
    public static string RenameTuningValues(int count, string from, string to) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} tuning value(s) '{from}' -> '{to}'");

    /// <summary>The text of <see cref="AsmDocument.ReplaceClip"/>.</summary>
    /// <param name="oldClip">The clip that was replaced.</param>
    /// <param name="newClip">The new clip.</param>
    /// <param name="controllers">The result of the edit: the number of controllers that changed.</param>
    public static string ReplaceClip(string oldClip, string newClip, int controllers) =>
        string.Create(CultureInfo.InvariantCulture, $"clip '{oldClip}' -> '{newClip}' in {controllers} controller(s)");

    /// <summary>The text of <see cref="AsmDocument.CloneState"/> and the swaps and attribute changes that follow it.</summary>
    /// <param name="source">The state that was copied.</param>
    /// <param name="name">The name of the copy.</param>
    /// <param name="connections">The result of the clone: the number of connections that were copied.</param>
    /// <param name="clipsSwapped">The number of controllers that got another clip (0 without a swap).</param>
    /// <param name="attributesSet">The number of attributes that were set (0 without a change).</param>
    public static string CloneState(string source, string name, int connections, int clipsSwapped, int attributesSet) =>
        string.Create(CultureInfo.InvariantCulture,
            $"cloned state '{source}' as '{name}' with {connections} connection(s), {clipsSwapped} clip(s) swapped, {attributesSet} attribute(s) set");

    /// <summary>The text of <see cref="AsmDocument.AddState"/> and the connections that follow it.</summary>
    /// <param name="name">The new state.</param>
    /// <param name="actor">The actor of its controller.</param>
    /// <param name="clip">The clip of its controller.</param>
    /// <param name="connections">The number of connections that were added.</param>
    public static string AddState(string name, string actor, string clip, int connections) =>
        string.Create(CultureInfo.InvariantCulture,
            $"added state '{name}' (actor '{actor}', clip '{clip}') with {connections} connection(s)");

    /// <summary>The text of <see cref="AsmDocument.AddSelector"/>.</summary>
    /// <param name="state">The state that got the selector.</param>
    /// <param name="parameter">The parameter that the selector uses.</param>
    /// <param name="choices">The result of the edit: the number of choices.</param>
    public static string AddSelector(string state, string parameter, int choices) =>
        string.Create(CultureInfo.InvariantCulture,
            $"state '{state}': added a ParameterSelector on '{parameter}' with {choices} choice(s)");

    /// <summary>The text of <see cref="AsmDocument.AddChoice"/>.</summary>
    /// <param name="state">The state of the selector.</param>
    /// <param name="value">The value (or weight) of the new choice.</param>
    /// <param name="edit">The result of the edit.</param>
    /// <param name="clip">The clip that was given for the new choice, or null. It adds the clip part.</param>
    public static string AddChoice(string state, string value, AsmChoiceEdit edit, string? clip)
    {
        string text = string.Create(CultureInfo.InvariantCulture, $"state '{state}': added choice '{value}' (#{edit.Choice})");
        if (clip is not null)
            text += string.Create(CultureInfo.InvariantCulture, $", clip '{clip}' in {edit.Controllers} controller(s)");
        return text + CopiesText(edit.Copies);
    }

    /// <summary>The text of <see cref="AsmDocument.RemoveChoice"/>.</summary>
    /// <param name="state">The state of the selector.</param>
    /// <param name="choice">The removed choice.</param>
    public static string RemoveChoice(string state, string choice) =>
        $"state '{state}': removed choice '{choice}'";

    /// <summary>The text of <see cref="AsmDocument.SetChoiceClip"/>.</summary>
    /// <param name="state">The state of the selector.</param>
    /// <param name="choice">The choice.</param>
    /// <param name="clip">The new clip.</param>
    /// <param name="edit">The result of the edit.</param>
    public static string SetChoiceClip(string state, string choice, string clip, AsmChoiceEdit edit) =>
        string.Create(CultureInfo.InvariantCulture,
            $"state '{state}': choice '{choice}' plays '{clip}' in {edit.Controllers} controller(s)") + CopiesText(edit.Copies);

    /// <summary>The text of <see cref="AsmDocument.SetControllerClip"/>.</summary>
    /// <param name="state">The state of the controller.</param>
    /// <param name="controller">The controller (its <c>unique_id</c> or <c>#n</c>).</param>
    /// <param name="clip">The new clip.</param>
    /// <param name="edit">The result of the edit.</param>
    public static string SetControllerClip(string state, string controller, string clip, AsmControllerEdit edit) =>
        string.Create(CultureInfo.InvariantCulture,
            $"state '{state}': controller '{controller}' plays '{clip}' in {edit.Controllers} controller(s)") + CopiesText(edit.Copies);

    /// <summary>The text of <see cref="AsmDocument.RemoveState"/>.</summary>
    /// <param name="name">The removed state.</param>
    /// <param name="connections">The result of the edit: the number of connections that went with it.</param>
    public static string RemoveState(string name, int connections) =>
        string.Create(CultureInfo.InvariantCulture, $"removed state '{name}' with {connections} connection(s)");

    /// <summary>The text of <see cref="AsmDocument.AddActor"/>.</summary>
    /// <param name="name">The new actor.</param>
    /// <param name="type">Its type.</param>
    public static string AddActor(string name, string type) => $"added actor '{name}' ({type})";

    /// <summary>The text of <see cref="AsmDocument.RemoveActor"/>.</summary>
    /// <param name="name">The removed actor.</param>
    public static string RemoveActor(string name) => $"removed actor '{name}'";

    /// <summary>The text of <see cref="AsmDocument.AddParameter"/>.</summary>
    /// <param name="parameter">The parameter that was added, as the document holds it.</param>
    public static string AddParameter(AsmParameter parameter)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        string text = $"added parameter '{parameter.Name}' ({parameter.Type}";
        if (parameter.Type == "enum")
            text += $": {string.Join(", ", parameter.Labels!)}";
        return text + (parameter.Default is { } shown ? $"; default {shown})" : ")");
    }

    /// <summary>The text of <see cref="AsmDocument.RemoveParameter"/>.</summary>
    /// <param name="name">The removed parameter.</param>
    public static string RemoveParameter(string name) => $"removed parameter '{name}'";

    /// <summary>The text of <see cref="AsmDocument.UnshareChoice"/>.</summary>
    /// <param name="state">The state of the selector.</param>
    /// <param name="choice">The choice.</param>
    /// <param name="copies">The result of the edit: the number of <c>Reference</c> elements that became a copy.</param>
    public static string UnshareChoice(string state, string choice, int copies) =>
        $"state '{state}': choice '{choice}' has its own content" + CopiesText(copies);

    /// <summary>The text of <see cref="AsmDocument.AddConnection"/>.</summary>
    /// <param name="from">The state that the connection starts at.</param>
    /// <param name="to">The state that it ends at.</param>
    public static string Connect(string from, string to) => $"added connection '{from}' -> '{to}'";

    /// <summary>The text of <see cref="AsmDocument.RemoveConnection"/>.</summary>
    /// <param name="from">The state that the connection started at.</param>
    /// <param name="to">The state that it ended at.</param>
    /// <param name="removed">The result of the edit: the number of connections that were removed.</param>
    public static string Disconnect(string from, string to, int removed) =>
        string.Create(CultureInfo.InvariantCulture, $"removed {removed} connection(s) '{from}' -> '{to}'");

    /// <summary>The part of an edit text that gives the copies of shared content, or nothing when there is none.</summary>
    private static string CopiesText(int copies) =>
        copies == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $", {copies} Reference(s) replaced by a copy of the shared content");
}
