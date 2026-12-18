using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// SimData (DATA) resource containing structured game data.
/// Resource Type: 0x545AC67A
/// Source: DataResource.cs from legacy s4pi Wrappers/DataResource/
/// </summary>
// Cell edits go through SimDataTable in the viewer. Nothing that a property grid can reach marks the resource changed
// (Changed, IsDirty), so the application would not commit a grid edit (issue #262 point 2).
[ReadOnly(true)]
public sealed class SimDataResource : TypedResource
{
    /// <summary>
    /// Magic bytes: "DATA"
    /// </summary>
    public const uint Magic = 0x41544144; // "DATA" in little-endian

    /// <summary>
    /// Header size in bytes (6 x uint32 = 24 bytes).
    /// </summary>
    private const int HeaderSize = 24;

    /// <summary>
    /// Structure entry size in bytes (6 x uint32 = 24 bytes).
    /// </summary>
    private const int StructureEntrySize = 24;

    /// <summary>
    /// Field entry size in bytes (5 x uint32 = 20 bytes).
    /// </summary>
    private const int FieldEntrySize = 20;

    /// <summary>
    /// Data entry size in bytes (7 x uint32 = 28 bytes).
    /// </summary>
    private const int DataEntrySize = 28;

    // The model of the data: the bytes of the resource. Each table holds a slice of this array as its row data, so a
    // cell edit writes into it.
    private byte[] _rawData = [];

    // The copy of _rawData that Data gave last, until the next cell edit.
    private byte[]? _written;

    /// <summary>
    /// Format version (typically 0x100).
    /// </summary>
    public uint Version { get; private set; }

    /// <summary>
    /// Position of the data table in the file.
    /// </summary>
    public uint DataTablePosition { get; private set; }

    /// <summary>
    /// Position of the structure table in the file.
    /// </summary>
    public uint StructureTablePosition { get; private set; }

    /// <summary>
    /// Size of <see cref="RawData"/> in bytes.
    /// </summary>
    public int DataSize => _rawData.Length;

    /// <summary>
    /// Whether this is a valid SimData file.
    /// </summary>
    public bool IsValid { get; private set; }

    /// <summary>
    /// Schema (structure) definitions found in the SimData.
    /// </summary>
    public IReadOnlyList<SimDataSchema> Schemas => _schemas;
    private readonly List<SimDataSchema> _schemas = [];

    /// <summary>
    /// Data tables found in the SimData.
    /// </summary>
    public IReadOnlyList<SimDataTable> Tables => _tables;
    private readonly List<SimDataTable> _tables = [];

    /// <summary>
    /// Number of schemas in this SimData.
    /// </summary>
    public int SchemaCount => _schemas.Count;

    /// <summary>
    /// Number of tables in this SimData.
    /// </summary>
    public int TableCount => _tables.Count;

