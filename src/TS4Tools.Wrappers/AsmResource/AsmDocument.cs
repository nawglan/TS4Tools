// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Source: legacy_references/Sims4Tools/s4pi Wrappers/JazzResource/JazzResource.cs lines 135-1189
// Legacy has no counterpart for this file. Legacy shows a Sims 4 animation state machine as text (TextResources.txt)
// and its JazzResource.cs reads only the binary chunk form of The Sims 3. The names used here (state machine, actor
// definition, parameter definition, state, play animation, select on parameter) follow that legacy file where the
// two formats have the same concept. The XML layout itself comes from game data: the 667 XML state machines of the
// base game, EP01, GP01 and SP01.

using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.Wrappers;

/// <summary>The storage form of an animation state machine resource (type 0x02D5DF13).</summary>
public enum AsmForm
{
    /// <summary>Not recognized.</summary>
    Unknown,

    /// <summary>XML text with an <c>ASM</c> root. The base game, early packs and most mods use it.</summary>
    Xml,

    /// <summary>
    /// The binary <c>DATA</c> container with a packed XML document (see <see cref="PackedXml"/>). Later packs and all
    /// delta builds use it. It is read into the same model; a changed document is written in the XML form.
    /// </summary>
    BinaryData,
}

/// <summary>An <c>Actor</c> of a state machine.</summary>
/// <param name="Name">The actor name, for example <c>x</c>.</param>
/// <param name="Type">The actor type, for example <c>Sim</c> or <c>Object</c>.</param>
/// <param name="Element">The XML element.</param>
public sealed record AsmActor(string Name, string? Type, XElement Element);

/// <summary>A <c>Parameter</c> of a state machine.</summary>
/// <param name="Name">The parameter name, for example <c>x:age</c>.</param>
/// <param name="Type">The parameter type, for example <c>enum</c>, <c>bool</c> or <c>string</c>.</param>
/// <param name="Labels">The values of an enum parameter, or null when the parameter has no <c>labels</c>.</param>
/// <param name="Default">The default value, or null.</param>
/// <param name="Element">The XML element.</param>
public sealed record AsmParameter(string Name, string? Type, IReadOnlyList<string>? Labels, string? Default, XElement Element);

/// <summary>
/// A state. The XML has a short declaration of each state before the connections and the state with its content
/// after them.
/// </summary>
/// <param name="Name">The state name.</param>
/// <param name="Declarations">The <c>State</c> elements without child elements.</param>
/// <param name="Bodies">The <c>State</c> elements with child elements.</param>
public sealed record AsmState(string Name, IReadOnlyList<XElement> Declarations, IReadOnlyList<XElement> Bodies);

/// <summary>A <c>Connection</c> from one state to another.</summary>
/// <param name="From">The source state, or <c>entry</c>.</param>
/// <param name="To">The target state, or <c>exit</c>.</param>
/// <param name="Element">The XML element.</param>
public sealed record AsmConnection(string From, string To, XElement Element);

/// <summary>A <c>Controller</c>: one clip that plays on one actor.</summary>
/// <param name="Target">The actor that the clip plays on.</param>
/// <param name="Expression">The <c>controller</c> attribute, for example <c>@ClipController(clip=a_x, loop_count=#1)</c>.</param>
/// <param name="Kind">The controller kind (<c>ClipController</c>), or null when the expression cannot be read.</param>
/// <param name="Arguments">The arguments of the expression by name.</param>
/// <param name="Element">The XML element.</param>
public sealed record AsmController(string? Target, string Expression, string? Kind,
    IReadOnlyDictionary<string, string> Arguments, XElement Element)
{
    /// <summary>The <c>clip</c> argument, or null.</summary>
    public string? Clip => Arguments.GetValueOrDefault("clip");

    /// <summary>True when <see cref="Clip"/> is the name of a clip resource and not a reference to a parameter.</summary>
    public bool HasClipName => Clip is { Length: > 0 } clip && !clip.StartsWith('{');
}

/// <summary>An edit of a state machine that cannot be made.</summary>
public sealed class AsmEditException : Exception
{
    /// <inheritdoc />
    public AsmEditException() { }

    /// <inheritdoc />
    public AsmEditException(string message) : base(message) { }

    /// <inheritdoc />
    public AsmEditException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>
/// An animation state machine: a read model and edits that keep the references in the document consistent.
/// </summary>
/// <remarks>
/// Both storage forms give the same model. The binary form is decoded to XML text first (see
/// <see cref="PackedXml.DecodeToText"/>), so line numbers of a binary state machine are lines of that text. This
/// class does not write the binary form: <see cref="ToBytes"/> gives the source bytes for a document without a
/// change, and XML for a changed one. The game reads both forms of the resource type.
/// </remarks>
public sealed partial class AsmDocument
{
    /// <summary>The resource type of an animation state machine.</summary>
    public const uint TypeId = 0x02D5DF13;

    /// <summary>The resource type of an animation clip.</summary>
    public const uint ClipTypeId = 0x6B20C4F3;

    /// <summary>The state that each state machine starts in. It is not declared.</summary>
    public const string EntryState = "entry";

    /// <summary>The state that each state machine ends in. It is not declared.</summary>
    public const string ExitState = "exit";

    /// <summary>
    /// Element that holds data of the authoring tool (a copy of the graph with its layout). The game does not read
    /// it, so the model and the checks skip all that is in it.
    /// </summary>
    internal const string EditorDataElement = "SwingPrivate";

    /// <summary>The elements whose <c>target</c> attribute names an actor.</summary>
    internal static readonly FrozenSet<string> ActorTargetElements =
        new[] { "Controller", "Stop", "SetMirror", "TrackOffset", "ForEach", "ActorMask" }.ToFrozenSet(StringComparer.Ordinal);

