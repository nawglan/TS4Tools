using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.ViewModels.Editors;

/// <remarks>
/// Change tracking source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 700-705
/// (resource_ResourceChanged). Cell edits write into <see cref="SimDataTable"/> buffers,
/// whose DataChanged events are forwarded as <see cref="ContentChanged"/>.
/// <para>
/// The viewer does not subscribe to <see cref="IResource.Changed"/> of the wrapper. Its own cell edits raise that
/// signal (table DataChanged, then SimDataResource.OnTableDataChanged, then OnChanged), and a reload on that signal
/// would replace the rows that the user edits. No other editor can change a SimData wrapper: the wrapper carries
/// <c>[ReadOnly(true)]</c>, so the property grid of a SimData resource is read-only (issue #262 point 2). If an editor
/// that can change it is added, the viewer must follow that editor without a reload on its own edits.
/// </para>
/// </remarks>
public partial class SimDataViewerViewModel : ViewModelBase, IResourceEditorViewModel, IDisposable
{
    private const int HexPreviewBytes = 256;

    private bool _disposed;
    private SimDataResource? _resource;
    private readonly List<SimDataTable> _subscribedTables = [];
    private readonly EventHandler _tableDataChangedHandler;

    /// <inheritdoc />
    public event EventHandler? ContentChanged;

    public SimDataViewerViewModel()
    {
        _tableDataChangedHandler = (_, _) => ContentChanged?.Invoke(this, EventArgs.Empty);
    }

    [ObservableProperty]
    private bool _isValid;

    [ObservableProperty]
    private string _versionHex = string.Empty;

    [ObservableProperty]
    private int _schemaCount;

    [ObservableProperty]
    private int _tableCount;

    [ObservableProperty]
    private int _dataSize;

    [ObservableProperty]
    private string _headerInfo = string.Empty;

    [ObservableProperty]
    private string _hexPreview = string.Empty;

    [ObservableProperty]
    private SimDataSchemaViewModel? _selectedSchema;

    [ObservableProperty]
    private SimDataTableViewModel? _selectedTable;

    public ObservableCollection<SimDataSchemaViewModel> Schemas { get; } = [];
    public ObservableCollection<SimDataTableViewModel> Tables { get; } = [];

    public void LoadResource(SimDataResource resource)
    {
        _resource = resource;
        IsValid = resource.IsValid;
        VersionHex = $"0x{resource.Version:X8}";
        SchemaCount = resource.SchemaCount;
        TableCount = resource.TableCount;
        DataSize = resource.DataSize;

        BuildHeaderInfo(resource);
        BuildHexPreview(resource);
        LoadSchemas(resource);
        LoadTables(resource);
    }

    private void BuildHeaderInfo(SimDataResource resource)
    {
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"Magic: DATA (0x{SimDataResource.Magic:X8})");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Version: {VersionHex}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Data Table Position: 0x{resource.DataTablePosition:X8}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Structure Table Position: 0x{resource.StructureTablePosition:X8}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Schema Count: {SchemaCount}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Table Count: {TableCount}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Data Size: {DataSize:N0} bytes");

        if (!IsValid)
        {
            sb.AppendLine();
            sb.AppendLine("WARNING: Invalid or unsupported SimData format");
        }

        HeaderInfo = sb.ToString();
    }

    private void BuildHexPreview(SimDataResource resource)
    {
        var data = resource.RawData.Span;
        var previewLength = Math.Min(HexPreviewBytes, data.Length);
        var sb = new StringBuilder();

        sb.AppendLine("First bytes (hex dump):");
        sb.AppendLine();

        for (int offset = 0; offset < previewLength; offset += 16)
        {
            sb.Append(CultureInfo.InvariantCulture, $"{offset:X8}  ");

            int lineBytes = Math.Min(16, previewLength - offset);
            for (int i = 0; i < 16; i++)
            {
                if (i < lineBytes)
                {
                    sb.Append(CultureInfo.InvariantCulture, $"{data[offset + i]:X2} ");
                }
                else
                {
                    sb.Append("   ");
                }
                if (i == 7) sb.Append(' ');
            }

            sb.Append(' ');
            for (int i = 0; i < lineBytes; i++)
            {
                byte b = data[offset + i];
                char c = (b >= 32 && b < 127) ? (char)b : '.';
                sb.Append(c);
            }

            sb.AppendLine();
        }

        if (data.Length > previewLength)
        {
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"... and {data.Length - previewLength:N0} more bytes");
        }

        HexPreview = sb.ToString();
    }

    private void LoadSchemas(SimDataResource resource)
    {
        Schemas.Clear();

        foreach (var schema in resource.Schemas)
        {
            Schemas.Add(new SimDataSchemaViewModel(schema));
        }

        if (Schemas.Count > 0)
            SelectedSchema = Schemas[0];
    }

    private void LoadTables(SimDataResource resource)
    {
        ClearTableSubscriptions();
        Tables.Clear();

        foreach (var table in resource.Tables)
        {
            table.DataChanged += _tableDataChangedHandler;
            _subscribedTables.Add(table);
            Tables.Add(new SimDataTableViewModel(table));
        }

        if (Tables.Count > 0)
            SelectedTable = Tables[0];
    }

    private void ClearTableSubscriptions()
    {
        foreach (var table in _subscribedTables)
        {
            table.DataChanged -= _tableDataChangedHandler;
        }
        _subscribedTables.Clear();
    }

    /// <inheritdoc />
    public ReadOnlyMemory<byte> GetData() => _resource?.Data ?? ReadOnlyMemory<byte>.Empty;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        ClearTableSubscriptions();
        GC.SuppressFinalize(this);
    }
}