    /// <summary>
    /// Creates a new SimData resource by parsing data.
    /// </summary>
    public SimDataResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data)
    {
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        _rawData = data.ToArray();
        _written = null;
        _schemas.Clear();
        _tables.Clear();
        IsValid = false;

        if (data.Length < HeaderSize)
            return;

        // Read and validate magic
        // Source: DataResource.cs lines 48-52
        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (magic != Magic)
            return;

        // Read version
        // Source: DataResource.cs line 54
        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);

        // Read data table position (relative offset)
        // Source: DataResource.cs lines 56-58
        if (!SimDataReader.TryGetOffset(data, 8, out uint dataTablePos))
            return;
        DataTablePosition = dataTablePos;

        // Read data count
        int dataCount = SimDataReader.ReadInt32(data, 12);
        if (dataCount < 0 || dataCount > 10000)
            return; // Security: prevent unreasonable counts

        // Read structure table position (relative offset)
        // Source: DataResource.cs lines 62-64
        if (!SimDataReader.TryGetOffset(data, 16, out uint structTablePos))
            return;
        StructureTablePosition = structTablePos;

        // Read structure count
        int structCount = SimDataReader.ReadInt32(data, 20);
        if (structCount < 0 || structCount > 10000)
            return; // Security: prevent unreasonable counts

        IsValid = true;

        // Parse structure table (two-pass: headers first, then field tables)
        // Source: DataResource.cs line 70
        ParseStructures(data, (int)structTablePos, structCount);

        // Parse data table
        // Source: DataResource.cs line 72
        ParseDataTables(data, (int)dataTablePos, dataCount);
    }

    /// <summary>
    /// Parses the structure (schema) table.
    /// Source: DataResource.cs StructureList constructor, lines 321-343
    /// </summary>
    private void ParseStructures(ReadOnlySpan<byte> data, int tablePosition, int count)
    {
        if (tablePosition < 0 || tablePosition >= data.Length)
            return;

        // First pass: parse structure headers
        for (int i = 0; i < count; i++)
        {
            int pos = tablePosition + (i * StructureEntrySize);
            if (pos + StructureEntrySize > data.Length)
                break;

            var schema = ParseStructureEntry(data, pos, i);
            _schemas.Add(schema);
        }

        // Second pass: parse field tables for each structure
        // Source: DataResource.cs lines 337-341
        foreach (var schema in _schemas)
        {
            if (schema.FieldTablePosition != SimDataReader.NullOffset &&
                schema.FieldTablePosition < data.Length)
            {
                ParseFieldTable(data, schema);
            }
        }
    }

    /// <summary>
    /// Parses a single structure entry.
    /// Source: DataResource.cs Structure.Parse, lines 211-223
    /// </summary>
    private static SimDataSchema ParseStructureEntry(ReadOnlySpan<byte> data, int position, int index)
    {
        // Read name position (relative offset)
        SimDataReader.TryGetOffset(data, position, out uint namePos);
        string name = SimDataReader.ReadNullTerminatedString(data, namePos);

        uint nameHash = SimDataReader.ReadUInt32(data, position + 4);
        uint unknown08 = SimDataReader.ReadUInt32(data, position + 8);
        uint size = SimDataReader.ReadUInt32(data, position + 12);

        // Read field table position (relative offset)
        SimDataReader.TryGetOffset(data, position + 16, out uint fieldTablePos);
        uint fieldCount = SimDataReader.ReadUInt32(data, position + 20);

        return new SimDataSchema
        {
            Index = index,
            Name = name,
            NameHash = nameHash,
            Unknown08 = unknown08,
            Size = size,
            FieldTablePosition = fieldTablePos,
            FieldCount = (int)fieldCount,
            Position = (uint)position
        };
    }

    /// <summary>
    /// Parses the field table for a structure.
    /// Source: DataResource.cs Structure.ParseFieldTable, lines 225-236
    /// </summary>
    private static void ParseFieldTable(ReadOnlySpan<byte> data, SimDataSchema schema)
    {
        int pos = (int)schema.FieldTablePosition;

        for (int i = 0; i < schema.FieldCount; i++)
        {
            int fieldPos = pos + (i * FieldEntrySize);
            if (fieldPos + FieldEntrySize > data.Length)
                break;

            var field = ParseFieldEntry(data, fieldPos, i);
            schema.AddField(field);
        }
    }

    /// <summary>
    /// Parses a single field entry.
    /// Source: DataResource.cs Field.Parse, lines 416-427
    /// </summary>
    private static SimDataField ParseFieldEntry(ReadOnlySpan<byte> data, int position, int index)
    {
        // Read name position (relative offset)
        SimDataReader.TryGetOffset(data, position, out uint namePos);
        string name = SimDataReader.ReadNullTerminatedString(data, namePos);

        uint nameHash = SimDataReader.ReadUInt32(data, position + 4);
        // Planned difference from legacy: legacy reads the type as one 32-bit number (Field.Parse line 421). In the
        // game files it is a 16-bit type and 16-bit flags, so legacy does not know the type of a column whose flags
        // are not 0 (issue #289).
        uint typeAndFlags = SimDataReader.ReadUInt32(data, position + 8);
        uint typeValue = typeAndFlags & 0xFFFF;
        ushort flags = (ushort)(typeAndFlags >> 16);
        uint dataOffset = SimDataReader.ReadUInt32(data, position + 12);

        // Read unknown10 position (relative offset)
        SimDataReader.TryGetOffset(data, position + 16, out uint unknown10Pos);

        return new SimDataField
        {
            Index = index,
            Name = name,
            NameHash = nameHash,
            Type = (SimDataFieldType)typeValue,
            TypeValue = typeValue,
            Flags = flags,
            DataOffset = dataOffset,
            Unknown10Position = unknown10Pos,
            Position = (uint)position
        };
    }

    /// <summary>
    /// Parses the data table.
    /// Source: DataResource.cs DataList constructor, lines 719-751
    /// </summary>
    private void ParseDataTables(ReadOnlySpan<byte> data, int tablePosition, int count)
    {
        if (tablePosition < 0 || tablePosition >= data.Length)
            return;

        // First pass: parse data entry headers
        var entries = new List<(SimDataTable Table, uint FieldPos)>();

        for (int i = 0; i < count; i++)
        {
            int pos = tablePosition + (i * DataEntrySize);
            if (pos + DataEntrySize > data.Length)
                break;

            var (table, fieldPos) = ParseDataEntry(data, pos, i);
            _tables.Add(table);
            entries.Add((table, fieldPos));
        }

        // Sort by field position to calculate data lengths
        // Source: DataResource.cs lines 742-750
        // Planned difference from legacy: legacy refuses a table with no row data position (Data.Parse line 590
        // throws for the null offset), and it does not test a position against the length of the data. This reader
        // takes a table with the null offset, or with a position after the data, as a table with no row data, and
        // leaves both out of the sort. In the sort (as until issue #264) such a table sorted after the real ones.
        // The last real table then ended at its position, which is not inside the data, and got no row data either.
        int dataLength = data.Length;
        var sorted = entries
            .Where(e => e.FieldPos != SimDataReader.NullOffset && e.FieldPos < dataLength)
            .OrderBy(e => e.FieldPos)
            .ToList();

        for (int i = 0; i < sorted.Count; i++)
        {
            var (table, fieldPos) = sorted[i];

            // Calculate length based on next entry or structure table
            uint nextPos = i < sorted.Count - 1
                ? sorted[i + 1].FieldPos
                : StructureTablePosition;

            if (nextPos <= fieldPos || nextPos > data.Length)
                continue;

            uint length = nextPos - fieldPos;
            table.SetRawData(_rawData.AsMemory((int)fieldPos, (int)length));
        }
    }

    /// <summary>
    /// Parses a single data entry.
    /// Source: DataResource.cs Data.Parse, lines 572-593
    /// </summary>
    private (SimDataTable Table, uint FieldPos) ParseDataEntry(ReadOnlySpan<byte> data, int position, int index)
    {
        // Read name position (relative offset)
        SimDataReader.TryGetOffset(data, position, out uint namePos);
        string name = SimDataReader.ReadNullTerminatedString(data, namePos);

        uint nameHash = SimDataReader.ReadUInt32(data, position + 4);

        // Read structure position (relative offset)
        SimDataReader.TryGetOffset(data, position + 8, out uint structPos);

        // Find the associated schema
        SimDataSchema? schema = null;
        foreach (var s in _schemas)
        {
            if (s.Position == structPos)
            {
                schema = s;
                break;
            }
        }

        uint unknown0C = SimDataReader.ReadUInt32(data, position + 12);
        uint unknown10 = SimDataReader.ReadUInt32(data, position + 16);

        // Read field position (relative offset)
        SimDataReader.TryGetOffset(data, position + 20, out uint fieldPos);
        uint fieldCount = SimDataReader.ReadUInt32(data, position + 24);

        var table = new SimDataTable
        {
            Index = index,
            Name = name,
            NameHash = nameHash,
            Schema = schema,
            Unknown0C = unknown0C,
            Unknown10 = unknown10,
            RowCount = (int)fieldCount,
            Position = (uint)position
        };

        // Subscribe to data changes to mark resource dirty
        table.DataChanged += OnTableDataChanged;

        return (table, fieldPos);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// <para>The model of a SimData resource is its bytes. The row data of each table is a slice of them, and the only
    /// change that the model allows is the value of a cell (<see cref="SimDataTable.SetUInt32"/> and the other setters
    /// of <see cref="SimDataTable"/>), which writes into that slice. A cell has a fixed size and a fixed position, so
    /// the bytes differ from the loaded bytes in the cells that changed and in no other byte. The result is a copy of
    /// the bytes, so that a later cell edit does not change data that a caller already holds. The copy is kept until
    /// the next cell edit.</para>
    /// <para>Planned difference from legacy: legacy <c>UnParse</c> returns the stored bytes in its first statement
    /// (DataResource.cs lines 80-82), so legacy saves no edit. This wrapper saves the cells, because an editor that
    /// drops each edit is of no use. The legacy code after that statement (lines 83-167) never runs. It builds a new
    /// layout, and its own comments say that the padding is not known. Until issue #264 a port of that code was the
    /// writer here. It gave other bytes than the game stores for 5,325 of the 5,925 SimData resources of
    /// ClientFullBuild0.package with no change of a value: it wrote the names in another order and wrote a shared
    /// name two times, it did not keep the padding before the row data of the first table, and it wrote the row data
    /// in the order of the table entries, which is not always the order in the file. The row data holds offsets
    /// from one table to another, so that last point can break them.</para>
    /// </remarks>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (_rawData.Length == 0)
            return SerializeNew();

        return _written ??= _rawData.AsSpan().ToArray();
    }

    /// <summary>
    /// Writes a resource that was made with no data: the header, with no table and no structure.
    /// </summary>
    /// <remarks>
    /// Legacy has no counterpart: its constructor calls <c>UnParse</c> for a null stream (DataResource.cs lines 30-34),
    /// which wraps the null <c>rawData</c> in a <c>MemoryStream</c> and throws. The 6 header fields and the 8 bytes of
    /// zeros after them follow the header of the legacy code that never runs (lines 92-104). That code puts both
    /// tables after the zeros, at the end of the data, where <see cref="Parse"/> accepts no position. Both tables are
    /// at the zeros here, so that the result is valid for <see cref="Parse"/>.
    /// </remarks>
    private byte[] SerializeNew()
    {
        byte[] output = new byte[HeaderSize + 8];
        Span<byte> span = output;
        BinaryPrimitives.WriteUInt32LittleEndian(span, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], Version);
        // An offset is relative to its own position. Both tables are empty and start after the header.
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], HeaderSize - 8);
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], HeaderSize - 16);
        return output;
    }

    /// <summary>
    /// Event handler for table data changes.
    /// </summary>
    private void OnTableDataChanged(object? sender, EventArgs e)
    {
        // The cell is written into _rawData already. The copy that Data gave before is out of date.
        _written = null;
        // Report the edit through IResource (IsDirty, Changed), so consumers that watch the resource rather than its
        // tables see cell edits.
        OnChanged();
    }

    /// <inheritdoc/>
    protected override void InitializeDefaults()
    {
        _rawData = [];
        _written = null;
        Version = 0x100;
        DataTablePosition = 0;
        StructureTablePosition = 0;
        IsValid = false;
        _schemas.Clear();
        _tables.Clear();
    }

    /// <summary>
    /// The bytes of the resource: the loaded data with the cell edits. It is not a copy, so it can show a cell edit
    /// that is made after it was read. <see cref="TypedResource.Data"/> gives a copy.
    /// </summary>
    public ReadOnlyMemory<byte> RawData => _rawData;
}

