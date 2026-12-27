// Source: legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 48-72, 211-236, 416-427
// and 572-593 for the structures, and game data of December 2026 for the rest.
// Legacy has no XML form: it shows SimData as tables in the property grid. The XML form is the form that Sims 4 Studio
// exports, and its details (attribute order, "/>" with no space, the text of each type) come from 83,399 files that
// Sims 4 Studio exported from the game of December 2026.

namespace TS4Tools.Wrappers;

/// <summary>
/// Converts binary SimData to the XML form of Sims 4 Studio.
/// </summary>
/// <remarks>
/// The reader validates each offset, count and size against the data. A damaged or hostile file cannot make it loop,
/// nest without a limit or allocate without a limit: it counts each value and each level against
/// <see cref="SimDataEncoder.MaxValues"/> and <see cref="SimDataEncoder.MaxDepth"/>, as the encoder does, and the XML
/// text against <see cref="MaxXmlBytes"/>. A row can be shared by many references, so a small file could otherwise
/// give a very large text.
/// </remarks>
internal static class SimDataDecoder
{
    /// <summary>
    /// The largest number of bytes of the XML text, and of the names and texts that the reader reads from the data.
    /// It is the largest resource that a package can hold.
    /// </summary>
    public const int MaxXmlBytes = PackageLimits.MaxResourceSize;

    /// <summary>
    /// The longest name of a schema, a column or a table, in bytes. The longest name of the SimData of the game of
    /// December 2026 and of the checked mods (330,302 SimData) has 104 bytes, so the limit has a margin of almost 40.
    /// </summary>
    /// <remarks>
    /// Many entries can share one name, and the XML repeats a column name for each value. Without a limit a name of
    /// 1 MB made each column cost 1 MB.
    /// </remarks>
    public const int MaxNameBytes = 4 * 1024;

    private const uint NullOffset = 0x80000000;
    private const int HeaderSize = 32;
    private const int TableEntrySize = 28;
    private const int SchemaEntrySize = 24;
    private const int ColumnEntrySize = 20;

    /// <summary>
    /// Converts binary SimData to XML text: UTF-8 with no byte order mark, <c>\n</c> line ends and an indent of two
    /// spaces.
    /// </summary>
    /// <exception cref="ResourceFormatException">
    /// The data is not valid SimData, it holds a value that the XML form cannot hold, or it passes a limit.
    /// </exception>
    public static byte[] Decode(ReadOnlyMemory<byte> data) => new Reader(data, exact: false).Read();

    /// <summary>
    /// Converts binary SimData to XML text, as <see cref="Decode"/> does, for data that the XML can give back
    /// exactly. It stops with <see cref="ResourceFormatException"/> as soon as the XML cannot give back the data:
    /// when a row or a text is reached a second time, because the encoder writes each value of the XML in a row of its
    /// own, when a row of a table is reached by no value, because the XML holds no such row (the rows of a table of type
    /// Char8 are characters: the texts and the Char8 values), or when the XML text
    /// passes <see cref="SimDataXml.MaxExactXmlBytes"/>.
    /// </summary>
    /// <remarks>
    /// Many references to the same rows are valid SimData, and <see cref="Decode"/> writes each of them. A small file
    /// can so give XML text up to <see cref="MaxXmlBytes"/> (a file of 21 KB took 1.7 GB of memory and 6 seconds). For
    /// <see cref="SimDataXml.TryToExactXml"/> such text is of no use, because its answer would be false. One SimData of
    /// the game of December 2026 shares a row: <c>lifeMilestone_Life_AdoptedHorse</c> of EP14 (issue #343), where the
    /// offset of a list is wrong. No other SimData of that game or of the mods that were checked shares a row, and
    /// none shares a text.
    /// </remarks>
    public static byte[] DecodeExact(ReadOnlyMemory<byte> data) => new Reader(data, exact: true).Read();

    private static ResourceFormatException Error(string message) => new(message);

    private static string Cut(string text) => SimDataEncoder.Cut(text);

    private sealed class Column(string name, SimDataType type, ushort flags, int offset)
    {
        public string Name { get; } = name;
        public SimDataType Type { get; } = type;
        public ushort Flags { get; } = flags;

        /// <summary>The position of the value in the row.</summary>
        public int Offset { get; } = offset;
    }

    private sealed class Schema(string name, uint hash, int rowSize, Column[] columns)
    {
        public string Name { get; } = name;
        public uint Hash { get; } = hash;
        public int RowSize { get; } = rowSize;

        /// <summary>The columns in row order.</summary>
        public Column[] Columns { get; } = columns;
    }

