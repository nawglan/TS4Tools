// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Source: legacy_references/Sims4Tools/s4pi Wrappers/JazzResource/JazzResource.cs lines 1267-1606
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text. Its JazzResource.cs
// (The Sims 3) names the same concepts: "select on parameter" and "random" nodes with their cases. The XML layout
// of the selectors comes from game data (ParameterSelector, PostureSelector, RandomSelector, Choice, Reference).

namespace TS4Tools.Wrappers;

/// <summary>One <c>Choice</c> of a selector.</summary>
/// <param name="Index">The position in the selector, from 1.</param>
/// <param name="Value">The parameter value or posture that selects the choice. Null in a <c>RandomSelector</c>.</param>
/// <param name="Weight">The weight in a <c>RandomSelector</c>, or null.</param>
/// <param name="Clips">The clips of the controllers in the choice that are not in a selector below it.</param>
/// <param name="References">The <c>target</c> of each <c>Reference</c> in the choice that is not in a selector below it.</param>
/// <param name="NestedSelectors">The <see cref="AsmSelector.Index"/> of each selector directly below the choice.</param>
/// <param name="Element">The XML element.</param>
public sealed record AsmChoice(int Index, string? Value, string? Weight, IReadOnlyList<string> Clips,
    IReadOnlyList<string> References, IReadOnlyList<int> NestedSelectors, XElement Element);

/// <summary>
/// A selector of a state: the element that chooses which content plays. A <c>ParameterSelector</c> chooses by the
/// value of a parameter, a <c>PostureSelector</c> by the posture of an actor, a <c>RandomSelector</c> by chance.
/// </summary>
/// <param name="Index">The position among the selectors of the state in document order, from 1.</param>
/// <param name="Kind">The element name: <c>ParameterSelector</c>, <c>PostureSelector</c> or <c>RandomSelector</c>.</param>
/// <param name="Parameter">The parameter that selects, or null for a <c>RandomSelector</c>.</param>
/// <param name="Id">The <c>unique_id</c> (or <c>id</c>) of the selector, or null.</param>
/// <param name="Depth">0 for a selector that is not inside another one.</param>
/// <param name="Choices">The choices, in document order.</param>
/// <param name="Element">The XML element.</param>
public sealed record AsmSelector(int Index, string Kind, string? Parameter, string? Id, int Depth,
    IReadOnlyList<AsmChoice> Choices, XElement Element);

/// <summary>The result of an edit of a choice.</summary>
/// <param name="Choice">The <see cref="AsmChoice.Index"/> of the choice.</param>
/// <param name="Controllers">The number of controllers that play another clip now.</param>
/// <param name="Copies">
/// The number of <c>Reference</c> elements that the edit replaced by a copy of what they pointed at, in the choice
/// and in other choices. The file grows by these copies.
/// </param>
public readonly record struct AsmChoiceEdit(int Choice, int Controllers, int Copies);

/// <summary>The result of an edit of one controller.</summary>
/// <param name="Controller">The <see cref="AsmStateController.Index"/> of the controller.</param>
/// <param name="Controllers">The number of controllers that play another clip now: 0 or 1.</param>
/// <param name="Copies">
/// The number of <c>Reference</c> elements that the edit replaced by a copy of what they pointed at. The file grows
/// by these copies.
/// </param>
public readonly record struct AsmControllerEdit(int Controller, int Controllers, int Copies);

/// <summary>One <c>Controller</c> of a state.</summary>
/// <param name="Index">The position among the controllers of the state in document order, from 1 (the <c>#n</c> of an edit).</param>
/// <param name="Id">The <c>unique_id</c> of the controller, or null.</param>
/// <param name="InSelector">True when a selector of the state holds the controller.</param>
/// <param name="Controller">The controller.</param>
/// <param name="Element">The XML element.</param>
public sealed record AsmStateController(int Index, string? Id, bool InSelector, AsmController Controller, XElement Element);

public sealed partial class AsmDocument
{
    private const string RandomSelectorName = "RandomSelector";

    /// <summary>The most levels of <c>Reference</c> that an edit follows. Game files have two.</summary>
    private const int MaxReferenceDepth = 32;

    private static readonly FrozenSet<string> SelectorElements =
        new[] { "ParameterSelector", "PostureSelector", RandomSelectorName }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>The selectors of a state, in document order. A selector inside a choice of another one is listed too.</summary>
    /// <exception cref="AsmEditException">The state does not exist.</exception>
    public IReadOnlyList<AsmSelector> SelectorsOf(string state)
    {
        ArgumentException.ThrowIfNullOrEmpty(state);
        var elements = SelectorElementsOf(state);
        var index = new Dictionary<XElement, int>();
        for (int i = 0; i < elements.Count; i++)
            index.Add(elements[i], i + 1);

        var result = new List<AsmSelector>(elements.Count);
        foreach (var element in elements)
        {
            var choices = new List<AsmChoice>();
            foreach (var choice in element.Elements("Choice"))
            {
                var clips = new List<string>();
                var references = new List<string>();
                var nested = new List<int>();
                foreach (var below in ChoiceContent(choice))
                {
                    if (SelectorElements.Contains(below.Name.LocalName))
                        nested.Add(index[below]);
                    else if (below.Name == "Controller" && ReadController(below) is { HasClipName: true } controller)
                        clips.Add(controller.Clip!);
                    else if (below.Name == "Reference")
                        references.Add(Attr(below, "target"));
                }
                choices.Add(new AsmChoice(choices.Count + 1, (string?)choice.Attribute("value"), (string?)choice.Attribute("weight"),
                    clips, references, nested, choice));
            }
            result.Add(new AsmSelector(index[element], element.Name.LocalName, (string?)element.Attribute("parameter"),
                (string?)element.Attribute("unique_id") ?? (string?)element.Attribute("id"),
                element.Ancestors().Count(a => SelectorElements.Contains(a.Name.LocalName)), choices, element));
        }
        return result;
    }