/// <summary>
/// Represents a schema (structure) definition in SimData.
/// Source: DataResource.cs Structure class, lines 188-317
/// </summary>
public sealed class SimDataSchema
{
    private readonly List<SimDataField> _fields = [];

    /// <summary>Index within the SimData.</summary>
    public int Index { get; init; }

    /// <summary>Schema name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Schema name hash (FNV32).</summary>
    public uint NameHash { get; init; }

    /// <summary>Unknown value at offset 0x08.</summary>
    public uint Unknown08 { get; init; }

    /// <summary>Byte size of data for this schema.</summary>
    public uint Size { get; init; }

    /// <summary>Position of the field table in the file.</summary>
    public uint FieldTablePosition { get; init; }

    /// <summary>Number of fields in this schema.</summary>
    public int FieldCount { get; init; }

    /// <summary>Position of this entry in the file.</summary>
    internal uint Position { get; init; }

    /// <summary>Fields (columns) defined by this schema.</summary>
    public IReadOnlyList<SimDataField> Fields => _fields;

    /// <summary>Number of columns/fields.</summary>
    public int ColumnCount => _fields.Count;

    internal void AddField(SimDataField field) => _fields.Add(field);
}

/// <summary>
/// Represents a field (column) definition within a schema.
/// Source: DataResource.cs Field class, lines 397-495
/// </summary>
public sealed class SimDataField
{
    /// <summary>Index within the schema.</summary>
    public int Index { get; init; }