    private sealed class Table(int namePosition, Schema? schema, SimDataType type, int rowSize, int start, int rowCount)
    {
        /// <summary>The position of the name in the data, or -1 for a table with no name.</summary>
        public int NamePosition { get; } = namePosition;

        public Schema? Schema { get; } = schema;
        public SimDataType Type { get; } = type;
        public int RowSize { get; } = rowSize;

        /// <summary>The position of the first row in the data.</summary>
        public int Start { get; } = start;

        public int RowCount { get; } = rowCount;

        /// <summary>The position after the last row.</summary>
        public int End => Start + (RowSize * RowCount);
    }

    private sealed class Reader(ReadOnlyMemory<byte> memory, bool exact)
    {
        private readonly ReadOnlyMemory<byte> _memory = memory;
        private readonly Dictionary<int, string> _names = [];
        private readonly Dictionary<int, string> _texts = [];

        // The bytes of the texts in _texts. Texts can overlap (each a later start in one long text), so the cache
        // stops at the length of the data, and a text past that is read again at each use.
        private long _cachedTextBytes;
        private readonly Output _output = new(exact ? SimDataXml.MaxExactXmlBytes(memory.Length) : MaxXmlBytes);

        // In the exact mode: the bytes of the rows and texts that the XML holds already.
        private readonly BitArray? _reached = exact ? new BitArray(memory.Length) : null;
        private Table[] _tables = [];

        // The tables that hold at least one row, sorted by position, to find the table of an offset.
        private Table[] _byPosition = [];


        private int _values;
        private long _scanned;

        // The bytes of all names read. Names at different positions do not overlap in real data, so they cannot hold
        // more bytes than the data. Names that overlap (each a later start in one long name) could otherwise make each
        // entry read a long name.
        private long _nameBytes;

        // The most bytes of text that the reader reads: the XML holds each of them at least once.
        private readonly long _maxScanned = exact ? SimDataXml.MaxExactXmlBytes(memory.Length) : MaxXmlBytes;

        private ReadOnlySpan<byte> Data => _memory.Span;

        public byte[] Read()
        {
            if (Data.Length < HeaderSize || !Data[..4].SequenceEqual("DATA"u8))
            {
                throw Error("The data is not SimData: it does not start with a DATA header of 32 bytes.");
            }

            var version = UInt32(4);
            if (version is not (0x100 or 0x101))
            {
                throw Error($"The SimData version is 0x{version.ToString("X8", CultureInfo.InvariantCulture)}. "
                    + "Only 0x00000100 and 0x00000101 have an XML form.");
            }

            // Only version 0x101 has the field u. The XML form gives 0 for version 0x100.
            var u = version == 0x101 ? UInt32(24) : 0;
            var (schemas, schemaOrder) = ReadSchemas();
            ReadTables(schemas);

            _output.Raw("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<SimData version=\""u8);
            _output.Hex32(version);
            _output.Raw("\" u=\""u8);
            _output.Hex32(u);
            _output.Raw("\">\n"u8);
            WriteInstances();
            CheckAllRowsReached();
            WriteSchemas(schemaOrder);
            _output.Raw("</SimData>\n"u8);
            return _output.ToArray();
        }

        private uint UInt32(int position) => BinaryPrimitives.ReadUInt32LittleEndian(Data[position..]);

        /// <summary>
        /// Reads the offset at <paramref name="position"/>. It is relative to its own position. Returns -1 for the
        /// null offset.
        /// </summary>
        private int Offset(int position, string what)
        {
            if (position < 0 || position > Data.Length - 4)
            {
                throw Error($"The {what} at 0x{Hex(position)} is not inside the data.");
            }

            var raw = UInt32(position);
            if (raw == NullOffset)
            {
                return -1;
            }

            var target = position + (long)(int)raw;
            if (target < 0 || target > Data.Length)
            {
                throw Error($"The {what} at 0x{Hex(position)} points outside the data.");
            }

            return (int)target;
        }

        private int RequiredOffset(int position, string what)
        {
            var target = Offset(position, what);
            return target >= 0 ? target : throw Error($"The {what} at 0x{Hex(position)} is null.");
        }

        private static string Hex(long value) => value.ToString("X", CultureInfo.InvariantCulture);

        /// <summary>Checks that a list of <paramref name="count"/> entries of <paramref name="size"/> bytes fits in the data.</summary>
        private void CheckList(int start, uint count, int size, string what)
        {
            if (start + ((long)count * size) > Data.Length)
            {
                throw Error($"The {what} list at 0x{Hex(start)} with {count.ToString(CultureInfo.InvariantCulture)} "
                    + "entries does not fit in the data.");
            }
        }

