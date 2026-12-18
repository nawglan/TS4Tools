using AwesomeAssertions;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for <see cref="SimDataViewerViewModel"/>.
/// </summary>
public class SimDataViewerViewModelTests
{
    private static readonly ResourceKey TestKey = new(0x545AC67A, 0, 0);

    [Fact]
    public void Constructor_InitializesEmptyState()
    {
        // Act
        var vm = new SimDataViewerViewModel();

        // Assert
        vm.IsValid.Should().BeFalse();
        vm.VersionHex.Should().BeEmpty();
        vm.SchemaCount.Should().Be(0);
        vm.TableCount.Should().Be(0);
        vm.DataSize.Should().Be(0);
        vm.HeaderInfo.Should().BeEmpty();
        vm.HexPreview.Should().BeEmpty();
        vm.SelectedSchema.Should().BeNull();
        vm.SelectedTable.Should().BeNull();
        vm.Schemas.Should().BeEmpty();
        vm.Tables.Should().BeEmpty();
    }

    [Fact]
    public void LoadResource_WithEmptyData_SetsInvalid()
    {
        // Arrange
        var vm = new SimDataViewerViewModel();
        var resource = new SimDataResource(TestKey, ReadOnlyMemory<byte>.Empty);

        // Act
        vm.LoadResource(resource);

        // Assert
        vm.IsValid.Should().BeFalse();
    }

    [Fact]
    public void LoadResource_SetsVersionHex()
    {
        // Arrange
        var vm = new SimDataViewerViewModel();
        var resource = new SimDataResource(TestKey, ReadOnlyMemory<byte>.Empty);

        // Act
        vm.LoadResource(resource);

        // Assert
        vm.VersionHex.Should().StartWith("0x");
    }

    [Fact]
    public void LoadResource_BuildsHeaderInfo()
    {
        // Arrange
        var vm = new SimDataViewerViewModel();
        var resource = new SimDataResource(TestKey, ReadOnlyMemory<byte>.Empty);

        // Act
        vm.LoadResource(resource);

        // Assert
        vm.HeaderInfo.Should().NotBeEmpty();
        vm.HeaderInfo.Should().Contain("Magic: DATA");
    }

    [Fact]
    public void LoadResource_InvalidData_ShowsWarningInHeader()
    {
        // Arrange
        var vm = new SimDataViewerViewModel();
        var resource = new SimDataResource(TestKey, ReadOnlyMemory<byte>.Empty);

        // Act
        vm.LoadResource(resource);

        // Assert
        vm.HeaderInfo.Should().Contain("WARNING");
    }

    [Fact]
    public void LoadResource_BuildsHexPreview()
    {
        // Arrange
        var vm = new SimDataViewerViewModel();
        var data = new byte[100];
        for (int i = 0; i < data.Length; i++)
            data[i] = (byte)i;
        var resource = new SimDataResource(TestKey, data);

        // Act
        vm.LoadResource(resource);

        // Assert
        vm.HexPreview.Should().NotBeEmpty();
        vm.HexPreview.Should().Contain("hex dump");
    }

    [Fact]
    public void LoadResource_ClearsCollectionsOnReload()
    {
        // Arrange
        var vm = new SimDataViewerViewModel();
        var resource1 = new SimDataResource(TestKey, ReadOnlyMemory<byte>.Empty);
        var resource2 = new SimDataResource(TestKey, ReadOnlyMemory<byte>.Empty);

        // Act
        vm.LoadResource(resource1);
        vm.LoadResource(resource2);

        // Assert - should work without errors
        vm.Schemas.Should().BeEmpty(); // Empty data means no schemas
        vm.Tables.Should().BeEmpty();
    }

