// Source: legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 48-72 (the DATA header: magic,
//   version, table position and count, structure position and count), lines 211-236 (a structure and its field table)
//   and lines 416-427 (a field); Util.cs line 12 (the null offset 0x80000000). Offsets are relative to their own position.
// Legacy has no counterpart for the content. Legacy reads the DATA container of SimData and shows a state machine as
// text (TextResources.txt line 4). The game stores most state machines as a DATA container with the structures
// PackedXmlDocument, PackedXmlNode and PackedXmlAttribute. That layout comes from game data: all binary state machines
// of the game have exactly these three structures. The packages of the game install (December 2026) hold 17,022 copies
// of binary state machines, 6,168 distinct documents; the measurements below count every copy.

namespace TS4Tools.Wrappers;

/// <summary>
/// Reads the packed XML form of a resource: an XML tree stored in the DATA container that SimData uses.
/// </summary>
/// <remarks>
/// <para>
/// The container has one row of <c>PackedXmlDocument</c> (<c>first_element</c>, <c>top_element</c>,
/// <c>element_count</c>, <c>string_table</c>), rows of <c>PackedXmlNode</c> (<c>text</c>, <c>attrs</c>,
/// <c>children</c>) and rows of <c>PackedXmlAttribute</c> (<c>name</c>, <c>value</c>). <c>text</c>, <c>name</c> and
/// <c>value</c> are indexes into the string table. <c>attrs</c> and <c>children</c> point to a list of pointers that
/// ends with a null offset. A node row before <c>first_element</c> is a text node, and its <c>text</c> is the text.
/// A node row from <c>first_element</c> on is an element, and its <c>text</c> is the element name.
/// </para>
/// <para>
/// Equal subtrees, attribute lists and attributes are stored once and shared. The reader gives each use its own
/// copy, so the result is a normal tree.
/// </para>
/// </remarks>
public static class PackedXml
{
    /// <summary>The most nodes that <see cref="Decode"/> gives. Shared subtrees count once per use.</summary>
    public const int MaxNodes = 4_000_000;

    private const uint NullOffset = 0x80000000;
    private const int TableInfoSize = 28;
    private const int SchemaSize = 24;
    private const int ColumnSize = 20;

    /// <summary>True when the data starts with the magic of a DATA container.</summary>
    public static bool HasDataMagic(ReadOnlySpan<byte> data) => data.Length >= 4 && data[..4].SequenceEqual("DATA"u8);

    /// <summary>Decodes the document to its root element.</summary>
    /// <exception cref="ResourceFormatException">
    /// The data is not a DATA container with a packed XML document, an offset or a count points outside the data, a
    /// name is not a valid XML name, or the tree is deeper than <see cref="StyledXml.MaxDepth"/> or larger than
    /// <see cref="MaxNodes"/>. Also when the decoded strings hold more characters in all than the data has bytes, when
    /// the XML text of the tree would be longer than the output limit (64 characters for each byte of data plus
    /// 16 Mi characters, at most 64 Mi characters), when a known structure is there twice or has more than
    /// <see cref="MaxFields"/> fields, or when an element has more than <see cref="MaxAttributes"/> attributes or one
    /// attribute twice.
    /// </exception>
    public static XElement Decode(ReadOnlyMemory<byte> data) => new Reader(data, rootOnly: false).ReadDocument();

    /// <summary>
    /// Decodes the root element with its attributes and without its children: enough to read the name of a state
    /// machine (ResourceNameReader) without the cost of its whole tree. The strings of the string table are decoded
    /// only when the root uses them, so a large document allocates only the strings of the root. Internal: an element
    /// whose children are missing is no document for other callers.
    /// </summary>
    /// <exception cref="ResourceFormatException">See <see cref="Decode"/>, for the parts of the data that it reads.</exception>
    /// <remarks>
    /// The strings that the root uses may have at most <see cref="MaxRootCharacters"/> characters in all, so that a
    /// crafted root cannot make a small resource allocate much memory. The name of a state machine is far shorter.
    /// </remarks>
    internal static XElement DecodeRoot(ReadOnlyMemory<byte> data) => new Reader(data, rootOnly: true).ReadDocument();