    private readonly byte[]? _binary;

    private AsmDocument(StyledXml xml, byte[]? binary)
    {
        Xml = xml;
        _binary = binary;
    }

    /// <summary>The form that the document was read from.</summary>
    public AsmForm SourceForm => _binary is null ? AsmForm.Xml : AsmForm.BinaryData;

    /// <summary>The XML document. Changes to it are written by <see cref="ToBytes"/>.</summary>
    public StyledXml Xml { get; }

    /// <summary>The <c>ASM</c> root element.</summary>
    public XElement Root => Xml.Root;

    /// <summary>The <c>name</c> of the state machine, or an empty string.</summary>
    public string Name => (string?)Root.Attribute("name") ?? string.Empty;

    /// <summary>Tells the storage form from the first bytes.</summary>
    public static AsmForm DetectForm(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 4 && data[0] == 'D' && data[1] == 'A' && data[2] == 'T' && data[3] == 'A')
            return AsmForm.BinaryData;
        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
            data = data[3..];
        int i = 0;
        while (i < data.Length && data[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            i++;
        return i < data.Length && data[i] == '<' ? AsmForm.Xml : AsmForm.Unknown;
    }

    /// <summary>Parses a state machine in the XML form or in the binary form.</summary>
    /// <exception cref="ResourceFormatException">
    /// The data is not well-formed XML (see <see cref="StyledXml.Parse"/>), is not a readable packed XML document
    /// (see <see cref="PackedXml.Decode"/>), or its root is not <c>ASM</c>.
    /// </exception>
    public static AsmDocument Parse(ReadOnlyMemory<byte> data)
    {
        byte[]? binary = null;
        if (DetectForm(data.Span) == AsmForm.BinaryData)
        {
            binary = data.ToArray();
            data = Encoding.UTF8.GetBytes(PackedXml.DecodeToText(binary));
        }
        var xml = StyledXml.Parse(data);
        if (xml.Root.Name != "ASM")
            throw new ResourceFormatException($"root element is '{xml.Root.Name.LocalName}', not 'ASM'");
        return new AsmDocument(xml, binary);
    }

    /// <summary>
    /// The resource bytes. A document without a change gives the bytes that were parsed, in either form. A changed
    /// document gives XML (see <see cref="StyledXml.ToBytes"/>), also when it was read from the binary form.
    /// </summary>
    public byte[] ToBytes() => _binary is not null && !Xml.IsModified ? (byte[])_binary.Clone() : Xml.ToBytes();

    /// <summary>The document as XML, with the edits. For a document read from the binary form, this is its XML form.</summary>
    public byte[] ToXmlBytes() => Xml.ToBytes();

    /// <summary>The instance ID that the game computes for a state machine name: FNV-64 of the lower-case name.</summary>
    public static ulong InstanceOf(string name) => FnvHash.Fnv64Lower(name);

    /// <summary>
    /// The two instance IDs under which the tools look for a clip resource of this name: FNV-64 of the lower-case
    /// name, and that value with the top bit set (the same rule as for tuning instance IDs).
    /// The game stores its own clips under the first value, the hash as it is: no clip of the two base game
    /// packages that ClipInstanceRealDataTests (TS4Tools.Wrappers.Tests) reads is under the second value when the
    /// two differ. The eight <c>_secondaryMotion_additiveClip_*</c> clips of the base game are the exception: they
    /// are under neither value, so this method does not give their instance. To store a clip, use the first value.
    /// No data shows that the game finds a clip under the second value.
    /// </summary>
    public static (ulong Hash, ulong WithTopBit) ClipInstancesOf(string clipName)
    {
        ulong hash = FnvHash.Fnv64Lower(clipName);
        return (hash, hash | 0x8000_0000_0000_0000UL);
    }

    /// <summary>The actors, in document order.</summary>
    public IReadOnlyList<AsmActor> Actors =>
        [.. Root.Elements("Actor").Select(e => new AsmActor(Attr(e, "name"), (string?)e.Attribute("type"), e))];

    /// <summary>The parameters, in document order.</summary>
    public IReadOnlyList<AsmParameter> Parameters =>
        [.. Root.Elements("Parameter").Select(e => new AsmParameter(
            Attr(e, "name"),
            (string?)e.Attribute("type"),
            ((string?)e.Attribute("labels"))?.Split(',', StringSplitOptions.TrimEntries),
            (string?)e.Attribute("default"),
            e))];

    /// <summary>The states by name, in the order of their first element.</summary>
    public IReadOnlyList<AsmState> States
    {
        get
        {
            var order = new List<string>();
            var byName = new Dictionary<string, (List<XElement> Declarations, List<XElement> Bodies)>(StringComparer.Ordinal);
            foreach (var e in Root.Elements("State"))
            {
                string name = Attr(e, "name");
                if (!byName.TryGetValue(name, out var lists))
                {
                    lists = ([], []);
                    byName.Add(name, lists);
                    order.Add(name);
                }
                (e.HasElements ? lists.Bodies : lists.Declarations).Add(e);
            }
            return [.. order.Select(n => new AsmState(n, byName[n].Declarations, byName[n].Bodies))];
        }
    }

    /// <summary>The connections, in document order.</summary>
    public IReadOnlyList<AsmConnection> Connections =>
        [.. Root.Elements("Connection").Select(e => new AsmConnection(Attr(e, "from"), Attr(e, "to"), e))];

    /// <summary>All controllers, in document order.</summary>
    public IReadOnlyList<AsmController> Controllers =>
        [.. GameElements().Where(e => e.Name == "Controller").Select(ReadController)];

    /// <summary>The names of the clips that the controllers play, without repeats, in document order.</summary>
    public IReadOnlyList<string> ClipNames =>
        [.. Controllers.Where(c => c.HasClipName).Select(c => c.Clip!).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The elements that the game reads: all descendants of the root that are not editor data.</summary>
    public IEnumerable<XElement> GameElements() => GameElements(Root);

    private static IEnumerable<XElement> GameElements(XElement parent)
    {
        foreach (var child in parent.Elements())
        {
            if (child.Name == EditorDataElement)
                continue;
            yield return child;
            foreach (var below in GameElements(child))
                yield return below;
        }
    }

    /// <summary>Reads a <c>Controller</c> element.</summary>
    public static AsmController ReadController(XElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        string expression = Attr(element, "controller");
        string? kind = null;
        var arguments = new Dictionary<string, string>(StringComparer.Ordinal);
        if (TrySplitExpression(expression, out var parsedKind, out var parts))
        {
            kind = parsedKind;
            foreach (var (name, value, _, _) in parts)
                arguments.TryAdd(name, value);
        }
        return new AsmController((string?)element.Attribute("target"), expression, kind, arguments, element);
    }

    /// <summary>
    /// Splits <c>@Kind(name=value, name=value)</c>. Each part gives the start and the length of its value in
    /// <paramref name="expression"/>, so that an edit can replace the value and keep the rest of the text.
    /// </summary>
    private static bool TrySplitExpression(string expression, [NotNullWhen(true)] out string? kind,
        out List<(string Name, string Value, int ValueStart, int ValueLength)> parts)
    {
        kind = null;
        parts = [];
        int open = expression.IndexOf('(', StringComparison.Ordinal);
        if (expression.Length < 4 || expression[0] != '@' || open < 2 || expression[^1] != ')')
            return false;
        string name = expression[1..open];
        if (!name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
            return false;

        int pos = open + 1;
        int end = expression.Length - 1;
        while (pos < end)
        {
            int comma = expression.IndexOf(',', pos, end - pos);
            int stop = comma < 0 ? end : comma;
            int eq = expression.IndexOf('=', pos, stop - pos);
            if (eq < 0)
                return false;
            int valueStart = eq + 1;
            while (valueStart < stop && expression[valueStart] == ' ') valueStart++;
            int valueEnd = stop;
            while (valueEnd > valueStart && expression[valueEnd - 1] == ' ') valueEnd--;
            string argument = expression[pos..eq].Trim();
            if (argument.Length == 0)
                return false;
            parts.Add((argument, expression[valueStart..valueEnd], valueStart, valueEnd - valueStart));
            pos = stop + 1;
        }
        kind = name;
        return true;
    }

    // ---- edits ----

    /// <summary>
    /// Renames a state in its <c>State</c> elements and in each <c>Connection</c>.
    /// </summary>
    /// <returns>The number of attributes that changed.</returns>
    /// <exception cref="AsmEditException">The state does not exist, or the new name is in use or reserved.</exception>
    public int RenameState(string oldName, string newName)
    {
        ArgumentException.ThrowIfNullOrEmpty(oldName);
        ArgumentException.ThrowIfNullOrEmpty(newName);
        if (IsReservedState(oldName))
            throw new AsmEditException($"'{oldName}' is a built-in state and cannot be renamed");
        if (IsReservedState(newName))
            throw new AsmEditException($"'{newName}' is a built-in state name");
        var states = Root.Elements("State").ToList();
        if (!states.Any(s => Attr(s, "name") == oldName))
            throw new AsmEditException($"state '{oldName}' does not exist");
        if (oldName == newName)
            return 0;
        if (states.Any(s => Attr(s, "name") == newName))
            throw new AsmEditException($"state '{newName}' exists already");

        int changed = 0;
        foreach (var state in states)
            changed += Replace(state, "name", oldName, newName);
        foreach (var connection in Root.Elements("Connection"))
        {
            changed += Replace(connection, "from", oldName, newName);
            changed += Replace(connection, "to", oldName, newName);
        }
        return changed;
    }

    /// <summary>
    /// Renames an actor: the <c>Actor</c> element, each <c>target</c> that names it, <c>MapNamespace</c>,
    /// <c>PostureManifest</c>, the parameters with the prefix <c>old:</c> and each selector that uses them.
    /// </summary>
    /// <returns>The number of attributes that changed.</returns>
    /// <exception cref="AsmEditException">The actor does not exist, or the new name is in use or not valid.</exception>
    public int RenameActor(string oldName, string newName)
    {
        ArgumentException.ThrowIfNullOrEmpty(oldName);
        ArgumentException.ThrowIfNullOrEmpty(newName);
        if (newName.Contains(':', StringComparison.Ordinal) || newName.Contains(',', StringComparison.Ordinal))
            throw new AsmEditException($"'{newName}' is not a valid actor name (it has ':' or ',')");
        var actors = Root.Elements("Actor").ToList();
        if (!actors.Any(a => Attr(a, "name") == oldName))
            throw new AsmEditException($"actor '{oldName}' does not exist");
        if (oldName == newName)
            return 0;
        if (actors.Any(a => Attr(a, "name") == newName))
            throw new AsmEditException($"actor '{newName}' exists already");

        string oldPrefix = oldName + ":";
        string Renamed(string parameter) => newName + ":" + parameter[oldPrefix.Length..];

        int changed = 0;
        foreach (var actor in actors)
            changed += Replace(actor, "name", oldName, newName);
        foreach (var (element, attribute) in ActorUses(oldName))
        {
            string value = Attr(element, attribute);
            if (attribute == "actors")
            {
                var names = value.Split(',');
                for (int i = 0; i < names.Length; i++)
                {
                    if (names[i].Trim() == oldName)
                        names[i] = names[i].Replace(oldName, newName, StringComparison.Ordinal);
                }
                element.SetAttributeValue(attribute, string.Join(',', names));
            }
            else
            {
                element.SetAttributeValue(attribute, attribute is "name" or "parameter" ? Renamed(value) : newName);
            }
            changed++;
        }
        return changed;
    }

    /// <summary>One attribute that names an actor (or a parameter of it) outside the <c>Actor</c> element itself.</summary>
    private readonly record struct ActorUse(XElement Element, string Attribute);

    /// <summary>
    /// The places that name an actor, in document order: each <c>target</c> and <c>MapNamespace</c> that names it, the
    /// <c>PostureManifest</c> that lists it, the parameters with the prefix <c>actor:</c> and each selector that uses
    /// one. <see cref="RenameActor"/> changes these and <see cref="RemoveActor"/> refuses an actor that has any.
    /// </summary>
    private List<ActorUse> ActorUses(string actor)
    {
        string prefix = actor + ":";
        var uses = new List<ActorUse>();
        foreach (var element in GameElements())
        {
            string tag = element.Name.LocalName;
            bool atRoot = element.Parent == Root;
            if (ActorTargetElements.Contains(tag))
            {
                if (Attr(element, "target") == actor)
                    uses.Add(new ActorUse(element, "target"));
            }
            else if (tag == "MapNamespace")
            {
                if (Attr(element, "actor") == actor)
                    uses.Add(new ActorUse(element, "actor"));
            }
            else if (tag == "Parameter" && atRoot)
            {
                if (Attr(element, "name").StartsWith(prefix, StringComparison.Ordinal))
                    uses.Add(new ActorUse(element, "name"));
            }
            else if (tag == "PostureManifest" && atRoot)
            {
                if (Attr(element, "actors").Split(',').Any(n => n.Trim() == actor))
                    uses.Add(new ActorUse(element, "actors"));
            }
            else if (tag is "ParameterSelector" or "PostureSelector" && Attr(element, "parameter").StartsWith(prefix, StringComparison.Ordinal))
            {
                uses.Add(new ActorUse(element, "parameter"));
            }
        }
        return uses;
    }

    /// <summary>The kinds of actor that a state machine of the game has.</summary>
    public static IReadOnlyList<string> ActorTypes { get; } = ["Sim", "Object", "Prop"];

    /// <summary>The types of parameter that a state machine of the game has.</summary>
    public static IReadOnlyList<string> ParameterTypes { get; } = ["enum", "bool", "string"];

    /// <summary>
    /// Adds an <c>Actor</c> after the last one. It has <c>name</c> and <c>type</c>, and <c>master</c> and <c>virtual</c>
    /// (as <c>false</c>) when another actor of the file has them; the first actor of a file gets <c>virtual</c>.
    /// </summary>
    /// <exception cref="AsmEditException">The name is empty, in use or not valid, or the type is not in <see cref="ActorTypes"/>.</exception>
    public void AddActor(string name, string type)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(type);
        CheckName(name, "actor", allowColon: false);
        if (!ActorTypes.Contains(type, StringComparer.Ordinal))
            throw new AsmEditException($"'{type}' is not an actor type ({string.Join(", ", ActorTypes)})");
        var actors = Root.Elements("Actor").ToList();
        if (actors.Any(a => Attr(a, "name") == name))
            throw new AsmEditException($"actor '{name}' exists already");

        var actor = new XElement("Actor", new XAttribute("name", name), new XAttribute("type", type));
        if (actors.Any(a => a.Attribute("master") is not null))
            actor.Add(new XAttribute("master", "false"));
        if (actors.Count == 0 || actors.Any(a => a.Attribute("virtual") is not null))
            actor.Add(new XAttribute("virtual", "false"));
        Insert(actor, actors.LastOrDefault(), "Parameter", "State");
    }

    /// <summary>Removes an actor that nothing uses (see <see cref="RenameActor"/> for the places that name an actor).</summary>
    /// <exception cref="AsmEditException">The actor does not exist, or a target, a manifest, a parameter or a selector uses it.</exception>
    public void RemoveActor(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var actors = Root.Elements("Actor").Where(a => Attr(a, "name") == name).ToList();
        if (actors.Count == 0)
            throw new AsmEditException($"actor '{name}' does not exist");
        var uses = ActorUses(name);
        if (uses.Count > 0)
        {
            var (element, attribute) = uses[0];
            string kind = element.Name.LocalName switch
            {
                "Controller" => "a controller",
                "Parameter" => $"the parameter '{Attr(element, "name")}'",
                var other => "a " + other,
            };
            string where = element.Ancestors("State").FirstOrDefault() is { } state ? $" in state '{Attr(state, "name")}'" : string.Empty;
            throw new AsmEditException(string.Create(CultureInfo.InvariantCulture,
                $"actor '{name}' is used in {uses.Count} place(s), first by {kind}{where}; remove or change {(uses.Count == 1 ? "it" : "them")} first"));
        }
        foreach (var actor in actors)
            RemoveWithIndent(actor);
    }

    /// <summary>
    /// Adds a <c>Parameter</c> after the last one (after the last actor when there is none).
    /// </summary>
    /// <param name="name">The name, usually <c>actor:name</c>.</param>
    /// <param name="type">One of <see cref="ParameterTypes"/>.</param>
    /// <param name="labels">An <c>enum</c> needs at least one. A <c>bool</c> and a <c>string</c> take none.</param>
    /// <param name="defaultValue">One of the labels of an <c>enum</c> (null: the first), <c>true</c> or <c>false</c> for a <c>bool</c> (null: <c>false</c>). A <c>string</c> takes none.</param>
    /// <exception cref="AsmEditException">The name is empty, in use or not valid, the type is not in <see cref="ParameterTypes"/>, or the labels or the default do not fit the type.</exception>
    public void AddParameter(string name, string type, IReadOnlyList<string>? labels = null, string? defaultValue = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(type);
        CheckName(name, "parameter", allowColon: true);
        if (!ParameterTypes.Contains(type, StringComparer.Ordinal))
            throw new AsmEditException($"'{type}' is not a parameter type ({string.Join(", ", ParameterTypes)})");
        if (Root.Elements("Parameter").Any(p => Attr(p, "name") == name))
            throw new AsmEditException($"parameter '{name}' exists already");

        var parameter = new XElement("Parameter", new XAttribute("name", name), new XAttribute("type", type));
        switch (type)
        {
            case "enum":
                if (labels is null || labels.Count == 0)
                    throw new AsmEditException("an enum parameter needs at least one label");
                foreach (var label in labels)
                {
                    if (string.IsNullOrWhiteSpace(label))
                        throw new AsmEditException("a label of an enum parameter is empty");
                    if (label.Contains(',', StringComparison.Ordinal) || label != label.Trim())
                        throw new AsmEditException($"'{label}' is not a valid label (it has ',' or space at its start or end)");
                }
                if (labels.Distinct(StringComparer.Ordinal).Count() != labels.Count)
                    throw new AsmEditException($"label '{labels.GroupBy(l => l, StringComparer.Ordinal).First(g => g.Count() > 1).Key}' is in the list two times");
                string first = defaultValue ?? labels[0];
                if (!labels.Contains(first, StringComparer.Ordinal))
                    throw new AsmEditException($"default '{first}' is not one of the labels ({string.Join(", ", labels)})");
                parameter.Add(new XAttribute("labels", string.Join(',', labels)), new XAttribute("default", first));
                break;
            case "bool":
                if (labels is { Count: > 0 })
                    throw new AsmEditException("a bool parameter has no labels (they are always true,false)");
                if (defaultValue is not (null or "true" or "false"))
                    throw new AsmEditException($"default '{defaultValue}' of a bool parameter is not 'true' or 'false'");
                parameter.Add(new XAttribute("labels", "true,false"), new XAttribute("default", defaultValue ?? "false"));
                break;
            default:
                if (labels is { Count: > 0 })
                    throw new AsmEditException("a string parameter has no labels");
                if (defaultValue is not null)
                    throw new AsmEditException("a string parameter has no default");
                break;
        }
        Insert(parameter, Root.Elements("Parameter").LastOrDefault() ?? Root.Elements("Actor").LastOrDefault(), "State");
    }

    /// <summary>Removes a parameter that no selector uses.</summary>
    /// <exception cref="AsmEditException">The parameter does not exist, or a selector uses it.</exception>
    public void RemoveParameter(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var parameters = Root.Elements("Parameter").Where(p => Attr(p, "name") == name).ToList();
        if (parameters.Count == 0)
            throw new AsmEditException($"parameter '{name}' does not exist");
        string braced = "{" + name + "}";
        var uses = GameElements()
            .Where(e => e.Name.LocalName is "ParameterSelector" or "PostureSelector" && Attr(e, "parameter") == name
                || e.Name.LocalName == "Controller" && Attr(e, "controller").Contains(braced, StringComparison.Ordinal))
            .ToList();
        if (uses.Count > 0)
        {
            string holder = uses[0].Ancestors("State").Select(s => Attr(s, "name")).FirstOrDefault() ?? "(no state)";
            bool onlySelectors = uses.All(e => e.Name.LocalName != "Controller");
            string first = uses[0].Name.LocalName == "Controller" ? "a controller" : "a selector";
            if (onlySelectors)
                throw new AsmEditException(string.Create(CultureInfo.InvariantCulture,
                    $"parameter '{name}' is used by {uses.Count} selector(s), first in state '{holder}'; remove them first"));
            throw new AsmEditException(string.Create(CultureInfo.InvariantCulture,
                $"parameter '{name}' is used in {uses.Count} place(s), first by {first} in state '{holder}'; remove or change them first"));
        }
        foreach (var parameter in parameters)
            RemoveWithIndent(parameter);
    }

    private static void CheckName(string name, string what, bool allowColon)
    {
        if (name.Length == 0)
            throw new AsmEditException($"the name of the {what} is empty");
        if (name.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c == ',' || c == ':' && !allowColon))
            throw new AsmEditException($"'{name}' is not a valid {what} name (it has {(allowColon ? "white space or ','" : "':', ',' or white space")})");
    }

    /// <summary>
    /// Puts a new top-level element after <paramref name="after"/>; without it, before the first element that is named
    /// in <paramref name="before"/>; without that, at the end. It takes the line end and the indent of its neighbour.
    /// </summary>
    private void Insert(XElement added, XElement? after, params string[] before)
    {
        if (after is not null)
        {
            InsertAfter(after, added);
            return;
        }
        var next = Root.Elements().FirstOrDefault(e => before.Contains(e.Name.LocalName, StringComparer.Ordinal));
        if (next is null)
        {
            string indent = Root.FirstNode is XText lead and not XCData && string.IsNullOrWhiteSpace(lead.Value) && Root.HasElements
                ? LastLine(lead.Value)
                : "\n  ";
            if (Root.LastNode is XText tail and not XCData && string.IsNullOrWhiteSpace(tail.Value))
                tail.AddBeforeSelf(new XText(indent), added);
            else
                Root.Add(new XText(indent), added, new XText("\n"));
        }
        else if (next.PreviousNode is XText indent and not XCData && string.IsNullOrWhiteSpace(indent.Value))
        {
            next.AddBeforeSelf(added, new XText(LastLine(indent.Value)));
        }
        else
        {
            next.AddBeforeSelf(added);
        }
    }

    /// <summary>
    /// Replaces a clip name in each controller that plays it. Clip names are compared without case, because the
    /// game finds a clip by the hash of its lower-case name.
    /// </summary>
    /// <param name="oldClip">The clip to replace.</param>
    /// <param name="newClip">The clip to play in its place.</param>
    /// <param name="state">Only the controllers of this state change. Null for all states.</param>
    /// <returns>The number of controllers that changed.</returns>
    /// <exception cref="AsmEditException">
    /// No controller (of the state) plays the clip, the state does not exist, or the new name is not valid.
    /// </exception>
    public int ReplaceClip(string oldClip, string newClip, string? state = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(oldClip);
        ArgumentException.ThrowIfNullOrEmpty(newClip);
        if (!IsClipName(newClip))
            throw new AsmEditException($"'{newClip}' is not a valid clip name");
        IEnumerable<XElement> scope = GameElements();
        if (state is not null)
        {
            var bodies = Root.Elements("State").Where(e => Attr(e, "name") == state).ToList();
            if (bodies.Count == 0)
                throw new AsmEditException($"state '{state}' does not exist");
            scope = bodies.SelectMany(GameElements);
        }

        int changed = 0, playing = 0;
        foreach (var element in scope.Where(e => e.Name == "Controller").ToList())
        {
            string expression = Attr(element, "controller");
            if (!TrySplitExpression(expression, out _, out var parts))
                continue;
            foreach (var (name, value, start, length) in parts)
            {
                if (name == "clip" && string.Equals(value, oldClip, StringComparison.OrdinalIgnoreCase))
                {
                    playing++;
                    if (!string.Equals(value, newClip, StringComparison.Ordinal))
                    {
                        element.SetAttributeValue("controller", string.Concat(expression.AsSpan(0, start), newClip, expression.AsSpan(start + length)));
                        changed++;
                    }
                    break;
                }
            }
        }
        if (playing == 0)
            throw new AsmEditException(state is null
                ? $"no controller plays clip '{oldClip}'"
                : $"no controller of state '{state}' plays clip '{oldClip}'");
        return changed;
    }

    /// <summary>
    /// Copies a state under a new name: its declaration, its body and, on request, its connections. The copy gets
    /// new <c>unique_id</c> values, and a <c>Reference</c> in the copy that points into the copy follows them.
    /// </summary>
    /// <param name="source">The state to copy.</param>
    /// <param name="newName">The name of the copy.</param>
    /// <param name="copyConnections">
    /// True to give the copy the connections of the source: each <c>X -&gt; source</c> gets a <c>X -&gt; copy</c>
    /// and each <c>source -&gt; Y</c> a <c>copy -&gt; Y</c>. False leaves the copy without a connection.
    /// </param>
    /// <returns>The number of connections that were added.</returns>
    /// <exception cref="AsmEditException">The source does not exist, or the new name is in use or reserved.</exception>
    public int CloneState(string source, string newName, bool copyConnections = true)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentException.ThrowIfNullOrEmpty(newName);
        CheckNewStateName(newName);
        var originals = Root.Elements("State").Where(e => Attr(e, "name") == source).ToList();
        if (originals.Count == 0)
            throw new AsmEditException($"state '{source}' does not exist");

        int nextId = NextUniqueId();
        var copies = new List<XElement>();
        foreach (var original in originals)
        {
            var copy = new XElement(original);
            copy.SetAttributeValue("name", newName);
            InsertAfter(original, copy);
            copies.Add(copy);
        }

        // New IDs for the copy. Only numbers are renumbered: all IDs of the game and of known mods are numbers.
        var renumbered = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var element in copies.SelectMany(c => c.Descendants()))
        {
            if ((string?)element.Attribute("unique_id") is { } id && int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                if (!renumbered.TryGetValue(id, out var fresh))
                    renumbered.Add(id, fresh = (nextId++).ToString(CultureInfo.InvariantCulture));
                element.SetAttributeValue("unique_id", fresh);
            }
        }
        foreach (var reference in copies.SelectMany(c => c.Descendants("Reference")))
        {
            if ((string?)reference.Attribute("target") is { } target && renumbered.TryGetValue(target, out var fresh))
                reference.SetAttributeValue("target", fresh);
        }