        /// <summary>
        /// Reads the schema list. The key is the position of the entry, which a table points to. The list keeps the
        /// order of the schema list, which the XML repeats: .NET does not promise an order for a dictionary.
        /// </summary>
        private (Dictionary<int, Schema> ByEntry, List<Schema> InOrder) ReadSchemas()
        {
            var list = RequiredOffset(16, "schema list offset");
            var count = UInt32(20);
            CheckList(list, count, SchemaEntrySize, "schema");

            // Two schemas can point to the same columns. The total stays below the number of column entries that
            // the data can hold, so that the columns take no more memory than the data.
            var columnBudget = (long)Data.Length / ColumnEntrySize;
            var schemas = new Dictionary<int, Schema>((int)count);
            var order = new List<Schema>((int)count);
            for (var i = 0; i < count; i++)
            {
                var entry = list + (SchemaEntrySize * i);
                var name = Name(RequiredOffset(entry, "schema name offset"));
                var hash = UInt32(entry + 8);
                var rowSize = UInt32(entry + 12);
                var columnCount = UInt32(entry + 20);
                var columnList = columnCount == 0 ? 0 : RequiredOffset(entry + 16, "column list offset");
                CheckList(columnList, columnCount, ColumnEntrySize, "column");
                columnBudget -= columnCount;
                if (columnBudget < 0)
                {
                    throw Error("The schemas of the SimData have more columns than the data can hold.");
                }

                if (rowSize > int.MaxValue)
                {
                    throw Error($"The schema '{Cut(name)}' has the row size {rowSize.ToString(CultureInfo.InvariantCulture)}, "
                        + "which is too large.");
                }

                var columns = new Column[columnCount];
                for (var c = 0; c < columnCount; c++)
                {
                    var columnEntry = columnList + (ColumnEntrySize * c);
                    var columnName = Name(RequiredOffset(columnEntry, "column name offset"));
                    var code = BinaryPrimitives.ReadUInt16LittleEndian(Data[(columnEntry + 8)..]);
                    var flags = BinaryPrimitives.ReadUInt16LittleEndian(Data[(columnEntry + 10)..]);
                    var offset = UInt32(columnEntry + 12);
                    if (!TryType(code, out var type))
                    {
                        throw Error($"The column '{Cut(columnName)}' of the schema '{Cut(name)}' has the unknown type "
                            + $"{code.ToString(CultureInfo.InvariantCulture)}.");
                    }

                    if (offset + (long)SimDataTypes.Size(type) > rowSize)
                    {
                        throw Error($"The column '{Cut(columnName)}' of the schema '{Cut(name)}' does not fit in a row of "
                            + $"{rowSize.ToString(CultureInfo.InvariantCulture)} bytes.");
                    }

                    columns[c] = new Column(columnName, type, flags, (int)offset);
                }

                // The list is sorted by the hash of the name. The XML form lists the columns in row order.
                var inRowOrder = columns.OrderBy(column => column.Offset).ToArray();
                var schema = new Schema(name, hash, (int)rowSize, inRowOrder);
                schemas.Add(entry, schema);
                order.Add(schema);
            }

            return (schemas, order);
        }

        /// <summary>
        /// The type of <paramref name="code"/>. The caller builds the message of an unknown type: a message built
        /// before the check would cost its text for each column, also when nothing is wrong.
        /// </summary>
        private static bool TryType(uint code, out SimDataType type)
        {
            type = (SimDataType)code;
            return code <= (uint)SimDataType.Variant;
        }