    /// <summary>The most characters of strings that <see cref="DecodeRoot"/> decodes for the root.</summary>
    internal const int MaxRootCharacters = 64 * 1024;

    /// <summary>
    /// The most characters of strings that one decode of a document of <paramref name="dataLength"/> bytes decodes:
    /// the data length. Each string counts with its end byte. The strings of a valid document lie in the data and do
    /// not overlap. Of the binary state machines of the game install, the largest total was 0.49 characters for each
    /// byte of data.
    /// </summary>
    internal static long MaxDecodedCharacters(int dataLength) => dataLength;

    /// <summary>
    /// The most fields that one of the known structures may have. The structures of the game have 2 to 4 fields
    /// (all 17,022 copies in the game install, see the file header, each with 3 structures).
    /// </summary>
    internal const int MaxFields = 64;

    /// <summary>
    /// The most characters that the tree of a document of <paramref name="dataLength"/> bytes may give as text (counted
    /// by Charge in <see cref="Reader"/>). The tree can use one string at many nodes, so a small document could give a
    /// very large tree and text; the strings budget counts each string once. Real documents share parts of the tree a
    /// lot, so the floor is large: of the 17,022 copies of binary state machines in the game install, the largest
    /// gives 1,385,951 characters (the floor is 12 times that), the largest ratio is 68.9 characters for each byte (a
    /// document of 9,586 bytes, which the floor covers), and of the documents over 64 KiB the largest ratio is 5.9
    /// (<see cref="OutputPerByte"/> is 10 times that). The text of DecodeToText is never longer than the count. A flat
    /// cap of <see cref="OutputCap"/> holds for large data: at 64 characters for each byte, a document of 4 MiB could
    /// give a text of about 1.4 GB in memory, and one of 64 MiB a text that a StringBuilder cannot hold.
    /// </summary>
    internal static long MaxOutputCharacters(int dataLength) =>
        Math.Min(OutputPerByte * (long)dataLength + OutputFloor, OutputCap);

    /// <summary>Characters of output allowed for each byte of data.</summary>
    internal const long OutputPerByte = 64;

    /// <summary>Characters of output allowed for any document, on top of <see cref="OutputPerByte"/>.</summary>
    internal const long OutputFloor = 16 * 1024 * 1024;

    /// <summary>The most characters of output for any document: 46 times the largest output of the game.</summary>
    internal const long OutputCap = 64 * 1024 * 1024;

    /// <summary>
    /// The most attributes that one element may have. An element of the game has at most 18 attributes. XElement
    /// looks for a duplicate name at each added attribute, so the work for one element grows with the square of its
    /// attributes; many elements can share one attribute list, and 12,000 names on 340 elements kept a decode busy for
    /// 51 seconds. With this limit, the work is at most <see cref="MaxNodes"/> times half the limit comparisons of
    /// names: about 2.6 seconds on a desktop machine (0.17 ms for an element of 256 attributes, and 15,564 such
    /// elements).
    /// </summary>
    internal const int MaxAttributes = 256;

    /// <summary>
    /// The document as XML text in the layout of the game's XML state machines: a declaration, CRLF line ends, two
    /// spaces of indent and <c>&lt;X /&gt;</c> for an empty element.
    /// </summary>
    /// <exception cref="ResourceFormatException">See <see cref="Decode"/>.</exception>
    public static string DecodeToText(ReadOnlyMemory<byte> data)
    {
        var root = Decode(data);
        // The first capacity is bounded too: four characters for each byte of a large document were 512 MB before a
        // single character was written.
        var sb = new StringBuilder((int)Math.Min(data.Length * 4L, 1024 * 1024));
        sb.Append("<?xml version=\"1.0\"?>\r\n");
        Write(sb, root, 0);
        sb.Append("\r\n");
        return sb.ToString();
    }