        if (!copyConnections)
            return 0;
        int added = 0;
        foreach (var connection in Root.Elements("Connection").ToList())
        {
            string from = Attr(connection, "from"), to = Attr(connection, "to");
            if (from != source && to != source)
                continue;
            string newFrom = from == source ? newName : from;
            string newTo = to == source ? newName : to;
            if (Root.Elements("Connection").Any(c => Attr(c, "from") == newFrom && Attr(c, "to") == newTo))
                continue;
            InsertAfter(connection, new XElement("Connection", new XAttribute("from", newFrom), new XAttribute("to", newTo)));
            added++;
        }
        return added;
    }

    /// <summary>
    /// Removes a state: each <c>State</c> element with the name (the declaration and the body or bodies) and each
    /// <c>Connection</c> from it or to it, each with the white space before it.
    /// </summary>
    /// <param name="name">The state to remove.</param>
    /// <returns>The number of connections that were removed.</returns>
    /// <exception cref="AsmEditException">
    /// The name is <c>entry</c> or <c>exit</c>, the state does not exist, or a <c>Reference</c> in another state points
    /// at content of the state. The document is not changed.
    /// </exception>
    public int RemoveState(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (IsReservedState(name))
            throw new AsmEditException($"'{name}' is a built-in state");
        var states = Root.Elements("State").Where(e => Attr(e, "name") == name).ToList();
        if (states.Count == 0)
            throw new AsmEditException($"state '{name}' does not exist");

        // A Reference inside the removed state goes with it; only a Reference in another state is a problem.
        foreach (var element in states.SelectMany(s => s.DescendantsAndSelf()).Where(e => Attr(e, "unique_id").Length > 0))
        {
            var outside = ReferencesTo(element).FirstOrDefault(r => !states.Any(s => r.Ancestors().Contains(s)));
            if (outside is not null)
            {
                string holder = outside.Ancestors("State").Select(s => Attr(s, "name")).FirstOrDefault() ?? "(no state)";
                throw new AsmEditException(
                    $"state '{name}' holds content that a Reference in state '{holder}' points at (unique_id '{Attr(outside, "target")}'); remove that Reference first");
            }
        }

        var connections = Root.Elements("Connection").Where(c => Attr(c, "from") == name || Attr(c, "to") == name).ToList();
        foreach (var element in connections.Concat(states))
            RemoveWithIndent(element);
        return connections.Count;
    }

