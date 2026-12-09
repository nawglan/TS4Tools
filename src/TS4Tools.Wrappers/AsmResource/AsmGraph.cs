// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and draws no graph.
// The output is Mermaid flowchart text (https://mermaid.js.org/syntax/flowchart.html), a TS4Tools addition.

namespace TS4Tools.Wrappers;

/// <summary>Options of <see cref="AsmGraph.ToMermaid"/>.</summary>
public sealed class AsmGraphOptions
{
    /// <summary>When true, each state shows the clips that its controllers play.</summary>
    public bool ShowClips { get; init; } = true;

    /// <summary>The largest number of clip names in one state. The rest is shown as a count.</summary>
    public int MaxClipsPerState { get; init; } = 4;
}

/// <summary>Writes the states and connections of an animation state machine as a diagram in Mermaid text.</summary>
public static class AsmGraph
{
    private const string EntryId = "s_entry";
    private const string ExitId = "s_exit";

    /// <summary>
    /// Gives a Mermaid flowchart, left to right: one node for each state, one arrow for each connection. A state
    /// that a connection names and that is not declared is drawn with a dashed border.
    /// </summary>
    /// <remarks>
    /// The text has LF line ends. Node IDs are generated (<c>s0</c>, <c>s1</c>, ...), so a state name with any
    /// character is safe: the name is only in the quoted label.
    /// </remarks>
    public static string ToMermaid(AsmDocument document, AsmGraphOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        options ??= new AsmGraphOptions();

        var states = document.States;
        var connections = document.Connections;
        var ids = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AsmDocument.EntryState] = EntryId,
            [AsmDocument.ExitState] = ExitId,
        };
        var declared = new List<AsmState>();
        foreach (var state in states)
        {
            // A State element with the name of a built-in state is an error of the file; it is drawn as that state.
            if (ids.TryAdd(state.Name, "s" + declared.Count.ToString(CultureInfo.InvariantCulture)))
                declared.Add(state);
        }
        var missing = new List<string>();
        foreach (var name in connections.SelectMany(c => new[] { c.From, c.To }))
        {
            if (ids.TryAdd(name, "m" + missing.Count.ToString(CultureInfo.InvariantCulture)))
                missing.Add(name);
        }

        var text = new StringBuilder();
        text.Append("---\n");
        text.Append("title: \"").Append(YamlText(document.Name)).Append("\"\n");
        text.Append("---\n");
        text.Append("flowchart LR\n");
        text.Append("    ").Append(EntryId).Append("([entry])\n");
        foreach (var state in declared)
        {
            text.Append("    ").Append(ids[state.Name]).Append("[\"").Append(LabelText(state.Name));
            if (options.ShowClips)
                AppendClips(text, state, options.MaxClipsPerState);
            text.Append("\"]\n");
        }
        foreach (var name in missing)
            text.Append("    ").Append(ids[name]).Append("[\"").Append(LabelText(name)).Append("<br/>(not declared)\"]:::missing\n");
        text.Append("    ").Append(ExitId).Append("([exit])\n");

        var drawn = new HashSet<(string, string)>();
        foreach (var connection in connections)
        {
            if (drawn.Add((connection.From, connection.To)))
                text.Append("    ").Append(ids[connection.From]).Append(" --> ").Append(ids[connection.To]).Append('\n');
        }
        if (missing.Count > 0)
            text.Append("    classDef missing stroke-dasharray: 5 5\n");
        return text.ToString();
    }

    /// <summary>The controllers in the bodies of a state, in document order. Controllers in editor data are left out.</summary>
    public static IReadOnlyList<AsmController> ControllersOf(AsmState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return [.. state.Bodies
            .SelectMany(body => body.Descendants("Controller"))
            .Where(e => !e.Ancestors(AsmDocument.EditorDataElement).Any())
            .Select(AsmDocument.ReadController)];
    }

    /// <summary>
    /// The clip names that the controllers of a state play (<see cref="ControllersOf"/>), each one time (letter case
    /// does not count; the first spelling stays), in document order. A clip that is a parameter is left out. A diagram
    /// shows these clips in the box of the state.
    /// </summary>
    public static IReadOnlyList<string> ClipsOf(AsmState state) =>
        [.. ControllersOf(state)
            .Where(c => c.HasClipName)
            .Select(c => c.Clip!)
            .Distinct(StringComparer.OrdinalIgnoreCase)];

    private static void AppendClips(StringBuilder text, AsmState state, int max)
    {
        var clips = ClipsOf(state);
        foreach (var clip in clips.Take(Math.Max(0, max)))
            text.Append("<br/>").Append(LabelText(clip));
        int rest = clips.Count - Math.Max(0, max);
        if (rest > 0)
            text.Append("<br/>").Append(string.Create(CultureInfo.InvariantCulture, $"(+{rest} more)"));
    }

    /// <summary>
    /// Text for a quoted Mermaid label. Mermaid reads <c>#name;</c> as a character entity, and a label can hold
    /// HTML, so the characters with a meaning are written as entities.
    /// </summary>
    private static string LabelText(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': text.Append("#quot;"); break;
                case '<': text.Append("#lt;"); break;
                case '>': text.Append("#gt;"); break;
                case '&': text.Append("#amp;"); break;
                case '#': text.Append("#35;"); break;
                case ';': text.Append("#59;"); break;
                case '\r' or '\n' or '\t': text.Append(' '); break;
                default: text.Append(c); break;
            }
        }
        return text.ToString();
    }

    /// <summary>Text for a double-quoted YAML string on one line.</summary>
    private static string YamlText(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append("\\\\"); break;
                case '\r' or '\n' or '\t': text.Append(' '); break;
                default: text.Append(c); break;
            }
        }
        return text.ToString();
    }
}