    /// <summary>
    /// Adds a choice to a selector as a copy of one of its choices. The copy gets new <c>unique_id</c> values. Change
    /// what it plays with <paramref name="clip"/> or with <see cref="SetChoiceClip"/>. A <c>Reference</c> outside
    /// the selector to the selector, or to an element that holds it (a shared selector), is first replaced by a copy
    /// of what it points at, so that the other choice does not get the new choice.
    /// </summary>
    /// <param name="state">The state that holds the selector.</param>
    /// <param name="selector">
    /// Which selector: <c>#n</c> (its <see cref="AsmSelector.Index"/>), its <c>unique_id</c>, its parameter, or
    /// <c>random</c>. Null when the state has one selector. A number (<c>#n</c>) is a position: an edit that adds
    /// or removes a choice can change it, so read it again with <see cref="SelectorsOf"/> after each edit. A
    /// <c>unique_id</c> does not change.
    /// </param>
    /// <param name="value">
    /// The parameter value or posture of the new choice. For a <c>RandomSelector</c>, the weight, or null to keep
    /// the weight of the copied choice.
    /// </param>
    /// <param name="like">The choice to copy: its full value (<c>child,teen</c>) or <c>#n</c>. Null for the last choice.</param>
    /// <param name="clip">The clip that the new choice plays, or null to keep what the copied choice plays.</param>
    /// <param name="oldClip">The clip that <paramref name="clip"/> replaces. Needed when the copied choice plays several clips.</param>
    /// <returns>The <see cref="AsmChoice.Index"/> of the new choice, with the controllers and copies that changed.</returns>
    /// <exception cref="AsmEditException">
    /// The state, the selector or the choice to copy is not found, the selector has no choice, it has a choice
    /// with the value already, or a <c>Reference</c> outside the selector points at a <c>unique_id</c> that the
    /// selector or an element that holds it shares with another element. With <paramref name="clip"/>, also each
    /// error of <see cref="SetChoiceClip"/>; an error about the clips of the copied choice is thrown after the
    /// choice was added, so do not write the document then.
    /// </exception>
    public AsmChoiceEdit AddChoice(string state, string? selector, string? value, string? like = null, string? clip = null, string? oldClip = null)
    {
        if (clip is not null && !IsClipName(clip))
            throw new AsmEditException($"'{clip}' is not a valid clip name");
        if (clip is null && oldClip is not null)
            throw new AsmEditException("the clip to replace needs the new clip");
        var element = FindSelector(state, selector);
        var choices = element.Elements("Choice").ToList();
        if (choices.Count == 0)
            throw new AsmEditException("the selector has no choice to copy");
        bool random = element.Name == RandomSelectorName;
        if (!random)
        {
            if (string.IsNullOrEmpty(value))
                throw new AsmEditException("the new choice needs a value");
            // A value can hold several labels ("child,teen"); a label must select one choice only.
            var labels = LabelsOf(value);
            if (labels.Length == 0 || labels.Any(l => l.Length == 0))
                throw new AsmEditException($"'{value}' has an empty label");
            if (labels.Distinct(StringComparer.Ordinal).Count() != labels.Length)
                throw new AsmEditException($"'{value}' has a label twice");
            if (choices.FirstOrDefault(c => LabelsOf(Attr(c, "value")).Intersect(labels, StringComparer.Ordinal).Any()) is { } taken)
                throw new AsmEditException($"the selector has a choice '{Attr(taken, "value")}' already");
        }
        var source = like is null ? choices[^1] : FindChoice(element, like);

        // A Reference outside the selector to the selector, or to an element that holds it, shares the selector.
        // Each such reference first gets its own copy of what it points at, so that only this place gets the choice.
        var shared = SharedWith(element, withContent: false);
        foreach (var (reference, targets) in shared)
        {
            if (targets.Count > 1)
            {
                throw new AsmEditException(
                    $"a Reference outside the selector points at unique_id '{Attr(reference, "target")}', which {targets.Count} elements have; give them different unique_id values first");
            }
        }
        foreach (var (reference, targets) in shared)
            ReplaceWithCopy(reference, targets[0]);

        var copy = new XElement(source);
        if (value is not null)
            copy.SetAttributeValue(random ? "weight" : "value", value);
        InsertAfter(choices[^1], copy);
        Renumber(copy);
        var (controllers, copies) = clip is null ? (0, 0) : SetClip(copy, clip, oldClip);
        return new AsmChoiceEdit(choices.Count + 1, controllers, shared.Count + copies);
    }