    /// <summary>
    /// Adds a state that plays one clip on one actor. The new elements take their attributes from the last state
    /// and the first controller of the document (with its transitions), so that they look like the ones that are
    /// there. The state has no connection: add them with <see cref="AddConnection"/>.
    /// </summary>
    /// <param name="name">The name of the new state.</param>
    /// <param name="actor">The actor that the clip plays on.</param>
    /// <param name="clip">The name of the clip.</param>
    /// <exception cref="AsmEditException">The name is in use or reserved, the actor does not exist, or the clip name is not valid.</exception>
    public void AddState(string name, string actor, string clip)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(actor);
        ArgumentException.ThrowIfNullOrEmpty(clip);
        CheckNewStateName(name);
        if (!Root.Elements("Actor").Any(a => Attr(a, "name") == actor))
            throw new AsmEditException($"actor '{actor}' does not exist");
        if (!IsClipName(clip))
            throw new AsmEditException($"'{clip}' is not a valid clip name");

        var states = Root.Elements("State").ToList();
        var lastDeclaration = states.LastOrDefault(e => !e.HasElements);
        var lastBody = states.LastOrDefault(e => e.HasElements);

        XElement NewState(XElement? template)
        {
            var state = new XElement("State");
            if (template is null)
            {
                state.Add(new XAttribute("name", name), new XAttribute("type", "public"), new XAttribute("skippable", "false"),
                    new XAttribute("interrupt_this", "false"), new XAttribute("focus", "none"), new XAttribute("facialoverlays", "false"));
            }
            else
            {
                foreach (var attribute in template.Attributes())
                    state.Add(new XAttribute(attribute.Name, attribute.Name == "name" ? name : attribute.Value));
                if (state.Attribute("name") is null)
                    state.Add(new XAttribute("name", name));
            }
            return state;
        }

