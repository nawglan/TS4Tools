// Source: legacy_references/Sims4Tools/s4pi Wrappers/JazzResource/JazzResource.cs lines 135-1189
// Legacy has no counterpart for this file: neither s4pi nor s4pe checks a state machine. The rules come from game
// data. Each rule that is an error holds for all 667 XML state machines of the base game, EP01, GP01 and SP01
// (game version of December 2026). A property that some game files do not have is a warning or a note.

namespace TS4Tools.Wrappers;

/// <summary>How serious an <see cref="AsmIssue"/> is.</summary>
public enum AsmSeverity
{
    /// <summary>A fact that is unusual but occurs in game data.</summary>
    Note,

    /// <summary>A probable defect. Some game files have it.</summary>
    Warning,

    /// <summary>A defect: a reference to something that does not exist, or text that cannot be read.</summary>
    Error,
}

/// <summary>One finding of <see cref="AsmValidator"/>.</summary>
/// <param name="Rule">The rule ID, for example <c>ASM010</c>.</param>
/// <param name="Severity">How serious the finding is.</param>
/// <param name="Message">The finding in words.</param>
/// <param name="Line">The line in the source text (1-based), or 0.</param>
/// <param name="Column">The column in the source text (1-based), or 0.</param>
public sealed record AsmIssue(string Rule, AsmSeverity Severity, string Message, int Line, int Column)
{
    /// <summary>
    /// The names of the states that the finding applies to, without repeats, in document order. Empty for a finding at
    /// a connection, an actor, a parameter or the root.
    /// </summary>
    public IReadOnlyList<string> States { get; init; } = [];

    /// <summary>
    /// Two findings are equal when all their values are equal. The states are compared name by name, so that the
    /// findings of two runs on the same document are equal (a record compares a list by reference, not by content).
    /// This method and <see cref="GetHashCode"/> are written by hand: add each new member of the record to both.
    /// </summary>
    public bool Equals(AsmIssue? other) =>
        other is not null && Rule == other.Rule && Severity == other.Severity && Message == other.Message
        && Line == other.Line && Column == other.Column && States.SequenceEqual(other.States, StringComparer.Ordinal);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Rule, StringComparer.Ordinal);
        hash.Add(Severity);
        hash.Add(Message, StringComparer.Ordinal);
        hash.Add(Line);
        hash.Add(Column);
        foreach (string state in States) hash.Add(state, StringComparer.Ordinal);
        return hash.ToHashCode();
    }
}

/// <summary>What <see cref="AsmValidator.Validate(AsmDocument, AsmValidationOptions?)"/> can use besides the document.</summary>
public sealed class AsmValidationOptions
{
    /// <summary>
    /// Tells if a clip with this name exists. Null when the caller cannot look clips up: then no clip is reported.
    /// </summary>
    public Func<string, bool>? ClipExists { get; init; }

    /// <summary>The instance ID of the resource, to compare with the hash of the name. Null to skip that note.</summary>
    public ulong? Instance { get; init; }
}

/// <summary>One finding of the tuning checks (ASM071, ASM072) with the tuning resource that it is in.</summary>
/// <param name="Tuning">The tuning resource.</param>
/// <param name="Issue">The finding. Its message does not hold the source of the tuning. Its line and column are those in the tuning.</param>
public sealed record AsmTuningFinding(IAsmTuning Tuning, AsmIssue Issue)
{
    /// <summary>The finding with the source of the tuning at the start of its message, as the list of one state machine shows it.</summary>
    public AsmIssue WithSource() => Issue with { Message = Tuning.Source + ": " + Issue.Message };
}