        private void ReadTables(Dictionary<int, Schema> schemas)
        {
            var list = RequiredOffset(8, "table list offset");
            var count = UInt32(12);
            CheckList(list, count, TableEntrySize, "table");

            _tables = new Table[count];
            for (var i = 0; i < count; i++)
            {
                var entry = list + (TableEntrySize * i);
                var namePosition = Offset(entry, "table name offset");
                var schemaPosition = Offset(entry + 8, "table schema offset");
                var code = UInt32(entry + 12);
                if (!TryType(code, out var type))
                {
                    throw Error($"The table {i.ToString(CultureInfo.InvariantCulture)} has the unknown type "
                        + $"{code.ToString(CultureInfo.InvariantCulture)}.");
                }

                var rowSize = UInt32(entry + 16);
                var start = RequiredOffset(entry + 20, "table row offset");
                var rowCount = UInt32(entry + 24);

                // A table of objects has the row size of its schema. Another table has the size of its type.
                Schema? schema = null;
                if (type == SimDataType.Object)
                {
                    if (schemaPosition < 0 || !schemas.TryGetValue(schemaPosition, out schema))
                    {
                        throw Error($"The table at 0x{Hex(entry)} holds objects, but has no schema.");
                    }

                    if (rowSize != schema.RowSize)
                    {
                        throw Error($"The table at 0x{Hex(entry)} has another row size than its schema '{Cut(schema.Name)}'.");
                    }
                }
                else if (schemaPosition >= 0 || rowSize != SimDataTypes.Size(type))
                {
                    throw Error($"The table at 0x{Hex(entry)} of {type} values has a schema or a wrong row size.");
                }

                // A row of no bytes (a schema with no columns) gives a table that starts where the next one starts,
                // and objects that all have one position, so an offset could point to more than one value. The
                // encoder refuses such a schema, and no SimData of the game of December 2026, of the checked mods or
                // of the export of Sims 4 Studio has one.
                if (rowSize == 0)
                {
                    throw Error($"The table at 0x{Hex(entry)} has rows of no bytes. The data cannot say which of its "
                        + "rows an offset points to.");
                }

                if (start + ((long)rowSize * rowCount) > Data.Length || rowCount > int.MaxValue)
                {
                    throw Error($"The rows of the table at 0x{Hex(entry)} do not fit in the data.");
                }

                _tables[i] = new Table(namePosition, schema, type, (int)rowSize, start, (int)rowCount);
            }

            // The tables must not overlap, so that each position belongs to one table at most.
            _byPosition = [.. _tables.Where(table => table.End > table.Start).OrderBy(table => table.Start)];
            for (var i = 1; i < _byPosition.Length; i++)
            {
                if (_byPosition[i].Start < _byPosition[i - 1].End)
                {
                    throw Error($"The rows of two tables overlap at 0x{Hex(_byPosition[i].Start)}.");
                }
            }
        }

        /// <summary>
        /// Finds the table of the row at <paramref name="position"/>, with a binary search.
        /// </summary>
        private Table FindTable(int position, string what)
        {
            int low = 0, high = _byPosition.Length - 1;
            while (low <= high)
            {
                var middle = low + ((high - low) / 2);
                var table = _byPosition[middle];
                if (position < table.Start)
                {
                    high = middle - 1;
                }
                else if (position >= table.End)
                {
                    low = middle + 1;
                }
                else
                {
                    if ((position - table.Start) % table.RowSize != 0)
                    {
                        throw Error($"The {what} points to 0x{Hex(position)}, which is not the start of a row.");
                    }

                    return table;
                }
            }

            throw Error($"The {what} points to 0x{Hex(position)}, which is in no table.");
        }

        /// <summary>
        /// Reads the text at <paramref name="position"/>, which ends with a zero byte. Each byte that is read counts
        /// against the limit of the XML (<see cref="MaxXmlBytes"/>, or the exact limit in the exact mode), so that many
        /// references to long texts cannot take much time. A text of more than <paramref name="maxLength"/> bytes is
        /// an error.
        /// </summary>
        private string Text(int position, string what, int maxLength = int.MaxValue)
        {
            var available = Data[position..];
            var limit = (int)Math.Min(Math.Min(available.Length, _maxScanned - _scanned + 1), maxLength + 1L);
            var length = available[..limit].IndexOf((byte)0);
            if (length < 0)
            {
                throw limit == maxLength + 1L
                    ? Error($"The {what} at 0x{Hex(position)} is longer than the limit of {maxLength.ToString("N0", CultureInfo.InvariantCulture)} bytes.")
                    : limit < available.Length
                    ? Error($"The SimData has more text than the limit of {_maxScanned.ToString("N0", CultureInfo.InvariantCulture)} bytes.")
                    : Error($"The {what} at 0x{Hex(position)} has no zero byte at its end.");
            }

            _scanned += length + 1;
            var bytes = available[..length];
            if (!Utf8.IsValid(bytes))
            {
                throw Error($"The {what} at 0x{Hex(position)} is not valid UTF-8.");
            }

            return Encoding.UTF8.GetString(bytes);
        }

        /// <summary>
        /// Reads the text of a value. Many values can point to one text: it is read and decoded once, and each value
        /// counts its bytes against the limit, as the XML holds them each time.
        /// </summary>
        private string Value(int position)
        {
            if (!_texts.TryGetValue(position, out var text))
            {
                text = Text(position, "text");
                var bytes = Encoding.UTF8.GetByteCount(text) + 1L;
                if (_cachedTextBytes + bytes <= Data.Length)
                {
                    _cachedTextBytes += bytes;
                    _texts.Add(position, text);
                }

                return text;
            }

            var length = Encoding.UTF8.GetByteCount(text) + 1L;
            if (length > _maxScanned - _scanned)
            {
                throw Error($"The SimData has more text than the limit of {_maxScanned.ToString("N0", CultureInfo.InvariantCulture)} bytes.");
            }

            _scanned += length;
            return text;
        }