        // The controller: a copy of the first one (the same attributes and transitions), or the attributes that
        // each controller of the game has.
        XElement controller;
        string? templateIndent = null;
        if (GameElements().FirstOrDefault(e => e.Name == "Controller") is { } first)
        {
            controller = new XElement(first);
            if (first.PreviousNode is XText before and not XCData && string.IsNullOrWhiteSpace(before.Value))
                templateIndent = LastLine(before.Value);
            if (controller.Attribute("unique_id") is not null)
                controller.SetAttributeValue("unique_id", NextUniqueId().ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            controller = new XElement("Controller",
                new XAttribute("target", actor), new XAttribute("controller", ""), new XAttribute("overridePosture", "false"),
                new XAttribute("mask", ""), new XAttribute("track", "normal"), new XAttribute("transition_class_in", "Default"),
                new XAttribute("transition_class_out", "Default"), new XAttribute("ik_configuration", ""), new XAttribute("focus", "none"));
        }
        controller.SetAttributeValue("target", actor);
        controller.SetAttributeValue("controller", $"@ClipController(clip={clip}, loop_count=#1)");

        // The layout of the game: a short declaration before the connections, and the state with its content after
        // them. A document whose states are complete elements gets one complete element.
        var bodyAnchor = lastBody ?? lastDeclaration;
        string indent = bodyAnchor?.PreviousNode is XText space and not XCData && string.IsNullOrWhiteSpace(space.Value)
            ? LastLine(space.Value)
            : "\n  ";
        var body = NewState(lastBody ?? lastDeclaration);
        // The copied controller comes from another depth: move the lines of its content to the new depth.
        if (templateIndent is not null && templateIndent != indent + "  ")
        {
            foreach (var line in controller.DescendantNodes().OfType<XText>().Where(t => t is not XCData && string.IsNullOrWhiteSpace(t.Value)).ToList())
                line.Value = line.Value.Replace(templateIndent, indent + "  ", StringComparison.Ordinal);
        }
        body.Add(new XText(indent + "  "), controller, new XText(indent));

        if (lastDeclaration is not null && lastBody is not null)
            InsertAfter(lastDeclaration, NewState(lastDeclaration));
        if (bodyAnchor is not null)
            InsertAfter(bodyAnchor, body);
        else if (Root.LastNode is XText tail and not XCData && string.IsNullOrWhiteSpace(tail.Value))
            tail.AddBeforeSelf(new XText(indent), body);
        else
            Root.Add(new XText(indent), body, new XText("\n"));
    }