    /// <summary>Field name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Field name hash (FNV32).</summary>
    public uint NameHash { get; init; }

    /// <summary>Field data type.</summary>
    public SimDataFieldType Type { get; init; }

    /// <summary>
    /// The code of the type as the file stores it: a 16-bit number. It is the number of <see cref="Type"/>, also for
    /// a code that the game does not have.
    /// </summary>
    public uint TypeValue { get; init; }

    /// <summary>The 16-bit flags that the file stores after the type.</summary>
    public ushort Flags { get; init; }

    /// <summary>Offset of this field's data within a row.</summary>
    public uint DataOffset { get; init; }

    /// <summary>Unknown position at offset 0x10.</summary>
    public uint Unknown10Position { get; init; }

    /// <summary>Position of this entry in the file.</summary>
    internal uint Position { get; init; }

    /// <summary>
    /// Gets the number of bytes of a value of this field in a row, or 0 for a type that the game does not have.
    /// </summary>
    public int DataSize => Type.GetSize();
}

/// <summary>
/// Represents a data table (record) in SimData.
/// Source: DataResource.cs Data class, lines 546-704
/// </summary>
public sealed class SimDataTable
{
    private Memory<byte> _rawData = Memory<byte>.Empty;

    /// <summary>Index within the SimData.</summary>
    public int Index { get; init; }