    [Fact]
    public void GetData_WithNoResource_ReturnsEmpty()
    {
        // Arrange
        var vm = new SimDataViewerViewModel();

        // Act
        var data = vm.GetData();

        // Assert
        data.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void GetData_WithResource_ReturnsResourceData()
    {
        // Arrange
        var vm = new SimDataViewerViewModel();
        var resourceData = new byte[] { 1, 2, 3, 4 };
        var resource = new SimDataResource(TestKey, resourceData);
        vm.LoadResource(resource);

        // Act
        var data = vm.GetData();

        // Assert
        data.Length.Should().Be(resourceData.Length);
    }

    #region SimDataSchemaViewModel Tests

    [Fact]
    public void SimDataSchemaViewModel_DisplayName_ShowsSchemaIndex_WhenNameEmpty()
    {
        // Arrange - ColumnCount is computed from Fields.Count, not settable
        var schema = new SimDataSchema
        {
            Index = 5,
            Name = "",
            NameHash = 0x12345678,
            Size = 100
        };

        // Act
        var vm = new SimDataSchemaViewModel(schema);

        // Assert
        vm.DisplayName.Should().Be("Schema 5");
        vm.Index.Should().Be(5);
        vm.NameHashHex.Should().Be("0x12345678");
        vm.ColumnCount.Should().Be(0); // No fields added
        vm.Size.Should().Be(100);
    }

    [Fact]
    public void SimDataSchemaViewModel_DisplayName_ShowsName_WhenProvided()
    {
        // Arrange
        var schema = new SimDataSchema
        {
            Index = 0,
            Name = "TestSchema",
            NameHash = 0,
            Size = 0
        };

        // Act
        var vm = new SimDataSchemaViewModel(schema);

        // Assert
        vm.DisplayName.Should().Be("TestSchema");
        vm.Name.Should().Be("TestSchema");
    }

    #endregion

    #region SimDataFieldViewModel Tests

    [Fact]
    public void SimDataFieldViewModel_FormatsCorrectly()
    {
        // Arrange - DataSize is computed from Type.GetSize(), not settable
        var field = new SimDataField
        {
            Index = 1,
            Name = "TestField",
            NameHash = 0xABCDEF01,
            Type = SimDataFieldType.Single,
            TypeValue = 10,
            DataOffset = 100
        };

        // Act
        var vm = new SimDataFieldViewModel(field);

        // Assert
        vm.Index.Should().Be(1);
        vm.Name.Should().Be("TestField");
        vm.DisplayName.Should().Be("TestField");
        vm.NameHashHex.Should().Be("0xABCDEF01");
        vm.TypeName.Should().Be("Single");
        vm.DataOffset.Should().Be(100);
        vm.DataSize.Should().Be(4);
    }

    [Fact]
    public void SimDataFieldViewModel_DisplayName_ShowsFieldIndex_WhenNameEmpty()
    {
        // Arrange - DataSize is computed from Type.GetSize()
        var field = new SimDataField
        {
            Index = 3,
            Name = "",
            NameHash = 0,
            Type = SimDataFieldType.Boolean,
            TypeValue = 0,
            DataOffset = 0
        };

        // Act
        var vm = new SimDataFieldViewModel(field);

        // Assert
        vm.DisplayName.Should().Be("Field 3");
    }

    // The names are those of the game's type table (issue #289). The legacy table named type 6 "Int16" and
    // type 16 "RGB Color".
    [Theory]
    [InlineData(SimDataFieldType.Boolean, "Boolean")]
    [InlineData(SimDataFieldType.Int16, "Int16")]
    [InlineData(SimDataFieldType.Int32, "Int32")]
    [InlineData(SimDataFieldType.Single, "Single")]
    [InlineData(SimDataFieldType.String, "String")]
    [InlineData(SimDataFieldType.Float3, "Float3")]
    [InlineData(SimDataFieldType.Float4, "Float4")]
    [InlineData(SimDataFieldType.TableSetReference, "TableSetReference")]
    [InlineData(SimDataFieldType.ResourceKey, "ResourceKey")]
    [InlineData(SimDataFieldType.LocalizationKey, "LocalizationKey")]
    [InlineData((SimDataFieldType)0x16, "Unknown (0x16)")]
    public void SimDataFieldViewModel_TypeName_MapsCorrectly(SimDataFieldType type, string expectedName)
    {
        // Arrange - DataSize is computed from Type.GetSize()
        var field = new SimDataField
        {
            Index = 0,
            Name = "",
            NameHash = 0,
            Type = type,
            TypeValue = (uint)type,
            DataOffset = 0
        };

        // Act
        var vm = new SimDataFieldViewModel(field);

        // Assert
        vm.TypeName.Should().Be(expectedName);
    }

    #endregion

    #region SimDataCellViewModel Tests (issue #289)

    private const int RowStart = 0x34;
    private const int RowSize = 24;
    private const int CellOffset = 4;

    /// <summary>
    /// A SimData with one table of one row of 24 bytes, laid out as header (0x00) | data entry (0x18) | row data
    /// (0x34) | structure entry (0x4C) | field entry (0x64). The column of the cell is at offset 4 of the row, with
    /// 0xEE bytes before and after it, so that a write that is too long shows. The type of the column is written as
    /// the file stores it: a 16-bit type and 16-bit flags.
    /// </summary>
    private static (SimDataCellViewModel Cell, SimDataResource Resource, SimDataTable Table) Cell(
        SimDataFieldType type, byte[] value, ushort flags = 0)
    {
        const uint Null = 0x80000000;
        byte[] row = Enumerable.Repeat((byte)0xEE, RowSize).ToArray();
        value.CopyTo(row, CellOffset);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(SimDataResource.Magic);
        w.Write(0x100u);
        w.Write(0x18u - 0x08u); // data table at 0x18
        w.Write(1u);
        w.Write(0x4Cu - 0x10u); // structure table at 0x4C
        w.Write(1u);
        // 0x18: data entry
        w.Write(Null);
        w.Write(0u);
        w.Write(0x4Cu - 0x20u); // structure at 0x4C
        w.Write(0u);
        w.Write(0u);
        w.Write(0x34u - 0x2Cu); // row data at 0x34
        w.Write(1u); // row count
        // 0x34: row data
        w.Write(row);
        // 0x4C: structure entry
        w.Write(Null);
        w.Write(0u);
        w.Write(0u);
        w.Write((uint)RowSize);
        w.Write(0x64u - 0x5Cu); // field table at 0x64
        w.Write(1u);
        // 0x64: field entry
        w.Write(Null);
        w.Write(0u);
        w.Write((ushort)type);
        w.Write(flags);
        w.Write((uint)CellOffset);
        w.Write(Null);

        var resource = new SimDataResource(TestKey, ms.ToArray());
        var table = resource.Tables[0];
        return (new SimDataCellViewModel(table, 0, table.Schema!.Fields[0]), resource, table);
    }

    private static byte[] Row(SimDataResource resource) => resource.Data.Slice(RowStart, RowSize).ToArray();

    private static byte[] ExpectedRow(byte[] value)
    {
        byte[] row = Enumerable.Repeat((byte)0xEE, RowSize).ToArray();
        value.CopyTo(row, CellOffset);
        return row;
    }

    private static byte[] Bytes(params float[] values) =>
        values.SelectMany(BitConverter.GetBytes).ToArray();

    public static TheoryData<SimDataFieldType, byte[], string> DisplayCases => new()
    {
        { SimDataFieldType.Boolean, [1], "True" },
        { SimDataFieldType.Boolean, [0], "False" },
        { SimDataFieldType.Boolean, [7], "7" },
        { SimDataFieldType.Char8, [65], "65" },
        { SimDataFieldType.Int8, [0xFF], "-1" },
        { SimDataFieldType.UInt8, [0xFF], "255" },
        { SimDataFieldType.Int16, [0xFE, 0xFF], "-2" },
        { SimDataFieldType.UInt16, [0xFE, 0xFF], "65534" },
        // Type 6 has 4 bytes. The legacy table read 2 of them, so 70000 showed as 4464.
        { SimDataFieldType.Int32, BitConverter.GetBytes(70000), "70000" },
        { SimDataFieldType.Int32, BitConverter.GetBytes(-1), "-1" },
        { SimDataFieldType.UInt32, BitConverter.GetBytes(0xFFFFFFFF), "4294967295" },
        { SimDataFieldType.Int64, BitConverter.GetBytes(-5L), "-5" },
        { SimDataFieldType.UInt64, BitConverter.GetBytes(ulong.MaxValue), "18446744073709551615" },
        { SimDataFieldType.Single, Bytes(0.1f), "0.1" },
        { SimDataFieldType.Float2, Bytes(1f, -2.5f), "1, -2.5" },
        { SimDataFieldType.Float3, Bytes(1f, 0.5f, 0.25f), "1, 0.5, 0.25" },
        { SimDataFieldType.Float4, Bytes(1f, 2f, 3f, 4f), "1, 2, 3, 4" },
        { SimDataFieldType.TableSetReference, BitConverter.GetBytes(0x0123456789ABCDEFul), "0x0123456789ABCDEF" },
        { SimDataFieldType.LocalizationKey, BitConverter.GetBytes(0xDEADBEEFu), "0xDEADBEEF" },
        // The game stores instance, type, group.
        {
            SimDataFieldType.ResourceKey,
            [0xEF, 0xCD, 0xAB, 0x89, 0x67, 0x45, 0x23, 0x01, 0x7A, 0xC6, 0x5A, 0x54, 0x02, 0x00, 0x00, 0x80],
            "T:0x545AC67A G:0x80000002 I:0x0123456789ABCDEF"
        },
        { SimDataFieldType.String, [0x10, 0, 0, 0], "10 00 00 00" },
        { SimDataFieldType.Vector, [1, 2, 3, 4, 5, 6, 7, 8], "01 02 03 04 05 06 07 08" },
    };

    [Theory]
    [MemberData(nameof(DisplayCases))]
    public void Cell_ShowsTheValueOfTheGameType(SimDataFieldType type, byte[] value, string expected)
    {
        var (cell, _, _) = Cell(type, value);

        cell.DisplayValue.Should().Be(expected);
        cell.EditValue.Should().Be(expected);
        cell.HasEditError.Should().BeFalse();
    }

    public static TheoryData<SimDataFieldType, string, byte[]> EditCases => new()
    {
        { SimDataFieldType.Boolean, "true", [1] },
        { SimDataFieldType.Boolean, "1", [1] },
        { SimDataFieldType.Int8, "-1", [0xFF] },
        { SimDataFieldType.UInt8, "200", [200] },
        { SimDataFieldType.Int16, "-2", [0xFE, 0xFF] },
        { SimDataFieldType.UInt16, "65534", [0xFE, 0xFF] },
        { SimDataFieldType.Int32, "70000", BitConverter.GetBytes(70000) },
        { SimDataFieldType.Int32, "-1", BitConverter.GetBytes(-1) },
        { SimDataFieldType.UInt32, "4294967295", BitConverter.GetBytes(0xFFFFFFFF) },
        { SimDataFieldType.Int64, "-5", BitConverter.GetBytes(-5L) },
        { SimDataFieldType.UInt64, "18446744073709551615", BitConverter.GetBytes(ulong.MaxValue) },
        { SimDataFieldType.Single, "0.1", Bytes(0.1f) },
        { SimDataFieldType.Float2, "1, -2.5", Bytes(1f, -2.5f) },
        { SimDataFieldType.Float3, "1,0.5,0.25", Bytes(1f, 0.5f, 0.25f) },
        { SimDataFieldType.Float4, " 1, 2, 3, 4 ", Bytes(1f, 2f, 3f, 4f) },
        { SimDataFieldType.TableSetReference, "0x0123456789ABCDEF", BitConverter.GetBytes(0x0123456789ABCDEFul) },
        // Without the prefix 0x the number is decimal, as the SimData XML form writes a TableSetReference.
        { SimDataFieldType.TableSetReference, "12345", BitConverter.GetBytes(12345ul) },
        // A LocalizationKey is hexadecimal with or without the prefix: no form of it is decimal.
        { SimDataFieldType.LocalizationKey, "12345678", BitConverter.GetBytes(0x12345678u) },
        { SimDataFieldType.LocalizationKey, "ff", BitConverter.GetBytes(0xFFu) },
        { SimDataFieldType.Single, "-Infinity", Bytes(float.NegativeInfinity) },
        { SimDataFieldType.LocalizationKey, "0xDEADBEEF", BitConverter.GetBytes(0xDEADBEEFu) },
        {
            SimDataFieldType.ResourceKey,
            "T:0x545AC67A G:0x80000002 I:0x0123456789ABCDEF",
            [0xEF, 0xCD, 0xAB, 0x89, 0x67, 0x45, 0x23, 0x01, 0x7A, 0xC6, 0x5A, 0x54, 0x02, 0x00, 0x00, 0x80]
        },
    };

    [Theory]
    [MemberData(nameof(EditCases))]
    public void Cell_AnEdit_WritesTheBytesOfTheCell_AndNoOtherByte(SimDataFieldType type, string text, byte[] expected)
    {
        var (cell, resource, table) = Cell(type, new byte[expected.Length]);
        int changes = 0;
        table.DataChanged += (_, _) => changes++;
        cell.IsEditable.Should().BeTrue();

        cell.EditValue = text;

        Row(resource).Should().Equal(ExpectedRow(expected));
        changes.Should().Be(1);
        cell.HasEditError.Should().BeFalse();

        // The text that the cell then shows gives the same bytes: the display and the edit agree.
        var (again, _, _) = Cell(type, expected);
        cell.DisplayValue.Should().Be(again.DisplayValue);
    }

    [Theory]
    [InlineData(SimDataFieldType.Boolean, "maybe")]
    [InlineData(SimDataFieldType.Boolean, "2")]
    [InlineData(SimDataFieldType.Int8, "128")]
    [InlineData(SimDataFieldType.UInt8, "-1")]
    [InlineData(SimDataFieldType.Int16, "40000")]
    [InlineData(SimDataFieldType.Int32, "3000000000")]
    [InlineData(SimDataFieldType.Int32, "1.5")]
    [InlineData(SimDataFieldType.UInt32, "-1")]
    [InlineData(SimDataFieldType.Single, "abc")]
    [InlineData(SimDataFieldType.Float3, "1, 2")]
    [InlineData(SimDataFieldType.Float3, "1, 2, 3, 4")]
    [InlineData(SimDataFieldType.LocalizationKey, "0x1FFFFFFFF")]
    [InlineData(SimDataFieldType.TableSetReference, "xyz")]
    [InlineData(SimDataFieldType.TableSetReference, "ff")] // hexadecimal needs the prefix 0x
    [InlineData(SimDataFieldType.LocalizationKey, "123456789")] // 9 hexadecimal digits
    [InlineData(SimDataFieldType.TableSetReference, "0000000000012345")] // a hexadecimal instance with no prefix
    [InlineData(SimDataFieldType.TableSetReference, "012")]
    [InlineData(SimDataFieldType.Single, "1e39")] // too large for a float: it would be stored as infinity
    [InlineData(SimDataFieldType.Float3, "1, -1e39, 3")]
    [InlineData(SimDataFieldType.Boolean, "yes")]
    [InlineData(SimDataFieldType.ResourceKey, "0x545AC67A")]
    public void Cell_ATextThatIsNoValueOfTheType_IsRefused_AndTheDataDoesNotChange(SimDataFieldType type, string text)
    {
        var (cell, resource, table) = Cell(type, new byte[type.GetSize()]);
        int changes = 0;
        table.DataChanged += (_, _) => changes++;

        cell.EditValue = text;

        Row(resource).Should().Equal(ExpectedRow(new byte[type.GetSize()]));
        changes.Should().Be(0);
        cell.HasEditError.Should().BeTrue();
        cell.EditError.Should().Contain(type.GetName());

        // Until issue #289 a text that was not "true", "1" or "yes" set a Boolean to false with no sign.
        cell.RevertEdit();
        cell.HasEditError.Should().BeFalse();
        cell.EditValue.Should().Be(cell.DisplayValue);
    }

    [Fact]
    public void Cell_AnotherTextForTheSameValue_WritesNothing_AndIsNoError()
    {
        var (cell, _, table) = Cell(SimDataFieldType.Boolean, [1]);
        int changes = 0;
        table.DataChanged += (_, _) => changes++;

        cell.EditValue = "1";

        changes.Should().Be(0);
        cell.HasEditError.Should().BeFalse();
    }

    [Fact]
    public void Cell_ARefusedTextThatIsCorrected_ClearsTheError()
    {
        var (cell, resource, _) = Cell(SimDataFieldType.Int32, [0, 0, 0, 0]);

        cell.EditValue = "12x";
        cell.HasEditError.Should().BeTrue();
        cell.EditValue = "12";

        cell.HasEditError.Should().BeFalse();
        Row(resource).Should().Equal(ExpectedRow([12, 0, 0, 0]));
    }

    [Theory]
    [InlineData(SimDataFieldType.String)]
    [InlineData(SimDataFieldType.HashedString)]
    [InlineData(SimDataFieldType.Object)]
    [InlineData(SimDataFieldType.Vector)]
    [InlineData(SimDataFieldType.Variant)]
    [InlineData((SimDataFieldType)22)]
    public void Cell_OfATypeThatHoldsAnOffset_OrOfAnUnknownType_IsNotEditable(SimDataFieldType type)
    {
        var (cell, resource, _) = Cell(type, []);

        cell.IsEditable.Should().BeFalse();
        cell.EditValue = "0";
        cell.ApplyEdit().Should().BeFalse();

        Row(resource).Should().Equal(ExpectedRow([]));
        resource.IsDirty.Should().BeFalse();
    }

    [Fact]
    public void Cell_OfAColumnWithFlags_HasTheTypeOfTheLow16Bits()
    {
        // Until issue #289 the type and the flags were read as one number, so this column had an unknown type.
        var (cell, resource, _) = Cell(SimDataFieldType.Int32, BitConverter.GetBytes(70000), flags: 1);

        resource.Schemas[0].Fields[0].Type.Should().Be(SimDataFieldType.Int32);
        resource.Schemas[0].Fields[0].Flags.Should().Be(1);
        cell.TypeName.Should().Be("Int32");
        cell.DisplayValue.Should().Be("70000");
        cell.IsEditable.Should().BeTrue();
    }

    [Fact]
    public void Cell_ABooleanEdit_ChangesOneByte_AndTheResourceWritesIt()
    {
        // The legacy size of a Boolean was 4 bytes: this edit wrote 01 00 00 00 over the 3 bytes after the cell.
        var (cell, resource, _) = Cell(SimDataFieldType.Boolean, [0]);

        cell.EditValue = "True";

        Row(resource).Should().Equal(ExpectedRow([1]));
        resource.IsDirty.Should().BeTrue();
    }

    #endregion
}