    /// <summary>Sets an attribute of each <c>State</c> element of a state (its declaration and its body).</summary>
    /// <returns>The number of elements that changed.</returns>
    /// <exception cref="AsmEditException">The state does not exist, or the attribute is <c>name</c>.</exception>
    public int SetStateAttribute(string state, string attribute, string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(state);
        ArgumentException.ThrowIfNullOrEmpty(attribute);
        ArgumentNullException.ThrowIfNull(value);
        if (attribute == "name")
            throw new AsmEditException("use RenameState to change the name of a state");
        var elements = Root.Elements("State").Where(e => Attr(e, "name") == state).ToList();
        if (elements.Count == 0)
            throw new AsmEditException($"state '{state}' does not exist");
        int changed = 0;
        foreach (var element in elements)
        {
            if ((string?)element.Attribute(attribute) == value)
                continue;
            try
            {
                element.SetAttributeValue(attribute, value);
            }
            catch (XmlException ex)
            {
                throw new AsmEditException($"'{attribute}' is not a valid attribute name", ex);
            }
            changed++;
        }
        return changed;
    }

    /// <summary>Adds a <c>Connection</c> after the last one, with the same layout as that one.</summary>
    /// <exception cref="AsmEditException">A state does not exist, or the connection exists already.</exception>
    public void AddConnection(string from, string to)
    {
        ArgumentException.ThrowIfNullOrEmpty(from);
        ArgumentException.ThrowIfNullOrEmpty(to);
        var names = Root.Elements("State").Select(s => Attr(s, "name")).ToHashSet(StringComparer.Ordinal);
        if (from == ExitState || to == EntryState)
            throw new AsmEditException("a connection cannot start at 'exit' or end at 'entry'");
        if (from != EntryState && !names.Contains(from))
            throw new AsmEditException($"state '{from}' does not exist");
        if (to != ExitState && !names.Contains(to))
            throw new AsmEditException($"state '{to}' does not exist");
        if (Root.Elements("Connection").Any(c => Attr(c, "from") == from && Attr(c, "to") == to))
            throw new AsmEditException($"connection '{from}' -> '{to}' exists already");

        var connection = new XElement("Connection", new XAttribute("from", from), new XAttribute("to", to));
        var anchor = Root.Elements("Connection").LastOrDefault() ?? Root.Elements("State").LastOrDefault();
        if (anchor is null)
        {
            Root.Add(connection);
            return;
        }
        InsertAfter(anchor, connection);
    }