    /// <summary>Table name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Table name hash (FNV32).</summary>
    public uint NameHash { get; init; }

    /// <summary>Schema that defines this table's structure.</summary>
    public SimDataSchema? Schema { get; init; }

    /// <summary>Unknown value at offset 0x0C.</summary>
    public uint Unknown0C { get; init; }

    /// <summary>Unknown value at offset 0x10.</summary>
    public uint Unknown10 { get; init; }

    /// <summary>Number of rows in this table.</summary>
    public int RowCount { get; init; }

    /// <summary>Position of this entry in the file.</summary>
    internal uint Position { get; init; }

    /// <summary>
    /// The row data of this table: the rows, and the bytes after them up to the next table. It is not a copy, so it
    /// can show a cell edit that is made after it was read.
    /// </summary>
    public ReadOnlyMemory<byte> RawData => _rawData;

    /// <summary>
    /// Sets the row data. The setters write into <paramref name="data"/>, they do not copy it.
    /// </summary>
    internal void SetRawData(Memory<byte> data) => _rawData = data;

    /// <summary>
    /// Finds the bytes of a cell in the row data. The row size and the offset come from the file, so the position is
    /// computed in 64 bits and tested against the row and the row data. A cell that ends after its row is not a cell:
    /// a write to it would change the next row.
    /// </summary>
    private bool TryFindCell(int rowIndex, SimDataField field, out int offset, out int size)
    {
        offset = 0;
        size = field.DataSize;
        if (Schema == null || size == 0 || rowIndex < 0 || rowIndex >= RowCount)
            return false;

        if ((long)field.DataOffset + size > Schema.Size)
            return false;

        long start = ((long)rowIndex * Schema.Size) + field.DataOffset;
        if (start + size > _rawData.Length)
            return false;

        offset = (int)start;
        return true;
    }