        /// <summary>Reads a name. An equal position gives the same string, and is read once.</summary>
        private string Name(int position)
        {
            if (!_names.TryGetValue(position, out var name))
            {
                name = Text(position, "name", MaxNameBytes);
                _nameBytes += Encoding.UTF8.GetByteCount(name) + 1;
                if (_nameBytes > Data.Length)
                {
                    throw Error("The names of the SimData have more bytes than the data. Names that overlap are not "
                        + "valid.");
                }

                _names.Add(position, name);
            }

            return name;
        }

        /// <summary>Counts one value at <paramref name="depth"/>, as <see cref="SimDataEncoder"/> counts it.</summary>
        private void CountValue(int depth)
        {
            if (depth > SimDataEncoder.MaxDepth)
            {
                throw Error($"The values of the SimData are nested more than {SimDataEncoder.MaxDepth.ToString(CultureInfo.InvariantCulture)} levels deep.");
            }

            if (++_values > SimDataEncoder.MaxValues)
            {
                throw Error($"The SimData has more than the limit of {SimDataEncoder.MaxValues.ToString("N0", CultureInfo.InvariantCulture)} values.");
            }
        }

        /// <summary>
        /// In the exact mode, records that the XML holds the <paramref name="length"/> bytes at
        /// <paramref name="position"/>, and stops when it holds one of them already.
        /// </summary>
        private void Reach(int position, long length, string what)
        {
            if (_reached is null || length <= 0)
            {
                return;
            }

            for (var i = position; i < position + length; i++)
            {
                if (_reached[i])
                {
                    throw Error($"The {what} at 0x{Hex(position)} holds bytes that another value of the SimData holds "
                        + "too. The XML would hold them two times and would not give back the same data.");
                }

                _reached[i] = true;
            }
        }

        /// <summary>
        /// In the exact mode, stops when a row of a table is reached by no value. The rows of a table of type
        /// <see cref="SimDataType.Char8"/> are characters: the texts, and the Char8 values of a list or a variant.
        /// Characters that no value points at stop here too, with a message of their own. The names of tables,
        /// schemas and columns are in no table and do not count.
        /// </summary>
        /// <remarks>
        /// Found in game data of December 2026 (issue #343): 2 SimData of the game (<c>rankedStatistic_Fame</c> of EP06
        /// and <c>lifeMilestone_Life_AdoptedHorse</c> of EP14) hold a list of lists whose offset is one row too early,
        /// so some rows are reached by no value. The XML is a tree of values and cannot hold such a row, and the
        /// encoder writes only rows that the XML holds. This check gives the cause at once, in place of an encode that
        /// ends with a general message. Legacy s4pi has no counterpart: its writer does not run (see the file header).
        /// No SimData of that game has characters that no value points at. The message for them differs, so that
        /// the reason names what the bytes are.
        /// </remarks>
        private void CheckAllRowsReached()
        {
            if (_reached is null)
            {
                return;
            }

            var rows = default((long Missing, long First));
            var characters = default((long Missing, long First));
            foreach (var table in _tables)
            {
                ref var found = ref table.Type == SimDataType.Char8 ? ref characters : ref rows;

                // Long arithmetic, as in ReadTables, which made sure that the rows are inside the data.
                var end = table.Start + ((long)table.RowCount * table.RowSize);
                for (long i = table.Start; i < end; i++)
                {
                    if (_reached[(int)i])
                    {
                        continue;
                    }

                    // The list of tables can have another order than the rows in the data.
                    if (found.Missing++ == 0 || i < found.First)
                    {
                        found.First = i;
                    }
                }
            }

            // Rows first: a row that no value points at leaves its texts with no value too.
            var (missing, first, what) = rows.Missing > 0
                ? (rows.Missing, rows.First, "rows")
                : (characters.Missing, characters.First, "characters (texts or Char8 values)");
            if (missing > 0)
            {
                throw Error($"The SimData holds {missing.ToString(CultureInfo.InvariantCulture)} {(missing == 1 ? "byte" : "bytes")} of {what} that no "
                    + $"value points at, the first at 0x{Hex(first)}. The XML would not hold them and would not give "
                    + "back the same data.");
            }
        }