    /// <summary>Removes a <c>Connection</c> and the white space before it.</summary>
    /// <returns>The number of elements that were removed.</returns>
    /// <exception cref="AsmEditException">The connection does not exist.</exception>
    public int RemoveConnection(string from, string to)
    {
        ArgumentException.ThrowIfNullOrEmpty(from);
        ArgumentException.ThrowIfNullOrEmpty(to);
        var found = Root.Elements("Connection").Where(c => Attr(c, "from") == from && Attr(c, "to") == to).ToList();
        if (found.Count == 0)
            throw new AsmEditException($"connection '{from}' -> '{to}' does not exist");
        foreach (var connection in found)
        {
            if (connection.PreviousNode is XText indent and not XCData && string.IsNullOrWhiteSpace(indent.Value))
            {
                // Keep blank lines above; remove only this element's own line end and indent.
                string kept = indent.Value[..^LastLine(indent.Value).Length];
                if (kept.Length == 0) indent.Remove();
                else indent.Value = kept;
            }
            connection.Remove();
        }
        return found.Count;
    }

    private static bool IsReservedState(string name) => name is EntryState or ExitState;

    /// <summary>
    /// True for a name that an edit takes as a clip name: not empty, with no white space and none of <c>, ( ) = "</c>,
    /// which would break the controller expression.
    /// </summary>
    public static bool IsClipName(string clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        return clip.Length > 0 && !clip.Any(c => c is ',' or '(' or ')' or '=' or '"' || char.IsWhiteSpace(c));
    }