    private static void Write(StringBuilder sb, XElement element, int depth)
    {
        sb.Append(' ', depth * 2).Append('<').Append(element.Name.LocalName);
        foreach (var attribute in element.Attributes())
        {
            sb.Append(' ').Append(attribute.Name.LocalName).Append("=\"");
            Escape(sb, attribute.Value, attribute: true);
            sb.Append('"');
        }
        if (!element.Nodes().Any())
        {
            sb.Append(" />");
            return;
        }
        sb.Append('>');
        if (element.Nodes().All(n => n is XText))
        {
            foreach (var text in element.Nodes().OfType<XText>())
                Escape(sb, text.Value, attribute: false);
        }
        else
        {
            foreach (var node in element.Nodes())
            {
                sb.Append("\r\n");
                if (node is XElement child)
                {
                    Write(sb, child, depth + 1);
                }
                else if (node is XText text)
                {
                    sb.Append(' ', (depth + 1) * 2);
                    Escape(sb, text.Value.Trim(), attribute: false);
                }
            }
            sb.Append("\r\n").Append(' ', depth * 2);
        }
        sb.Append("</").Append(element.Name.LocalName).Append('>');
    }

    private static void Escape(StringBuilder sb, string value, bool attribute)
    {
        foreach (char c in value)
        {
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>' when !attribute: sb.Append("&gt;"); break;
                case '"' when attribute: sb.Append("&quot;"); break;
                case '\n' when attribute: sb.Append("&#xA;"); break;
                case '\r' when attribute: sb.Append("&#xD;"); break;
                case '\t' when attribute: sb.Append("&#x9;"); break;
                case '\r': break; // A line end in text is written as CRLF from its '\n'.
                case '\n': sb.Append("\r\n"); break;
                default: sb.Append(c); break;
            }
        }
    }

    private sealed class Reader(ReadOnlyMemory<byte> memory, bool rootOnly)
    {
        private readonly ReadOnlyMemory<byte> _memory = memory;
        private readonly bool _rootOnly = rootOnly;
        private string[] _strings = [];
        private int _stringList, _stringCount;
        private readonly Dictionary<int, string> _decoded = [];
        private long _rootCharacters;
        private long _decodedCharacters;
        private long _outputCost;
        private readonly HashSet<string> _attributeNames = new(StringComparer.Ordinal);
        private static readonly UTF8Encoding StrictUtf8 = new(false, true);
        private readonly Dictionary<string, int> _escapedLength = new(ReferenceEqualityComparer.Instance);
        private int _textOffset, _attrsOffset, _childrenOffset, _nodeSize;
        private int _attrNameOffset, _attrValueOffset, _attrSize;
        private int _firstElement;
        private int _nodes;

        private ReadOnlySpan<byte> Data => _memory.Span;

        public XElement ReadDocument()
        {
            if (!HasDataMagic(Data) || Data.Length < 24)
                throw new ResourceFormatException("not a DATA container");
            int tables = Pointer(8, "table list");
            int tableCount = Count(12, TableInfoSize, tables, "table");
            int schemas = Pointer(16, "structure list");
            int schemaCount = Count(20, SchemaSize, schemas, "structure");

            int documentSchema = -1, documentSize = 0;
            int firstOffset = -1, topOffset = -1, countOffset = -1, stringsOffset = -1;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < schemaCount; i++)
            {
                int schema = schemas + i * SchemaSize;
                // The name is compared as bytes and not decoded: the structure list is not bounded by the strings
                // budget, and many structures can point into one long string (review of issue 268).
                int namePosition = Pointer(schema, "structure name");
                string? name = IsName(namePosition, "PackedXmlDocument"u8) ? "PackedXmlDocument"
                    : IsName(namePosition, "PackedXmlNode"u8) ? "PackedXmlNode"
                    : IsName(namePosition, "PackedXmlAttribute"u8) ? "PackedXmlAttribute"
                    : null;
                if (name is null)
                    continue;

                // Each known structure may appear once. Many entries with one known name that share one large field
                // table made the field walk run once for each entry: work that grows with the square of the data
                // (review of issue 268). Every binary state machine of the game has each of them once.
                if (!seen.Add(name))
                    throw new ResourceFormatException($"packed XML has the structure {name} more than once");
                int size = (int)Math.Min(U32(schema + 12), int.MaxValue);
                var columns = Columns(schema);
                switch (name)
                {
                    case "PackedXmlDocument":
                        documentSchema = schema;
                        documentSize = size;
                        firstOffset = Column(columns, "first_element", name);
                        topOffset = Column(columns, "top_element", name);
                        countOffset = Column(columns, "element_count", name);
                        stringsOffset = Column(columns, "string_table", name);
                        break;
                    case "PackedXmlNode":
                        _nodeSize = size;
                        _textOffset = Column(columns, "text", name);
                        _attrsOffset = Column(columns, "attrs", name);
                        _childrenOffset = Column(columns, "children", name);
                        break;
                    case "PackedXmlAttribute":
                        _attrSize = size;
                        _attrNameOffset = Column(columns, "name", name);
                        _attrValueOffset = Column(columns, "value", name);
                        break;
                }
            }
            if (documentSchema < 0 || _nodeSize < 12 || _attrSize < 8 || documentSize < 20)
                throw new ResourceFormatException("the DATA container holds no packed XML document");

            // The document is the first row of the table that has the document structure.
            int document = -1;
            for (int i = 0; i < tableCount; i++)
            {
                int table = tables + i * TableInfoSize;
                if (U32(table + 8) == NullOffset || Pointer(table + 8, "table structure") != documentSchema)
                    continue;
                if (U32(table + 24) == 0)
                    break;
                document = Pointer(table + 20, "document row");
                break;
            }
            if (document < 0)
                throw new ResourceFormatException("the packed XML document has no row");
            Require(document, documentSize, "document row");

            int stringList = Pointer(document + stringsOffset, "string table");
            int stringCount = Count(document + stringsOffset + 4, 4, stringList, "string");
            _stringList = stringList;
            _stringCount = stringCount;
            if (!_rootOnly)
            {
                _strings = new string[stringCount];
                for (int i = 0; i < stringCount; i++)
                    _strings[i] = CString(Pointer(stringList + i * 4, "string"));
            }

            _firstElement = U32(document + firstOffset) == NullOffset ? int.MaxValue : Pointer(document + firstOffset, "first element");
            int top = Pointer(document + topOffset, "top element");
            if (top < _firstElement)
                throw new ResourceFormatException("the top node of the packed XML document is a text node");
            _ = U32(document + countOffset); // element_count: the rows from first_element on; not needed to read the tree.
            Charge(64);   // the declaration and the line ends around the root
            return ReadElement(top, 1);
        }

        private XElement ReadElement(int node, int depth)
        {
            if (depth > StyledXml.MaxDepth)
                throw new ResourceFormatException($"packed XML nests deeper than {StyledXml.MaxDepth} elements");
            if (++_nodes > MaxNodes)
                throw new ResourceFormatException($"packed XML has more than {MaxNodes} nodes");
            Require(node, _nodeSize, "node");

            XElement element;
            try
            {
                string elementName = String(U32(node + _textOffset));
                // The start and end tags, their indent and line ends (DecodeToText writes depth * 2 spaces of indent).
                Charge(2L * Escaped(elementName) + 4L * depth + 16);
                element = new XElement(elementName);
                if (U32(node + _attrsOffset) != NullOffset)
                {
                    _attributeNames.Clear();
                    for (int entry = Pointer(node + _attrsOffset, "attribute list"); ; entry += 4)
                    {
                        Require(entry, 4, "attribute list");
                        if (U32(entry) == NullOffset)
                            break;
                        int attribute = Pointer(entry, "attribute");
                        Require(attribute, _attrSize, "attribute");
                        if (++_nodes > MaxNodes)
                            throw new ResourceFormatException($"packed XML has more than {MaxNodes} nodes");
                        if (_attributeNames.Count >= MaxAttributes)
                            throw new ResourceFormatException($"packed XML element '{element.Name.LocalName}' has more than {MaxAttributes} attributes");
                        string name = String(U32(attribute + _attrNameOffset));
                        if (!_attributeNames.Add(name))
                            throw new ResourceFormatException($"packed XML element '{element.Name.LocalName}' has the attribute '{name}' more than once");
                        string value = String(U32(attribute + _attrValueOffset));
                        Charge(Escaped(name) + Escaped(value) + 4L);
                        element.Add(new XAttribute(name, value));
                    }
                }
            }
            catch (XmlException ex)
            {
                throw new ResourceFormatException("packed XML has a name that is not a valid XML name", ex);
            }
            catch (ArgumentException ex)
            {
                throw new ResourceFormatException("packed XML has a value that XML cannot hold", ex);
            }

            if (_rootOnly)
                return element;

            if (U32(node + _childrenOffset) != NullOffset)
            {
                for (int entry = Pointer(node + _childrenOffset, "child list"); ; entry += 4)
                {
                    Require(entry, 4, "child list");
                    if (U32(entry) == NullOffset)
                        break;
                    int child = Pointer(entry, "child node");
                    if (child < _firstElement)
                    {
                        Require(child, _nodeSize, "text node");
                        if (++_nodes > MaxNodes)
                            throw new ResourceFormatException($"packed XML has more than {MaxNodes} nodes");
                        try
                        {
                            string text = String(U32(child + _textOffset));
                            Charge(Escaped(text) + 2L * depth + 4);
                            element.Add(new XText(XmlConvert.VerifyXmlChars(text)));
                        }
                        catch (XmlException ex)
                        {
                            throw new ResourceFormatException("packed XML has text that XML cannot hold", ex);
                        }
                    }
                    else
                    {
                        element.Add(ReadElement(child, depth + 1));
                    }
                }
            }
            return element;
        }

        /// <summary>
        /// Adds the characters that one use of a string (or the tags of an element) gives in the text of
        /// <see cref="DecodeToText"/>, and refuses the document when the total passes
        /// <see cref="MaxOutputCharacters"/>. Each string counts at each use, with escapes, so the check bounds the
        /// size of the tree and of its text (review of issue 268).
        /// </summary>
        private void Charge(long characters)
        {
            _outputCost += characters;
            if (_outputCost > MaxOutputCharacters(Data.Length))
                throw new ResourceFormatException(
                    $"packed XML gives more than {MaxOutputCharacters(Data.Length)} characters of XML for {Data.Length} bytes of data");
        }

        /// <summary>
        /// The length of a string as DecodeToText writes it, escapes included (the longer escape of an attribute or a
        /// text for each character). Kept for each string object: a string is decoded once for each place.
        /// </summary>
        private int Escaped(string value)
        {
            if (_escapedLength.TryGetValue(value, out int known))
                return known;
            long length = 0;
            foreach (char c in value)
            {
                length += c switch
                {
                    '&' => 5,
                    '<' or '>' => 4,
                    '"' => 6,
                    '\n' or '\r' or '\t' => 5,
                    _ => 1,
                };
            }
            int result = (int)Math.Min(length, int.MaxValue);
            _escapedLength[value] = result;
            return result;
        }

        private Dictionary<string, int> Columns(int schema)
        {
            var columns = new Dictionary<string, int>(StringComparer.Ordinal);
            if (U32(schema + 16) == NullOffset)
                return columns;
            int list = Pointer(schema + 16, "field table");
            int count = Count(schema + 20, ColumnSize, list, "field");
            if (count > MaxFields)
                throw new ResourceFormatException($"packed XML structure has {count} fields, more than {MaxFields}");
            for (int i = 0; i < count; i++)
            {
                int column = list + i * ColumnSize;

                // Only the fields that the reader uses are kept, and their names are compared as bytes, not decoded.
                int namePosition = Pointer(column, "field name");
                foreach (var (field, bytes) in KnownFields)
                {
                    if (IsName(namePosition, bytes.Span))
                    {
                        columns.TryAdd(field, (int)Math.Min(U32(column + 12), int.MaxValue));
                        break;
                    }
                }
            }
            return columns;
        }

        /// <summary>The names of the fields that the reader asks <see cref="Column"/> for.</summary>
        private static readonly (string Name, ReadOnlyMemory<byte> Bytes)[] KnownFields =
            [.. new[] { "first_element", "top_element", "element_count", "string_table", "text", "attrs", "children", "name", "value" }
                .Select(name => (name, (ReadOnlyMemory<byte>)Encoding.UTF8.GetBytes(name)))];

        /// <summary>Whether the zero-ended string at <paramref name="position"/> is <paramref name="name"/>.</summary>
        private bool IsName(int position, ReadOnlySpan<byte> name) =>
            position <= Data.Length - name.Length - 1
            && Data.Slice(position, name.Length).SequenceEqual(name)
            && Data[position + name.Length] == 0;

        private static int Column(Dictionary<string, int> columns, string name, string schema) =>
            columns.TryGetValue(name, out int offset) && offset is >= 0 and < 4096
                ? offset
                : throw new ResourceFormatException($"structure {schema} has no field '{name}'");

        private uint U32(int offset)
        {
            Require(offset, 4, "value");
            return BinaryPrimitives.ReadUInt32LittleEndian(Data[offset..]);
        }

        /// <summary>The position that the relative offset at <paramref name="at"/> points to.</summary>
        private int Pointer(int at, string what)
        {
            uint raw = U32(at);
            if (raw == NullOffset)
                throw new ResourceFormatException($"packed XML has no {what}");
            long target = at + (long)(int)raw;
            if (target < 0 || target >= Data.Length)
                throw new ResourceFormatException($"packed XML {what} is outside the data");
            return (int)target;
        }

        /// <summary>A count whose items of <paramref name="itemSize"/> bytes at <paramref name="start"/> fit in the data.</summary>
        private int Count(int at, int itemSize, int start, string what)
        {
            uint count = U32(at);
            if (count > (uint)((Data.Length - start) / itemSize))
                throw new ResourceFormatException($"packed XML {what} count {count} does not fit in the data");
            return (int)count;
        }

        private void Require(int offset, int size, string what)
        {
            if (offset < 0 || size < 0 || offset > Data.Length - size)
                throw new ResourceFormatException($"packed XML {what} is outside the data");
        }

        private string String(uint index)
        {
            if (index >= (uint)_stringCount)
                throw new ResourceFormatException($"packed XML string index {index} is outside the string table");
            // In the root-only mode a string is decoded when it is used (see DecodeRoot), at most once for each place
            // in the data, and the root may use at most MaxRootCharacters characters of strings.
            return _rootOnly ? CString(Pointer(_stringList + (int)index * 4, "string"), countForRoot: true) : _strings[index];
        }

        private string CString(int offset, bool countForRoot = false)
        {
            // Each place in the data is decoded once. Many attributes (or many entries of the string table) can point
            // at one long string; a decode for each of them gave a new copy for each, a memory amplification that a
            // small crafted resource could use (review of issue 268).
            if (_decoded.TryGetValue(offset, out var known))
                return known;

            // An empty string costs nothing and gets no entry: a table of pointers at many zero bytes made one entry
            // for each.
            if (Data[offset] == 0)
                return string.Empty;

            // The strings of one document may hold at most MaxDecodedCharacters(data length) characters in all. The
            // strings of a valid document do not overlap, so they hold fewer bytes than the data. Entries of the string
            // table that each point one byte further into one long string gave a copy of nearly all of it for each
            // entry: memory that grows with the square of the data (review of issue 268). The scan for the end is
            // bounded by the same budget.
            // Each string counts its end byte too (length + 1): a valid string owns it, so the strings of a valid
            // document still need at most the data length, and a string of one character costs 2.
            long budget = MaxDecodedCharacters(Data.Length) - _decodedCharacters;
            var rest = Data[offset..];
            int window = (int)Math.Min(rest.Length, Math.Max(0, budget));
            int length = rest[..window].IndexOf((byte)0);
            if (length < 0)
            {
                if (window < rest.Length)
                    throw new ResourceFormatException($"the strings of the packed XML document are longer than {MaxDecodedCharacters(Data.Length)} characters");
                throw new ResourceFormatException("packed XML string has no end");
            }
            _decodedCharacters += length + 1;
            if (countForRoot)
            {
                // A UTF-8 string has at most as many characters as bytes, so the bound holds before the decode.
                _rootCharacters += length;
                if (_rootCharacters > MaxRootCharacters)
                    throw new ResourceFormatException($"the strings of the packed XML root are longer than {MaxRootCharacters} characters");
            }
            try
            {
                var value = StrictUtf8.GetString(Data.Slice(offset, length));
                _decoded[offset] = value;
                return value;
            }
            catch (DecoderFallbackException ex)
            {
                throw new ResourceFormatException("packed XML string is not valid UTF-8", ex);
            }
        }
    }
}