/// <summary>
/// ViewModel for SimData schema (structure) display.
/// </summary>
public sealed class SimDataSchemaViewModel
{
    public int Index { get; }
    public string Name { get; }
    public string DisplayName { get; }
    public string NameHashHex { get; }
    public int ColumnCount { get; }
    public uint Size { get; }
    public ObservableCollection<SimDataFieldViewModel> Fields { get; } = [];

    public SimDataSchemaViewModel(SimDataSchema schema)
    {
        Index = schema.Index;
        Name = schema.Name;
        DisplayName = string.IsNullOrEmpty(schema.Name)
            ? $"Schema {schema.Index}"
            : schema.Name;
        NameHashHex = $"0x{schema.NameHash:X8}";
        ColumnCount = schema.ColumnCount;
        Size = schema.Size;

        foreach (var field in schema.Fields)
        {
            Fields.Add(new SimDataFieldViewModel(field));
        }
    }
}

/// <summary>
/// ViewModel for SimData field (column) display.
/// </summary>
public sealed class SimDataFieldViewModel
{
    public int Index { get; }
    public string Name { get; }
    public string DisplayName { get; }
    public string NameHashHex { get; }
    public string TypeName { get; }
    public uint TypeValue { get; }
    public uint DataOffset { get; }
    public int DataSize { get; }

    public SimDataFieldViewModel(SimDataField field)
    {
        Index = field.Index;
        Name = field.Name;
        DisplayName = string.IsNullOrEmpty(field.Name)
            ? $"Field {field.Index}"
            : field.Name;
        NameHashHex = $"0x{field.NameHash:X8}";
        TypeName = field.Type.GetName();
        TypeValue = field.TypeValue;
        DataOffset = field.DataOffset;
        DataSize = field.DataSize;
    }
}

/// <summary>
/// ViewModel for SimData table (record) display.
/// </summary>
public sealed class SimDataTableViewModel
{
    private readonly SimDataTable _table;

    public int Index { get; }
    public string Name { get; }
    public string DisplayName { get; }
    public string NameHashHex { get; }
    public string SchemaName { get; }
    public int RowCount { get; }
    public int DataLength { get; }

    /// <summary>
    /// The underlying table for editing operations.
    /// </summary>
    public SimDataTable Table => _table;

    public ObservableCollection<SimDataRowViewModel> Rows { get; } = [];

    public SimDataTableViewModel(SimDataTable table)
    {
        _table = table;
        Index = table.Index;
        Name = table.Name;
        DisplayName = string.IsNullOrEmpty(table.Name)
            ? $"Table {table.Index}"
            : table.Name;
        NameHashHex = $"0x{table.NameHash:X8}";
        SchemaName = table.Schema?.Name ?? "(none)";
        RowCount = table.RowCount;
        DataLength = table.RawData.Length;

        LoadRows();
    }

    private void LoadRows()
    {
        Rows.Clear();
        if (_table.Schema == null) return;

        for (int i = 0; i < RowCount; i++)
        {
            Rows.Add(new SimDataRowViewModel(_table, i));
        }
    }
}

/// <summary>
/// ViewModel for a single row in a SimData table.
/// </summary>
public sealed partial class SimDataRowViewModel : ViewModelBase
{
    private readonly SimDataTable _table;

