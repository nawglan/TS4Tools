// Source: legacy s4pi and s4pe have no counterpart: they show tuning as text and do not read its values. The nearest
// legacy code is legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 5 (0x03B33DDF "TS4 XML
// tuning", shown as plain text). The element names (I, M, C, T, E, L, U, V and the shared nodes g and r of combined
// tuning) are those of the game files of December 2026 (GitHub issue 295, step 1).

namespace TS4Tools.Wrappers;

/// <summary>The kind of a <see cref="TuningNode"/>: the element of the tuning XML that it comes from.</summary>
public enum TuningNodeKind
{
    /// <summary><c>&lt;T&gt;</c>: a value written as text (a number, a name, a key, a text).</summary>
    Text,

    /// <summary><c>&lt;E&gt;</c>: the name of an enum value.</summary>
    Enum,

    /// <summary><c>&lt;L&gt;</c>: a list, a set or a mapping.</summary>
    List,

    /// <summary><c>&lt;U&gt;</c>: a tuple with named members.</summary>
    Tuple,

    /// <summary><c>&lt;V&gt;</c>: a variant (also an optional value), with the name of its option in <c>t</c>.</summary>
    Variant,

    /// <summary>
    /// A reference of combined tuning (<c>&lt;r x=".."/&gt;</c>) to a shared node that the document does not hold. The
    /// game files hold such references only in shared nodes that no instance uses.
    /// </summary>
    MissingReference,
}

/// <summary>
/// One value of a tuning: the tree of a <c>&lt;T&gt;</c>, <c>&lt;E&gt;</c>, <c>&lt;L&gt;</c>, <c>&lt;U&gt;</c> or
/// <c>&lt;V&gt;</c> element. A node of combined tuning can be shared by many trees (the <c>&lt;r&gt;</c> references to
/// the shared nodes), so the tree is a graph without cycles. Do not change it.
/// </summary>
public sealed class TuningNode
{
    private static readonly KeyValuePair<string, TuningNode>[] NoMembers = [];
    private static readonly TuningNode[] NoItems = [];

    private TuningNode(TuningNodeKind kind, string? text, TuningNode[] items, KeyValuePair<string, TuningNode>[] members,
        TuningNode? value)
    {
        _items = items;
        _members = members;
        Kind = kind;
        Text = text;
        Value = value;
    }

    private readonly TuningNode[] _items;
    private readonly KeyValuePair<string, TuningNode>[] _members;

    /// <summary>The id of the shared node that a reference names before the read resolves it; -1 for other nodes.</summary>
    internal int PendingId { get; private init; } = -1;

    internal static TuningNode CreatePending(int id) =>
        new(TuningNodeKind.MissingReference, null, NoItems, NoMembers, null) { PendingId = id };

    internal static TuningNode CreateMissing(string id) =>
        new(TuningNodeKind.MissingReference, id, NoItems, NoMembers, null);

    /// <summary>
    /// Puts <paramref name="resolve"/> of each child in place of the child. True when a child was a pending
    /// reference.
    /// </summary>
    internal bool ReplaceChildren(Func<TuningNode, TuningNode> resolve)
    {
        bool changed = false;
        for (int i = 0; i < _items.Length; i++)
        {
            var next = resolve(_items[i]);
            changed |= !ReferenceEquals(next, _items[i]);
            _items[i] = next;
        }

        for (int i = 0; i < _members.Length; i++)
        {
            var next = resolve(_members[i].Value);
            changed |= !ReferenceEquals(next, _members[i].Value);
            _members[i] = new(_members[i].Key, next);
        }

        if (Value is { } value)
        {
            var next = resolve(value);
            changed |= !ReferenceEquals(next, value);
            Value = next;
        }

        return changed;
    }

    /// <summary>The children of the node: items, members and the value of a variant.</summary>
    internal IEnumerable<TuningNode> Children()
    {
        foreach (var item in _items)
            yield return item;
        foreach (var member in _members)
            yield return member.Value;
        if (Value is { } value)
            yield return value;
    }

    internal static TuningNode CreateText(TuningNodeKind kind, string? text) => new(kind, text, NoItems, NoMembers, null);

    internal static TuningNode CreateList(TuningNode[] items) => new(TuningNodeKind.List, null, items, NoMembers, null);

    internal static TuningNode CreateTuple(KeyValuePair<string, TuningNode>[] members) =>
        new(TuningNodeKind.Tuple, null, NoItems, members, null);

    internal static TuningNode CreateVariant(string? option, TuningNode? value) =>
        new(TuningNodeKind.Variant, option, NoItems, NoMembers, value);

    /// <summary>The kind of the element.</summary>
    public TuningNodeKind Kind { get; }

    /// <summary>
    /// <see cref="TuningNodeKind.Text"/> and <see cref="TuningNodeKind.Enum"/>: the text of the element, null for an
    /// empty element (<c>&lt;T/&gt;</c>, which means the default). <see cref="TuningNodeKind.Variant"/>: the name of
    /// the option (<c>t</c>), null when the element has none. <see cref="TuningNodeKind.MissingReference"/>: the id of
    /// the shared node. Null for the other kinds.
    /// </summary>
    public string? Text { get; }

    /// <summary>The items of a <see cref="TuningNodeKind.List"/>, in the order of the XML. Empty for other kinds.</summary>
    public IReadOnlyList<TuningNode> Items => _items;