/// <summary>Checks an animation state machine for references that do not resolve and for text that cannot be read.</summary>
/// <remarks>
/// <list type="table">
/// <item><term>ASM002</term><description>error: the root has no <c>name</c></description></item>
/// <item><term>ASM010</term><description>error: a <c>Connection</c> names a state that does not exist</description></item>
/// <item><term>ASM011</term><description>error: a state is declared twice or has two bodies</description></item>
/// <item><term>ASM012</term><description>warning: a state has a declaration and no body, or a body and no declaration</description></item>
/// <item><term>ASM013</term><description>warning: a state cannot be reached from <c>entry</c></description></item>
/// <item><term>ASM014</term><description>warning: <c>exit</c> cannot be reached from <c>entry</c></description></item>
/// <item><term>ASM020</term><description>error: two actors have the same name</description></item>
/// <item><term>ASM021</term><description>error: a <c>target</c>, <c>MapNamespace</c> or <c>PostureManifest</c> names an actor that does not exist</description></item>
/// <item><term>ASM030</term><description>error: two parameters have the same name</description></item>
/// <item><term>ASM031</term><description>error: a <c>ParameterSelector</c> uses a parameter that is not declared</description></item>
/// <item><term>ASM032</term><description>warning: a <c>Choice</c> value is not one of the labels of its parameter</description></item>
/// <item><term>ASM033</term><description>error: a <c>PostureSelector</c> parameter is not declared and is not <c>actor:posture</c></description></item>
/// <item><term>ASM034</term><description>warning: the prefix of a parameter name is not an actor</description></item>
/// <item><term>ASM040</term><description>error: a <c>controller</c> expression cannot be read</description></item>
/// <item><term>ASM041</term><description>warning: a clip was not found</description></item>
/// <item><term>ASM050</term><description>note: two or more elements have the same <c>unique_id</c> (no game file has this, but mods that work in the game do)</description></item>
/// <item><term>ASM060</term><description>note: the instance ID is not the hash of the name, with or without the top bit that mods set</description></item>
/// </list>
/// </remarks>
public static class AsmValidator
{
    /// <summary>Mods set the top bit of a hashed instance ID, so that the ID is not one of the game.</summary>
    private const ulong HighBit = 0x8000_0000_0000_0000UL;

    /// <summary>
    /// Checks one state machine with the tuning that names it: the findings of
    /// <see cref="Validate(AsmDocument, AsmValidationOptions?)"/>, then ASM071 and ASM072 of each tuning resource
    /// (<see cref="TuningFindings"/>), with the source of the tuning at the start of the message.
    /// </summary>
    /// <param name="document">The state machine.</param>
    /// <param name="tuning">The tuning to check. A resource that does not name the state machine adds nothing.</param>
    /// <param name="instance">
    /// The instance of the state machine. Tuning names a state machine by its instance, so the caller must give it:
    /// with null (a state machine with no key) no tuning is checked.
    /// </param>
    /// <param name="clipExists">See <see cref="AsmValidationOptions.ClipExists"/>.</param>
    public static IReadOnlyList<AsmIssue> Validate(AsmDocument document, IEnumerable<IAsmTuning> tuning, ulong? instance,
        Func<string, bool>? clipExists = null)
    {
        ArgumentNullException.ThrowIfNull(tuning);
        var issues = Validate(document, new AsmValidationOptions { Instance = instance, ClipExists = clipExists }).ToList();
        issues.AddRange(TuningFindings(document, tuning, instance).Select(f => f.WithSource()));
        return issues;
    }