    public int RowIndex { get; }
    public ObservableCollection<SimDataCellViewModel> Cells { get; } = [];

    public SimDataRowViewModel(SimDataTable table, int rowIndex)
    {
        _table = table;
        RowIndex = rowIndex;

        LoadCells();
    }

    private void LoadCells()
    {
        Cells.Clear();
        if (_table.Schema == null) return;

        foreach (var field in _table.Schema.Fields)
        {
            Cells.Add(new SimDataCellViewModel(_table, RowIndex, field));
        }
    }
}

/// <summary>
/// ViewModel for a single cell (field value) in a SimData row.
/// </summary>
/// <remarks>
/// The text of a cell follows the type of the column in the game's type table (<see cref="SimDataFieldType"/>).
/// Until issue #289 it followed the legacy table: a 32-bit integer was read and written as 16 bits, a Boolean was
/// written as 4 bytes, and a group of floats was shown as a color and edited as one integer.
/// </remarks>
public sealed partial class SimDataCellViewModel : ViewModelBase
{
    private readonly SimDataTable _table;
    private readonly int _rowIndex;
    private readonly SimDataField _field;

    [ObservableProperty]
    private string _displayValue = string.Empty;

    [ObservableProperty]
    private string _editValue = string.Empty;

    /// <summary>
    /// Why the text of the cell is not the value of the data: the text does not fit the type of the column, or the
    /// table refused the write. Null when the text is the value.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEditError))]
    private string? _editError;

    /// <summary>Whether the text of the cell was refused, so that the data holds another value.</summary>
    public bool HasEditError => EditError is not null;

    // Flag to prevent recursive apply during refresh
    private bool _isRefreshing;

    partial void OnEditValueChanged(string value)
    {
        if (_isRefreshing || !IsEditable)
            return;

        if (value == DisplayValue)
            EditError = null;
        else
            ApplyEdit();
    }

    public string FieldName => _field.Name;
    public string FieldNameHex => $"0x{_field.NameHash:X8}";
    public SimDataFieldType FieldType => _field.Type;
    public string TypeName { get; }

    /// <summary>
    /// Whether the cell can be edited: the value is a number, a group of numbers or a key, and the table has its
    /// bytes. A text, a row of another table, a list and a variant hold an offset into the data, and an edit of an
    /// offset can only break it. A column whose type the game does not have has no known size.
    /// </summary>
    public bool IsEditable { get; }

    public SimDataCellViewModel(SimDataTable table, int rowIndex, SimDataField field)
    {
        _table = table;
        _rowIndex = rowIndex;
        _field = field;
        TypeName = field.Type.GetName();
        IsEditable = IsValueType(field.Type) && !table.GetFieldBytes(rowIndex, field).IsEmpty;

        RefreshValue();
    }

    private static bool IsValueType(SimDataFieldType type) => type switch
    {
        SimDataFieldType.String or SimDataFieldType.HashedString or SimDataFieldType.Object
            or SimDataFieldType.Vector or SimDataFieldType.Variant => false,
        _ => SimDataFieldTypeExtensions.IsKnownType((uint)type),
    };

