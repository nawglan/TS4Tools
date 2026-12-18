// Source: legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 48-72, 211-236, 416-427
// and 572-593 for the structures, and game data of December 2026 for the rest.
// Legacy has no XML form, and its writer does not run: UnParse returns the bytes that it read (lines 80-82).
// The order of the tables, rows and names, and the alignment of the tables, come from the game files of December
// 2026: this layout gives back 21,604 of 21,871 game files byte for byte from the XML of Sims 4 Studio. The others
// differ only in decimals that Sims 4 Studio rounds.

using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.Wrappers;

/// <summary>
/// Converts a SimData XML document (the form of Sims 4 Studio) to the binary form of the game.
/// </summary>
internal static class SimDataEncoder
{
    /// <summary>The largest number of values that a document can hold.</summary>
    public const int MaxValues = 4_000_000;

    /// <summary>The largest number of levels that values can be nested below an instance.</summary>
    public const int MaxDepth = 64;

    /// <summary>
    /// The largest number of bytes of the binary form, for the rows of all tables together and for the whole output.
    /// A package can hold no larger resource.
    /// </summary>
    public const int MaxBytes = PackageLimits.MaxResourceSize;

    private const uint NullOffset = 0x80000000;
    private const int HeaderSize = 32;
    private const int TableEntrySize = 28;
    private const int SchemaEntrySize = 24;
    private const int ColumnEntrySize = 20;

    /// <summary>
    /// Converts <paramref name="document"/> to binary SimData.
    /// </summary>
    /// <exception cref="ResourceFormatException">The document is not valid SimData XML.</exception>
    public static byte[] Encode(XDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new Builder().Build(document);
    }

    private static int Line(IXmlLineInfo item) => item.LineNumber;

    /// <summary>The most characters of a name or a value that a message repeats.</summary>
    private const int MaxQuoteLength = 64;

    /// <summary>
    /// A name or value for a message, cut to <see cref="MaxQuoteLength"/> characters with "…" at the end. A file can
    /// hold a name of millions of characters, and the message must stay short. Each control character, U+2028, U+2029
    /// and each surrogate that is not part of a pair then shows as an escape (<c>\r</c>, <c>\n</c>, <c>\t</c>,
    /// <c>\u001B</c>), as in the messages of <c>ts4tools hash</c>: a name of a hostile file could otherwise change what a
    /// terminal shows, or start a second line of a message or of a list file. Only a message calls it, so it costs
    /// nothing when the data is good.
    /// </summary>
    internal static string Cut(object? value, int maxLength = MaxQuoteLength)
    {
        var text = value?.ToString() ?? "";
        var cut = text.Length > maxLength;
        if (cut)
        {
            text = text[..(char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength)];
        }

        text = Printable(text);
        return cut ? text + "\u2026" : text;
    }

