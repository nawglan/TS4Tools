using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Combined tuning (<c>_XML .bnry</c>): all tuning instances and modules of a pack merged into one
/// <c>&lt;combined&gt;</c> XML document, stored either as plain XML text or as a binary "packed XML" SimData container.
/// Type ID: 0x62E94D38
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 137 (0x62E94D38 _XML .bnry). The binary
/// form is a SimData (<c>DATA</c>) container; its header, table directory, schema directory and column entries are
/// read as in legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 44-75 (header),
/// lines 211-223 (Structure.Parse), lines 416-427 (Field.Parse) and lines 572-593 (Data.Parse), with relative offsets
/// resolved as in Util.cs lines 39-45 (offset + position of the offset field; 0x80000000 is null).</para>
/// <para>Survey of the game install (every package, 269 resources of this type): 266 are <c>DATA</c> version 0x101,
/// 3 are plain UTF-8 XML text starting with <c>&lt;combined&gt;</c> (no BOM, no declaration), none are empty and none
/// are anything else. Every <c>DATA</c> resource has the same 3 schemas and 7 tables:</para>
/// <code>
/// schema PackedXmlDocument (20 bytes): first_element Object @0, top_element Object @4, element_count UInt32 @8,
///                                      string_table Vector @12 (offset, count)
/// schema PackedXmlNode (12 bytes):     text UInt32 @0, attrs Object @4, children Object @8
/// schema PackedXmlAttribute (8 bytes): name UInt32 @0, value UInt32 @4
/// table 0 "documents": 1 PackedXmlDocument row
/// table 1: PackedXmlNode rows        table 2: PackedXmlAttribute rows
/// table 3: node pointer lists        table 4: attribute pointer lists (4-byte relative offsets, each list ends with null)
/// table 5: string table (4-byte relative offsets to NUL-terminated UTF-8)   table 6: string bytes
/// </code>
/// <para>A node row before <c>first_element</c> is a text node (<c>text</c> is the index of its string); a row at or
/// after it is an element (<c>text</c> is the index of its tag name, <c>attrs</c> and <c>children</c> point to
/// pointer lists or are null). <c>top_element</c> is the root (<c>&lt;combined&gt;</c>) and <c>element_count</c> is
/// the number of element rows. Identical subtrees are stored once and shared. In one game resource
/// (EP01/SimulationFullBuild0.package) the schema offsets of tables 1 and 2 do not point at a schema entry, so the
/// tables are found by their row sizes, not by their schema offsets, and table schema offsets are only bounds checked
/// (legacy Data.Parse would refuse that resource).</para>
/// <para>The mapping is confirmed against a Sims4Studio XML export of 62E94D38:00000000:F1352E740C4710BA taken from the
/// surveyed install's Data/Simulation/SimulationDeltaBuild0.package: <see cref="ToXml"/> of that resource is
/// byte-identical to the export (41,934,261 bytes: declaration, no whitespace, <c>" /&gt;"</c> for empty elements,
/// the same escaping). No game string holds a tab, line feed or carriage return, so how Sims4Studio writes those
/// characters is not confirmed.</para>
/// <para><see cref="Parse"/> validates the container (header, directories, schema and table entries, the packed XML
/// schemas and the document row). The node tree itself is validated while <see cref="WriteXml"/> walks it. The
/// original bytes are kept and written back unchanged in both forms. A resource of length 0 is valid and stays
/// empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class CombinedTuningResource : TypedResource
{
    /// <summary>Type ID for combined tuning.</summary>
    public const uint TypeId = 0x62E94D38;

    /// <summary>The only <c>DATA</c> version in game data.</summary>
    public const uint SupportedVersion = 0x101;

    /// <summary>
    /// Most characters <see cref="WriteXml"/> writes before refusing the data: about 3 times the largest real output
    /// (about 42 million). Shared subtrees let a very small resource describe an output of any size, so this limit is
    /// what bounds the output and the time of the walk. An empty text node writes no characters, so each visit of one
    /// counts as 32 characters against this limit; otherwise many pointers to one shared empty text node would cost
    /// time and never reach it. No game resource holds more than one empty text node.
    /// </summary>
    public const long MaxXmlChars = 128L * 1024 * 1024;

    /// <summary>What one visit of an empty text node counts against <see cref="MaxXmlChars"/>.</summary>
    internal const int EmptyTextCost = 32;

    /// <summary>Deepest element nesting <see cref="WriteXml"/> accepts (game data: at most 33).</summary>
    public const int MaxDepth = 512;

    private const uint DataMagic = 0x41544144; // "DATA"
    private const uint NullOffset = SimDataReader.NullOffset;
    private const int HeaderSize = 24;
    private const int TableEntrySize = 28;
    private const int SchemaEntrySize = 24;
    private const int ColumnEntrySize = 20;
    private const int MaxDirectoryCount = 4096;
    private const int MaxNameBytes = 256; // schema, column and table names; the longest in game data has 18 bytes
    private const int MaxQuotedNameChars = 256; // most characters of a tag or attribute name quoted in a message
    private const int DocumentRowSize = 20;
    private const int NodeRowSize = 12;
    private const int AttributeRowSize = 8;
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private byte[] _raw = [];
    private string? _text;

    // Packed XML layout, absolute offsets into _raw (DATA form only).
    private int _nodeStart;
    private int _nodeEnd;
    private int _firstElement;
    private int _topElement;
    private int _attrStart;
    private int _attrEnd;
    private int _stringTable;

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Length of the data in bytes.</summary>
    public int Length => _raw.Length;

    /// <summary>True for the plain XML text form; false for the binary <c>DATA</c> form (and when empty).</summary>
    public bool IsXml { get; private set; }

    /// <summary>The XML text of the text form; empty for the <c>DATA</c> form (use <see cref="ToXml"/>).</summary>
    public string Text => IsXml ? _text ??= StrictUtf8.GetString(TextBytes(_raw)) : string.Empty;

    /// <summary><c>DATA</c> version (0x101 in game data); 0 for the text form.</summary>
    public uint Version { get; private set; }

    /// <summary>Number of tables in the <c>DATA</c> container (7 in game data); 0 for the text form.</summary>
    public int TableCount { get; private set; }

    /// <summary>Number of schemas in the <c>DATA</c> container (3 in game data); 0 for the text form.</summary>
    public int SchemaCount { get; private set; }

    /// <summary>Number of element nodes in the packed XML document; 0 for the text form.</summary>
    public int ElementCount { get; private set; }

    /// <summary>Number of strings in the packed XML string table; 0 for the text form.</summary>
    public int StringCount { get; private set; }

    /// <inheritdoc/>
    public CombinedTuningResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(data) == DataMagic)
        {
            ParseData(data);
            return;
        }

        // Text form: UTF-8, optional BOM and XML declaration, then the <combined> root.
        var text = TextBytes(data);
        if (!Utf8.IsValid(text))
            throw new ResourceFormatException("Combined tuning text is not valid UTF-8");
        var rest = SkipWhitespace(text);
        if (rest.StartsWith("<?xml"u8))
        {
            int end = rest.IndexOf("?>"u8);
            if (end < 0)
                throw new ResourceFormatException("Combined tuning XML declaration is not closed");
            rest = SkipWhitespace(rest[(end + 2)..]);
        }
        if (!rest.StartsWith("<combined"u8) || rest.Length < 10 || !IsTagEnd(rest[9]))
            throw new ResourceFormatException("Combined tuning is neither DATA nor XML starting with <combined>");

        _raw = data.ToArray();
        _text = null;
        IsXml = true;
        Version = 0;
        TableCount = SchemaCount = ElementCount = StringCount = 0;
    }

    private void ParseData(ReadOnlySpan<byte> data)
    {
        // Header. Source: DataResource.cs lines 44-75.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException("Combined tuning DATA header is truncated");
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (version != SupportedVersion)
            throw new ResourceFormatException($"Combined tuning DATA version 0x{version:X} is not supported");
        int tables = Offset(data, 8, "table directory");
        int tableCount = Count(data, 12, "table");
        int schemas = Offset(data, 16, "schema directory");
        int schemaCount = Count(data, 20, "schema");
        RequireRange(data, tables, (long)tableCount * TableEntrySize, "table directory");
        RequireRange(data, schemas, (long)schemaCount * SchemaEntrySize, "schema directory");

        // Schemas. Source: DataResource.cs lines 211-223 (Structure.Parse) and 416-427 (Field.Parse).
        bool docSchema = false, nodeSchema = false, attrSchema = false;
        int totalColumns = 0;
        for (int i = 0; i < schemaCount; i++)
        {
            int p = schemas + i * SchemaEntrySize;
            string name = OptionalString(data, p, "schema name");
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(data[(p + 12)..]);
            int columnCount = Count(data, p + 20, "column");
            // Schemas may share one column table, so the sum is limited too: it bounds the work of this loop.
            totalColumns += columnCount;
            if (totalColumns > MaxDirectoryCount)
                throw new ResourceFormatException(
                    $"Combined tuning schemas declare more than {MaxDirectoryCount} columns in all");
            int columns = columnCount == 0 ? 0 : Offset(data, p + 16, "column table");
            RequireRange(data, columns, (long)columnCount * ColumnEntrySize, "column table");
            var cols = new Dictionary<string, uint>(columnCount, StringComparer.Ordinal);
            for (int c = 0; c < columnCount; c++)
            {
                int cp = columns + c * ColumnEntrySize;
                cols[OptionalString(data, cp, "column name")] = BinaryPrimitives.ReadUInt32LittleEndian(data[(cp + 12)..]);
            }

            switch (name)
            {
                case "PackedXmlDocument":
                    docSchema = size == DocumentRowSize && Has(cols, "first_element", 0) && Has(cols, "top_element", 4)
                        && Has(cols, "element_count", 8) && Has(cols, "string_table", 12);
                    break;
                case "PackedXmlNode":
                    nodeSchema = size == NodeRowSize && Has(cols, "text", 0) && Has(cols, "attrs", 4)
                        && Has(cols, "children", 8);
                    break;
                case "PackedXmlAttribute":
                    attrSchema = size == AttributeRowSize && Has(cols, "name", 0) && Has(cols, "value", 4);
                    break;
            }
        }
        if (!docSchema || !nodeSchema || !attrSchema)
            throw new ResourceFormatException("Combined tuning DATA does not have the PackedXml schemas");

        // Tables. Source: DataResource.cs lines 572-593 (Data.Parse); the row offset must not be null.
        int documents = -1;
        var rowTables = new List<(int Start, int End, int RowSize)>(tableCount);
        for (int i = 0; i < tableCount; i++)
        {
            int p = tables + i * TableEntrySize;
            string name = OptionalString(data, p, "table name");
            uint schema = BinaryPrimitives.ReadUInt32LittleEndian(data[(p + 8)..]);
            if (schema != NullOffset)
                Offset(data, p + 8, "table schema"); // only bounds checked, see remarks
            uint rowSize = BinaryPrimitives.ReadUInt32LittleEndian(data[(p + 16)..]);
            int rows = Offset(data, p + 20, "table rows");
            uint rowCount = BinaryPrimitives.ReadUInt32LittleEndian(data[(p + 24)..]);
            long bytes = (long)rowSize * rowCount;
            RequireRange(data, rows, bytes, "table rows");
            rowTables.Add((rows, rows + (int)bytes, (int)rowSize));
            if (name == "documents" && rowSize == DocumentRowSize && rowCount == 1)
                documents = rows;
        }
        if (documents < 0)
            throw new ResourceFormatException("Combined tuning DATA has no 'documents' table with one row");

        // Document row.
        int first = Offset(data, documents, "first element");
        int top = Offset(data, documents + 4, "top element");
        uint elementCount = BinaryPrimitives.ReadUInt32LittleEndian(data[(documents + 8)..]);
        int strings = Offset(data, documents + 12, "string table");
        uint stringCount = BinaryPrimitives.ReadUInt32LittleEndian(data[(documents + 16)..]);
        RequireRange(data, strings, (long)stringCount * 4, "string table");

        int nodeStart = -1, nodeEnd = -1, attrStart = -1, attrEnd = -1, attrTables = 0;
        foreach (var (start, end, size) in rowTables)
        {
            if (size == NodeRowSize && top >= start && top < end && (top - start) % NodeRowSize == 0)
                (nodeStart, nodeEnd) = (start, end);
            if (size == AttributeRowSize)
            {
                (attrStart, attrEnd) = (start, end);
                attrTables++;
            }
        }
        if (nodeStart < 0)
            throw new ResourceFormatException("Combined tuning top element is not a node row");
        if (attrTables != 1)
            throw new ResourceFormatException($"Combined tuning DATA has {attrTables} attribute tables, expected 1");
        if (first < nodeStart || first > top || (first - nodeStart) % NodeRowSize != 0)
            throw new ResourceFormatException("Combined tuning first element is not a node row before the top element");
        if (elementCount != (uint)((nodeEnd - first) / NodeRowSize))
            throw new ResourceFormatException(
                $"Combined tuning declares {elementCount} elements but the node table holds {(nodeEnd - first) / NodeRowSize}");

        _raw = data.ToArray();
        _text = null;
        IsXml = false;
        Version = version;
        TableCount = tableCount;
        SchemaCount = schemaCount;
        ElementCount = (int)elementCount;
        StringCount = (int)stringCount;
        _nodeStart = nodeStart;
        _nodeEnd = nodeEnd;
        _firstElement = first;
        _topElement = top;
        _attrStart = attrStart;
        _attrEnd = attrEnd;
        _stringTable = strings;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;

    /// <summary>
    /// Returns the combined tuning as XML text: <see cref="Text"/> for the text form, the decoded packed XML document
    /// (with an XML declaration, no whitespace between elements) for the <c>DATA</c> form, and an empty string when the
    /// resource is empty. For large resources prefer <see cref="WriteXml"/>, which streams.
    /// </summary>
    /// <exception cref="ResourceFormatException">
    /// The node tree is malformed or exceeds a limit of <see cref="WriteXml"/>.
    /// </exception>
    public string ToXml()
    {
        if (IsEmpty)
            return string.Empty;
        if (IsXml)
            return Text;
        using var writer = new StringWriter(new StringBuilder((int)Math.Min((long)_raw.Length * 2, MaxXmlChars)));
        WriteXml(writer);
        return writer.ToString();
    }

    /// <summary>
    /// Writes the combined tuning as XML text (the same text as <see cref="ToXml"/>) to <paramref name="writer"/>.
    /// </summary>
    /// <exception cref="ResourceFormatException">
    /// A node, attribute, pointer list or string offset is out of place, a string is not valid UTF-8 or holds a
    /// character XML cannot represent, a tag or attribute name is not an XML name, the tree is deeper than
    /// <see cref="MaxDepth"/>, or the output would exceed <see cref="MaxXmlChars"/> (a shared node counts each time
    /// the walk visits it). The text written before the exception stays in <paramref name="writer"/>: write to a
    /// temporary target if a partial result must not be kept.
    /// </exception>
    public void WriteXml(TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsEmpty)
            return;
        if (IsXml)
        {
            writer.Write(Text);
            return;
        }
        new PackedXmlWriter(this, writer).Write();
    }

    private static bool Has(Dictionary<string, uint> columns, string name, uint offset) =>
        columns.TryGetValue(name, out uint o) && o == offset;

    private static ReadOnlySpan<byte> TextBytes(ReadOnlySpan<byte> data) =>
        data.StartsWith("﻿"u8) ? data[3..] : data;

    private static ReadOnlySpan<byte> SkipWhitespace(ReadOnlySpan<byte> s)
    {
        int i = 0;
        while (i < s.Length && s[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            i++;
        return s[i..];
    }

    private static bool IsTagEnd(byte b) => b is (byte)'>' or (byte)'/' or (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n';

    /// <summary>Reads the relative offset at <paramref name="position"/> (Source: Util.cs lines 39-45); null is refused.</summary>
    private static int Offset(ReadOnlySpan<byte> data, int position, string what)
    {
        if (!TryOffset(data, position, out int offset))
            throw new ResourceFormatException($"Combined tuning {what} offset at 0x{position:X} is null or outside the data");
        return offset;
    }

    private static bool TryOffset(ReadOnlySpan<byte> data, int position, out int offset)
    {
        // Relative offsets may point backwards: SimDataReader adds them with the same wrap as legacy Util.GetOffset.
        bool valid = SimDataReader.TryGetOffset(data, position, out uint absolute);
        offset = valid ? (int)absolute : -1;
        return valid;
    }

    private static int Count(ReadOnlySpan<byte> data, int position, string what)
    {
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(data[position..]);
        if (count > MaxDirectoryCount)
            throw new ResourceFormatException($"Combined tuning {what} count {count} is not plausible");
        return (int)count;
    }

    private static void RequireRange(ReadOnlySpan<byte> data, int start, long length, string what)
    {
        if (start < 0 || length < 0 || start + length > data.Length)
            throw new ResourceFormatException($"Combined tuning {what} at 0x{start:X} ({length} bytes) is outside the data");
    }

    /// <summary>
    /// A name offset may be null (empty name); otherwise it must point to a NUL-terminated string of at most
    /// <see cref="MaxNameBytes"/> bytes.
    /// </summary>
    private static string OptionalString(ReadOnlySpan<byte> data, int position, string what)
    {
        if (BinaryPrimitives.ReadUInt32LittleEndian(data[position..]) == NullOffset)
            return string.Empty;
        return ReadString(data, Offset(data, position, what), what, MaxNameBytes);
    }

    private static string ReadString(ReadOnlySpan<byte> data, int offset, string what, int maxLength = int.MaxValue)
    {
        var rest = data[offset..];
        bool limited = rest.Length > maxLength;
        if (limited)
            rest = rest[..(maxLength + 1)];
        int length = rest.IndexOf((byte)0);
        if (length < 0 && limited)
            throw new ResourceFormatException($"Combined tuning {what} at 0x{offset:X} is longer than {maxLength} bytes");
        if (length < 0)
            throw new ResourceFormatException($"Combined tuning {what} at 0x{offset:X} is not NUL-terminated");
        try
        {
            return StrictUtf8.GetString(data.Slice(offset, length));
        }
        catch (DecoderFallbackException)
        {
            throw new ResourceFormatException($"Combined tuning {what} at 0x{offset:X} is not valid UTF-8");
        }
    }

    /// <summary>Walks the packed node tree without recursion and writes it as XML.</summary>
    private sealed class PackedXmlWriter(CombinedTuningResource owner, TextWriter writer)
    {
        private readonly byte[] _data = owner._raw;
        // Decoded strings by string-table index. The caches grow with the strings the tree uses, not with the
        // declared string count, which a hostile resource can set far above what it uses.
        private readonly Dictionary<uint, string> _textCache = [];
        private readonly Dictionary<uint, string> _attrCache = [];
        private readonly Dictionary<uint, string> _nameCache = [];
        private long _written;

        public void Write()
        {
            Emit(Declaration);
            var stack = new Stack<(int Node, int Cursor)>();
            if (!OpenElement(owner._topElement, out int topCursor))
                return;
            stack.Push((owner._topElement, topCursor));
            while (stack.Count > 0)
            {
                var (node, cursor) = stack.Pop();
                int child = NextChild(ref cursor);
                if (child < 0)
                {
                    Emit("</");
                    Emit(Name(node));
                    Emit(">");
                    continue;
                }
                stack.Push((node, cursor));
                if (child < owner._firstElement)
                {
                    RequireNoLists(child);
                    string text = TextString(U32(child));
                    if (text.Length == 0)
                        Charge(EmptyTextCost); // writes nothing, but the visit must count (see MaxXmlChars)
                    else
                        Emit(text);
                    continue;
                }
                if (stack.Count >= MaxDepth)
                    throw new ResourceFormatException($"Combined tuning nests deeper than {MaxDepth} elements");
                if (OpenElement(child, out int childCursor))
                    stack.Push((child, childCursor));
            }
        }

        /// <summary>Writes the start tag; returns false (after writing " />") when there are no children.</summary>
        private bool OpenElement(int node, out int cursor)
        {
            Emit("<");
            Emit(Name(node));
            int attrs = ListStart(node + 4);
            if (attrs >= 0)
            {
                for (int a = Next(ref attrs); a >= 0; a = Next(ref attrs))
                {
                    if (a < owner._attrStart || a >= owner._attrEnd || (a - owner._attrStart) % AttributeRowSize != 0)
                        throw new ResourceFormatException($"Combined tuning attribute pointer to 0x{a:X} is not an attribute row");
                    Emit(" ");
                    Emit(NameString(U32(a)));
                    Emit("=\"");
                    Emit(AttrString(U32(a + 4)));
                    Emit("\"");
                }
            }
            cursor = ListStart(node + 8);
            if (cursor < 0 || PeekEnd(cursor))
            {
                Emit(" />");
                return false;
            }
            Emit(">");
            return true;
        }

        private int NextChild(ref int cursor)
        {
            int child = Next(ref cursor);
            if (child >= 0 && (child < owner._nodeStart || child >= owner._nodeEnd || (child - owner._nodeStart) % NodeRowSize != 0))
                throw new ResourceFormatException($"Combined tuning child pointer to 0x{child:X} is not a node row");
            return child;
        }

        private string Name(int node) => NameString(U32(node));

        private void RequireNoLists(int node)
        {
            if (U32(node + 4) != NullOffset || U32(node + 8) != NullOffset)
                throw new ResourceFormatException($"Combined tuning text node at 0x{node:X} has attributes or children");
        }

        /// <summary>Start of the pointer list referenced at <paramref name="field"/>, or -1 when null.</summary>
        private int ListStart(int field)
        {
            if (U32(field) == NullOffset)
                return -1;
            return Offset(_data, field, "pointer list");
        }

        private bool PeekEnd(int cursor) => cursor <= _data.Length - 4 && U32(cursor) == NullOffset;

        /// <summary>Reads the next pointer of a null-terminated list; returns -1 at its end.</summary>
        private int Next(ref int cursor)
        {
            if (cursor > _data.Length - 4)
                throw new ResourceFormatException("Combined tuning pointer list runs past the end of the data");
            if (U32(cursor) == NullOffset)
                return -1;
            int target = Offset(_data, cursor, "list entry");
            cursor += 4;
            return target;
        }

        private uint U32(int position) => BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(position));

        private string RawString(uint index)
        {
            if (index >= (uint)owner.StringCount)
                throw new ResourceFormatException($"Combined tuning string index {index} is outside the string table");
            int entry = owner._stringTable + (int)index * 4;
            return ReadString(_data, Offset(_data, entry, "string"), "string");
        }

        private string NameString(uint index)
        {
            if (_nameCache.TryGetValue(index, out string? cached))
                return cached;
            string s = RawString(index);
            if (s.Length == 0) // VerifyName throws ArgumentNullException for an empty name, not XmlException
                throw new ResourceFormatException("Combined tuning has an empty tag or attribute name");
            try
            {
                XmlConvert.VerifyName(s);
            }
            catch (XmlException)
            {
                // The name comes from the data and has no length limit, so the message quotes only its start.
                string start = s;
                if (s.Length > MaxQuotedNameChars)
                {
                    // Do not cut between the two halves of a surrogate pair.
                    int cut = char.IsHighSurrogate(s[MaxQuotedNameChars - 1]) ? MaxQuotedNameChars - 1 : MaxQuotedNameChars;
                    start = s[..cut] + "...";
                }
                throw new ResourceFormatException($"Combined tuning name '{start}' is not an XML name");
            }
            return _nameCache[index] = s;
        }

        private string TextString(uint index) =>
            _textCache.TryGetValue(index, out string? cached)
                ? cached
                : _textCache[index] = Escape(RawString(index), attribute: false);

        private string AttrString(uint index) =>
            _attrCache.TryGetValue(index, out string? cached)
                ? cached
                : _attrCache[index] = Escape(RawString(index), attribute: true);

        /// <summary>Escapes like System.Xml.XmlWriter: &amp; &lt; &gt; always, quotes and tab/newline in attributes.</summary>
        private static string Escape(string s, bool attribute)
        {
            StringBuilder? sb = null;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                string? rep = c switch
                {
                    '&' => "&amp;",
                    '<' => "&lt;",
                    '>' => "&gt;",
                    '\r' => "&#xD;",
                    '"' when attribute => "&quot;",
                    '\n' when attribute => "&#xA;",
                    '\t' when attribute => "&#x9;",
                    _ => null,
                };
                if (rep is null && ((c < 0x20 && c is not ('\t' or '\n')) || c is '￾' or '￿'))
                    throw new ResourceFormatException($"Combined tuning string holds character U+{(int)c:X4}, which XML cannot hold");
                if (rep is null)
                {
                    sb?.Append(c);
                    continue;
                }
                sb ??= new StringBuilder(s.Length + 16).Append(s, 0, i);
                sb.Append(rep);
            }
            return sb?.ToString() ?? s;
        }

        private void Emit(string s)
        {
            Charge(s.Length);
            writer.Write(s);
        }

        private void Charge(int characters)
        {
            _written += characters;
            if (_written > MaxXmlChars)
                throw new ResourceFormatException(
                    $"Combined tuning XML would be longer than {MaxXmlChars} characters " +
                    $"(an empty text node counts as {EmptyTextCost})");
        }
    }
}