    /// <summary>
    /// The members of a <see cref="TuningNodeKind.Tuple"/> with their names (<c>n</c>), in the order of the XML.
    /// Empty for other kinds.
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, TuningNode>> Members => _members;

    /// <summary>The value of the option of a <see cref="TuningNodeKind.Variant"/>, null when the XML states none.</summary>
    public TuningNode? Value { get; private set; }

    /// <summary>
    /// Finds the member <paramref name="name"/> of a tuple. When the XML names a member two times, the last one counts,
    /// as the game reads it.
    /// </summary>
    public bool TryGetMember(string name, [NotNullWhen(true)] out TuningNode? member) => TryGet(Members, name, out member);

    internal static bool TryGet(IReadOnlyList<KeyValuePair<string, TuningNode>> members, string name,
        [NotNullWhen(true)] out TuningNode? member)
    {
        for (int i = members.Count - 1; i >= 0; i--)
        {
            if (string.Equals(members[i].Key, name, StringComparison.Ordinal))
            {
                member = members[i].Value;
                return true;
            }
        }

        member = null;
        return false;
    }
}

/// <summary>
/// One tuning instance (<c>&lt;I&gt;</c>) or one class of module tuning (<c>&lt;M&gt;&lt;C&gt;</c>), with the tunables
/// that its XML states.
/// </summary>
public sealed class TuningInstance
{
    internal TuningInstance(string name, string? instanceType, string? className, ulong? instanceId, bool isModuleClass,
        KeyValuePair<string, TuningNode>[] members)
    {
        Name = name;
        InstanceType = instanceType;
        ClassName = className;
        InstanceId = instanceId;
        IsModuleClass = isModuleClass;
        Members = members;
    }

    internal static TuningInstance EmptyModuleClass(string name) =>
        new(name, null, name[(name.LastIndexOf('.') + 1)..], null, isModuleClass: true, []);

    /// <summary>
    /// The name: <c>n</c> of an instance, or <c>module.Class</c> (with the names of the outer classes) for a class of
    /// module tuning. A SimData table of the same tuning has this name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// The instance type of an instance (<c>i</c>, for example <c>buff</c>), which is the name of its instance manager.
    /// Null for a module class, and when the XML has none.
    /// </summary>
    public string? InstanceType { get; }

    /// <summary>The class of an instance (<c>c</c>), or the name of a module class. Null when the XML has none.</summary>
    public string? ClassName { get; }

    /// <summary>The instance ID (<c>s</c>), null when the XML has none or it is not a number.</summary>
    public ulong? InstanceId { get; }

    /// <summary>True for a class of module tuning (<c>&lt;M&gt;&lt;C&gt;</c>).</summary>
    public bool IsModuleClass { get; }

    /// <summary>The tunables that the XML states, with their names, in the order of the XML.</summary>
    public IReadOnlyList<KeyValuePair<string, TuningNode>> Members { get; }

    /// <summary>Finds a tunable by name; the last one counts when the XML names it two times.</summary>
    public bool TryGetMember(string name, [NotNullWhen(true)] out TuningNode? member) =>
        TuningNode.TryGet(Members, name, out member);
}

/// <summary>The instances and module classes of combined tuning (<see cref="TuningXml.ReadCombined"/>).</summary>
public sealed class CombinedTuningInstances
{
    internal CombinedTuningInstances(Dictionary<ulong, IReadOnlyList<TuningInstance>> instances, Dictionary<string, TuningInstance> moduleClasses,
        HashSet<string> moduleNames, int elements)
    {
        ModuleNames = moduleNames;
        Instances = instances;
        ModuleClasses = moduleClasses;
        Elements = elements;
    }

    /// <summary>
    /// The instances by instance ID, in the order of the XML. Instances of different instance types can have one ID
    /// (the game has 15 instances named <c>default</c>), and the group of a SimData tells them apart.
    /// </summary>
    public IReadOnlyDictionary<ulong, IReadOnlyList<TuningInstance>> Instances { get; }

    /// <summary>The module classes by <see cref="TuningInstance.Name"/> (<c>module.Class</c>).</summary>
    public IReadOnlyDictionary<string, TuningInstance> ModuleClasses { get; }

    /// <summary>The number of elements that the read kept as nodes (the shared nodes and the instances it read).</summary>
    public int Elements { get; }

    /// <summary>The names of the modules (<c>&lt;M n=".."&gt;</c>), also of those that state no class.</summary>
    public IReadOnlySet<string> ModuleNames { get; }
}

/// <summary>A tuning file read by <see cref="TuningXml.Read"/>.</summary>
public sealed class TuningDocument
{
    internal TuningDocument(string? moduleName, IReadOnlyList<TuningInstance> instances)
    {
        ModuleName = moduleName;
        Instances = instances;
    }

    /// <summary>The name of the module of a root <c>&lt;M&gt;</c>; null for a root <c>&lt;I&gt;</c>.</summary>
    public string? ModuleName { get; }

    /// <summary>The instance of a root <c>&lt;I&gt;</c>, or the classes of a root <c>&lt;M&gt;</c> (none when it states none).</summary>
    public IReadOnlyList<TuningInstance> Instances { get; }
}

