// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResource.cs lines 46-77
// Legacy has no counterpart for this file: legacy shows tuning XML as text and does not follow its references. The
// field names (asm_key, begin_states, end_states, actor_name, ...) are those of the game's animation element
// tuning. They were checked on a mod package with 84 such references, all of which resolve.

namespace TS4Tools.Wrappers;

/// <summary>
/// A place in a tuning file that names a state machine: an <c>asm_key</c> value with the states and actors that
/// the fields next to it name.
/// </summary>
/// <param name="Key">The resource key of the state machine.</param>
/// <param name="KeyElement">The <c>T n="asm_key"</c> element.</param>
/// <param name="States">The elements whose text is a state name (<c>begin_states</c>, <c>end_states</c>).</param>
/// <param name="Actors">The elements whose text is an actor name (<c>actor_name</c>, <c>target_name</c>, ...).</param>
public sealed record AsmTuningReference(ResourceKey Key, XElement KeyElement,
    IReadOnlyList<XElement> States, IReadOnlyList<XElement> Actors)
{
    // These two tables decide which names a tuning resource gives, and the tuning cache stores those names
    // (AsmTuningCache). A cache file holds RuleFields, so a change of a table makes each old cache file invalid.
    // A change of how Find reads a reference, with no change of a table, needs a new AsmTuningCache.FormatVersion
    // in a build that has no commit in its assembly version.
    private static readonly FrozenSet<string> StateLists =
        new[] { "begin_states", "end_states" }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> ActorFields = new[]
    {
        "actor_name", "target_name", "carry_target_name", "create_target_name", "base_object_name", "surface_target_name",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>The state lists and the actor fields as one text, in a fixed order: a part of <see cref="AsmTuningCache.Rules"/>.</summary>
    internal static string RuleFields { get; } =
        string.Join(",", StateLists.Order(StringComparer.Ordinal)) + "|" + string.Join(",", ActorFields.Order(StringComparer.Ordinal));

    /// <summary>Finds the references in a tuning document (root <c>I</c> or <c>M</c>).</summary>
    public static IReadOnlyList<AsmTuningReference> Find(XElement tuningRoot)
    {
        ArgumentNullException.ThrowIfNull(tuningRoot);
        var found = new List<AsmTuningReference>();
        foreach (var keyElement in tuningRoot.Descendants("T"))
        {
            if ((string?)keyElement.Attribute("n") != "asm_key" || keyElement.Parent is not { } owner)
                continue;
            if (!TryParseKey(DirectText(keyElement), out var key))
                continue;
            var states = new List<XElement>();
            var actors = new List<XElement>();
            foreach (var field in owner.Elements())
            {
                string? name = (string?)field.Attribute("n");
                if (name is null)
                    continue;
                if (field.Name == "L" && StateLists.Contains(name))
                    states.AddRange(field.Elements("T").Where(t => DirectText(t).Length > 0));
                else if (field.Name == "T" && ActorFields.Contains(name) && DirectText(field).Length > 0)
                    actors.Add(field);
            }
            found.Add(new AsmTuningReference(key, keyElement, states, actors));
        }
        return found;
    }

    /// <summary>
    /// The names of this reference as they are now, with their places: the form that the checks read, and that
    /// <see cref="AsmTuningCache"/> stores.
    /// </summary>
    public AsmTuningNames ToNames() => new(Key,
        [.. States.Select(e => NameOf(e, (string?)e.Parent?.Attribute("n") ?? string.Empty))],
        [.. Actors.Select(e => NameOf(e, (string?)e.Attribute("n") ?? string.Empty))]);

    private static AsmTuningName NameOf(XElement element, string field)
    {
        var (line, column) = StyledXml.PositionOf(element);
        return new AsmTuningName(field, DirectText(element), line, column);
    }

    /// <summary>
    /// The text of a tuning value without the comment that can follow it
    /// (<c>&lt;T&gt;12345&lt;!--name--&gt;&lt;/T&gt;</c>).
    /// </summary>
    public static string DirectText(XElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return string.Concat(element.Nodes().OfType<XText>().Select(t => t.Value)).Trim();
    }

    /// <summary>Reads a key in the form of an <c>asm_key</c> value: <c>TTTTTTTT:GGGGGGGG:IIIIIIIIIIIIIIII</c> in hex.</summary>
    internal static bool TryParseKey(string text, out ResourceKey key)
    {
        key = default;
        var parts = text.Split(':');
        if (parts.Length != 3
            || !uint.TryParse(parts[0], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint type)
            || !uint.TryParse(parts[1], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint group)
            || !ulong.TryParse(parts[2], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong instance))
            return false;
        key = new ResourceKey(type, group, instance);
        return true;
    }
}

/// <summary>One state name or actor name that tuning gives for a state machine.</summary>
/// <param name="Field">
/// The tuning field that holds the name: <c>begin_states</c> or <c>end_states</c> for a state, and for an actor
/// <c>actor_name</c>, <c>target_name</c> or one of the other actor fields.
/// </param>
/// <param name="Name">The name.</param>
/// <param name="Line">The line of the value in the tuning (1-based), or 0.</param>
/// <param name="Column">The column of the value in the tuning (1-based), or 0.</param>
public sealed record AsmTuningName(string Field, string Name, int Line, int Column);

/// <summary>
/// The names that one <c>asm_key</c> of a tuning resource gives for its state machine. This is an
/// <see cref="AsmTuningReference"/> without its XML: all that the checks ASM071 and ASM072 read.
/// </summary>
public sealed class AsmTuningNames
{
    /// <summary>Creates the names of one reference.</summary>
    /// <param name="key">The resource key of the state machine.</param>
    /// <param name="states">The state names (<c>begin_states</c>, <c>end_states</c>), in document order.</param>
    /// <param name="actors">The actor names (<c>actor_name</c>, <c>target_name</c>, ...), in document order.</param>
    public AsmTuningNames(ResourceKey key, IReadOnlyList<AsmTuningName> states, IReadOnlyList<AsmTuningName> actors)
    {
        ArgumentNullException.ThrowIfNull(states);
        ArgumentNullException.ThrowIfNull(actors);
        Key = key;
        States = states;
        Actors = actors;
    }

    /// <summary>The resource key of the state machine.</summary>
    public ResourceKey Key { get; }

    /// <summary>The state names, in document order.</summary>
    public IReadOnlyList<AsmTuningName> States { get; }

    /// <summary>The actor names, in document order.</summary>
    public IReadOnlyList<AsmTuningName> Actors { get; }

    /// <summary>The rule of a state name that the state machine does not have.</summary>
    public const string StateRule = "ASM071";

    /// <summary>The rule of an actor name that the state machine does not have.</summary>
    public const string ActorRule = "ASM072";

    /// <summary>
    /// The rules that <see cref="Validate"/> can report: the errors that come from tuning and not from the state
    /// machine. A new rule of <see cref="Validate"/> goes into this list, so that each reader of the errors knows
    /// it (<see cref="AsmValidator.IsTuningError"/>, the refusal text of the command line).
    /// </summary>
    public static IReadOnlyList<string> Rules { get; } = [StateRule, ActorRule];

    /// <summary>True when the key of these names is for the state machine with this instance (<see cref="IsFor(ResourceKey, ulong)"/>).</summary>
    public bool IsFor(ulong asmInstance) => IsFor(Key, asmInstance);

    /// <summary>
    /// The one test for "this <c>asm_key</c> names the state machine with this instance": the key has the state
    /// machine type and the instance. The group is not compared. The checks, the rename in tuning and the editor
    /// all decide with it which tuning belongs to a state machine.
    /// </summary>
    public static bool IsFor(ResourceKey key, ulong asmInstance) =>
        key.ResourceType == AsmDocument.TypeId && key.Instance == asmInstance;

    /// <summary>
    /// Checks the state and actor names against the state machine that the key names. This is the one place that
    /// decides ASM071 and ASM072.
    /// </summary>
    /// <remarks>
    /// <list type="table">
    /// <item><term>ASM071</term><description>error: a state name is not a state of the state machine</description></item>
    /// <item><term>ASM072</term><description>error: an actor name is not an actor of the state machine</description></item>
    /// </list>
    /// </remarks>
    /// <returns>The findings: the states first, then the actors. The line and column are those in the tuning.</returns>
    public IReadOnlyList<AsmIssue> Validate(AsmDocument target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var issues = new List<AsmIssue>();
        var states = target.States.Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        var actors = target.Actors.Select(a => a.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var state in States)
        {
            if (!states.Contains(state.Name) && state.Name is not (AsmDocument.EntryState or AsmDocument.ExitState))
            {
                issues.Add(new AsmIssue(StateRule, AsmSeverity.Error,
                    $"state '{state.Name}' is not a state of state machine '{target.Name}'", state.Line, state.Column));
            }
        }
        foreach (var actor in Actors)
        {
            if (!actors.Contains(actor.Name))
            {
                issues.Add(new AsmIssue(ActorRule, AsmSeverity.Error,
                    $"{actor.Field} '{actor.Name}' is not an actor of state machine '{target.Name}'", actor.Line, actor.Column));
            }
        }
        return issues;
    }
}

/// <summary>
/// One tuning resource as the checks of a state machine see it: a name for messages, and the names of each of its
/// references. <see cref="AsmTuningFile"/> is the form with the XML (for a rename), and
/// <see cref="AsmTuningSummary"/> the form without it (from <see cref="AsmTuningCache"/>).
/// </summary>
public interface IAsmTuning
{
    /// <summary>The name of the resource in messages.</summary>
    string Source { get; }

    /// <summary>The resource key, when it is known.</summary>
    ResourceKey? Key { get; }

    /// <summary>The names of each reference to a state machine, in document order.</summary>
    IReadOnlyList<AsmTuningNames> Names { get; }
}

/// <summary>A tuning resource without its XML: what <see cref="AsmTuningCache"/> stores of it.</summary>
public sealed class AsmTuningSummary : IAsmTuning
{
    /// <summary>Creates a summary.</summary>
    /// <param name="source">The name of the resource in messages.</param>
    /// <param name="key">The resource key, when it is known.</param>
    /// <param name="names">The names of each reference to a state machine, in document order.</param>
    public AsmTuningSummary(string source, ResourceKey? key, IReadOnlyList<AsmTuningNames> names)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(names);
        Source = source;
        Key = key;
        Names = names;
    }

    /// <inheritdoc />
    public string Source { get; }

    /// <inheritdoc />
    public ResourceKey? Key { get; }

    /// <inheritdoc />
    public IReadOnlyList<AsmTuningNames> Names { get; }
}