        private void WriteInstances()
        {
            // Only the table of an instance has a name. Its rows are the instances, in table order.
            var any = false;
            foreach (var table in _tables)
            {
                if (table.NamePosition < 0)
                {
                    continue;
                }

                var schema = table.Schema
                    ?? throw Error($"The table of {table.Type} values at 0x{Hex(table.Start)} has a name. Only a "
                        + "table of objects can have a name.");
                var name = Name(table.NamePosition);
                for (var row = 0; row < table.RowCount; row++)
                {
                    if (!any)
                    {
                        _output.Raw("  <Instances>\n"u8);
                        any = true;
                    }

                    CountValue(0);
                    Reach(table.Start + (row * table.RowSize), table.RowSize, "instance");
                    _output.Indent(2);
                    _output.Raw("<I name=\""u8);
                    _output.Attribute(name);
                    _output.Raw("\" schema=\""u8);
                    _output.Attribute(schema.Name);
                    _output.Raw("\" type=\"Object\""u8);
                    WriteColumns(schema, table.Start + (row * table.RowSize), 0, "I");
                }
            }

            _output.Raw(any ? "  </Instances>\n"u8 : "  <Instances/>\n"u8);
        }

        /// <summary>
        /// Writes the end of an open start tag, the columns of the object row at <paramref name="position"/> and the
        /// end tag.
        /// </summary>
        private void WriteColumns(Schema schema, int position, int depth, string tag)
        {
            if (schema.Columns.Length == 0)
            {
                _output.Raw("/>\n"u8);
                return;
            }

            _output.Raw(">\n"u8);
            foreach (var column in schema.Columns)
            {
                WriteValue(column.Type, position + column.Offset, depth + 1, column.Name);
            }

            EndTag(depth, tag);
        }

        private void EndTag(int depth, string tag)
        {
            _output.Indent(depth + 2);
            _output.Raw("</"u8);
            _output.Ascii(tag);
            _output.Raw(">\n"u8);
        }

        /// <summary>
        /// Writes a value: a column of an object when <paramref name="name"/> is not null, else an item of a vector
        /// or the value of a variant.
        /// </summary>
        private void WriteValue(SimDataType type, int position, int depth, string? name)
        {
            CountValue(depth);
            var tag = type switch
            {
                SimDataType.Object => "U",
                SimDataType.Vector => "L",
                SimDataType.Variant => "V",
                _ => "T",
            };

            _output.Indent(depth + 2);
            _output.Raw("<"u8);
            _output.Ascii(tag);
            if (name is not null)
            {
                _output.Raw(" name=\""u8);
                _output.Attribute(name);
            }
            else
            {
                _output.Raw(" type=\""u8);
                _output.Ascii(type.ToString());
            }

            _output.Raw("\""u8);
            switch (type)
            {
                case SimDataType.Object:
                {
                    var target = RequiredOffset(position, "object offset");
                    var schema = ObjectSchema(FindTable(target, "object offset"));
                    Reach(target, schema.RowSize, "object");
                    _output.Raw(" schema=\""u8);
                    _output.Attribute(schema.Name);
                    _output.Raw("\""u8);
                    WriteColumns(schema, target, depth, tag);
                    break;
                }

                case SimDataType.Vector:
                    WriteVector(position, depth);
                    break;

                case SimDataType.Variant:
                    WriteVariant(position, depth);
                    break;

                case SimDataType.String:
                case SimDataType.HashedString:
                {
                    var target = Offset(position, "text offset");
                    if (target < 0)
                    {
                        throw Error($"The text offset at 0x{Hex(position)} is null. The XML form has no null text.");
                    }

                    var text = Value(target);
                    Reach(target, Encoding.UTF8.GetByteCount(text) + 1L, "text");
                    if (text.Length == 0)
                    {
                        _output.Raw("/>\n"u8);
                        break;
                    }

                    _output.Raw(">"u8);
                    _output.Text(text);
                    _output.Raw("</T>\n"u8);
                    break;
                }

                default:
                    _output.Raw(">"u8);
                    WriteNumber(type, position);
                    _output.Raw("</T>\n"u8);
                    break;
            }
        }

        private static Schema ObjectSchema(Table table) =>
            table.Schema ?? throw Error($"An object offset points to the table of {table.Type} values at "
                + $"0x{Hex(table.Start)}.");

        private void WriteVector(int position, int depth)
        {
            var target = Offset(position, "vector offset");
            var count = UInt32(position + 4);
            if (target < 0 || count == 0)
            {
                if (target < 0 && count != 0)
                {
                    throw Error($"The vector at 0x{Hex(position)} has a null offset and {count.ToString(CultureInfo.InvariantCulture)} items.");
                }

                _output.Raw("/>\n"u8);
                return;
            }

            if (count > (uint)(SimDataEncoder.MaxValues - _values))
            {
                throw Error($"The vector at 0x{Hex(position)} has more than the limit of {SimDataEncoder.MaxValues.ToString("N0", CultureInfo.InvariantCulture)} values.");
            }

            var table = FindTable(target, "vector offset");
            if (target + ((long)count * table.RowSize) > table.End)
            {
                throw Error($"The {count.ToString(CultureInfo.InvariantCulture)} items of the vector at "
                    + $"0x{Hex(position)} do not fit in their table.");
            }

            Reach(target, count * (long)table.RowSize, "vector");
            _output.Raw(">\n"u8);
            for (var i = 0; i < count; i++)
            {
                WriteItem(table, target + (i * table.RowSize), depth + 1);
            }

            EndTag(depth, "L");
        }