/// <summary>
/// Reads tuning XML: a tuning file (root <c>&lt;I&gt;</c> or <c>&lt;M&gt;</c>) and combined tuning
/// (<c>&lt;combined&gt;</c>, type 0x62E94D38), into <see cref="TuningInstance"/> trees.
/// </summary>
/// <remarks>
/// <para>Combined tuning keeps nodes that many instances share in <c>&lt;g&gt;</c> (each with an id <c>x</c>) and
/// refers to them with <c>&lt;r n=".." x=".."/&gt;</c>. A node inside a shared node can have an id too. The read puts
/// the shared node in place of each reference, so a tree is the same as the tree of a tuning file. A reference in
/// <c>&lt;g&gt;</c> can name a node that comes later (the game files have such references). A cycle of references
/// stops the read. A reference to a node that the document does not hold becomes a
/// <see cref="TuningNodeKind.MissingReference"/> node: the full builds of the packs hold such references in shared
/// nodes that no instance uses.</para>
/// <para>Limits: an element deeper than <see cref="MaxDepth"/>, more than <see cref="MaxElements"/> elements, a DTD, or
/// a tuning file larger than <see cref="MaxTuningFileSize"/> stops the read with a
/// <see cref="ResourceFormatException"/>.</para>
/// </remarks>
public static class TuningXml
{
    /// <summary>The deepest element that the read takes. The deepest element of the game files is at depth 33.</summary>
    public const int MaxDepth = 256;

    /// <summary>The most elements that one read keeps as nodes.</summary>
    public const int MaxElements = 16_000_000;

    /// <summary>The largest tuning file that <see cref="Read"/> takes, in bytes.</summary>
    public const int MaxTuningFileSize = 32 * 1024 * 1024;