    /// <summary>
    /// Reads a field value from the raw data at the specified row and field.
    /// </summary>
    /// <param name="rowIndex">The row index (0-based).</param>
    /// <param name="field">The field to read.</param>
    /// <returns>
    /// The bytes of the value, <see cref="SimDataField.DataSize"/> of them. Empty if the table has no such row, if
    /// the type of the field is not a type of the game, or if the value does not lie inside the row and the row data.
    /// </returns>
    public ReadOnlySpan<byte> GetFieldBytes(int rowIndex, SimDataField field) =>
        TryFindCell(rowIndex, field, out int offset, out int size)
            ? _rawData.Span.Slice(offset, size)
            : ReadOnlySpan<byte>.Empty;

    /// <summary>
    /// Reads the value of a field of 4 bytes as a uint32.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="field"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The table has no row <paramref name="rowIndex"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The field does not have this number of bytes, the table has no schema, the type of the field is not a type of
    /// the game, or the value does not lie inside the row and the row data.
    /// </exception>
    public uint GetUInt32(int rowIndex, SimDataField field) =>
        BinaryPrimitives.ReadUInt32LittleEndian(Cell(rowIndex, field, sizeof(uint)));

    /// <summary>
    /// Reads the value of a field of 4 bytes as a float.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="field"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The table has no row <paramref name="rowIndex"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The field does not have this number of bytes, the table has no schema, the type of the field is not a type of
    /// the game, or the value does not lie inside the row and the row data.
    /// </exception>
    public float GetFloat(int rowIndex, SimDataField field) =>
        BinaryPrimitives.ReadSingleLittleEndian(Cell(rowIndex, field, sizeof(float)));

    /// <summary>
    /// Reads the value of a field of 1 byte as a boolean: true if the byte is not 0.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="field"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The table has no row <paramref name="rowIndex"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The field does not have this number of bytes, the table has no schema, the type of the field is not a type of
    /// the game, or the value does not lie inside the row and the row data.
    /// </exception>
    public bool GetBoolean(int rowIndex, SimDataField field) => Cell(rowIndex, field, sizeof(byte))[0] != 0;

    /// <summary>
    /// Reads the value of a field of 2 bytes as an int16.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="field"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The table has no row <paramref name="rowIndex"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The field does not have this number of bytes, the table has no schema, the type of the field is not a type of
    /// the game, or the value does not lie inside the row and the row data.
    /// </exception>
    public short GetInt16(int rowIndex, SimDataField field) =>
        BinaryPrimitives.ReadInt16LittleEndian(Cell(rowIndex, field, sizeof(short)));

    /// <summary>
    /// Reads the value of a field of 8 bytes as a uint64.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="field"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The table has no row <paramref name="rowIndex"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The field does not have this number of bytes, the table has no schema, the type of the field is not a type of
    /// the game, or the value does not lie inside the row and the row data.
    /// </exception>
    public ulong GetUInt64(int rowIndex, SimDataField field) =>
        BinaryPrimitives.ReadUInt64LittleEndian(Cell(rowIndex, field, sizeof(ulong)));

    /// <summary>
    /// Event raised when data is modified.
    /// </summary>
    public event EventHandler? DataChanged;