        private void WriteVariant(int position, int depth)
        {
            var target = Offset(position, "variant offset");
            _output.Raw(" variant=\""u8);
            _output.Hex32(UInt32(position + 4));
            _output.Raw("\""u8);
            if (target < 0)
            {
                _output.Raw("/>\n"u8);
                return;
            }

            // A variant that holds an object has its schema and the columns of the object as children. A variant
            // that holds another value has that value as its one child.
            var table = FindTable(target, "variant offset");
            Reach(target, table.RowSize, "variant value");
            if (table.Schema is { } schema)
            {
                _output.Raw(" schema=\""u8);
                _output.Attribute(schema.Name);
                _output.Raw("\""u8);
                WriteColumns(schema, target, depth, "V");
                return;
            }

            _output.Raw(">\n"u8);
            WriteItem(table, target, depth + 1);
            EndTag(depth, "V");
        }

        /// <summary>Writes the row at <paramref name="position"/> of <paramref name="table"/> as an item.</summary>
        private void WriteItem(Table table, int position, int depth)
        {
            if (table.Schema is not { } schema)
            {
                WriteValue(table.Type, position, depth, name: null);
                return;
            }

            CountValue(depth);
            _output.Indent(depth + 2);
            _output.Raw("<U type=\"Object\" schema=\""u8);
            _output.Attribute(schema.Name);
            _output.Raw("\""u8);
            WriteColumns(schema, position, depth, "U");
        }

        private void WriteNumber(SimDataType type, int position)
        {
            var value = Data[position..];
            switch (type)
            {
                case SimDataType.Boolean:
                    if (value[0] > 1)
                    {
                        throw Error($"The Boolean at 0x{Hex(position)} is {value[0].ToString(CultureInfo.InvariantCulture)}. "
                            + "The XML form has only 0 and 1.");
                    }

                    _output.Number(value[0]);
                    break;
                case SimDataType.Char8:
                case SimDataType.UInt8:
                    _output.Number(value[0]);
                    break;
                case SimDataType.Int8:
                    _output.Number((sbyte)value[0]);
                    break;
                case SimDataType.Int16:
                    _output.Number(BinaryPrimitives.ReadInt16LittleEndian(value));
                    break;
                case SimDataType.UInt16:
                    _output.Number(BinaryPrimitives.ReadUInt16LittleEndian(value));
                    break;
                case SimDataType.Int32:
                    _output.Number(BinaryPrimitives.ReadInt32LittleEndian(value));
                    break;
                case SimDataType.UInt32:
                    _output.Number(BinaryPrimitives.ReadUInt32LittleEndian(value));
                    break;
                case SimDataType.Int64:
                    _output.Number(BinaryPrimitives.ReadInt64LittleEndian(value));
                    break;
                case SimDataType.UInt64:
                case SimDataType.TableSetReference:
                    _output.Number(BinaryPrimitives.ReadUInt64LittleEndian(value));
                    break;
                case SimDataType.LocalizationKey:
                    _output.Hex32(BinaryPrimitives.ReadUInt32LittleEndian(value));
                    break;
                case SimDataType.Single:
                case SimDataType.Float2:
                case SimDataType.Float3:
                case SimDataType.Float4:
                {
                    var count = SimDataTypes.Size(type) / 4;
                    for (var i = 0; i < count; i++)
                    {
                        if (i > 0)
                        {
                            _output.Raw(","u8);
                        }

                        _output.Single(BinaryPrimitives.ReadSingleLittleEndian(value[(4 * i)..]));
                    }

                    break;
                }

                case SimDataType.ResourceKey:
                    // The game stores instance, type, group. The text is type-group-instance.
                    _output.Formatted(BinaryPrimitives.ReadUInt32LittleEndian(value[8..]), "X8");
                    _output.Raw("-"u8);
                    _output.Formatted(BinaryPrimitives.ReadUInt32LittleEndian(value[12..]), "X8");
                    _output.Raw("-"u8);
                    _output.Formatted(BinaryPrimitives.ReadUInt64LittleEndian(value), "X16");
                    break;
                default:
                    throw new InvalidOperationException($"The type {type} is not a number.");
            }
        }