    /// <summary>Removes a choice from a selector, with the white space before it.</summary>
    /// <param name="state">The state that holds the selector.</param>
    /// <param name="selector">Which selector (see <see cref="AddChoice"/>).</param>
    /// <param name="choice">The choice: its value or <c>#n</c>.</param>
    /// <exception cref="AsmEditException">
    /// The state, the selector or the choice is not found, the choice is the only one, or a <c>Reference</c> outside
    /// the choice points at an element inside it or at an element that holds it (a shared selector).
    /// </exception>
    public void RemoveChoice(string state, string? selector, string choice)
    {
        ArgumentException.ThrowIfNullOrEmpty(choice);
        var element = FindSelector(state, selector);
        var target = FindChoice(element, choice);
        if (element.Elements("Choice").Count() == 1)
            throw new AsmEditException("the choice is the only one of the selector");

        var shared = SharedWith(target);
        if (shared.Count > 0)
        {
            var (reference, targets) = shared[0];
            string id = Attr(reference, "target");
            var (place, unshare) = Place(reference);
            string more = shared.Count > 1 ? string.Create(CultureInfo.InvariantCulture, $" ({shared.Count} such references)") : "";
            string what = targets.Any(t => Holds(t, target))
                ? $"an element that holds the choice to remove, so that choice is shared{more}"
                : $"inside the choice to remove{more}";
            string advice = unshare is null
                ? "no action gives that Reference a copy: remove it, or replace it with its content by hand"
                : $"give the choice with the Reference its own copy first ({unshare})";
            throw new AsmEditException($"a Reference {place} points at unique_id '{id}', {what}; {advice}");
        }
        RemoveWithIndent(target);
    }

    /// <summary>
    /// Sets the clip that a choice plays, in all that is below the choice (also in a selector inside it). A
    /// <c>Reference</c> in the choice to content that plays the clip (content shared with another choice) is first
    /// replaced by a copy of what it points at, also behind a <c>Reference</c> in that content, so that only this
    /// choice changes. A <c>Reference</c> outside the choice to content inside it that plays the clip, or to an element that holds the choice (a shared selector),
    /// is replaced by a copy too, which keeps the old clip. To change a clip in all places, use
    /// <see cref="ReplaceClip"/>.
    /// </summary>
    /// <param name="state">The state that holds the selector.</param>
    /// <param name="selector">Which selector (see <see cref="AddChoice"/>).</param>
    /// <param name="choice">The choice: its value or <c>#n</c>.</param>
    /// <param name="newClip">The clip to play.</param>
    /// <param name="oldClip">The clip to replace. Required when the choice plays more than one clip.</param>
    /// <returns>
    /// The controllers that changed and the copies that the edit made. Both are 0, and the document does not
    /// change, when the choice plays <paramref name="newClip"/> already.
    /// </returns>
    /// <exception cref="AsmEditException">
    /// The state, the selector or the choice is not found, the clip name is not valid, a reference cannot be
    /// resolved, the choice plays no clip, it plays several and <paramref name="oldClip"/> does not choose one, or
    /// a <c>Reference</c> outside the choice points at a <c>unique_id</c> that an element inside it, or an element
    /// that holds it, shares with another element.
    /// </exception>
    public AsmChoiceEdit SetChoiceClip(string state, string? selector, string choice, string newClip, string? oldClip = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(choice);
        ArgumentException.ThrowIfNullOrEmpty(newClip);
        if (!IsClipName(newClip))
            throw new AsmEditException($"'{newClip}' is not a valid clip name");
        var element = FindSelector(state, selector);
        var target = FindChoice(element, choice);
        var (controllers, copies) = SetClip(target, newClip, oldClip);
        return new AsmChoiceEdit(target.ElementsBeforeSelf("Choice").Count() + 1, controllers, copies);
    }

    /// <summary>
    /// The clips that a choice plays: those of the controllers in it and below it (also in a selector inside it), and
    /// those behind each <c>Reference</c> in it that has one target. Without repeats (letter case is ignored), in
    /// document order. When it has more than one, <see cref="SetChoiceClip"/> and <see cref="AddChoice"/> (on the
    /// copied choice) need the clip to replace, and their message lists these clips.
    /// </summary>
    /// <param name="state">The state that holds the selector.</param>
    /// <param name="selector">Which selector (see <see cref="AddChoice"/>).</param>
    /// <param name="choice">The choice: its value or <c>#n</c>.</param>
    /// <exception cref="AsmEditException">The state, the selector or the choice is not found.</exception>
    public IReadOnlyList<string> ClipsOfChoice(string state, string? selector, string choice)
    {
        ArgumentException.ThrowIfNullOrEmpty(choice);
        return PlayingClips(FindChoice(FindSelector(state, selector), choice), out _);
    }

    /// <summary>
    /// Gives a choice its own copy of all content that it plays through a <c>Reference</c>, also behind a
    /// <c>Reference</c> in that content. After it, the choice plays no content through a <c>Reference</c>, and
    /// what it plays is the same. A <c>Reference</c> of another choice into this choice stays.
    /// </summary>
    /// <param name="state">The state that holds the selector.</param>
    /// <param name="selector">Which selector (see <see cref="AddChoice"/>).</param>
    /// <param name="choice">The choice: its value or <c>#n</c>.</param>
    /// <returns>The number of <c>Reference</c> elements that a copy replaced. 0 when the choice has none.</returns>
    /// <exception cref="AsmEditException">
    /// The state, the selector or the choice is not found, or a <c>Reference</c> in the choice cannot be resolved.
    /// </exception>
    public int UnshareChoice(string state, string? selector, string choice)
    {
        ArgumentException.ThrowIfNullOrEmpty(choice);
        var target = FindChoice(FindSelector(state, selector), choice);
        if (ReferenceProblem(target) is { } problem)
            throw new AsmEditException(problem);
        return Expand(target, _ => true, []);
    }