    /// <summary>
    /// Refreshes the display value from the underlying data.
    /// </summary>
    public void RefreshValue()
    {
        _isRefreshing = true;
        try
        {
            DisplayValue = ReadFormattedValue();
            EditValue = DisplayValue;
            EditError = null;
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    /// <summary>
    /// Applies the edited value to the underlying data.
    /// </summary>
    /// <returns>
    /// True if the data changed. False if the text is the value already, or if it was refused. Then
    /// <see cref="EditError"/> gives the reason and the data did not change.
    /// </returns>
    public bool ApplyEdit()
    {
        if (!IsEditable || EditValue == DisplayValue)
            return false;

        Span<byte> value = stackalloc byte[_field.DataSize];
        if (!TryParseValue(EditValue.AsSpan().Trim(), value))
        {
            EditError = $"'{EditValue}' is not a value of the type {TypeName}.";
            return false;
        }

        if (value.SequenceEqual(_table.GetFieldBytes(_rowIndex, _field)))
        {
            // Another text for the value that the data holds, for example "1" for "True".
            EditError = null;
            return false;
        }

        try
        {
            _table.SetFieldBytes(_rowIndex, _field, value);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            EditError = ErrorText.Of(ex);
            return false;
        }

        EditError = null;
        // Update display value without triggering OnEditValueChanged
        _isRefreshing = true;
        try
        {
            DisplayValue = ReadFormattedValue();
        }
        finally
        {
            _isRefreshing = false;
        }

        return true;
    }

    /// <summary>
    /// Reverts the edit value to the current display value.
    /// </summary>
    public void RevertEdit()
    {
        EditValue = DisplayValue;
        EditError = null;
    }

    /// <summary>
    /// Command to apply the current edit.
    /// </summary>
    [RelayCommand]
    private void CommitEdit()
    {
        ApplyEdit();
    }

    /// <summary>
    /// Turns the text of the cell into the bytes of a value of the column type. <paramref name="value"/> has the
    /// size of the column.
    /// </summary>
    private bool TryParseValue(ReadOnlySpan<char> text, Span<byte> value)
    {
        var invariant = CultureInfo.InvariantCulture;
        switch (_field.Type)
        {
            case SimDataFieldType.Boolean:
                if (text.Equals("true", StringComparison.OrdinalIgnoreCase) || text is "1")
                    value[0] = 1;
                else if (text.Equals("false", StringComparison.OrdinalIgnoreCase) || text is "0")
                    value[0] = 0;
                else
                    return false;
                return true;

            case SimDataFieldType.Char8:
            case SimDataFieldType.UInt8:
                return byte.TryParse(text, NumberStyles.Integer, invariant, out value[0]);

            case SimDataFieldType.Int8:
                if (!sbyte.TryParse(text, NumberStyles.Integer, invariant, out sbyte int8))
                    return false;
                value[0] = (byte)int8;
                return true;

            case SimDataFieldType.Int16:
                if (!short.TryParse(text, NumberStyles.Integer, invariant, out short int16))
                    return false;
                BinaryPrimitives.WriteInt16LittleEndian(value, int16);
                return true;

            case SimDataFieldType.UInt16:
                if (!ushort.TryParse(text, NumberStyles.Integer, invariant, out ushort uint16))
                    return false;
                BinaryPrimitives.WriteUInt16LittleEndian(value, uint16);
                return true;

            case SimDataFieldType.Int32:
                if (!int.TryParse(text, NumberStyles.Integer, invariant, out int int32))
                    return false;
                BinaryPrimitives.WriteInt32LittleEndian(value, int32);
                return true;

            case SimDataFieldType.UInt32:
                if (!uint.TryParse(text, NumberStyles.Integer, invariant, out uint uint32))
                    return false;
                BinaryPrimitives.WriteUInt32LittleEndian(value, uint32);
                return true;

            case SimDataFieldType.Int64:
                if (!long.TryParse(text, NumberStyles.Integer, invariant, out long int64))
                    return false;
                BinaryPrimitives.WriteInt64LittleEndian(value, int64);
                return true;

            case SimDataFieldType.UInt64:
                if (!ulong.TryParse(text, NumberStyles.Integer, invariant, out ulong uint64))
                    return false;
                BinaryPrimitives.WriteUInt64LittleEndian(value, uint64);
                return true;

            case SimDataFieldType.Single:
            case SimDataFieldType.Float2:
            case SimDataFieldType.Float3:
            case SimDataFieldType.Float4:
            {
                int count = value.Length / sizeof(float);
                Span<Range> parts = stackalloc Range[count + 1];
                if (text.Split(parts, ',') != count)
                    return false;
                for (int i = 0; i < count; i++)
                {
                    var part = text[parts[i]].Trim();
                    if (!float.TryParse(part, NumberStyles.Float, invariant, out float single))
                        return false;
                    // A number that is too large for a float parses as infinity ("1e39", a slip of "1e9"). Only the
                    // text "Infinity" gives infinity, and no number has the letters "inf".
                    if (float.IsInfinity(single) && !part.Contains("inf", StringComparison.OrdinalIgnoreCase))
                        return false;

                    BinaryPrimitives.WriteSingleLittleEndian(value[(sizeof(float) * i)..], single);
                }

                return true;
            }

            case SimDataFieldType.TableSetReference:
                if (!TryParseInstance(text, out ulong instance))
                    return false;
                BinaryPrimitives.WriteUInt64LittleEndian(value, instance);
                return true;

            case SimDataFieldType.LocalizationKey:
                if (!TryParseHex32(text, out uint key))
                    return false;
                BinaryPrimitives.WriteUInt32LittleEndian(value, key);
                return true;

            case SimDataFieldType.ResourceKey:
                if (!ResourceKey.TryParse(text.ToString(), out var resourceKey))
                    return false;
                // The game stores instance, type, group.
                BinaryPrimitives.WriteUInt64LittleEndian(value, resourceKey.Instance);
                BinaryPrimitives.WriteUInt32LittleEndian(value[8..], resourceKey.ResourceType);
                BinaryPrimitives.WriteUInt32LittleEndian(value[12..], resourceKey.ResourceGroup);
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// Reads the instance of a <c>TableSetReference</c>: hexadecimal with the prefix <c>0x</c>, as the cell shows it,
    /// or decimal without a prefix, as the SimData XML form writes it.
    /// </summary>
    /// <remarks>
    /// Until issue #289 digits without a prefix were hexadecimal, so a number that was copied from the XML form gave
    /// another value with no sign. A decimal number with a zero in front is refused: the XML form writes none, and
    /// the tools write a hexadecimal instance with zeros in front and no prefix (<c>0000000000012345</c>), which
    /// must not be stored as the decimal number.
    /// </remarks>
    private static bool TryParseInstance(ReadOnlySpan<char> text, out ulong value)
    {
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return ulong.TryParse(text[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);

        value = 0;
        return !(text.Length > 1 && text[0] == '0')
            && ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// Reads a <c>LocalizationKey</c>: hexadecimal, with or without the prefix <c>0x</c>. The cell and the SimData
    /// XML form show the key in hexadecimal only, so digits without a prefix are hexadecimal, as in 0.6.0.
    /// </summary>
    private static bool TryParseHex32(ReadOnlySpan<char> text, out uint value)
    {
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            text = text[2..];
        return uint.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
    }

    private string ReadFormattedValue()
    {
        var invariant = CultureInfo.InvariantCulture;
        var value = _table.GetFieldBytes(_rowIndex, _field);
        if (value.IsEmpty)
            return "(empty)";

        switch (_field.Type)
        {
            case SimDataFieldType.Boolean:
                // The game has 0 and 1. Another value is not changed into one of them for the display.
                return value[0] switch { 0 => "False", 1 => "True", var other => other.ToString(invariant) };
            case SimDataFieldType.Char8:
            case SimDataFieldType.UInt8:
                return value[0].ToString(invariant);
            case SimDataFieldType.Int8:
                return ((sbyte)value[0]).ToString(invariant);
            case SimDataFieldType.Int16:
                return BinaryPrimitives.ReadInt16LittleEndian(value).ToString(invariant);
            case SimDataFieldType.UInt16:
                return BinaryPrimitives.ReadUInt16LittleEndian(value).ToString(invariant);
            case SimDataFieldType.Int32:
                return BinaryPrimitives.ReadInt32LittleEndian(value).ToString(invariant);
            case SimDataFieldType.UInt32:
                return BinaryPrimitives.ReadUInt32LittleEndian(value).ToString(invariant);
            case SimDataFieldType.Int64:
                return BinaryPrimitives.ReadInt64LittleEndian(value).ToString(invariant);
            case SimDataFieldType.UInt64:
                return BinaryPrimitives.ReadUInt64LittleEndian(value).ToString(invariant);
            case SimDataFieldType.Single:
            case SimDataFieldType.Float2:
            case SimDataFieldType.Float3:
            case SimDataFieldType.Float4:
            {
                // The shortest text that gives back the same float.
                var sb = new StringBuilder();
                for (int i = 0; i < value.Length; i += sizeof(float))
                {
                    if (i > 0)
                        sb.Append(", ");
                    sb.Append(BinaryPrimitives.ReadSingleLittleEndian(value[i..]).ToString("R", invariant));
                }

                return sb.ToString();
            }

            case SimDataFieldType.TableSetReference:
                return $"0x{BinaryPrimitives.ReadUInt64LittleEndian(value):X16}";
            case SimDataFieldType.LocalizationKey:
                return $"0x{BinaryPrimitives.ReadUInt32LittleEndian(value):X8}";
            case SimDataFieldType.ResourceKey:
                // The game stores instance, type, group.
                return new ResourceKey(
                    BinaryPrimitives.ReadUInt32LittleEndian(value[8..]),
                    BinaryPrimitives.ReadUInt32LittleEndian(value[12..]),
                    BinaryPrimitives.ReadUInt64LittleEndian(value)).ToString();
            default:
                return FormatRawBytes(value);
        }
    }

    private static string FormatRawBytes(ReadOnlySpan<byte> bytes)
    {
        var sb = new StringBuilder();
        foreach (var b in bytes)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(CultureInfo.InvariantCulture, $"{b:X2}");
        }
        return sb.ToString();
    }
}