        private void WriteSchemas(List<Schema> schemas)
        {
            if (schemas.Count == 0)
            {
                _output.Raw("  <Schemas/>\n"u8);
                return;
            }

            _output.Raw("  <Schemas>\n"u8);
            foreach (var schema in schemas)
            {
                _output.Raw("    <Schema name=\""u8);
                _output.Attribute(schema.Name);
                _output.Raw("\" schema_hash=\""u8);
                _output.Hex32(schema.Hash);
                if (schema.Columns.Length == 0)
                {
                    _output.Raw("\">\n      <Columns/>\n    </Schema>\n"u8);
                    continue;
                }

                _output.Raw("\">\n      <Columns>\n"u8);
                foreach (var column in schema.Columns)
                {
                    _output.Raw("        <Column name=\""u8);
                    _output.Attribute(column.Name);
                    _output.Raw("\" type=\""u8);
                    _output.Ascii(column.Type.ToString());
                    _output.Raw("\" flags=\""u8);
                    _output.Hex32(column.Flags);
                    _output.Raw("\"/>\n"u8);
                }

                _output.Raw("      </Columns>\n    </Schema>\n"u8);
            }

            _output.Raw("  </Schemas>\n"u8);
        }
    }

    /// <summary>
    /// The XML text as UTF-8 bytes. It writes the escapes of Sims 4 Studio, refuses a character that XML cannot hold,
    /// and stops at <see cref="MaxXmlBytes"/>.
    /// </summary>
    /// <remarks>
    /// <c>XmlWriter</c> is not used: it ends an empty element with <c>" /&gt;"</c>, and Sims 4 Studio writes
    /// <c>"/&gt;"</c> with no space.
    /// </remarks>
    private sealed class Output(int maxBytes)
    {
        private byte[] _buffer = new byte[4096];
        private int _length;

        public byte[] ToArray() => _buffer.AsSpan(0, _length).ToArray();

        private Span<byte> Reserve(int count)
        {
            if (count > maxBytes - _length)
            {
                throw Error($"The XML text of the SimData would be larger than the limit of {maxBytes.ToString("N0", CultureInfo.InvariantCulture)} bytes.");
            }

            if (_length + count > _buffer.Length)
            {
                var size = (int)Math.Min(maxBytes, Math.Max(_length + (long)count, 2L * _buffer.Length));
                Array.Resize(ref _buffer, size);
            }

            var span = _buffer.AsSpan(_length, count);
            _length += count;
            return span;
        }

        public void Raw(ReadOnlySpan<byte> bytes) => bytes.CopyTo(Reserve(bytes.Length));

        /// <summary>Writes text that is known to be ASCII with no character to escape: a tag or a type name.</summary>
        public void Ascii(string text) => Encoding.ASCII.GetBytes(text, Reserve(text.Length));

        public void Indent(int depth) => Reserve(2 * depth).Fill((byte)' ');

        public void Hex32(uint value)
        {
            Raw("0x"u8);
            Formatted(value, "X8");
        }

        public void Number<T>(T value) where T : IUtf8SpanFormattable => Formatted(value, default);

        public void Formatted<T>(T value, ReadOnlySpan<char> format) where T : IUtf8SpanFormattable
        {
            Span<byte> buffer = stackalloc byte[32];
            if (!value.TryFormat(buffer, out var written, format, CultureInfo.InvariantCulture))
            {
                throw new InvalidOperationException("A number has more than 32 characters.");
            }

            Raw(buffer[..written]);
        }

        /// <summary>Writes a decimal with the shortest text that gives back the same value.</summary>
        public void Single(float value) => Formatted(value, "R");

        /// <summary>Writes the text of an element. Sims 4 Studio keeps a line feed and a tab as they are.</summary>
        public void Text(string text) => Escaped(text, attribute: false);

        /// <summary>Writes the value of an attribute, with no quote marks.</summary>
        public void Attribute(string text) => Escaped(text, attribute: true);

        private void Escaped(string text, bool attribute)
        {
            var run = 0;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                var escape = c switch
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

                if (escape is null)
                {
                    if (XmlConvert.IsXmlChar(c))
                    {
                        continue;
                    }

                    if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], c))
                    {
                        i++;
                        continue;
                    }

                    throw Error($"A text or name holds the character U+{((int)c).ToString("X4", CultureInfo.InvariantCulture)}, which XML cannot hold.");
                }

                Utf8Text(text.AsSpan(run, i - run));
                Ascii(escape);
                run = i + 1;
            }

            Utf8Text(text.AsSpan(run));
        }

        private void Utf8Text(ReadOnlySpan<char> text)
        {
            var count = Encoding.UTF8.GetByteCount(text);
            Encoding.UTF8.GetBytes(text, Reserve(count));
        }
    }
}