    private void CheckNewStateName(string name)
    {
        if (IsReservedState(name))
            throw new AsmEditException($"'{name}' is a built-in state name");
        if (Root.Elements("State").Any(s => Attr(s, "name") == name))
            throw new AsmEditException($"state '{name}' exists already");
    }

    /// <summary>The next free <c>unique_id</c>: one more than the largest number in use.</summary>
    private int NextUniqueId()
    {
        int max = 0;
        foreach (var element in GameElements())
        {
            if ((string?)element.Attribute("unique_id") is { } id
                && int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number > max)
                max = number;
        }
        return max + 1;
    }

    /// <summary>
    /// Puts <paramref name="added"/> after <paramref name="anchor"/>. The white space before the anchor (its line end
    /// and indent) goes before the new element too, so that it starts on its own line at the same depth.
    /// </summary>
    private static void InsertAfter(XElement anchor, XElement added)
    {
        if (anchor.PreviousNode is XText indent and not XCData && string.IsNullOrWhiteSpace(indent.Value))
            anchor.AddAfterSelf(new XText(LastLine(indent.Value)), added);
        else
            anchor.AddAfterSelf(added);
    }

    /// <summary>The last line end of white space with what follows it (the indent), or all of it when it has no line end.</summary>
    private static string LastLine(string whiteSpace)
    {
        int at = whiteSpace.LastIndexOf('\n');
        return at < 0 ? whiteSpace : whiteSpace[at..];
    }

    private static int Replace(XElement element, string attribute, string oldValue, string newValue)
    {
        if ((string?)element.Attribute(attribute) != oldValue)
            return 0;
        element.SetAttributeValue(attribute, newValue);
        return 1;
    }

    internal static string Attr(XElement element, string name) => (string?)element.Attribute(name) ?? string.Empty;
}