    private static XmlReaderSettings Settings(long maxCharacters) => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
        MaxCharactersInDocument = maxCharacters,
    };

    /// <summary>
    /// True when the data starts like a tuning file: XML in UTF-8 or UTF-16 whose first element is <c>&lt;I</c> or
    /// <c>&lt;M</c>. It reads the text before that element and one character after its name, and it does not check
    /// the rest. A comment ends at <c>--&gt;</c> and a declaration at <c>?&gt;</c>, so a <c>&gt;</c> inside one of
    /// them does not end it.
    /// </summary>
    /// <remarks>
    /// <para>The encoding. UTF-16 is found by its byte order mark (<c>FF FE</c> or <c>FE FF</c>), or with no mark by
    /// a zero byte in the first two bytes (<c>3C 00</c> or <c>00 3C</c> for a first character <c>&lt;</c>), as the
    /// parser of the game finds it. Every other data is read as UTF-8. The text
    /// before the first element of XML is ASCII, so an encoding that keeps ASCII (one that the XML declaration
    /// names, for example ISO-8859-1) is read in the same way. The test is on bytes: it makes no text.</para>
    /// <para>The length. The test has no limit of its own: a comment before the first element can have any length.
    /// Its cost grows with the length of the data and no faster: each search goes on where the search before it
    /// ended. <see cref="SimDataCheckInput.CanBeTuning"/> gives it at most <see cref="MaxTuningFileSize"/>
    /// bytes.</para>
    /// <para>Why these rules. The scripts of the game read a tuning file with <c>ElementTree.parse</c> on the bytes
    /// of the resource (<c>sims4/tuning/serialization.py</c>, <c>ETreeTuningLoader.feed</c>, with the bytes from
    /// <c>sims4.resources.ResourceLoader.cook</c>). Its parser is expat 2.2.4 (<c>pyexpat_x64.pyd</c> of the game
    /// install), which reads UTF-8 and UTF-16, with or without a mark, and has no limit for the text before the
    /// first element. Until GitHub issue 372 this test read UTF-8 only and the first 4 KiB only, so the SimData
    /// check left out a tuning that this parser reads. A test in the game showed that the game loads a tuning in
    /// UTF-16 whose declaration names UTF-16, and does not load one whose declaration names UTF-8 (DECISIONS.md
    /// D-0019).</para>
    /// <para>Where it differs from <see cref="Read"/> and from the parser of the game. The test does not read the
    /// XML declaration. So it gives true for UTF-16 data whose declaration names another encoding (an editor that
    /// saves a tuning as UTF-16 keeps <c>encoding="utf-8"</c>): the parser of the game refuses such data, and
    /// <see cref="Read"/> refuses it with an error that says so. It gives false for UTF-32, which <see cref="Read"/>
    /// reads in most of its forms and the parser of the game does not. Data with a document type
    /// declaration that holds a <c>&gt;</c> gives false: <see cref="Read"/> refuses every document type
    /// declaration, and the parser of the game reads one. It gives true for data in UTF-8 whose declaration names
    /// another encoding: the XML reader and the parser of the game each decide by that name, and not always in the
    /// same way. So false is no proof that <see cref="Read"/> refuses the data, and true is no proof that it reads
    /// it. This list holds the known cases.</para>
    /// </remarks>
    public static bool LooksLikeTuning(ReadOnlySpan<byte> data)
    {
        data = SkipMark(data, out int width, out int low);

        // A byte at the end that is half a UTF-16 character is no character.
        int end = data.Length - (data.Length % width);
        int i = 0;
        while (i < end)
        {
            while (i < end && IsXmlSpace(CharAt(data, i, width, low)))
                i += width;
            if (i + width >= end || CharAt(data, i, width, low) != '<')
                return false;
            int next = CharAt(data, i + width, width, low);
            if (next is '?' or '!')
            {
                // A declaration or a comment: skip to its end. The end of a comment is "-->" and that of a declaration
                // or a processing instruction is "?>": a '>' inside one of them (<!-- 4 -> 5 -->) is not its end.
                bool comment = next == '!' && i + (4 * width) <= end && CharAt(data, i + (2 * width), width, low) == '-'
                    && CharAt(data, i + (3 * width), width, low) == '-';
                ReadOnlySpan<byte> terminator = comment ? "-->"u8 : next == '?' ? "?>"u8 : ">"u8;
                // The search starts after the two characters that were read ("<?", "<!"), and for a comment after
                // all four ("<!--"): the end of "<!-->" or "<?>" is not in its own start.
                int close = IndexOfText(data[..end], i + ((comment ? 4 : 2) * width), terminator, width, low);
                if (close < 0)
                    return false;
                i = close + (terminator.Length * width);
                continue;
            }

            return next is 'I' or 'M' && i + (2 * width) < end
                && CharAt(data, i + (2 * width), width, low) is ' ' or '>' or '/' or '\t' or '\r' or '\n';
        }

        return false;
    }

    private static bool IsXmlSpace(int c) => c is ' ' or '\t' or '\r' or '\n';

    /// <summary>
    /// Finds the encoding of XML data as <see cref="LooksLikeTuning"/> does, and gives the data after its byte order
    /// mark. <paramref name="width"/> is the number of bytes of a character (1: UTF-8 or another encoding that keeps
    /// ASCII, 2: UTF-16), and <paramref name="low"/> is the place of the low byte in a UTF-16 character. UTF-16
    /// holds an ASCII character as that byte and a zero byte.
    /// </summary>
    private static ReadOnlySpan<byte> SkipMark(ReadOnlySpan<byte> data, out int width, out int low)
    {
        width = 1;
        low = 0;
        if (data.StartsWith("\uFEFF"u8))
            return data[3..];
        if (data.Length < 2)
            return data;
        if (data[0] == 0xFF && data[1] == 0xFE)
        {
            width = 2;
            return data[2..];
        }

        if (data[0] == 0xFE && data[1] == 0xFF)
        {
            (width, low) = (2, 1);
            return data[2..];
        }

        // No mark: a zero byte in the first two bytes is half of a UTF-16 character, as in the parser of the game
        // (expat 2.2.4, xmltok.c, initScan: a first byte of zero is big-endian, else a second byte of zero is
        // little-endian). UTF-8 text holds no zero byte.
        if (data[0] == 0)
            (width, low) = (2, 1);
        else if (data[1] == 0)
            width = 2;
        return data;
    }

    /// <summary>The most characters of an XML declaration that <see cref="Utf16DeclaredEncoding"/> reads.</summary>
    private const int MaxDeclarationCharacters = 256;

    /// <summary>
    /// The encoding that the XML declaration of UTF-16 data names (<c>&lt;?xml version="1.0" encoding="utf-8"?&gt;</c>
    /// gives <c>utf-8</c>), or null: the data is not UTF-16 by <see cref="SkipMark"/>, it does not start with an XML
    /// declaration, the declaration is longer than <see cref="MaxDeclarationCharacters"/> or names no encoding, or
    /// the name is not a name of an encoding (ASCII letters, digits, <c>.</c>, <c>_</c> and <c>-</c>, at most 40).
    /// </summary>
    /// <remarks>
    /// An editor that saves a tuning as UTF-16 ("Unicode") keeps the declaration of the file, which names UTF-8 in
    /// each tuning that Sims 4 Studio or the game tools wrote. The parser of the game (expat 2.2.4) refuses such data
    /// with "encoding specified in XML declaration is incorrect". The XML reader of .NET refuses it too, with a
    /// message about a character 0x00 that does not name the cause. <see cref="Read"/> uses this method to give the
    /// cause (GitHub issue 372).
    /// </remarks>
    /// <param name="data">The data of the resource.</param>
    /// <param name="bigEndian">True when the data is big-endian UTF-16. It has a meaning only with a result.</param>
    internal static string? Utf16DeclaredEncoding(ReadOnlySpan<byte> data, out bool bigEndian)
    {
        data = SkipMark(data, out int width, out int low);
        bigEndian = low == 1;
        if (width != 2)
            return null;
        Span<char> text = stackalloc char[MaxDeclarationCharacters];
        int count = Math.Min(MaxDeclarationCharacters, data.Length / 2);
        for (int i = 0; i < count; i++)
        {
            int c = CharAt(data, i * 2, 2, low);
            text[i] = c is >= 0 and < 0x80 ? (char)c : '\uFFFD';
        }

        ReadOnlySpan<char> declaration = text[..count];
        if (!declaration.StartsWith("<?xml") || declaration.Length < 6 || !IsXmlSpace(declaration[5]))
            return null;
        int close = declaration.IndexOf("?>");
        if (close < 0)
            return null;
        declaration = declaration[..close];
        // The name of the pseudo-attribute must start after white space: "myencoding" is not "encoding".
        int at = 0;
        while (true)
        {
            int found = declaration[at..].IndexOf("encoding");
            if (found < 0)
                return null;
            at += found;
            if (IsXmlSpace(declaration[at - 1]))
                break;
            at += "encoding".Length;
        }

        var rest = declaration[(at + "encoding".Length)..].TrimStart(" \t\r\n");
        if (rest.IsEmpty || rest[0] != '=')
            return null;
        rest = rest[1..].TrimStart(" \t\r\n");
        if (rest.IsEmpty || rest[0] is not ('"' or '\''))
            return null;
        int end = rest[1..].IndexOf(rest[0]);
        if (end is < 1 or > 40)
            return null;
        var name = rest.Slice(1, end);
        foreach (char c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-'))
                return null;
        }

        return name.ToString();
    }

    /// <summary>
    /// The character at byte <paramref name="i"/> of text with <paramref name="width"/> bytes for each character
    /// (1: UTF-8, 2: UTF-16 with its low byte at <paramref name="low"/>), when it is ASCII. -1 for a UTF-16
    /// character that is not ASCII. A byte of UTF-8 above 0x7F is given as it is: the caller compares with ASCII only.
    /// </summary>
    private static int CharAt(ReadOnlySpan<byte> data, int i, int width, int low) =>
        width == 1 ? data[i] : data[i + 1 - low] == 0 ? data[i + low] : -1;

    /// <summary>
    /// The byte index of the first place at or after <paramref name="from"/> where the ASCII text
    /// <paramref name="text"/> stands in <paramref name="data"/>, or -1. For UTF-16 a place counts only at the start
    /// of a character: the bytes of two other characters can hold the same bytes one byte off.
    /// </summary>
    private static int IndexOfText(ReadOnlySpan<byte> data, int from, ReadOnlySpan<byte> text, int width, int low)
    {
        if (width == 1)
        {
            int found = from <= data.Length ? data[from..].IndexOf(text) : -1;
            return found < 0 ? -1 : from + found;
        }

        // One search for the bytes of the whole text. A place between the starts of two characters is skipped by
        // one byte: the search goes on at the next start of a character.
        Span<byte> encoded = stackalloc byte[text.Length * 2];
        encoded.Clear();
        for (int k = 0; k < text.Length; k++)
            encoded[(k * 2) + low] = text[k];
        while (from <= data.Length)
        {
            int found = data[from..].IndexOf(encoded);
            if (found < 0)
                return -1;
            from += found;
            if ((from & 1) == 0)
                return from;
            from++;
        }

        return -1;
    }

    /// <summary>
    /// Reads a tuning file: one instance for a root <c>&lt;I&gt;</c>, one for each class (also nested ones) for a root
    /// <c>&lt;M&gt;</c>.
    /// </summary>
    /// <param name="xml">
    /// The XML text, in the encoding that its byte order mark or declaration names. For UTF-16 the byte order mark,
    /// or with no mark a zero byte in the first two bytes, gives the encoding, and a declaration must agree: it names
    /// <c>utf-16</c>, or <c>utf-16le</c> or <c>utf-16be</c> for that byte order, or no encoding.
    /// </param>
    /// <exception cref="ResourceFormatException">
    /// The data is not well-formed XML, its root is not <c>&lt;I&gt;</c> or <c>&lt;M&gt;</c>, it holds an element that
    /// tuning does not have, or it passes a limit: the message names the line when the XML reader gives one. Or
    /// the data is UTF-16 and its XML declaration names another encoding: the parser of the
    /// game refuses such data, and the message says what to change.
    /// </exception>
    public static TuningDocument Read(ReadOnlyMemory<byte> xml)
    {
        if (xml.Length > MaxTuningFileSize)
            throw new ResourceFormatException($"The tuning file has {xml.Length} bytes, more than the limit of {MaxTuningFileSize}.");
        // UTF-16 data with a declaration that names another encoding. The parser of the game refuses it. The XML
        // reader refuses it for most names (utf-8, for example) with a message that does not name the cause, and it
        // reads it for a few names (ucs-2 and ucs-4, for example). The test is made before the read, so that the
        // result does not depend on what the XML reader does with such data.
        // The parser of the game takes the names UTF-16 and, for the byte order of the data, UTF-16LE or UTF-16BE.
        if (Utf16DeclaredEncoding(xml.Span, out bool bigEndian) is { } declared
            && !declared.Equals("utf-16", StringComparison.OrdinalIgnoreCase)
            && !declared.Equals(bigEndian ? "utf-16be" : "utf-16le", StringComparison.OrdinalIgnoreCase))
        {
            throw new ResourceFormatException(
                $"The tuning is in UTF-16, and its XML declaration names the encoding {declared}. The game does not read such a file. Change the declaration to encoding=\"utf-16\", or save the file as UTF-8.");
        }

        // UTF-16 with no byte order mark that starts with white space. The parser of the game reads it, and the XML
        // reader finds UTF-16 with no mark only by a first character '<'. So the reader gets the data after the
        // mark of its byte order. Planned difference from the XML reader of .NET, to read what the game reads.
        var unmarked = SkipMark(xml.Span, out int width, out int low);
        if (width == 2 && unmarked.Length == xml.Length && IsXmlSpace(CharAt(unmarked, 0, 2, low)))
        {
            byte[] marked = new byte[xml.Length + 2];
            (marked[0], marked[1]) = low == 1 ? ((byte)0xFE, (byte)0xFF) : ((byte)0xFF, (byte)0xFE);
            xml.CopyTo(marked.AsMemory(2));
            xml = marked;
        }

        var bytes = MemoryMarshal.TryGetArray(xml, out var segment) ? segment : new ArraySegment<byte>(xml.ToArray());
        using var stream = new MemoryStream(bytes.Array!, bytes.Offset, bytes.Count, writable: false);
        var result = new List<TuningInstance>();
        string? moduleName = null;
        try
        {
            // The reader is made inside the try: XmlReader.Create reads the first bytes to find the encoding, and it
            // throws an XmlException for some of them (an encoding that the system does not have, a byte that is not
            // valid after a byte order mark).
            using var reader = XmlReader.Create(stream, Settings(MaxTuningFileSize * 4L));
            var builder = new Builder(reader, null);
            reader.MoveToContent();
            switch (reader.LocalName)
            {
                case "I" when reader.NodeType == XmlNodeType.Element:
                    result.Add(builder.Instance(reader.GetAttribute("i")));
                    break;
                case "M" when reader.NodeType == XmlNodeType.Element:
                    moduleName = reader.GetAttribute("n") ?? string.Empty;
                    builder.Module(result.Add);
                    break;
                default:
                    throw builder.Error($"The root element <{Cut(reader.LocalName)}> is not <I> or <M>.");
            }

            // The rest of the document must be well-formed too.
            while (reader.Read())
            {
            }
        }
        catch (XmlException ex)
        {
            throw new ResourceFormatException($"The tuning is not valid XML. {Cut(ex.Message, 512)}", ex);
        }

        return new TuningDocument(moduleName, result);
    }

    /// <summary>
    /// Reads combined tuning: the shared nodes, the instances (all, or those of <paramref name="instances"/>) and all
    /// module classes.
    /// </summary>
    /// <param name="resource">The combined tuning resource, in the text form or the binary DATA form.</param>
    /// <param name="instances">The instance IDs to read, or null for all. A smaller set keeps fewer nodes in memory.</param>
    /// <exception cref="ResourceFormatException">
    /// The resource does not decode (<see cref="CombinedTuningResource.WriteXml"/>), the XML is not combined tuning, a
    /// reference names no shared node before it, or the XML passes a limit.
    /// </exception>
    public static CombinedTuningInstances ReadCombined(CombinedTuningResource resource, IReadOnlySet<ulong>? instances = null)
    {
        ArgumentNullException.ThrowIfNull(resource);
        if (resource.IsEmpty)
            return new CombinedTuningInstances([], [], [], 0);

        // The XML of the DATA form has at most MaxXmlChars characters. It goes to UTF-8 bytes in memory, which take
        // half the room of the text.
        using var buffer = new MemoryStream();
        using (var writer = new StreamWriter(buffer, new UTF8Encoding(false), 1 << 16, leaveOpen: true))
            resource.WriteXml(writer);
        buffer.Position = 0;
        using var reader = XmlReader.Create(buffer, Settings(CombinedTuningResource.MaxXmlChars * 4));
        var shared = new Dictionary<int, TuningNode>();
        var builder = new Builder(reader, shared);
        var byId = new Dictionary<ulong, IReadOnlyList<TuningInstance>>();
        var modules = new Dictionary<string, TuningInstance>(StringComparer.Ordinal);
        var moduleNames = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            reader.MoveToContent();
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "combined")
                throw builder.Error($"The root element <{Cut(reader.LocalName)}> is not <combined>.");
            if (!reader.IsEmptyElement)
            {
                reader.Read();
                while (reader.NodeType != XmlNodeType.EndElement && !reader.EOF)
                {
                    if (reader.NodeType != XmlNodeType.Element)
                    {
                        reader.Read();
                        continue;
                    }

                    switch (reader.LocalName)
                    {
                        case "g":
                            builder.Shared();
                            break;
                        case "R":
                            ReadGroup(reader, builder, instances, byId, modules, moduleNames);
                            break;
                        default:
                            throw builder.Error($"The element <{Cut(reader.LocalName)}> cannot be in <combined>.");
                    }
                }
            }

            while (reader.Read())
            {
            }
        }
        catch (XmlException ex)
        {
            throw new ResourceFormatException($"The combined tuning is not valid XML. {Cut(ex.Message, 512)}", ex);
        }

        return new CombinedTuningInstances(byId, modules, moduleNames, builder.Elements);
    }

    private static void ReadGroup(XmlReader reader, Builder builder, IReadOnlySet<ulong>? wanted,
        Dictionary<ulong, IReadOnlyList<TuningInstance>> byId, Dictionary<string, TuningInstance> modules,
        HashSet<string> moduleNames)
    {
        string? manager = reader.GetAttribute("n");
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return;
        }

        reader.Read();
        while (reader.NodeType != XmlNodeType.EndElement && !reader.EOF)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            if (reader.LocalName == "I")
            {
                ulong? id = ParseId(reader.GetAttribute("s"));
                if (wanted is not null && (id is not { } value || !wanted.Contains(value)))
                {
                    reader.Skip();
                    continue;
                }

                var instance = builder.Instance(reader.GetAttribute("i") ?? manager);
                if (instance.InstanceId is { } key)
                {
                    if (!byId.TryGetValue(key, out var list))
                        byId.Add(key, list = new List<TuningInstance>(1));
                    ((List<TuningInstance>)list).Add(instance);
                }
            }
            else if (reader.LocalName == "M")
            {
                moduleNames.Add(reader.GetAttribute("n") ?? string.Empty);
                builder.Module(c => modules[c.Name] = c);
            }
            else
            {
                throw builder.Error($"The element <{Cut(reader.LocalName)}> cannot be in <R>.");
            }
        }

        reader.Read();
    }

    private static ulong? ParseId(string? text) =>
        ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) ? id : null;

    internal static string Cut(string text, int length = 64) => text.Length <= length ? text : text[..length] + "...";

    /// <summary>Builds the nodes of one document, with the reader on an element.</summary>
    private sealed class Builder(XmlReader reader, Dictionary<int, TuningNode>? shared)
    {
        private readonly IXmlLineInfo? _lines = reader as IXmlLineInfo;

        // The same member names come back many times: one string for each name keeps the trees smaller.
        private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);

        // The shared nodes of combined tuning that are classes (<C x="..">): a module refers to them with <r n="Class">.
        private readonly HashSet<TuningNode> _classNodes = new(ReferenceEqualityComparer.Instance);

        private bool _inShared;

        // The nodes of <g> that hold a reference that is not resolved yet.
        private readonly List<TuningNode> _pendingParents = [];

        public int Elements { get; private set; }

        public ResourceFormatException Error(string message) =>
            new(_lines is { } l && l.HasLineInfo() ? $"{message} (line {l.LineNumber})" : message);

        private string Name(string? text)
        {
            if (text is null)
                return string.Empty;
            if (_names.TryGetValue(text, out var known))
                return known;
            if (_names.Count < 1_000_000)
                _names[text] = text;
            return text;
        }

        private void Count()
        {
            if (++Elements > MaxElements)
                throw Error($"The tuning has more than {MaxElements} elements.");
            if (reader.Depth > MaxDepth)
                throw Error($"The tuning is nested more than {MaxDepth} elements deep.");
        }

        /// <summary>Reads an <c>&lt;I&gt;</c> element and moves past it.</summary>
        public TuningInstance Instance(string? instanceType)
        {
            Count();
            string name = reader.GetAttribute("n") ?? string.Empty;
            string? className = reader.GetAttribute("c");
            ulong? id = ParseId(reader.GetAttribute("s"));
            var members = Members(skipClasses: false, onClass: null);
            return new TuningInstance(name, instanceType, className, id, isModuleClass: false, members);
        }

        /// <summary>Reads an <c>&lt;M&gt;</c> element with its classes and moves past it.</summary>
        public void Module(Action<TuningInstance> add)
        {
            Count();
            string module = reader.GetAttribute("n") ?? string.Empty;
            if (reader.IsEmptyElement)
            {
                reader.Read();
                return;
            }

            reader.Read();
            while (reader.NodeType != XmlNodeType.EndElement && !reader.EOF)
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    reader.Read();
                    continue;
                }

                if (reader.LocalName == "C")
                    Class(module, add);
                else if (!SharedClass(module, add))
                    Node(); // Module tuning can hold tunables of the module itself; no SimData table names them.
            }

            reader.Read();
        }

        private void Class(string prefix, Action<TuningInstance> add)
        {
            Count();
            string className = reader.GetAttribute("n") ?? string.Empty;
            string name = prefix + "." + className;
            var nested = new List<TuningInstance>();
            var members = Members(skipClasses: true, onClass: () => Class(name, nested.Add), name, nested.Add);
            add(new TuningInstance(name, null, className, null, isModuleClass: true, members));
            foreach (var inner in nested)
                add(inner);
        }

        /// <summary>Reads the children of the current element as named members, and moves past the element.</summary>
        private KeyValuePair<string, TuningNode>[] Members(bool skipClasses, Action? onClass, string? prefix = null,
            Action<TuningInstance>? addClass = null)
        {
            if (reader.IsEmptyElement)
            {
                reader.Read();
                return [];
            }

            var members = new List<KeyValuePair<string, TuningNode>>();
            reader.Read();
            while (reader.NodeType != XmlNodeType.EndElement && !reader.EOF)
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    reader.Read();
                    continue;
                }

                if (skipClasses && reader.LocalName == "C")
                {
                    onClass!();
                    continue;
                }

                if (skipClasses && SharedClass(prefix!, addClass!))
                    continue;

                string name = Name(reader.GetAttribute("n"));
                members.Add(new(name, Node()));
            }

            reader.Read();
            return [.. members];
        }

        /// <summary>
        /// For a reference (<c>&lt;r n="Class" x=".."/&gt;</c>) to a shared class: adds the class and moves past the
        /// reference. False, without a move, for any other element.
        /// </summary>
        private bool SharedClass(string prefix, Action<TuningInstance> add)
        {
            if (shared is null || reader.LocalName != "r")
                return false;
            string? x = reader.GetAttribute("x");
            if (!int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out int id)
                || !shared.TryGetValue(id, out var target) || !_classNodes.Contains(target))
            {
                return false;
            }

            Count();
            string className = reader.GetAttribute("n") ?? string.Empty;
            reader.Skip();
            add(new TuningInstance(prefix + "." + className, null, className, null, isModuleClass: true,
                [.. target.Members]));
            return true;
        }

        /// <summary>Reads the <c>&lt;g&gt;</c> element of combined tuning and moves past it.</summary>
        public void Shared()
        {
            Count();
            if (reader.IsEmptyElement)
            {
                reader.Read();
                return;
            }

            _inShared = true;
            reader.Read();
            while (reader.NodeType != XmlNodeType.EndElement && !reader.EOF)
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    reader.Read();
                    continue;
                }

                if (reader.GetAttribute("x") is null)
                    throw Error("A shared node has no id.");
                Node();
            }

            _inShared = false;
            reader.Read();
            ResolvePending();
        }

        /// <summary>
        /// Puts the shared node in place of each reference in <c>&lt;g&gt;</c> that named a node later in the XML (the
        /// game files have such references), or a <see cref="TuningNodeKind.MissingReference"/> node when the document
        /// does not hold it. Then makes sure that no shared node holds itself: a cycle stops the read.
        /// </summary>
        private void ResolvePending()
        {
            if (_pendingParents.Count == 0)
                return;
            TuningNode Resolve(TuningNode node) =>
                node.PendingId < 0 ? node
                : shared!.TryGetValue(node.PendingId, out var target) ? target
                : TuningNode.CreateMissing(node.PendingId.ToString(CultureInfo.InvariantCulture));
            foreach (var parent in _pendingParents)
                parent.ReplaceChildren(Resolve);

            // A cycle can only go through a reference that was resolved here. Depth-first search without recursion:
            // 1 on the path, 2 done.
            var state = new Dictionary<TuningNode, byte>(ReferenceEqualityComparer.Instance);
            var stack = new Stack<(TuningNode Node, IEnumerator<TuningNode> Children)>();
            foreach (var start in _pendingParents)
            {
                if (state.ContainsKey(start))
                    continue;
                state[start] = 1;
                stack.Push((start, start.Children().GetEnumerator()));
                while (stack.Count > 0)
                {
                    var (node, children) = stack.Peek();
                    if (!children.MoveNext())
                    {
                        state[node] = 2;
                        stack.Pop();
                        continue;
                    }

                    var child = children.Current;
                    if (!state.TryGetValue(child, out byte known))
                    {
                        state[child] = 1;
                        stack.Push((child, child.Children().GetEnumerator()));
                    }
                    else if (known == 1)
                    {
                        throw Error("The shared nodes of the combined tuning refer to each other in a cycle.");
                    }
                }
            }

            _pendingParents.Clear();
        }

        /// <summary>Keeps a node of <c>&lt;g&gt;</c> under its id. A node inside another shared node can have an id too.</summary>
        private void Keep(string? x, TuningNode node)
        {
            if (x is null)
                return;
            if (!int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out int id))
                throw Error($"A shared node has the id '{Cut(x)}', which is not a number.");
            if (!shared!.TryAdd(id, node))
                throw Error($"Two shared nodes have the id {id}.");
        }

        /// <summary>Reads one value element and moves past it.</summary>
        private TuningNode Node()
        {
            Count();
            if (!_inShared || reader.LocalName == "r")
                return Value();
            string? x = reader.GetAttribute("x");
            var node = Value();
            Keep(x, node);
            return node;
        }

        /// <summary>Records a node of <c>&lt;g&gt;</c> with a reference among its children that is not resolved yet.</summary>
        private TuningNode Track(TuningNode node)
        {
            if (_inShared && node.Children().Any(c => c.PendingId >= 0))
                _pendingParents.Add(node);
            return node;
        }

        private TuningNode Value()
        {
            switch (reader.LocalName)
            {
                case "T":
                case "E":
                {
                    var kind = reader.LocalName == "T" ? TuningNodeKind.Text : TuningNodeKind.Enum;
                    if (reader.IsEmptyElement)
                    {
                        reader.Read();
                        return TuningNode.CreateText(kind, null);
                    }

                    // ReadElementContentAsString refuses a child element, and a comment is ignored.
                    string text = reader.ReadElementContentAsString();
                    return TuningNode.CreateText(kind, text.Length == 0 ? null : text);
                }

                case "L":
                {
                    var items = new List<TuningNode>();
                    ForChildren(() => items.Add(Node()));
                    return Track(TuningNode.CreateList([.. items]));
                }

                case "U":
                case "C" when shared is not null:
                {
                    // A shared class of combined tuning (<C x="..">) holds named members, as a tuple does.
                    bool isClass = reader.LocalName == "C";
                    var members = new List<KeyValuePair<string, TuningNode>>();
                    ForChildren(() =>
                    {
                        string name = Name(reader.GetAttribute("n"));
                        members.Add(new(name, Node()));
                    });
                    var tuple = Track(TuningNode.CreateTuple([.. members]));
                    if (isClass)
                        _classNodes.Add(tuple);
                    return tuple;
                }

                case "V":
                {
                    string? option = reader.GetAttribute("t");
                    TuningNode? value = null;
                    ForChildren(() =>
                    {
                        var child = Node();
                        value ??= child;
                    });
                    return Track(TuningNode.CreateVariant(option, value));
                }

                case "r" when shared is not null:
                {
                    string? x = reader.GetAttribute("x");
                    if (!int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out int id))
                        throw Error($"The reference to the shared node '{Cut(x ?? string.Empty)}' has an id that is not a number.");
                    reader.Skip();
                    if (shared.TryGetValue(id, out var target))
                        return target;
                    // In <g>, a reference can name a node that comes later; the read resolves it at the end of <g>.
                    return _inShared ? TuningNode.CreatePending(id) : TuningNode.CreateMissing(x!);
                }

                default:
                    throw Error($"The element <{Cut(reader.LocalName)}> is not a tuning value.");
            }
        }

        private void ForChildren(Action child)
        {
            if (reader.IsEmptyElement)
            {
                reader.Read();
                return;
            }

            reader.Read();
            while (reader.NodeType != XmlNodeType.EndElement && !reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.Element)
                    child();
                else
                    reader.Read();
            }

            reader.Read();
        }
    }
}