    /// <summary>
    /// The controllers of a state, in document order, also those in a selector. A controller in editor data is not
    /// listed, and neither is content that the state plays through a <c>Reference</c>.
    /// </summary>
    /// <exception cref="AsmEditException">The state does not exist.</exception>
    public IReadOnlyList<AsmStateController> ControllersOf(string state)
    {
        ArgumentException.ThrowIfNullOrEmpty(state);
        var result = new List<AsmStateController>();
        foreach (var element in StateBodies(state).SelectMany(GameElements).Where(e => e.Name == "Controller"))
        {
            bool inSelector = element.Ancestors().TakeWhile(a => a.Name != "State").Any(a => SelectorElements.Contains(a.Name.LocalName));
            result.Add(new AsmStateController(result.Count + 1, (string?)element.Attribute("unique_id"), inSelector, ReadController(element), element));
        }
        return result;
    }

    /// <summary>
    /// Sets the clip of one controller of a state, and of nothing else. A <c>Reference</c> outside the controller
    /// that points at it, or at an element that holds it below the state (a shared selector), is first replaced by
    /// a copy of what it points at, which keeps the old clip. To change a clip in all places, use
    /// <see cref="ReplaceClip"/>.
    /// </summary>
    /// <param name="state">The state that holds the controller.</param>
    /// <param name="controller">
    /// The controller: its <c>unique_id</c>, or <c>#n</c> (its <see cref="AsmStateController.Index"/>). A number is a
    /// position: an edit that adds or copies content of the state can change it. A <c>unique_id</c> does not change.
    /// </param>
    /// <param name="newClip">The clip to play.</param>
    /// <returns>
    /// The <see cref="AsmStateController.Index"/> of the controller, with the controllers (0 or 1) and copies that
    /// changed. Both are 0, and the document does not change, when the controller plays <paramref name="newClip"/>
    /// already.
    /// </returns>
    /// <exception cref="AsmEditException">
    /// The state or the controller is not found, several controllers of the state have the <c>unique_id</c>, the
    /// clip name is not valid, the controller plays no clip name (its clip comes from a parameter), or a
    /// <c>Reference</c> outside the controller points at a <c>unique_id</c> that the controller or an element that
    /// holds it shares with another element.
    /// </exception>
    public AsmControllerEdit SetControllerClip(string state, string controller, string newClip)
    {
        ArgumentException.ThrowIfNullOrEmpty(controller);
        ArgumentException.ThrowIfNullOrEmpty(newClip);
        if (!IsClipName(newClip))
            throw new AsmEditException($"'{newClip}' is not a valid clip name");
        var target = FindController(state, controller);
        if (!target.Controller.HasClipName)
        {
            throw new AsmEditException(target.Controller.Clip is { Length: > 0 } clip
                ? $"controller '{controller}' of state '{state}' plays no clip name: its clip is '{clip}', which a parameter gives"
                : $"controller '{controller}' of state '{state}' plays no clip name");
        }
        string old = target.Controller.Clip!;
        if (string.Equals(old, newClip, StringComparison.Ordinal))
            return new AsmControllerEdit(target.Index, 0, 0);

        // Resolve first and change after, so that a failure leaves the document as it was.
        var shared = SharedWith(target.Element, withContent: false);
        foreach (var (reference, targets) in shared)
        {
            if (targets.Count > 1)
            {
                throw new AsmEditException(
                    $"a Reference outside the controller points at unique_id '{Attr(reference, "target")}', which {targets.Count} elements have; give them different unique_id values first");
            }
        }
        // Each other place that plays the controller gets its own copy, with the old clip, so that it plays as before.
        foreach (var (reference, targets) in shared)
            ReplaceWithCopy(reference, targets[0]);
        SetClipOf(target.Element, old, newClip);
        return new AsmControllerEdit(target.Index, 1, shared.Count);
    }