    /// <summary><paramref name="text"/> with each character that <see cref="Cut"/> escapes as an escape.</summary>
    internal static string Printable(string text)
    {
        StringBuilder? builder = null;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            var pair = char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]);
            if (pair)
            {
                builder?.Append(c).Append(text[i + 1]);
                i++;
                continue;
            }

            if (!char.IsControl(c) && c is not ('\u2028' or '\u2029') && !char.IsSurrogate(c))
            {
                builder?.Append(c);
                continue;
            }

            builder ??= new StringBuilder(text.Length + 16).Append(text, 0, i);
            builder.Append(c switch
            {
                '\r' => @"\r",
                '\n' => @"\n",
                '\t' => @"\t",
                _ => string.Create(CultureInfo.InvariantCulture, $@"\u{(int)c:X4}"),
            });
        }

        return builder?.ToString() ?? text;
    }

    /// <summary>
    /// Refuses text that is not white space in an element that takes child elements: only a <c>&lt;T&gt;</c> holds
    /// text. Other text would be dropped with no message (<c>&lt;L&gt;1 2 3&lt;/L&gt;</c> is an empty vector). A CDATA
    /// section is text too.
    /// </summary>
    /// <remarks>
    /// The message names the line where the text starts. The line of its first character that is not white space is
    /// not known: the text holds a character reference like <c>&amp;#10;</c> as a line break that the file does not
    /// have. The loop walks the nodes with no enumerator, because it runs for each element.
    /// </remarks>
    private static void CheckNoText(XElement element)
    {
        for (var node = element.FirstNode; node is not null; node = node.NextNode)
        {
            if (node is XText text && !string.IsNullOrWhiteSpace(text.Value))
            {
                throw Error($"The element <{Cut(element.Name)}> on line {Line(element)} holds the text that starts on "
                    + $"line {Line(text)}. Only a <T> element holds text.");
            }
        }
    }

    /// <summary>The name of an attribute as the file writes it: <c>xmlns:x</c> and <c>xml:space</c> with prefix.</summary>
    private static string AttributeName(XAttribute attribute)
    {
        if (attribute.IsNamespaceDeclaration)
        {
            return attribute.Name.Namespace == XNamespace.None ? "xmlns" : "xmlns:" + attribute.Name.LocalName;
        }

        if (attribute.Name.Namespace == XNamespace.Xml)
        {
            return "xml:" + attribute.Name.LocalName;
        }

        return attribute.Name.Namespace == XNamespace.None
            ? attribute.Name.LocalName
            : (attribute.Parent?.GetPrefixOfNamespace(attribute.Name.Namespace) ?? "?") + ":" + attribute.Name.LocalName;
    }

    /// <summary>
    /// Refuses an attribute that SimData XML does not have on <paramref name="element"/> at its place. The encoder
    /// ignored such an attribute, so a misspelled one (<c>shcema</c> on a variant) changed the result with no message.
    /// Namespace declarations (<c>xmlns</c>) and <c>xml:</c> attributes are refused too: Sims 4 Studio writes none,
    /// and no SimData XML needs one.
    /// </summary>
    /// <remarks>
    /// The lists are the attributes of the 83,399 files that Sims 4 Studio exported from the game of December 2026,
    /// which are also the attributes that the decoder writes.
    /// </remarks>
    private static void CheckAttributes(XElement element, string[] allowed)
    {
        for (var attribute = element.FirstAttribute; attribute is not null; attribute = attribute.NextAttribute)
        {
            if (attribute.Name.Namespace != XNamespace.None || Array.IndexOf(allowed, attribute.Name.LocalName) < 0)
            {
                throw Error($"The element <{Cut(element.Name)}> on line {Line(element)} has the attribute "
                    + $"'{Cut(AttributeName(attribute))}', which SimData XML does not have there. {AllowedText(allowed)}");
            }
        }
    }

    /// <summary>The sentence of a message that lists <paramref name="allowed"/>.</summary>
    internal static string AllowedText(string[] allowed) =>
        allowed.Length == 0 ? "It can have no attribute." : $"It can have {string.Join(", ", allowed)}.";

    internal static readonly string[] NoAttributes = [];
    internal static readonly string[] RootAttributes = ["version", "u"];
    internal static readonly string[] InstanceAttributes = ["name", "schema", "type"];
    internal static readonly string[] SchemaAttributes = ["name", "schema_hash"];
    internal static readonly string[] ColumnAttributes = ["name", "type", "flags"];
    internal static readonly string[] ColumnValueAttributes = ["name"];
    internal static readonly string[] ColumnObjectAttributes = ["name", "schema"];
    internal static readonly string[] ColumnVariantAttributes = ["name", "variant", "schema"];
    internal static readonly string[] ItemAttributes = ["type"];
    internal static readonly string[] ItemObjectAttributes = ["type", "schema"];
    internal static readonly string[] ItemVariantAttributes = ["type", "variant", "schema"];

    /// <summary>The attributes of a value: of a column (with a name), or of an item of a vector or a variant.</summary>
    private static string[] ValueAttributes(SimDataType type, bool item) => (type, item) switch
    {
        (SimDataType.Object, false) => ColumnObjectAttributes,
        (SimDataType.Object, true) => ItemObjectAttributes,
        (SimDataType.Variant, false) => ColumnVariantAttributes,
        (SimDataType.Variant, true) => ItemVariantAttributes,
        (_, false) => ColumnValueAttributes,
        (_, true) => ItemAttributes,
    };

    private static ResourceFormatException Error(string message) => new(message);

    private static long AlignUp(long value, int alignment) => (value + alignment - 1) / alignment * alignment;

    /// <summary>
    /// The <c>name</c> attribute of a schema, a column or an instance (the name of its table). The binary form holds
    /// such a name of at most <see cref="SimDataDecoder.MaxNameBytes"/> bytes, so <see cref="SimDataXml.ToXml"/>
    /// would refuse the result of a longer one.
    /// </summary>
    private static string NameAttribute(XElement element, string what)
    {
        var name = RequiredAttribute(element, "name");
        var bytes = Encoding.UTF8.GetByteCount(name);
        if (bytes > SimDataDecoder.MaxNameBytes)
        {
            throw Error($"The {what} '{Cut(name)}' on line {Line(element)} has a name of "
                + $"{bytes.ToString("N0", CultureInfo.InvariantCulture)} bytes. A name has at most "
                + $"{SimDataDecoder.MaxNameBytes.ToString("N0", CultureInfo.InvariantCulture)} bytes.");
        }

        return name;
    }

    private static string RequiredAttribute(XElement element, string name) =>
        element.Attribute(name)?.Value
        ?? throw Error($"The element <{Cut(element.Name)}> on line {Line(element)} has no '{Cut(name)}' attribute.");

    private static XElement RequiredChild(XElement element, string name) =>
        element.Element(name)
        ?? throw Error($"The element <{Cut(element.Name)}> on line {Line(element)} has no <{Cut(name)}> element.");

    private static uint HexAttribute(XElement element, string name)
    {
        var text = RequiredAttribute(element, name);
        if (!text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            || !uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
        {
            throw Error($"The attribute '{Cut(name)}' on line {Line(element)} is '{Cut(text)}'. It must be a hexadecimal number "
                + "like 0x0000001F.");
        }

        return value;
    }

    private static void CheckName(XElement element, string name)
    {
        if (element.Name != name)
        {
            throw Error($"The element <{Cut(element.Name)}> on line {Line(element)} must be <{Cut(name)}>.");
        }
    }

    /// <summary>A column of a schema.</summary>
    private sealed class Column(string name, SimDataType type, ushort flags, int offset)
    {
        public string Name { get; } = name;
        public SimDataType Type { get; } = type;
        public ushort Flags { get; } = flags;

        /// <summary>The position of the value in the row.</summary>
        public int Offset { get; } = offset;
    }

    /// <summary>A schema: the columns of an object row.</summary>
    private sealed class Schema(string name, uint hash)
    {
        public string Name { get; } = name;
        public uint Hash { get; } = hash;

        /// <summary>The columns in row order.</summary>
        public List<Column> Columns { get; } = [];

        public Dictionary<string, Column> ByName { get; } = new(StringComparer.Ordinal);
        public int RowSize { get; set; }

        /// <summary>The position of the entry in the schema list.</summary>
        public int EntryPosition { get; set; }

        /// <summary>The position of the first column entry.</summary>
        public int ColumnsPosition { get; set; }
    }

    /// <summary>A reference from a row to a position in a table, written when all tables have their place.</summary>
    private readonly record struct Reference(int Position, Table Target, int TargetPosition);

    /// <summary>A table: the rows of one type, or of one schema for objects.</summary>
    /// <remarks>
    /// <see cref="Add"/> can move the bytes of the table to a larger array. So the table gives no span of its bytes
    /// to keep: each write takes a position and finds the current array, also after rows were added to this table
    /// or to another one.
    /// </remarks>
    private sealed class Table(SimDataType type, Schema? schema, int rowSize)
    {
        private byte[] _data = new byte[64];

        public SimDataType Type { get; } = type;
        public Schema? Schema { get; } = schema;
        public int RowSize { get; } = rowSize;

        /// <summary>The name of the table. Only the table of an instance has one.</summary>
        public string? Name { get; set; }

        /// <summary>The line of the first object inside a value that has a row in this table, or 0 for none.</summary>
        public int NestedLine { get; set; }

        public int RowCount { get; set; }
        public int Length { get; private set; }
        public List<Reference> References { get; } = [];

        /// <summary>The position of the rows in the output.</summary>
        public int Position { get; set; }

        public ReadOnlySpan<byte> Data => _data.AsSpan(0, Length);

        /// <summary>Adds <paramref name="count"/> zero bytes and returns their position.</summary>
        public int Add(int count)
        {
            // The builder checks its byte budget before it adds rows. This check only keeps the arithmetic safe.
            var end = (long)Length + count;
            if (count < 0 || end > MaxBytes)
            {
                throw Error($"The SimData is larger than the limit of {MaxBytes.ToString("N0", CultureInfo.InvariantCulture)} bytes.");
            }

            var position = Length;
            if (end > _data.Length)
            {
                var size = (int)Math.Max(end, Math.Min(MaxBytes, 2L * _data.Length));
                Array.Resize(ref _data, size);
            }

            Length += count;
            return position;
        }

        public void Write(int position, ReadOnlySpan<byte> bytes) => bytes.CopyTo(_data.AsSpan(position, bytes.Length));

        public void WriteUInt32(int position, uint value) =>
            BinaryPrimitives.WriteUInt32LittleEndian(_data.AsSpan(position, 4), value);

        public void WriteInt32(int position, int value) =>
            BinaryPrimitives.WriteInt32LittleEndian(_data.AsSpan(position, 4), value);
    }

    /// <summary>Builds the tables of one document and writes them.</summary>
    private sealed class Builder
    {
        private readonly Dictionary<string, Schema> _schemas = new(StringComparer.Ordinal);
        private readonly List<Schema> _schemaOrder = [];
        private readonly Dictionary<Schema, Table> _objectTables = [];
        private readonly List<Table> _objectOrder = [];
        private readonly Dictionary<SimDataType, Table> _valueTables = [];
        private readonly List<Table> _valueOrder = [];
        private int _values;
        private long _bytes;

        public byte[] Build(XDocument document)
        {
            var root = document.Root ?? throw Error("The SimData XML has no root element.");
            if (root.Name != "SimData")
            {
                throw Error($"The root element on line {Line(root)} is <{Cut(root.Name)}>. It must be <SimData>.");
            }

            var version = HexAttribute(root, "version");
            var u = HexAttribute(root, "u");
            if (version is not (0x100 or 0x101))
            {
                throw Error($"The version on line {Line(root)} is 0x{version:X8}. It must be 0x00000100 or 0x00000101.");
            }

            if (version == 0x100 && u != 0)
            {
                throw Error($"The attribute 'u' on line {Line(root)} must be 0x00000000 for version 0x00000100.");
            }

            // A second block or an unknown child would be lost with no message: its instances or schemas would not
            // be in the binary form.
            var seen = new HashSet<XName>();
            foreach (var child in root.Elements())
            {
                if (child.Name != "Instances" && child.Name != "Schemas")
                {
                    throw Error($"The element <{Cut(child.Name)}> on line {Line(child)} cannot be in <SimData>. <SimData> "
                        + "holds one <Instances> and one <Schemas>.");
                }

                if (!seen.Add(child.Name))
                {
                    throw Error($"The element <{Cut(child.Name)}> on line {Line(child)} is there two times. <SimData> holds "
                        + "one <Instances> and one <Schemas>.");
                }
            }

            CheckNoText(root);
            CheckAttributes(root, RootAttributes);
            ReadSchemas(RequiredChild(root, "Schemas"));

            var instances = RequiredChild(root, "Instances");
            CheckNoText(instances);
            CheckAttributes(instances, NoAttributes);
            foreach (var instance in instances.Elements())
            {
                AddInstance(instance);
            }

            return Write(version, u);
        }

        private void ReadSchemas(XElement schemas)
        {
            CheckNoText(schemas);
            CheckAttributes(schemas, NoAttributes);
            foreach (var element in schemas.Elements())
            {
                CheckName(element, "Schema");
                CheckNoText(element);
                CheckAttributes(element, SchemaAttributes);
                var schema = new Schema(NameAttribute(element, "schema"), HexAttribute(element, "schema_hash"));
                if (!_schemas.TryAdd(schema.Name, schema))
                {
                    throw Error($"The schema '{Cut(schema.Name)}' on line {Line(element)} is there two times.");
                }

                _schemaOrder.Add(schema);

                // Each column is at its alignment. The row size is a multiple of the largest alignment.
                var offset = 0L;
                var alignment = 1;
                var columns = RequiredChild(element, "Columns");
                CheckNoText(columns);
                CheckAttributes(columns, NoAttributes);
                foreach (var columnElement in columns.Elements())
                {
                    CheckName(columnElement, "Column");
                    CheckNoText(columnElement);
                    CheckAttributes(columnElement, ColumnAttributes);
                    var name = NameAttribute(columnElement, "column");
                    var typeName = RequiredAttribute(columnElement, "type");
                    if (!SimDataTypes.TryParse(typeName, out var type))
                    {
                        throw Error($"The column '{Cut(name)}' on line {Line(columnElement)} has the unknown type "
                            + $"'{Cut(typeName)}'.");
                    }

                    var flags = HexAttribute(columnElement, "flags");
                    if (flags > ushort.MaxValue)
                    {
                        throw Error($"The flags of the column '{Cut(name)}' on line {Line(columnElement)} are larger "
                            + "than 0x0000FFFF.");
                    }

                    offset = AlignUp(offset, SimDataTypes.Alignment(type));
                    if (offset > int.MaxValue - 16)
                    {
                        throw Error($"The schema '{Cut(schema.Name)}' on line {Line(element)} has too many columns.");
                    }

                    var column = new Column(name, type, (ushort)flags, (int)offset);
                    if (!schema.ByName.TryAdd(name, column))
                    {
                        throw Error($"The column '{Cut(name)}' on line {Line(columnElement)} is there two times.");
                    }

                    schema.Columns.Add(column);
                    offset += SimDataTypes.Size(type);
                    alignment = Math.Max(alignment, SimDataTypes.Alignment(type));
                }

                // A row of a schema with no columns has no bytes. Objects of such a schema would all have one
                // position, and a table of them would start where the next table starts, so the binary form could
                // not tell them apart. No SimData of the game of December 2026, of the checked mods or of the export
                // of Sims 4 Studio has such a schema.
                if (schema.Columns.Count == 0)
                {
                    throw Error($"The schema '{Cut(schema.Name)}' on line {Line(element)} has no columns. A row of such a "
                        + "schema has no bytes, and the binary form cannot tell its objects apart.");
                }

                schema.RowSize = (int)AlignUp(offset, alignment);
            }
        }

        private void AddInstance(XElement instance)
        {
            CheckName(instance, "I");
            CheckAttributes(instance, InstanceAttributes);
            var name = NameAttribute(instance, "instance");
            var type = instance.Attribute("type")?.Value;
            if (type is not (null or "Object"))
            {
                throw Error($"The instance '{Cut(name)}' on line {Line(instance)} has the type '{Cut(type)}'. It must be "
                    + "'Object'.");
            }

            var (table, position) = AddRow(SimDataType.Object, RequiredAttribute(instance, "schema"), instance, name);
            if (table.Name is not null && table.Name != name)
            {
                throw Error($"The instance '{Cut(name)}' on line {Line(instance)} has the schema of the instance "
                    + $"'{Cut(table.Name)}'. Two instances with one schema must have the same name.");
            }

            table.Name = name;
            CountValue(instance, 0);
            FillObject(instance, table, position, 0);
        }

        /// <summary>Counts one value and stops a document that is too large or too deep.</summary>
        private void CountValue(XElement element, int depth)
        {
            if (depth > MaxDepth)
            {
                throw Error($"The value on line {Line(element)} is nested more than {MaxDepth} levels deep.");
            }

            if (++_values > MaxValues)
            {
                throw Error($"The value on line {Line(element)} is more than the limit of {MaxValues.ToString("N0", CultureInfo.InvariantCulture)} values.");
            }
        }

        private Schema FindSchema(string name, XElement element) =>
            _schemas.TryGetValue(name, out var schema)
                ? schema
                : throw Error($"The schema '{Cut(name)}' on line {Line(element)} does not exist.");

        /// <summary>
        /// Adds an empty row to the table of the type, or of the schema for an object. <paramref name="instance"/> is
        /// the name of an instance, or null for an object inside a value.
        /// </summary>
        /// <remarks>
        /// The table of an instance gets its name, and the reader shows every row of a named table as an instance.
        /// So an object inside a value cannot have the schema of an instance: it would come back as one more
        /// instance. No SimData of the game of December 2026 or of the mods that were checked has such an object.
        /// </remarks>
        private (Table Table, int Position) AddRow(SimDataType type, string? schemaName, XElement element,
            string? instance = null)
        {
            Table? table;
            if (type == SimDataType.Object)
            {
                var schema = FindSchema(
                    schemaName ?? throw Error($"The object on line {Line(element)} has no 'schema' attribute."),
                    element);
                if (!_objectTables.TryGetValue(schema, out table))
                {
                    table = new Table(type, schema, schema.RowSize);
                    _objectTables.Add(schema, table);
                    _objectOrder.Add(table);
                }

                if (instance is not null && table.NestedLine > 0)
                {
                    throw Error($"The instance '{Cut(instance)}' on line {Line(element)} has the schema '{Cut(schema.Name)}' "
                        + $"of the object on line {table.NestedLine}, which is inside a value. An object inside a "
                        + "value cannot have the schema of an instance.");
                }

                if (instance is null)
                {
                    if (table.Name is not null)
                    {
                        throw Error($"The object on line {Line(element)} has the schema '{Cut(schema.Name)}' of the "
                            + $"instance '{Cut(table.Name)}'. An object inside a value cannot have the schema of an "
                            + "instance.");
                    }

                    if (table.NestedLine == 0)
                    {
                        table.NestedLine = Line(element);
                    }
                }
            }
            else
            {
                table = ValueTable(type);
            }

            Reserve(table.RowSize, element);
            table.RowCount++;
            return (table, table.Add(table.RowSize));
        }

        /// <summary>
        /// Stops the conversion when <paramref name="count"/> more bytes of rows would pass <see cref="MaxBytes"/>.
        /// </summary>
        private void CheckBudget(long count, XElement element)
        {
            if (count > MaxBytes - _bytes)
            {
                throw Error($"The element on line {Line(element)} makes the SimData larger than the limit of "
                    + $"{MaxBytes.ToString("N0", CultureInfo.InvariantCulture)} bytes.");
            }
        }

        private void Reserve(long count, XElement element)
        {
            CheckBudget(count, element);
            _bytes += count;
        }

        private Table ValueTable(SimDataType type)
        {
            if (!_valueTables.TryGetValue(type, out var table))
            {
                table = new Table(type, null, SimDataTypes.Size(type));
                _valueTables.Add(type, table);
                _valueOrder.Add(table);
            }

            return table;
        }

        /// <summary>Fills the columns of an object row, in row order.</summary>
        private void FillObject(XElement element, Table table, int position, int depth)
        {
            CheckNoText(element);
            var schema = table.Schema!;
            var values = new Dictionary<string, XElement>(StringComparer.Ordinal);
            foreach (var child in element.Elements())
            {
                var name = RequiredAttribute(child, "name");
                if (!schema.ByName.ContainsKey(name))
                {
                    throw Error($"The column '{Cut(name)}' on line {Line(child)} is not in the schema '{Cut(schema.Name)}'.");
                }

                if (!values.TryAdd(name, child))
                {
                    throw Error($"The column '{Cut(name)}' on line {Line(child)} has a value two times.");
                }
            }

            foreach (var column in schema.Columns)
            {
                if (!values.TryGetValue(column.Name, out var value))
                {
                    throw Error($"The element <{Cut(element.Name)}> on line {Line(element)} has no value for the column "
                        + $"'{Cut(column.Name)}' of the schema '{Cut(schema.Name)}'.");
                }

                FillValue(column.Type, value, table, position + column.Offset, depth + 1, item: false);
            }
        }

        /// <summary>
        /// Fills a row of its own table: an item of a vector or the value of a variant. An object is the row itself.
        /// </summary>
        private void FillRow(SimDataType type, XElement element, Table table, int position, int depth)
        {
            if (type != SimDataType.Object)
            {
                FillValue(type, element, table, position, depth, item: true);
                return;
            }

            CountValue(element, depth);
            CheckName(element, "U");
            CheckAttributes(element, ItemObjectAttributes);
            FillObject(element, table, position, depth);
        }

        /// <summary>
        /// Fills the value of one column at <paramref name="position"/> of a row. <paramref name="item"/> is true for an
        /// item of a vector or the value of a variant, which has a type and no name.
        /// </summary>
        private void FillValue(SimDataType type, XElement element, Table table, int position, int depth, bool item)
        {
            CountValue(element, depth);
            // The one check of the element name of a value: the cases below rely on it.
            CheckName(element, type switch
            {
                SimDataType.Object => "U",
                SimDataType.Vector => "L",
                SimDataType.Variant => "V",
                _ => "T",
            });
            CheckAttributes(element, ValueAttributes(type, item));
            switch (type)
            {
                case SimDataType.Object:
                {
                    var (target, targetPosition) = AddRow(type, element.Attribute("schema")?.Value, element);
                    table.References.Add(new Reference(position, target, targetPosition));
                    FillObject(element, target, targetPosition, depth);
                    break;
                }

                case SimDataType.Vector:
                    FillVector(element, table, position, depth);
                    break;

                case SimDataType.Variant:
                    FillVariant(element, table, position, depth);
                    break;

                case SimDataType.String:
                case SimDataType.HashedString:
                {
                    CheckText(element);
                    var text = element.Value;
                    var characters = ValueTable(SimDataType.Char8);
                    var bytes = Encoding.UTF8.GetBytes(text);
                    Reserve(bytes.Length + 1L, element);
                    var textPosition = characters.Add(bytes.Length + 1);
                    characters.Write(textPosition, bytes);
                    characters.RowCount += bytes.Length + 1;
                    table.References.Add(new Reference(position, characters, textPosition));
                    if (type == SimDataType.HashedString)
                    {
                        table.WriteUInt32(position + 4, FnvHash.Fnv32Lower(text));
                    }

                    break;
                }

                default:
                    CheckText(element);
                    WriteNumber(type, element, table, position);
                    break;
            }
        }

        private void FillVector(XElement element, Table table, int position, int depth)
        {
            CheckNoText(element);
            var items = element.Elements().ToList();
            if (items.Count == 0)
            {
                table.WriteUInt32(position, NullOffset);
                return;
            }

            if (items.Count > MaxValues - _values)
            {
                throw Error($"The vector on line {Line(element)} has more than the limit of {MaxValues.ToString("N0", CultureInfo.InvariantCulture)} values.");
            }

            var type = ItemType(items[0]);
            var schema = items[0].Attribute("schema")?.Value;
            foreach (var item in items)
            {
                if (ItemType(item) != type)
                {
                    throw Error($"The items of the vector on line {Line(element)} do not all have one type. "
                        + $"The item on line {Line(item)} is different.");
                }

                if (type == SimDataType.Object && item.Attribute("schema")?.Value != schema)
                {
                    throw Error($"The items of the vector on line {Line(element)} do not all have one schema. "
                        + $"The item on line {Line(item)} is different.");
                }
            }

            // All rows of the vector are added before any item is filled, so a wide schema and many empty items
            // could allocate much memory before an error in an item stops the conversion. Check the size first.
            var rowSize = type != SimDataType.Object ? SimDataTypes.Size(type)
                : schema is not null ? FindSchema(schema, items[0]).RowSize
                : 0;
            CheckBudget((long)items.Count * rowSize, element);

            // The rows of all items come first, so that they are next to each other. Then each item is filled.
            var rows = new List<(Table Table, int Position)>(items.Count);
            foreach (var item in items)
            {
                rows.Add(AddRow(type, schema, item));
            }

            table.References.Add(new Reference(position, rows[0].Table, rows[0].Position));
            table.WriteInt32(position + 4, items.Count);
            for (var i = 0; i < items.Count; i++)
            {
                FillRow(type, items[i], rows[i].Table, rows[i].Position, depth + 1);
            }
        }

        private void FillVariant(XElement element, Table table, int position, int depth)
        {
            CheckNoText(element);
            table.WriteUInt32(position, NullOffset);
            table.WriteUInt32(position + 4, HexAttribute(element, "variant"));

            // A variant with a schema holds an object, and its children are the columns of that object.
            var schema = element.Attribute("schema")?.Value;
            if (schema is not null)
            {
                var (target, targetPosition) = AddRow(SimDataType.Object, schema, element);
                table.References.Add(new Reference(position, target, targetPosition));
                FillObject(element, target, targetPosition, depth);
                return;
            }

            var children = element.Elements().ToList();
            if (children.Count == 0)
            {
                return;
            }

            if (children.Count > 1)
            {
                throw Error($"The variant on line {Line(element)} has more than one value.");
            }

            var child = children[0];
            var type = ItemType(child);
            var (valueTable, valuePosition) = AddRow(type, child.Attribute("schema")?.Value, child);
            table.References.Add(new Reference(position, valueTable, valuePosition));
            FillRow(type, child, valueTable, valuePosition, depth + 1);
        }

        /// <summary>The type of an item of a vector or of the value of a variant, from its 'type' attribute.</summary>
        private static SimDataType ItemType(XElement item)
        {
            var name = RequiredAttribute(item, "type");
            return SimDataTypes.TryParse(name, out var type)
                ? type
                : throw Error($"The value on line {Line(item)} has the unknown type '{Cut(name)}'.");
        }

        private static void CheckText(XElement element)
        {
            if (element.HasElements)
            {
                throw Error($"The value on line {Line(element)} holds elements. It must hold only text.");
            }
        }

        private static void WriteNumber(SimDataType type, XElement element, Table table, int position)
        {
            // The value is built in a buffer of its own and then copied to the row.
            Span<byte> slot = stackalloc byte[16];
            slot = slot[..SimDataTypes.Size(type)];
            var text = element.Value.Trim();
            var valid = type switch
            {
                SimDataType.Boolean => TryBoolean(text, slot),
                SimDataType.Char8 or SimDataType.UInt8 => TryUnsigned(text, byte.MaxValue, slot),
                SimDataType.Int8 => TrySigned(text, sbyte.MinValue, sbyte.MaxValue, slot),
                SimDataType.Int16 => TrySigned(text, short.MinValue, short.MaxValue, slot),
                SimDataType.UInt16 => TryUnsigned(text, ushort.MaxValue, slot),
                SimDataType.Int32 => TrySigned(text, int.MinValue, int.MaxValue, slot),
                SimDataType.UInt32 or SimDataType.LocalizationKey => TryUnsigned(text, uint.MaxValue, slot),
                SimDataType.Int64 => TrySigned(text, long.MinValue, long.MaxValue, slot),
                SimDataType.UInt64 or SimDataType.TableSetReference => TryUnsigned(text, ulong.MaxValue, slot),
                SimDataType.Single => TryFloats(text, 1, slot),
                SimDataType.Float2 => TryFloats(text, 2, slot),
                SimDataType.Float3 => TryFloats(text, 3, slot),
                SimDataType.Float4 => TryFloats(text, 4, slot),
                SimDataType.ResourceKey => TryResourceKey(text, slot),
                _ => false,
            };

            if (!valid)
            {
                throw type is SimDataType.Single or SimDataType.Float2 or SimDataType.Float3 or SimDataType.Float4
                    && FloatsParse(text)
                    ? Error($"The value '{Cut(text)}' on line {Line(element)} does not fit in a float: it is too large, or "
                        + "too small and not zero.")
                    : Error($"The value '{Cut(text)}' on line {Line(element)} is not a valid {Cut(type)}.{Hint(type)}");
            }

            table.Write(position, slot);
        }

        private static string Hint(SimDataType type) => type switch
        {
            SimDataType.Boolean => " It must be 0 or 1.",
            SimDataType.LocalizationKey => " It must be a number like 0x0000001F.",
            SimDataType.Float2 => " It must be 2 numbers with commas between them.",
            SimDataType.Float3 => " It must be 3 numbers with commas between them.",
            SimDataType.Float4 => " It must be 4 numbers with commas between them.",
            SimDataType.ResourceKey => " It must be like 00B2D882-00000000-0000000000000001 (type, group, instance).",
            _ => "",
        };

        private static bool TryBoolean(string text, Span<byte> slot)
        {
            if (text is not ("0" or "1"))
            {
                return false;
            }

            slot[0] = text == "1" ? (byte)1 : (byte)0;
            return true;
        }

        /// <summary>Reads a decimal number, or a hexadecimal number that starts with 0x.</summary>
        private static bool TryParseUnsigned(string text, out ulong value)
        {
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                return ulong.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,
                    out value);
            }

            return ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryUnsigned(string text, ulong max, Span<byte> slot)
        {
            if (!TryParseUnsigned(text, out var value) || value > max)
            {
                return false;
            }

            WriteLittleEndian(value, slot);
            return true;
        }

        private static bool TrySigned(string text, long min, long max, Span<byte> slot)
        {
            long value;
            if (TryParseUnsigned(text, out var unsigned))
            {
                if (unsigned > (ulong)max)
                {
                    return false;
                }

                value = (long)unsigned;
            }
            else if (!text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value))
            {
                if (value < min || value > max)
                {
                    return false;
                }
            }
            else
            {
                return false;
            }

            WriteLittleEndian((ulong)value, slot);
            return true;
        }

        /// <summary>Writes the low bytes of <paramref name="value"/>, as many as the slot holds.</summary>
        private static void WriteLittleEndian(ulong value, Span<byte> slot)
        {
            for (var i = 0; i < slot.Length; i++)
            {
                slot[i] = (byte)(value >> (8 * i));
            }
        }

        /// <summary>True when each number of <paramref name="text"/> parses: a refusal is then for a value that does not fit.</summary>
        private static bool FloatsParse(string text)
        {
            foreach (var part in text.Split(','))
            {
                if (!float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool TryFloats(string text, int count, Span<byte> slot)
        {
            var parts = text.Split(',');
            if (parts.Length != count)
            {
                return false;
            }

            for (var i = 0; i < count; i++)
            {
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                    || !FitsInAFloat(parts[i].Trim(), value))
                {
                    return false;
                }

                BinaryPrimitives.WriteSingleLittleEndian(slot[(4 * i)..], value);
            }

            return true;
        }

        /// <summary>
        /// False for a number that does not fit in a float: <c>float.TryParse</c> gives infinity for <c>1e39</c> and 0
        /// for <c>1e-50</c>, and the file would hold another value than the text. A text with no digit that gives
        /// infinity or NaN names that value (<c>Infinity</c>, which the decoder writes, <c>-infinity</c>, <c>NaN</c>,
        /// <c>-NaN</c>, as .NET reads them with the invariant culture), so it is valid. The SimData of Sims 4 Studio holds none of them.
        /// </summary>
        private static bool FitsInAFloat(string text, float value)
        {
            if (float.IsInfinity(value) || float.IsNaN(value))
            {
                foreach (var c in text)
                {
                    if (char.IsAsciiDigit(c))
                    {
                        return false;
                    }
                }

                return true;
            }

            if (value != 0)
            {
                return true;
            }

            // The value is 0. The text must be a zero: no digit from 1 to 9 before the exponent.
            foreach (var c in text)
            {
                if (c is 'e' or 'E')
                {
                    break;
                }

                if (c is >= '1' and <= '9')
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Reads TTTTTTTT-GGGGGGGG-IIIIIIIIIIIIIIII. The game stores instance, type, group.</summary>
        private static bool TryResourceKey(string text, Span<byte> slot)
        {
            var parts = text.Split('-');
            if (parts.Length != 3
                || !uint.TryParse(parts[0], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var type)
                || !uint.TryParse(parts[1], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var group)
                || !ulong.TryParse(parts[2], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,
                    out var instance))
            {
                return false;
            }

            BinaryPrimitives.WriteUInt64LittleEndian(slot, instance);
            BinaryPrimitives.WriteUInt32LittleEndian(slot[8..], type);
            BinaryPrimitives.WriteUInt32LittleEndian(slot[12..], group);
            return true;
        }

        /// <summary>Gives each table, schema and name its place, and writes the binary form.</summary>
        private byte[] Write(uint version, uint u)
        {
            List<Table> tables = [.. _objectOrder, .. _valueOrder];

            // A table starts at a multiple of 16, and then moves by -position & (rowSize - 1). For a row size that
            // is not a power of two this is not a normal alignment, but the game files need exactly this formula.
            // Each row size is at least 1, because a schema has at least one column.
            long position = HeaderSize + ((long)TableEntrySize * tables.Count);
            foreach (var table in tables)
            {
                position = AlignUp(position, 16);
                position += -position & (table.RowSize - 1);

                table.Position = CheckSize(position);
                position += table.Length;
            }

            var schemaList = CheckSize(AlignUp(position, 16));
            position = schemaList + ((long)SchemaEntrySize * _schemaOrder.Count);
            for (var i = 0; i < _schemaOrder.Count; i++)
            {
                _schemaOrder[i].EntryPosition = schemaList + (SchemaEntrySize * i);
                _schemaOrder[i].ColumnsPosition = CheckSize(position);
                position += (long)ColumnEntrySize * _schemaOrder[i].Columns.Count;
            }

            // The names follow with no padding: for each schema the column names in row order and then the schema
            // name, then the table names. An equal name is stored once.
            var namesStart = CheckSize(position);
            var names = new Dictionary<string, int>(StringComparer.Ordinal);
            var nameBytes = new List<byte>();
            void AddName(string name)
            {
                if (names.TryAdd(name, CheckSize((long)namesStart + nameBytes.Count)))
                {
                    nameBytes.AddRange(Encoding.UTF8.GetBytes(name));
                    nameBytes.Add(0);
                }
            }

            foreach (var schema in _schemaOrder)
            {
                foreach (var column in schema.Columns)
                {
                    AddName(column.Name);
                }

                AddName(schema.Name);
            }

            foreach (var table in tables)
            {
                if (table.Name is not null)
                {
                    AddName(table.Name);
                }
            }

            var output = new byte[CheckSize((long)namesStart + nameBytes.Count)];
            var span = output.AsSpan();

            "DATA"u8.CopyTo(span);
            WriteUInt32(span, 4, version);
            WriteUInt32(span, 8, HeaderSize - 8);
            WriteUInt32(span, 12, (uint)tables.Count);
            WriteUInt32(span, 16, (uint)(schemaList - 16));
            WriteUInt32(span, 20, (uint)_schemaOrder.Count);
            WriteUInt32(span, 24, u);

            // Each offset is relative to its own position.
            for (var i = 0; i < tables.Count; i++)
            {
                var table = tables[i];
                var entry = HeaderSize + (TableEntrySize * i);
                WriteUInt32(span, entry, table.Name is null ? NullOffset : (uint)(names[table.Name] - entry));
                WriteUInt32(span, entry + 4, FnvHash.Fnv32Lower(table.Name ?? ""));
                WriteUInt32(span, entry + 8,
                    table.Schema is null ? NullOffset : (uint)(table.Schema.EntryPosition - (entry + 8)));
                WriteUInt32(span, entry + 12, (uint)table.Type);
                WriteUInt32(span, entry + 16, (uint)table.RowSize);
                WriteUInt32(span, entry + 20, (uint)(table.Position - (entry + 20)));
                WriteUInt32(span, entry + 24, (uint)table.RowCount);

                table.Data.CopyTo(span[table.Position..]);
                foreach (var reference in table.References)
                {
                    var from = table.Position + reference.Position;
                    var to = reference.Target.Position + reference.TargetPosition;
                    WriteUInt32(span, from, (uint)(to - from));
                }
            }

            foreach (var schema in _schemaOrder)
            {
                var entry = schema.EntryPosition;
                WriteUInt32(span, entry, (uint)(names[schema.Name] - entry));
                WriteUInt32(span, entry + 4, FnvHash.Fnv32Lower(schema.Name));
                WriteUInt32(span, entry + 8, schema.Hash);
                WriteUInt32(span, entry + 12, (uint)schema.RowSize);
                WriteUInt32(span, entry + 16, (uint)(schema.ColumnsPosition - (entry + 16)));
                WriteUInt32(span, entry + 20, (uint)schema.Columns.Count);

                // The column list is sorted by the hash of the name. OrderBy keeps the row order of equal hashes.
                var columnEntry = schema.ColumnsPosition;
                foreach (var column in schema.Columns.OrderBy(column => FnvHash.Fnv32Lower(column.Name)))
                {
                    WriteUInt32(span, columnEntry, (uint)(names[column.Name] - columnEntry));
                    WriteUInt32(span, columnEntry + 4, FnvHash.Fnv32Lower(column.Name));
                    BinaryPrimitives.WriteUInt16LittleEndian(span[(columnEntry + 8)..], (ushort)column.Type);
                    BinaryPrimitives.WriteUInt16LittleEndian(span[(columnEntry + 10)..], column.Flags);
                    WriteUInt32(span, columnEntry + 12, (uint)column.Offset);
                    WriteUInt32(span, columnEntry + 16, NullOffset);
                    columnEntry += ColumnEntrySize;
                }
            }

            nameBytes.CopyTo(output, namesStart);
            return output;
        }

        private static void WriteUInt32(Span<byte> span, int position, uint value) =>
            BinaryPrimitives.WriteUInt32LittleEndian(span[position..], value);

        private static int CheckSize(long position) =>
            position <= MaxBytes
                ? (int)position
                : throw Error($"The binary form of the SimData would be larger than the limit of {MaxBytes.ToString("N0", CultureInfo.InvariantCulture)} bytes.");
    }
}
