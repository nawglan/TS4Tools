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
    private static readonly FrozenSet<string> StateLists =
        new[] { "begin_states", "end_states" }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> ActorFields = new[]
    {
        "actor_name", "target_name", "carry_target_name", "create_target_name", "base_object_name", "surface_target_name",
    }.ToFrozenSet(StringComparer.Ordinal);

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
    /// Checks the state and actor names of this reference against the state machine that it names.
    /// </summary>
    /// <remarks>
    /// <list type="table">
    /// <item><term>ASM071</term><description>error: a state name is not a state of the state machine</description></item>
    /// <item><term>ASM072</term><description>error: an actor name is not an actor of the state machine</description></item>
    /// </list>
    /// </remarks>
    public IReadOnlyList<AsmIssue> Validate(AsmDocument target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var issues = new List<AsmIssue>();
        var states = target.States.Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        var actors = target.Actors.Select(a => a.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var element in States)
        {
            string name = DirectText(element);
            if (!states.Contains(name) && name is not (AsmDocument.EntryState or AsmDocument.ExitState))
            {
                var (line, column) = StyledXml.PositionOf(element);
                issues.Add(new AsmIssue("ASM071", AsmSeverity.Error,
                    $"state '{name}' is not a state of state machine '{target.Name}'", line, column));
            }
        }
        foreach (var element in Actors)
        {
            string name = DirectText(element);
            if (!actors.Contains(name))
            {
                var (line, column) = StyledXml.PositionOf(element);
                issues.Add(new AsmIssue("ASM072", AsmSeverity.Error,
                    $"{(string?)element.Attribute("n")} '{name}' is not an actor of state machine '{target.Name}'", line, column));
            }
        }
        return issues;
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

    private static bool TryParseKey(string text, out ResourceKey key)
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