    private AsmStateController FindController(string state, string controller)
    {
        var all = ControllersOf(state);
        if (all.Count == 0)
            throw new AsmEditException($"state '{state}' has no controller");
        List<AsmStateController> found;
        if (controller.StartsWith('#'))
        {
            found = int.TryParse(controller.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= 1 && number <= all.Count
                ? [all[number - 1]]
                : [];
        }
        else
        {
            found = [.. all.Where(c => c.Id == controller)];
        }
        return found.Count switch
        {
            1 => found[0],
            0 => throw new AsmEditException($"state '{state}' has no controller '{controller}'; it has: {Describe(all)}"),
            _ => throw new AsmEditException(string.Create(CultureInfo.InvariantCulture,
                $"unique_id '{controller}' names {found.Count} controllers of state '{state}'; use the number: {Describe(found)}")),
        };
    }

    private static string Describe(IEnumerable<AsmStateController> controllers) =>
        string.Join(", ", controllers.Select(c => string.Create(CultureInfo.InvariantCulture,
            $"#{c.Index}{(c.Id is null ? "" : $" (unique_id {c.Id})")}")));

    /// <summary>
    /// Sets the first <c>clip</c> argument of a controller that is <paramref name="oldClip"/> (in any letter case)
    /// to <paramref name="newClip"/>, and keeps the rest of the expression as it is.
    /// </summary>
    /// <returns>True when the expression changed.</returns>
    private static bool SetClipOf(XElement controller, string oldClip, string newClip)
    {
        string expression = Attr(controller, "controller");
        if (!TrySplitExpression(expression, out _, out var parts))
            return false;
        foreach (var (name, value, start, length) in parts)
        {
            if (name != "clip" || !string.Equals(value, oldClip, StringComparison.OrdinalIgnoreCase))
                continue;
            if (string.Equals(value, newClip, StringComparison.Ordinal))
                return false;
            controller.SetAttributeValue("controller", string.Concat(expression.AsSpan(0, start), newClip, expression.AsSpan(start + length)));
            return true;
        }
        return false;
    }

    /// <summary>The work of <see cref="SetChoiceClip"/> on a choice element.</summary>
    private (int Controllers, int Copies) SetClip(XElement target, string newClip, string? oldClip)
    {
        // Resolve first and change after, so that a failure leaves the document as it was. A reference that the
        // file does not resolve is an error only when the choice plays nothing else.
        var playing = PlayingClips(target, out var all);
        if (playing.Count == 0)
            throw new AsmEditException(ReferenceProblem(target) ?? "the choice plays no clip");
        if (oldClip is null && playing.Count > 1)
            throw new AsmEditException($"the choice plays {playing.Count} clips ({string.Join(", ", playing)}); name the one to replace");
        if (oldClip is not null && !playing.Contains(oldClip, StringComparer.OrdinalIgnoreCase))
            throw new AsmEditException($"the choice does not play clip '{oldClip}' (it plays {string.Join(", ", playing)})");
        string old = oldClip ?? playing[0];

        // The choice plays the new clip already (in each letter case that the file has): nothing to change or copy.
        if (all.Where(c => string.Equals(c, old, StringComparison.OrdinalIgnoreCase)).All(c => string.Equals(c, newClip, StringComparison.Ordinal)))
            return (0, 0);

        // A Reference outside the choice can share the choice too (the other direction): it points at content
        // inside the choice, or at an element that holds the choice (most often a selector).
        var shared = SharedWith(target);
        foreach (var (reference, targets) in shared)
        {
            if (targets.Count > 1)
            {
                throw new AsmEditException(
                    $"a Reference outside the choice points at unique_id '{Attr(reference, "target")}', which {targets.Count} elements have; give them different unique_id values first");
            }
        }

        // Only the shared content that plays the clip gets a copy, also behind a Reference in that content.
        int copies = Expand(target, original => Plays(original, old), []);

        // The other choice gets its own copy of what it pointed at, with the old clip, so that it plays as before.
        // This comes after the copies above: content that was behind a Reference in the choice is now in the choice.
        // An element that holds the choice always gets a copy. Content inside the choice gets one when it plays the clip.
        foreach (var (reference, targets) in shared)
        {
            var original = targets[0];
            if (Holds(original, target) || Plays(original, old))
            {
                ReplaceWithCopy(reference, original);
                copies++;
            }
        }

        int changed = GameElements(target).Where(e => e.Name == "Controller").ToList().Count(c => SetClipOf(c, old, newClip));
        return (changed, copies);
    }

    /// <summary>
    /// Puts the content of a state into a new <c>ParameterSelector</c>, with one choice for each value. The first
    /// choice holds the content of the state and each other choice holds a copy with new <c>unique_id</c> values,
    /// so that the state plays the same as before for each value. Change one choice with <see cref="SetChoiceClip"/>.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <param name="parameter">A declared parameter, for example <c>x:age</c>.</param>
    /// <param name="values">
    /// The values, one for each choice. A value can hold several labels with commas (<c>child,teen</c>). Null or
    /// empty for all labels of an enum parameter, one choice for each label.
    /// </param>
    /// <returns>The number of choices.</returns>
    /// <exception cref="AsmEditException">
    /// The state does not exist or has no single body with content, the parameter is not declared, a value is not a
    /// label of an enum parameter or is given twice, or there is no value.
    /// </exception>
    public int AddSelector(string state, string parameter, IReadOnlyList<string>? values = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(state);
        ArgumentException.ThrowIfNullOrEmpty(parameter);
        var bodies = StateBodies(state);
        if (bodies.Count != 1)
            throw new AsmEditException(bodies.Count == 0 ? $"state '{state}' has no content" : $"state '{state}' has {bodies.Count} bodies");
        var body = bodies[0];
        var declared = Parameters.FirstOrDefault(p => p.Name == parameter)
            ?? throw new AsmEditException($"parameter '{parameter}' is not declared");
        var labels = declared.Type == "enum" ? declared.Labels : null;
        if (values is null || values.Count == 0)
            values = labels ?? throw new AsmEditException($"parameter '{parameter}' is not an enum with labels; give the values");
        if (values.Count == 0 || values.Any(string.IsNullOrEmpty))
            throw new AsmEditException("a choice needs a value");
        // A value can hold several labels ("child,teen"), as in game files; a label must select one choice only.
        var given = values.SelectMany(LabelsOf).ToList();
        if (given.Any(l => l.Length == 0))
            throw new AsmEditException("a value has an empty label");
        if (given.Distinct(StringComparer.Ordinal).Count() != given.Count)
            throw new AsmEditException("a value is given twice");
        if (labels is not null && given.FirstOrDefault(v => !labels.Contains(v, StringComparer.Ordinal)) is { } unknown)
            throw new AsmEditException($"'{unknown}' is not a label of parameter '{parameter}' ({string.Join(", ", labels)})");

        // The description and the editor data stay direct children of the state.
        var content = body.Elements().Where(e => e.Name != "description" && e.Name != EditorDataElement).ToList();
        if (content.Count == 0)
            throw new AsmEditException($"state '{state}' has no content");

        string stateIndent = body.PreviousNode is XText outer and not XCData && string.IsNullOrWhiteSpace(outer.Value) ? LastLine(outer.Value) : "\n";
        string childIndent = content[0].PreviousNode is XText inner and not XCData && string.IsNullOrWhiteSpace(inner.Value)
            ? LastLine(inner.Value)
            : stateIndent + "  ";
        string step = childIndent.StartsWith(stateIndent, StringComparison.Ordinal) && childIndent.Length > stateIndent.Length
            ? childIndent[stateIndent.Length..]
            : "  ";
        string choiceIndent = childIndent + step, contentIndent = choiceIndent + step;

        int nextId = NextUniqueId();
        var selector = new XElement("ParameterSelector", new XAttribute("parameter", parameter),
            new XAttribute("unique_id", nextId.ToString(CultureInfo.InvariantCulture)));
        content[0].AddBeforeSelf(selector);
        foreach (var element in content)
        {
            if (element.PreviousNode is XText before and not XCData && string.IsNullOrWhiteSpace(before.Value))
                before.Remove();
            element.Remove();
        }
        for (int i = 0; i < values.Count; i++)
        {
            var choice = new XElement("Choice", new XAttribute("value", values[i]));
            foreach (var element in content)
            {
                var item = new XElement(element);
                Indent(item, childIndent, contentIndent);
                choice.Add(new XText(contentIndent), item);
            }
            choice.Add(new XText(choiceIndent));
            selector.Add(new XText(choiceIndent), choice);
            // The first choice keeps the unique_id values of the content, so that a Reference to them still resolves.
            if (i > 0)
                Renumber(choice);
        }
        selector.Add(new XText(childIndent));
        return values.Count;
    }

    // ---- helpers ----

    private List<XElement> StateBodies(string state)
    {
        var elements = Root.Elements("State").Where(e => Attr(e, "name") == state).ToList();
        if (elements.Count == 0)
            throw new AsmEditException($"state '{state}' does not exist");
        return [.. elements.Where(e => e.HasElements)];
    }

    private List<XElement> SelectorElementsOf(string state) =>
        [.. StateBodies(state).SelectMany(GameElements).Where(e => SelectorElements.Contains(e.Name.LocalName))];

    /// <summary>The elements of a choice that are not inside a selector below it; such a selector itself is given.</summary>
    private static IEnumerable<XElement> ChoiceContent(XElement parent)
    {
        foreach (var child in parent.Elements())
        {
            if (child.Name == EditorDataElement)
                continue;
            yield return child;
            if (SelectorElements.Contains(child.Name.LocalName))
                continue;
            foreach (var below in ChoiceContent(child))
                yield return below;
        }
    }

    private XElement FindSelector(string state, string? selector)
    {
        ArgumentException.ThrowIfNullOrEmpty(state);
        var all = SelectorElementsOf(state);
        if (all.Count == 0)
            throw new AsmEditException($"state '{state}' has no selector");
        if (selector is null)
        {
            return all.Count == 1
                ? all[0]
                : throw new AsmEditException($"state '{state}' has {all.Count} selectors; name one: {Describe(all, all)}");
        }
        if (selector.StartsWith('#'))
        {
            return int.TryParse(selector.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= 1 && number <= all.Count
                ? all[number - 1]
                : throw new AsmEditException($"state '{state}' has no selector {selector} (it has {all.Count})");
        }
        var found = all.Where(e => (string?)e.Attribute("unique_id") == selector || (string?)e.Attribute("id") == selector).ToList();
        if (found.Count == 0)
            found = [.. all.Where(e => (string?)e.Attribute("parameter") == selector)];
        if (found.Count == 0 && selector.Equals("random", StringComparison.OrdinalIgnoreCase))
            found = [.. all.Where(e => e.Name == RandomSelectorName)];
        return found.Count switch
        {
            1 => found[0],
            0 => throw new AsmEditException($"state '{state}' has no selector '{selector}'; it has: {Describe(all, all)}"),
            _ => throw new AsmEditException($"'{selector}' names {found.Count} selectors of state '{state}'; use the number: {Describe(found, all)}"),
        };
    }

    private static string Describe(List<XElement> selectors, List<XElement> all) =>
        string.Join(", ", selectors.Select(e => string.Create(CultureInfo.InvariantCulture,
            $"#{all.IndexOf(e) + 1} {e.Name.LocalName}{((string?)e.Attribute("parameter") is { } p ? " " + p : "")}")));

    /// <summary>The labels of a <c>Choice</c> value: the game separates them with commas, as in <c>child,teen</c>.</summary>
    private static string[] LabelsOf(string value) => value.Split(',', StringSplitOptions.TrimEntries);

    private static XElement FindChoice(XElement selector, string choice)
    {
        var choices = selector.Elements("Choice").ToList();
        if (choice.StartsWith('#'))
        {
            return int.TryParse(choice.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= 1 && number <= choices.Count
                ? choices[number - 1]
                : throw new AsmEditException($"the selector has no choice {choice} (it has {choices.Count})");
        }
        var found = choices.Where(c => (string?)c.Attribute("value") == choice).ToList();
        return found.Count switch
        {
            1 => found[0],
            0 => throw new AsmEditException(
                $"the selector has no choice '{choice}'; it has: {string.Join(", ", choices.Select((c, i) => (string?)c.Attribute("value") is { } v ? $"'{v}'" : string.Create(CultureInfo.InvariantCulture, $"#{i + 1}")))}"),
            _ => throw new AsmEditException($"the selector has {found.Count} choices '{choice}'; use the number (#n)"),
        };
    }

    /// <summary>
    /// The elements that a <c>Reference</c> points at: those with its target as <c>unique_id</c> in the state of
    /// the reference, or in the whole document when the state has none. Copies of a state share their IDs, so the
    /// state of the reference comes first.
    /// </summary>
    private List<XElement> ResolveReference(XElement reference)
    {
        string target = Attr(reference, "target");
        if (target.Length == 0)
            return [];
        if (reference.Ancestors("State").LastOrDefault() is { } state)
        {
            var local = GameElements(state).Where(e => (string?)e.Attribute("unique_id") == target).ToList();
            if (local.Count > 0)
                return local;
        }
        return [.. GameElements().Where(e => (string?)e.Attribute("unique_id") == target)];
    }

    /// <summary>
    /// The elements that a <c>Reference</c> points at, with the rule of the library: those with its target as
    /// <c>unique_id</c> in the state of the reference first, then in the whole document. Empty for no target.
    /// </summary>
    /// <exception cref="ArgumentException">The element is not a <c>Reference</c> of this document.</exception>
    public IReadOnlyList<XElement> ReferenceTargets(XElement reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (reference.Name != "Reference" || !GameElements().Contains(reference))
            throw new ArgumentException("The element is not a Reference of this document.", nameof(reference));
        return ResolveReference(reference);
    }

    /// <summary>
    /// Each <c>Reference</c> of the document (not in editor data) that points at <paramref name="element"/>, in
    /// document order. A reference inside the element is left out: a cycle is not sharing.
    /// </summary>
    public IReadOnlyList<XElement> ReferencesTo(XElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        string id = Attr(element, "unique_id");
        if (id.Length == 0)
            return [];
        // The IDs are compared first, so that only a reference that can match is resolved.
        return [.. GameElements().Where(e => e.Name == "Reference" && Attr(e, "target") == id
            && ResolveReference(e).Contains(element) && !e.Ancestors().Contains(element))];
    }

    /// <summary>True for the element that holds data of the authoring tool (<c>SwingPrivate</c>).</summary>
    public static bool IsEditorData(XElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.Name == EditorDataElement;
    }

    /// <summary>
    /// Gives new numbers to the <c>unique_id</c> values below <paramref name="copy"/> (and of it, on request), and
    /// lets each <c>Reference</c> in the copy that points into the copy follow. Only numbers are renumbered.
    /// </summary>
    private void Renumber(XElement copy, bool includeRoot = false)
    {
        // The IDs of the copy are still those of the original here, so the largest number in use is not changed by it.
        int nextId = NextUniqueId();
        var renumbered = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var element in includeRoot ? copy.DescendantsAndSelf() : copy.Descendants())
        {
            if ((string?)element.Attribute("unique_id") is { } id && int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                if (!renumbered.TryGetValue(id, out var fresh))
                    renumbered.Add(id, fresh = (nextId++).ToString(CultureInfo.InvariantCulture));
                element.SetAttributeValue("unique_id", fresh);
            }
        }
        foreach (var reference in copy.Descendants("Reference"))
        {
            if ((string?)reference.Attribute("target") is { } target && renumbered.TryGetValue(target, out var fresh))
                reference.SetAttributeValue("target", fresh);
        }
    }

    /// <summary>The one element that a <c>Reference</c> points at, or null: no element, several, or one that holds the reference.</summary>
    private XElement? SingleTarget(XElement reference) =>
        ResolveReference(reference) is [var only] && !reference.Ancestors().Contains(only) ? only : null;

    /// <summary>Why the first <c>Reference</c> of a choice that has no single target has none, or null.</summary>
    private string? ReferenceProblem(XElement choice)
    {
        foreach (var reference in GameElements(choice).Where(e => e.Name == "Reference"))
        {
            var targets = ResolveReference(reference);
            string id = Attr(reference, "target");
            if (targets.Count == 0)
                return $"Reference target '{id}' is not a unique_id of the state machine";
            if (targets.Count > 1)
                return $"Reference target '{id}' is the unique_id of {targets.Count} elements";
            if (reference.Ancestors().Contains(targets[0]))
                return $"Reference target '{id}' contains the reference";
        }
        return null;
    }

    /// <summary>
    /// Adds the clips that an element plays: its controller, those below it, and those behind each
    /// <c>Reference</c> below it that has a single target. <paramref name="path"/> holds the targets that are
    /// followed now, which stops a cycle of references.
    /// </summary>
    private void CollectClips(XElement root, HashSet<XElement> path, List<string> clips)
    {
        foreach (var element in new[] { root }.Concat(GameElements(root)))
        {
            if (element.Name == "Controller" && ReadController(element) is { HasClipName: true } controller)
            {
                clips.Add(controller.Clip!);
            }
            else if (element.Name == "Reference" && path.Count < MaxReferenceDepth && SingleTarget(element) is { } target && path.Add(target))
            {
                CollectClips(target, path, clips);
                path.Remove(target);
            }
        }
    }

    /// <summary>
    /// The clips that an element plays (see <see cref="CollectClips"/>) without repeats, letter case ignored.
    /// <paramref name="all"/> gets each clip as often as it is played, in the letter case of the file.
    /// </summary>
    private List<string> PlayingClips(XElement element, out List<string> all)
    {
        all = [];
        CollectClips(element, [], all);
        return [.. all.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private bool Plays(XElement element, string clip)
    {
        var clips = new List<string>();
        CollectClips(element, [], clips);
        return clips.Contains(clip, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Replaces each <c>Reference</c> below <paramref name="root"/> whose target is <paramref name="wanted"/> by a
    /// copy of the target, and then does the same in the copy. <paramref name="path"/> holds the targets that are
    /// copied now: a reference back to one of them stays a reference, which stops a cycle.
    /// </summary>
    /// <returns>The number of copies.</returns>
    private int Expand(XElement root, Func<XElement, bool> wanted, HashSet<XElement> path)
    {
        int copies = 0;
        foreach (var reference in GameElements(root).Where(e => e.Name == "Reference").ToList())
        {
            if (path.Count >= MaxReferenceDepth || SingleTarget(reference) is not { } original || path.Contains(original) || !wanted(original))
                continue;
            var copy = ReplaceWithCopy(reference, original);
            path.Add(original);
            copies += 1 + Expand(copy, wanted, path);
            path.Remove(original);
        }
        return copies;
    }

    /// <summary>
    /// Where a <c>Reference</c> is, for a message, and the names that <c>unshare-choice</c> takes for its choice.
    /// The names are null when the reference is not in a choice of a selector: no action gives it a copy then.
    /// </summary>
    private (string Where, string? Unshare) Place(XElement reference)
    {
        string state = reference.Ancestors("State").LastOrDefault() is { } body ? Attr(body, "name") : "";
        string inState = state.Length > 0 ? $"in state '{state}'" : "in the state machine";
        if (state.Length == 0 || reference.Ancestors("Choice").FirstOrDefault() is not { Parent: { } selector } choice)
            return ($"{inState} (not in a choice)", null);
        var selectors = SelectorElementsOf(state);
        int number = selectors.IndexOf(selector) + 1;
        if (number == 0)
            return ($"{inState} (not in a choice of a selector)", null);

        // The unique_id does not change with an edit, so it is the name when one selector of the state has it.
        string id = Attr(selector, "unique_id");
        string selectorName = id.Length > 0 && selectors.Count(e => Attr(e, "unique_id") == id) == 1
            ? id
            : string.Create(CultureInfo.InvariantCulture, $"#{number}");
        string choiceName = (string?)choice.Attribute("value")
            ?? string.Create(CultureInfo.InvariantCulture, $"#{choice.ElementsBeforeSelf("Choice").Count() + 1}");
        return ($"in choice '{choiceName}' of selector '{selectorName}' {inState}",
            $"unshare-choice with state '{state}', choice '{choiceName}', selector '{selectorName}'");
    }

    /// <summary>True when <paramref name="element"/> is the choice or an element above it.</summary>
    private static bool Holds(XElement element, XElement choice) => element == choice || choice.Ancestors().Contains(element);

    /// <summary>
    /// Each <c>Reference</c> outside an element (a choice or a selector) that shares it, with the elements that the
    /// reference resolves to: it points at the element, at an element that holds it below the state (a selector that
    /// other choices play through the reference) or, with <paramref name="withContent"/>, at content inside it. A
    /// reference inside the element that it points at is not given.
    /// </summary>
    private List<(XElement Reference, List<XElement> Targets)> SharedWith(XElement element, bool withContent = true)
    {
        HashSet<XElement> inside = withContent ? element.DescendantsAndSelf().ToHashSet() : [];
        var related = new HashSet<XElement>(inside) { element };
        related.UnionWith(element.Ancestors().TakeWhile(a => a.Name != "State"));
        var ids = related.Select(e => Attr(e, "unique_id")).Where(id => id.Length > 0).ToHashSet(StringComparer.Ordinal);

        var result = new List<(XElement, List<XElement>)>();
        foreach (var reference in GameElements().Where(e => e.Name == "Reference" && !inside.Contains(e)))
        {
            // The IDs are compared first, so that only a reference that can match is resolved.
            if (!ids.Contains(Attr(reference, "target")))
                continue;
            var targets = ResolveReference(reference);
            if (targets.Any(t => related.Contains(t) && !reference.Ancestors().Contains(t)))
                result.Add((reference, targets));
        }
        return result;
    }

    /// <summary>Puts a copy of <paramref name="original"/> with new <c>unique_id</c> values in the place of a <c>Reference</c> to it.</summary>
    /// <returns>The copy.</returns>
    private XElement ReplaceWithCopy(XElement reference, XElement original)
    {
        var copy = new XElement(original);
        MoveIndent(copy, original, reference);
        reference.ReplaceWith(copy);
        Renumber(copy, includeRoot: true);
        return copy;
    }

    /// <summary>Moves the lines inside a copy from the depth of <paramref name="original"/> to the depth of <paramref name="place"/>.</summary>
    private static void MoveIndent(XElement copy, XElement original, XElement place)
    {
        if (original.PreviousNode is XText from and not XCData && string.IsNullOrWhiteSpace(from.Value)
            && place.PreviousNode is XText to and not XCData && string.IsNullOrWhiteSpace(to.Value))
            Indent(copy, LastLine(from.Value), LastLine(to.Value));
    }

    private static void Indent(XElement element, string oldIndent, string newIndent)
    {
        if (oldIndent == newIndent || !oldIndent.Contains('\n', StringComparison.Ordinal))
            return;
        foreach (var line in element.DescendantNodes().OfType<XText>().Where(t => t is not XCData && string.IsNullOrWhiteSpace(t.Value)).ToList())
            line.Value = line.Value.Replace(oldIndent, newIndent, StringComparison.Ordinal);
    }

    private static void RemoveWithIndent(XElement element)
    {
        if (element.PreviousNode is XText indent and not XCData && string.IsNullOrWhiteSpace(indent.Value))
        {
            // Keep blank lines above; remove only this element's own line end and indent.
            string kept = indent.Value[..^LastLine(indent.Value).Length];
            if (kept.Length == 0) indent.Remove();
            else indent.Value = kept;
        }
        element.Remove();
    }
}