    /// <summary>
    /// ASM071 and ASM072 of one state machine: each state or actor that tuning names for its instance and that the
    /// state machine does not have. This is the one rule for the tuning errors: <c>asm check</c>, each edit of the
    /// command line and the state machine editor all get them from here.
    /// </summary>
    /// <param name="document">The state machine.</param>
    /// <param name="tuning">The tuning to check, as files or as summaries from <see cref="AsmTuningCache"/>.</param>
    /// <param name="instance">The instance of the state machine. With null, no tuning is checked.</param>
    /// <returns>
    /// The findings in the order of <paramref name="tuning"/>, and for one resource in the order of its references.
    /// The message of a finding does not hold the source of the tuning (see <see cref="AsmTuningFinding.WithSource"/>).
    /// </returns>
    public static IReadOnlyList<AsmTuningFinding> TuningFindings(AsmDocument document, IEnumerable<IAsmTuning> tuning, ulong? instance)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(tuning);
        var findings = new List<AsmTuningFinding>();
        if (instance is not { } named)
            return findings;
        foreach (var resource in tuning)
        {
            foreach (var names in resource.Names.Where(n => n.IsFor(named)))
                findings.AddRange(names.Validate(document).Select(issue => new AsmTuningFinding(resource, issue)));
        }
        return findings;
    }

    /// <summary>
    /// The errors of one state machine with its tuning, each as <c>rule: message</c>, in the order of the findings
    /// of <see cref="Validate(AsmDocument, IEnumerable{IAsmTuning}, ulong?, Func{string, bool}?)"/>. This is the
    /// one rule for "an edit adds an error": the command line (<c>--force</c>) and the state machine editor
    /// ("Save anyway") both compare this list before and after an edit. The text has no line number, so an error
    /// that only moved is not new.
    /// </summary>
    /// <param name="document">The state machine.</param>
    /// <param name="tuning">The tuning to check.</param>
    /// <param name="instance">The instance of the state machine. With null, no tuning is checked.</param>
    /// <param name="clipExists">See <see cref="AsmValidationOptions.ClipExists"/>.</param>
    public static IReadOnlyList<string> Errors(AsmDocument document, IEnumerable<IAsmTuning> tuning, ulong? instance,
        Func<string, bool>? clipExists = null) =>
        [.. Validate(document, tuning, instance, clipExists).Where(i => i.Severity == AsmSeverity.Error).Select(i => i.Rule + ": " + i.Message)];

    /// <summary>
    /// True when a text of <see cref="Errors"/> is of a tuning rule (<see cref="AsmTuningNames.Rules"/>: ASM071,
    /// ASM072): an error that comes from the tuning files that name the state machine, and that <c>--no-tuning</c>
    /// of the command line does not check.
    /// </summary>
    /// <param name="error">One text of <see cref="Errors"/>, <c>rule: message</c>.</param>
    public static bool IsTuningError(string error)
    {
        ArgumentNullException.ThrowIfNull(error);
        int end = error.IndexOf(": ", StringComparison.Ordinal);
        return end > 0 && AsmTuningNames.Rules.Contains(error[..end], StringComparer.Ordinal);
    }

    /// <summary>Checks one state machine.</summary>
    /// <returns>The findings, in document order.</returns>
    public static IReadOnlyList<AsmIssue> Validate(AsmDocument document, AsmValidationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        options ??= new AsmValidationOptions();
        var issues = new List<AsmIssue>();

        // Reports a finding. The states are those of the State element around "at", unless the caller gives them.
        void Report(string rule, AsmSeverity severity, XObject at, string message, IReadOnlyList<string>? states = null)
        {
            var (line, column) = StyledXml.PositionOf(at);
            issues.Add(new AsmIssue(rule, severity, message, line, column) { States = states ?? StatesAround(at) });
        }

        var root = document.Root;
        if (document.Name.Length == 0)
            Report("ASM002", AsmSeverity.Error, root, "the ASM element has no name");
        else if (options.Instance is { } instance && (instance | HighBit) != (AsmDocument.InstanceOf(document.Name) | HighBit))
            Report("ASM060", AsmSeverity.Note, root,
                string.Create(CultureInfo.InvariantCulture, $"instance 0x{instance:X16} is not the FNV-64 hash of the name '{document.Name}' (0x{AsmDocument.InstanceOf(document.Name):X16})"));

        // Actors
        var actors = new HashSet<string>(StringComparer.Ordinal);
        foreach (var actor in document.Actors)
        {
            if (!actors.Add(actor.Name))
                Report("ASM020", AsmSeverity.Error, actor.Element, $"actor '{actor.Name}' is defined more than once");
        }

        // Parameters
        var parameters = new Dictionary<string, AsmParameter>(StringComparer.Ordinal);
        foreach (var parameter in document.Parameters)
        {
            if (!parameters.TryAdd(parameter.Name, parameter))
                Report("ASM030", AsmSeverity.Error, parameter.Element, $"parameter '{parameter.Name}' is defined more than once");
            int colon = parameter.Name.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0 && !actors.Contains(parameter.Name[..colon]))
                Report("ASM034", AsmSeverity.Warning, parameter.Element,
                    $"parameter '{parameter.Name}' has the prefix '{parameter.Name[..colon]}', which is not an actor");
        }

        // States and connections
        var states = document.States;
        var stateNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var state in states)
        {
            stateNames.Add(state.Name);
            if (state.Declarations.Count > 1)
                Report("ASM011", AsmSeverity.Error, state.Declarations[1], $"state '{state.Name}' is declared more than once");
            if (state.Bodies.Count > 1)
                Report("ASM011", AsmSeverity.Error, state.Bodies[1], $"state '{state.Name}' has more than one body");
        }
        // The pair of a declaration and a body is the layout of each game file. A file that has no declarations at
        // all is not reported: its states are complete elements.
        if (states.Any(s => s.Declarations.Count > 0) && states.Any(s => s.Bodies.Count > 0))
        {
            foreach (var state in states)
            {
                if (state.Bodies.Count == 0)
                    Report("ASM012", AsmSeverity.Warning, state.Declarations[0], $"state '{state.Name}' is declared but has no body");
                else if (state.Declarations.Count == 0)
                    Report("ASM012", AsmSeverity.Warning, state.Bodies[0], $"state '{state.Name}' has a body but no declaration");
            }
        }

        var next = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var connection in document.Connections)
        {
            if (connection.From != AsmDocument.EntryState && !stateNames.Contains(connection.From))
                Report("ASM010", AsmSeverity.Error, connection.Element, $"connection starts at '{connection.From}', which is not a state");
            if (connection.To != AsmDocument.ExitState && !stateNames.Contains(connection.To))
                Report("ASM010", AsmSeverity.Error, connection.Element, $"connection ends at '{connection.To}', which is not a state");
            if (!next.TryGetValue(connection.From, out var list))
                next.Add(connection.From, list = []);
            list.Add(connection.To);
        }
        var reached = new HashSet<string>(StringComparer.Ordinal) { AsmDocument.EntryState };
        var pending = new Stack<string>([AsmDocument.EntryState]);
        while (pending.TryPop(out var current))
        {
            if (!next.TryGetValue(current, out var targets))
                continue;
            foreach (var target in targets)
            {
                if (reached.Add(target))
                    pending.Push(target);
            }
        }
        foreach (var state in states)
        {
            if (!reached.Contains(state.Name))
                Report("ASM013", AsmSeverity.Warning, state.Declarations.Concat(state.Bodies).First(),
                    $"state '{state.Name}' cannot be reached from 'entry'");
        }
        if (states.Count > 0 && !reached.Contains(AsmDocument.ExitState))
            Report("ASM014", AsmSeverity.Warning, root, "'exit' cannot be reached from 'entry'");

        // References from the content of the states
        // The states of a finding that spreads over several elements are collected while the loop runs.
        var uniqueIds = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var duplicateIds = new HashSet<string>(StringComparer.Ordinal);
        var missingClips = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var manifest in root.Elements("PostureManifest"))
        {
            foreach (var name in AsmDocument.Attr(manifest, "actors").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (!actors.Contains(name))
                    Report("ASM021", AsmSeverity.Error, manifest, $"PostureManifest names '{name}', which is not an actor");
            }
        }
        foreach (var element in document.GameElements())
        {
            string tag = element.Name.LocalName;

            if ((string?)element.Attribute("unique_id") is { } id)
            {
                if (!uniqueIds.TryGetValue(id, out var idStates))
                {
                    uniqueIds.Add(id, [.. StatesAround(element)]);
                }
                else
                {
                    AddDistinct(idStates, StatesAround(element));
                    if (duplicateIds.Add(id))
                        Report("ASM050", AsmSeverity.Note, element, $"unique_id '{id}' is used more than once", idStates);
                }
            }

            if (AsmDocument.ActorTargetElements.Contains(tag) && (string?)element.Attribute("target") is { } target
                && !actors.Contains(target))
                Report("ASM021", AsmSeverity.Error, element, $"{tag} has the target '{target}', which is not an actor");
            if (tag == "MapNamespace" && (string?)element.Attribute("actor") is { } mapped && !actors.Contains(mapped))
                Report("ASM021", AsmSeverity.Error, element, $"MapNamespace names '{mapped}', which is not an actor");

            switch (tag)
            {
                case "Controller":
                {
                    var controller = AsmDocument.ReadController(element);
                    if (controller.Kind is null)
                    {
                        Report("ASM040", AsmSeverity.Error, element, $"controller expression '{controller.Expression}' cannot be read");
                    }
                    else if (options.ClipExists is { } exists && controller.HasClipName)
                    {
                        if (missingClips.TryGetValue(controller.Clip!, out var clipStates))
                        {
                            AddDistinct(clipStates, StatesAround(element));
                        }
                        else if (!exists(controller.Clip!))
                        {
                            clipStates = [.. StatesAround(element)];
                            missingClips.Add(controller.Clip!, clipStates);
                            Report("ASM041", AsmSeverity.Warning, element, $"clip '{controller.Clip}' was not found", clipStates);
                        }
                    }
                    break;
                }
                case "ParameterSelector":
                {
                    string name = AsmDocument.Attr(element, "parameter");
                    if (!parameters.TryGetValue(name, out var parameter))
                    {
                        Report("ASM031", AsmSeverity.Error, element, $"ParameterSelector uses '{name}', which is not a parameter");
                    }
                    else if (parameter.Labels is { } labels && parameter.Type == "enum")
                    {
                        // Only an enum has labels to compare with. The game gives a bool parameter the attribute
                        // labels="true,false" or an empty one, and its choices are 'true' and 'false' in any case.
                        foreach (var choice in element.Elements("Choice"))
                        {
                            if ((string?)choice.Attribute("value") is not { } value)
                                continue;
                            foreach (var part in value.Split(',', StringSplitOptions.TrimEntries))
                            {
                                if (!labels.Contains(part, StringComparer.Ordinal))
                                    Report("ASM032", AsmSeverity.Warning, choice, $"choice value '{part}' is not a label of parameter '{name}'");
                            }
                        }
                    }
                    break;
                }
                case "PostureSelector":
                {
                    // The game gives each actor a posture parameter 'actor:posture' that no file declares.
                    string name = AsmDocument.Attr(element, "parameter");
                    const string suffix = ":posture";
                    bool builtIn = name.EndsWith(suffix, StringComparison.Ordinal) && actors.Contains(name[..^suffix.Length]);
                    if (!builtIn && !parameters.ContainsKey(name))
                        Report("ASM033", AsmSeverity.Error, element, $"PostureSelector uses '{name}', which is not a parameter and not the posture of an actor");
                    break;
                }
            }
        }
        // The validator adds states to a finding while it reads the document. Each finding leaves with a list
        // that does not change, because its hash depends on the states.
        return [.. issues.Select(issue => issue.States is List<string> live ? issue with { States = live.ToArray() } : issue)];
    }

    /// <summary>The name of the <c>State</c> element that contains the node, as a list of one or none.</summary>
    private static IReadOnlyList<string> StatesAround(XObject at)
    {
        var element = at as XElement ?? at.Parent;
        var state = element?.AncestorsAndSelf().FirstOrDefault(e => e.Name.LocalName == "State");
        return state is null ? [] : [AsmDocument.Attr(state, "name")];
    }

    private static void AddDistinct(List<string> list, IReadOnlyList<string> more)
    {
        foreach (var name in more)
        {
            if (!list.Contains(name, StringComparer.Ordinal))
                list.Add(name);
        }
    }
}