    /// <summary>
    /// Gets the bytes of a cell for a typed read or write of <paramref name="valueSize"/> bytes, or throws.
    /// </summary>
    /// <remarks>
    /// A typed getter reads the whole cell and a setter writes the whole cell, or they throw. Until issue #289 a
    /// setter wrote the first bytes of a longer cell, wrote nothing into a shorter cell or a row that the table does
    /// not have, and reported neither. A getter read the first bytes of a longer cell (the low 16 bits of a 32-bit
    /// integer) and gave 0 for a shorter cell or a row that the table does not have. A caller then showed a value
    /// that the data did not hold. <see cref="GetFieldBytes"/> stays the read that does not throw.
    /// </remarks>
    private Span<byte> Cell(int rowIndex, SimDataField field, int valueSize)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (Schema == null)
            throw new InvalidOperationException($"The table '{Name}' has no schema, so it has no cells.");
        if (rowIndex < 0 || rowIndex >= RowCount)
        {
            throw new ArgumentOutOfRangeException(nameof(rowIndex), rowIndex,
                $"The table '{Name}' has {RowCount.ToString(CultureInfo.InvariantCulture)} rows.");
        }

        if (!TryFindCell(rowIndex, field, out int offset, out int size))
        {
            throw new InvalidOperationException(size == 0
                ? $"The column '{field.Name}' has the type {field.Type.GetName()}, which is not a SimData type."
                : $"The value of the column '{field.Name}' does not lie inside the row or the row data of the table '{Name}'.");
        }

        if (size != valueSize)
        {
            throw new InvalidOperationException(
                $"The column '{field.Name}' has the type {field.Type.GetName()} with {size.ToString(CultureInfo.InvariantCulture)} bytes. "
                + $"A read or a write of {valueSize.ToString(CultureInfo.InvariantCulture)} bytes does not fit it.");
        }

        return _rawData.Span.Slice(offset, size);
    }

    /// <summary>
    /// Sets the bytes of a field value. <paramref name="value"/> must have <see cref="SimDataField.DataSize"/> bytes.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The table has no row <paramref name="rowIndex"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The value does not have the size of the field, the table has no schema, the type of the field is not a type of
    /// the game, or the value does not lie inside the row and the row data.
    /// </exception>
    public void SetFieldBytes(int rowIndex, SimDataField field, ReadOnlySpan<byte> value)
    {
        value.CopyTo(Cell(rowIndex, field, value.Length));
        DataChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Sets the value of a field of 4 bytes as a uint32.
    /// </summary>
    /// <inheritdoc cref="SetFieldBytes" path="/exception"/>
    public void SetUInt32(int rowIndex, SimDataField field, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(Cell(rowIndex, field, sizeof(uint)), value);
        DataChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Sets the value of a field of 4 bytes as a float.
    /// </summary>
    /// <inheritdoc cref="SetFieldBytes" path="/exception"/>
    public void SetFloat(int rowIndex, SimDataField field, float value)
    {
        BinaryPrimitives.WriteSingleLittleEndian(Cell(rowIndex, field, sizeof(float)), value);
        DataChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Sets the value of a field of 1 byte to 1 or 0.
    /// </summary>
    /// <inheritdoc cref="SetFieldBytes" path="/exception"/>
    public void SetBoolean(int rowIndex, SimDataField field, bool value)
    {
        Cell(rowIndex, field, sizeof(byte))[0] = value ? (byte)1 : (byte)0;
        DataChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Sets the value of a field of 2 bytes as an int16.
    /// </summary>
    /// <inheritdoc cref="SetFieldBytes" path="/exception"/>
    public void SetInt16(int rowIndex, SimDataField field, short value)
    {
        BinaryPrimitives.WriteInt16LittleEndian(Cell(rowIndex, field, sizeof(short)), value);
        DataChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Sets the value of a field of 8 bytes as a uint64.
    /// </summary>
    /// <inheritdoc cref="SetFieldBytes" path="/exception"/>
    public void SetUInt64(int rowIndex, SimDataField field, ulong value)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(Cell(rowIndex, field, sizeof(ulong)), value);
        DataChanged?.Invoke(this, EventArgs.Empty);
    }
}
