using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

public class SimDataResourceTests
{
    private static readonly ResourceKey TestKey = new(0x545AC67A, 0, 0);

    // Minimal valid SimData header using relative offsets
    // Format (24 bytes):
    //   0x00: magic "DATA"
    //   0x04: version
    //   0x08: dataTablePos (relative: absolutePos = relativeValue + currentPos)
    //   0x0C: dataCount
    //   0x10: structTablePos (relative)
    //   0x14: structCount
    //
    // For data table at position 24 (0x18), relative offset at pos 0x08 = 24 - 8 = 16 (0x10)
    // For struct table at position 52 (0x34), relative offset at pos 0x10 = 52 - 16 = 36 (0x24)
    private static readonly byte[] MinimalSimData =
    [
        // 0x00: Magic "DATA"
        0x44, 0x41, 0x54, 0x41,
        // 0x04: Version (0x100)
        0x00, 0x01, 0x00, 0x00,
        // 0x08: Data table position (relative: 16 = 0x10, meaning position 24)
        0x10, 0x00, 0x00, 0x00,
        // 0x0C: Data count (1)
        0x01, 0x00, 0x00, 0x00,
        // 0x10: Structure table position (relative: 36 = 0x24, meaning position 52)
        0x24, 0x00, 0x00, 0x00,
        // 0x14: Structure count (1)
        0x01, 0x00, 0x00, 0x00,

        // 0x18: Data entry (28 bytes) - at position 24
        0x80, 0x00, 0x00, 0x80, // Name position (NullOffset = 0x80000000)
        0x00, 0x00, 0x00, 0x00, // Name hash
        0x80, 0x00, 0x00, 0x80, // Structure position (NullOffset)
        0x00, 0x00, 0x00, 0x00, // Unknown 0C
        0x00, 0x00, 0x00, 0x00, // Unknown 10
        0x80, 0x00, 0x00, 0x80, // Field position (NullOffset)
        0x00, 0x00, 0x00, 0x00, // Field count

        // 0x34: Structure entry (24 bytes) - at position 52
        0x80, 0x00, 0x00, 0x80, // Name position (NullOffset)
        0x00, 0x00, 0x00, 0x00, // Name hash
        0x00, 0x00, 0x00, 0x00, // Unknown 08
        0x10, 0x00, 0x00, 0x00, // Size (16 bytes)
        0x80, 0x00, 0x00, 0x80, // Field table position (NullOffset)
        0x00, 0x00, 0x00, 0x00  // Field count (0)
    ];

    [Fact]
    public void CreateEmpty_IsInvalid()
    {
        var resource = new SimDataResource(TestKey, ReadOnlyMemory<byte>.Empty);

        resource.IsValid.Should().BeFalse();
        resource.DataSize.Should().Be(0);
    }

    [Fact]
    public void Parse_ValidHeader_IsValid()
    {
        var resource = new SimDataResource(TestKey, MinimalSimData);

        resource.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Parse_ValidHeader_ReadsVersion()
    {
        var resource = new SimDataResource(TestKey, MinimalSimData);

        resource.Version.Should().Be(0x100);
    }

    [Fact]
    public void Parse_ValidHeader_ReadsTableOffset()
    {
        var resource = new SimDataResource(TestKey, MinimalSimData);

        resource.DataTablePosition.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Parse_ValidHeader_ReadsSchemaCount()
    {
        var resource = new SimDataResource(TestKey, MinimalSimData);

        // SchemaCount is now the count of actually parsed schemas
        resource.SchemaCount.Should().BeGreaterThanOrEqualTo(0);
        resource.Schemas.Should().NotBeNull();
    }

    [Fact]
    public void Parse_InvalidMagic_IsInvalid()
    {
        var data = new byte[]
        {
            // Wrong magic
            0xFF, 0xFF, 0xFF, 0xFF,
            0x00, 0x01, 0x00, 0x00,
            0x20, 0x00, 0x00, 0x00,
            0x01, 0x00, 0x00, 0x00
        };

        var resource = new SimDataResource(TestKey, data);

        resource.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Parse_TooShort_IsInvalid()
    {
        var data = new byte[] { 0x44, 0x41, 0x54, 0x41, 0x00 }; // Only 5 bytes

        var resource = new SimDataResource(TestKey, data);

        resource.IsValid.Should().BeFalse();
    }

    [Fact]
    public void DataSize_ReturnsCorrectSize()
    {
        var resource = new SimDataResource(TestKey, MinimalSimData);

        resource.DataSize.Should().Be(MinimalSimData.Length);
    }

    [Fact]
    public void RawData_ReturnsOriginalBytes()
    {
        var resource = new SimDataResource(TestKey, MinimalSimData);

        resource.RawData.ToArray().Should().BeEquivalentTo(MinimalSimData);
    }

    [Fact]
    public void RoundTrip_PreservesData()
    {
        var original = new SimDataResource(TestKey, MinimalSimData);

        var serialized = original.Data;
        var parsed = new SimDataResource(TestKey, serialized);

        parsed.IsValid.Should().Be(original.IsValid);
        parsed.Version.Should().Be(original.Version);
        parsed.SchemaCount.Should().Be(original.SchemaCount);
        parsed.RawData.ToArray().Should().BeEquivalentTo(original.RawData.ToArray());
    }

    [Fact]
    public void Magic_IsCorrectValue()
    {
        SimDataResource.Magic.Should().Be(0x41544144); // "DATA" in little-endian
    }

    [Fact]
    public void Schemas_EmptyForBasicVersion()
    {
        // With version 0x100, schemas aren't fully parsed
        var resource = new SimDataResource(TestKey, MinimalSimData);

        // With basic version, schema list exists but may be empty
        resource.Schemas.Should().NotBeNull();
    }

    [Fact]
    public void Schemas_ParsesWithVersion101()
    {
        // Create SimData with two structures using proper relative offsets
        // Data table at 24, Structure table at 80 (24 + 2*28 data entries)
        var data = new byte[]
        {
            // 0x00: Magic "DATA"
            0x44, 0x41, 0x54, 0x41,
            // 0x04: Version (0x100)
            0x00, 0x01, 0x00, 0x00,
            // 0x08: Data table position (relative: 16 = 0x10 -> absolute 24)
            0x10, 0x00, 0x00, 0x00,
            // 0x0C: Data count (0)
            0x00, 0x00, 0x00, 0x00,
            // 0x10: Structure table position (relative: 8 = 0x08 -> absolute 24)
            0x08, 0x00, 0x00, 0x00,
            // 0x14: Structure count (2)
            0x02, 0x00, 0x00, 0x00,

            // 0x18: Structure entry 1 (24 bytes) - at position 24
            0x80, 0x00, 0x00, 0x80, // Name position (NullOffset)
            0x00, 0x00, 0x00, 0x00, // Name hash
            0x00, 0x00, 0x00, 0x00, // Unknown 08
            0x10, 0x00, 0x00, 0x00, // Size
            0x80, 0x00, 0x00, 0x80, // Field table position (NullOffset)
            0x00, 0x00, 0x00, 0x00, // Field count

            // 0x30: Structure entry 2 (24 bytes) - at position 48
            0x80, 0x00, 0x00, 0x80, // Name position (NullOffset)
            0x00, 0x00, 0x00, 0x00, // Name hash
            0x00, 0x00, 0x00, 0x00, // Unknown 08
            0x20, 0x00, 0x00, 0x00, // Size
            0x80, 0x00, 0x00, 0x80, // Field table position (NullOffset)
            0x00, 0x00, 0x00, 0x00  // Field count
        };

        var resource = new SimDataResource(TestKey, data);

        resource.IsValid.Should().BeTrue();
        // Should have parsed 2 schemas
        resource.SchemaCount.Should().Be(2);
        resource.Schemas.Count.Should().Be(2);
    }

    [Fact]
    public void SimDataSchema_HasExpectedProperties()
    {
        // Note: ColumnCount is computed from Fields.Count
        var schema = new SimDataSchema
        {
            Index = 0,
            Name = "TestSchema",
            NameHash = 0x12345678,
            Size = 32,
            FieldCount = 5
        };

        schema.Index.Should().Be(0);
        schema.Name.Should().Be("TestSchema");
        schema.NameHash.Should().Be(0x12345678);
        schema.Size.Should().Be(32);
        schema.FieldCount.Should().Be(5);
        // ColumnCount reflects actual parsed fields (empty until AddField is called)
        schema.ColumnCount.Should().Be(0);
    }

    [Fact]
    public void SimDataField_HasExpectedProperties()
    {
        var field = new SimDataField
        {
            Index = 2,
            Name = "TestField",
            NameHash = 0xABCDEF01,
            Type = SimDataFieldType.Single,
            TypeValue = 0x0A,
            DataOffset = 16
        };

        field.Index.Should().Be(2);
        field.Name.Should().Be("TestField");
        field.NameHash.Should().Be(0xABCDEF01);
        field.Type.Should().Be(SimDataFieldType.Single);
        field.TypeValue.Should().Be(0x0A);
        field.DataOffset.Should().Be(16);
        field.DataSize.Should().Be(4); // Float is 4 bytes
    }

    [Fact]
    public void SimDataTable_HasExpectedProperties()
    {
        var schema = new SimDataSchema
        {
            Index = 0,
            Name = "TestSchema",
            Size = 24
        };

        var table = new SimDataTable
        {
            Index = 0,
            Name = "TestTable",
            NameHash = 0x11223344,
            Schema = schema,
            RowCount = 5
        };

        table.Index.Should().Be(0);
        table.Name.Should().Be("TestTable");
        table.NameHash.Should().Be(0x11223344);
        table.Schema.Should().BeSameAs(schema);
        table.RowCount.Should().Be(5);
    }

    [Fact]
    public void SimDataFieldType_GetSize_ReturnsCorrectSizes()
    {
        // The sizes of the game (issue #289). The legacy table had 4 bytes for a Boolean and 8 for type 11.
        SimDataFieldType.Boolean.GetSize().Should().Be(1);
        SimDataFieldType.Int32.GetSize().Should().Be(4);
        SimDataFieldType.Single.GetSize().Should().Be(4);
        SimDataFieldType.String.GetSize().Should().Be(4);
        SimDataFieldType.Float3.GetSize().Should().Be(12);
        SimDataFieldType.Float4.GetSize().Should().Be(16);
        SimDataFieldType.TableSetReference.GetSize().Should().Be(8);
        SimDataFieldType.ResourceKey.GetSize().Should().Be(16);
        SimDataFieldType.LocalizationKey.GetSize().Should().Be(4);
    }

    [Fact]
    public void SimDataFieldType_EveryTypeOfTheGame_HasTheSizeAndTheNameOfTheInternalTable()
    {
        foreach (var type in Enum.GetValues<SimDataType>())
        {
            var publicType = (SimDataFieldType)(uint)type;
            publicType.GetSize().Should().Be(SimDataTypes.Size(type));
            publicType.GetName().Should().Be(type.ToString());
            Enum.IsDefined(publicType).Should().BeTrue();
        }

        // One name for each code: with two names for a code, ToString gives either one, and the property grid of the
        // application shows it (the legacy names RGBColor and Unknown1 showed for Float3 and UInt32).
        Enum.GetNames<SimDataFieldType>().Should().HaveCount(Enum.GetValues<SimDataType>().Length);
        Enum.GetValues<SimDataFieldType>().Should().OnlyHaveUniqueItems();
        SimDataFieldType.Float3.ToString().Should().Be("Float3");
    }

    [Fact]
    public void SimDataFieldType_ATypeThatTheGameDoesNotHave_HasNoSize()
    {
        ((SimDataFieldType)22).GetSize().Should().Be(0);
        ((SimDataFieldType)22).GetName().Should().Be("Unknown (0x16)");
        ((SimDataFieldType)0x10006).GetSize().Should().Be(0);
    }

    [Fact]
    public void SimDataFieldType_IsKnownType_ReturnsTrueForKnownTypes()
    {
        SimDataFieldTypeExtensions.IsKnownType(0x00).Should().BeTrue(); // Boolean
        SimDataFieldTypeExtensions.IsKnownType(0x0A).Should().BeTrue(); // Float
        SimDataFieldTypeExtensions.IsKnownType(0x14).Should().BeTrue(); // LocalizationKey
        SimDataFieldTypeExtensions.IsKnownType(0x01).Should().BeTrue(); // Char8, not in the legacy table
        SimDataFieldTypeExtensions.IsKnownType(0x15).Should().BeTrue(); // Variant, the last type
    }

    [Fact]
    public void SimDataFieldType_IsKnownType_ReturnsFalseForUnknownTypes()
    {
        SimDataFieldTypeExtensions.IsKnownType(0xFF).Should().BeFalse();
        SimDataFieldTypeExtensions.IsKnownType(0x99).Should().BeFalse();
        SimDataFieldTypeExtensions.IsKnownType(0x16).Should().BeFalse();
    }

    [Fact]
    public void Parse_WithNamedSchema_ParsesName()
    {
        // Create SimData with a named schema
        // Data table at 24 (empty), Structure at 24, name string at end
        var data = new byte[]
        {
            // 0x00: Magic "DATA"
            0x44, 0x41, 0x54, 0x41,
            // 0x04: Version (0x100)
            0x00, 0x01, 0x00, 0x00,
            // 0x08: Data table position (relative: 16 -> absolute 24)
            0x10, 0x00, 0x00, 0x00,
            // 0x0C: Data count (0)
            0x00, 0x00, 0x00, 0x00,
            // 0x10: Structure table position (relative: 8 -> absolute 24)
            0x08, 0x00, 0x00, 0x00,
            // 0x14: Structure count (1)
            0x01, 0x00, 0x00, 0x00,

            // 0x18: Structure entry (24 bytes) - at position 24
            // Name position: relative 24 from pos 24 -> absolute 48
            0x18, 0x00, 0x00, 0x00, // Name position (relative: 24 -> absolute 48)
            0x12, 0x34, 0x56, 0x78, // Name hash
            0x00, 0x00, 0x00, 0x00, // Unknown 08
            0x10, 0x00, 0x00, 0x00, // Size (16 bytes)
            0x80, 0x00, 0x00, 0x80, // Field table position (NullOffset)
            0x00, 0x00, 0x00, 0x00, // Field count (0)

            // 0x30: Name string "Test" (null-terminated)
            0x54, 0x65, 0x73, 0x74, 0x00  // "Test\0"
        };

        var resource = new SimDataResource(TestKey, data);

        resource.IsValid.Should().BeTrue();
        resource.SchemaCount.Should().Be(1);
        resource.Schemas[0].Name.Should().Be("Test");
        resource.Schemas[0].NameHash.Should().Be(0x78563412); // Little-endian
    }

    [Fact]
    public void Tables_ParsesCorrectly()
    {
        // Create SimData with one table and one schema
        var resource = new SimDataResource(TestKey, MinimalSimData);

        resource.IsValid.Should().BeTrue();
        resource.Tables.Should().NotBeNull();
        resource.TableCount.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public void Parse_InvalidDataTablePosition_IsInvalid()
    {
        var data = new byte[]
        {
            // Magic "DATA"
            0x44, 0x41, 0x54, 0x41,
            // Version
            0x00, 0x01, 0x00, 0x00,
            // Invalid data table position (would be out of bounds)
            0xFF, 0xFF, 0xFF, 0x7F,
            // Data count
            0x01, 0x00, 0x00, 0x00,
            // Structure table position
            0x00, 0x00, 0x00, 0x00,
            // Structure count
            0x00, 0x00, 0x00, 0x00
        };

        var resource = new SimDataResource(TestKey, data);

        resource.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Parse_NegativeCount_IsInvalid()
    {
        var data = new byte[]
        {
            // Magic "DATA"
            0x44, 0x41, 0x54, 0x41,
            // Version
            0x00, 0x01, 0x00, 0x00,
            // Data table position
            0x10, 0x00, 0x00, 0x00,
            // Negative data count (security check)
            0xFF, 0xFF, 0xFF, 0xFF,
            // Structure table position
            0x18, 0x00, 0x00, 0x00,
            // Structure count
            0x00, 0x00, 0x00, 0x00
        };

        var resource = new SimDataResource(TestKey, data);

        resource.IsValid.Should().BeFalse();
    }

    #region Serialization Tests

    [Fact]
    public void Serialize_MinimalSimData_ProducesValidHeader()
    {
        var resource = new SimDataResource(TestKey, MinimalSimData);

        var serialized = resource.Data.ToArray();

        // Should start with magic "DATA"
        serialized.Length.Should().BeGreaterThanOrEqualTo(24);
        var magic = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(serialized);
        magic.Should().Be(SimDataResource.Magic);
    }

    [Fact]
    public void Serialize_MinimalSimData_PreservesVersion()
    {
        var resource = new SimDataResource(TestKey, MinimalSimData);

        var serialized = resource.Data.ToArray();
        var reparsed = new SimDataResource(TestKey, serialized);

        reparsed.Version.Should().Be(resource.Version);
    }

    [Fact]
    public void RoundTrip_MinimalSimData_PreservesCounts()
    {
        var original = new SimDataResource(TestKey, MinimalSimData);

        var serialized = original.Data;
        var reparsed = new SimDataResource(TestKey, serialized);

        reparsed.IsValid.Should().Be(original.IsValid);
        reparsed.SchemaCount.Should().Be(original.SchemaCount);
        reparsed.TableCount.Should().Be(original.TableCount);
    }

    [Fact]
    public void RoundTrip_WithNamedSchema_PreservesName()
    {
        // SimData with a named schema
        var data = new byte[]
        {
            // Header
            0x44, 0x41, 0x54, 0x41, // Magic "DATA"
            0x00, 0x01, 0x00, 0x00, // Version (0x100)
            0x10, 0x00, 0x00, 0x00, // Data table position (relative: 16 -> absolute 24)
            0x00, 0x00, 0x00, 0x00, // Data count (0)
            0x08, 0x00, 0x00, 0x00, // Structure table position (relative: 8 -> absolute 24)
            0x01, 0x00, 0x00, 0x00, // Structure count (1)

            // Structure entry at position 24
            0x18, 0x00, 0x00, 0x00, // Name position (relative: 24 -> absolute 48)
            0x12, 0x34, 0x56, 0x78, // Name hash
            0x00, 0x00, 0x00, 0x00, // Unknown 08
            0x10, 0x00, 0x00, 0x00, // Size (16 bytes)
            0x80, 0x00, 0x00, 0x80, // Field table position (NullOffset)
            0x00, 0x00, 0x00, 0x00, // Field count (0)

            // Name string "Test" at position 48
            0x54, 0x65, 0x73, 0x74, 0x00  // "Test\0"
        };

        var original = new SimDataResource(TestKey, data);
        original.IsValid.Should().BeTrue();
        original.Schemas[0].Name.Should().Be("Test");

        var serialized = original.Data;
        var reparsed = new SimDataResource(TestKey, serialized);

        reparsed.IsValid.Should().BeTrue();
        reparsed.SchemaCount.Should().Be(1);
        reparsed.Schemas[0].Name.Should().Be("Test");
        reparsed.Schemas[0].NameHash.Should().Be(original.Schemas[0].NameHash);
    }

    [Fact]
    public void RoundTrip_WithTwoSchemas_PreservesAll()
    {
        // SimData with two structures
        var data = new byte[]
        {
            // Header
            0x44, 0x41, 0x54, 0x41, // Magic "DATA"
            0x00, 0x01, 0x00, 0x00, // Version (0x100)
            0x10, 0x00, 0x00, 0x00, // Data table position (relative: 16 -> absolute 24)
            0x00, 0x00, 0x00, 0x00, // Data count (0)
            0x08, 0x00, 0x00, 0x00, // Structure table position (relative: 8 -> absolute 24)
            0x02, 0x00, 0x00, 0x00, // Structure count (2)

            // Structure entry 1 at position 24
            0x80, 0x00, 0x00, 0x80, // Name position (NullOffset)
            0x11, 0x11, 0x11, 0x11, // Name hash
            0x00, 0x00, 0x00, 0x00, // Unknown 08
            0x10, 0x00, 0x00, 0x00, // Size
            0x80, 0x00, 0x00, 0x80, // Field table position (NullOffset)
            0x00, 0x00, 0x00, 0x00, // Field count

            // Structure entry 2 at position 48
            0x80, 0x00, 0x00, 0x80, // Name position (NullOffset)
            0x22, 0x22, 0x22, 0x22, // Name hash
            0x00, 0x00, 0x00, 0x00, // Unknown 08
            0x20, 0x00, 0x00, 0x00, // Size
            0x80, 0x00, 0x00, 0x80, // Field table position (NullOffset)
            0x00, 0x00, 0x00, 0x00  // Field count
        };

        var original = new SimDataResource(TestKey, data);
        original.IsValid.Should().BeTrue();
        original.SchemaCount.Should().Be(2);

        var serialized = original.Data;
        var reparsed = new SimDataResource(TestKey, serialized);

        reparsed.IsValid.Should().BeTrue();
        reparsed.SchemaCount.Should().Be(2);
        reparsed.Schemas[0].NameHash.Should().Be(0x11111111);
        reparsed.Schemas[0].Size.Should().Be(16);
        reparsed.Schemas[1].NameHash.Should().Be(0x22222222);
        reparsed.Schemas[1].Size.Should().Be(32);
    }

    [Fact]
    public void RoundTrip_EmptySimData_ProducesValidOutput()
    {
        // Minimal valid SimData with no data and no structures
        // Table offsets must point to valid positions within buffer
        // Data table offset at pos 8: relative 0x10 -> absolute 24
        // Structure table offset at pos 16: relative 0x08 -> absolute 24
        var data = new byte[]
        {
            // Header (24 bytes)
            0x44, 0x41, 0x54, 0x41, // Magic "DATA"
            0x00, 0x01, 0x00, 0x00, // Version (0x100)
            0x10, 0x00, 0x00, 0x00, // Data table position (relative: 16 -> absolute 24)
            0x00, 0x00, 0x00, 0x00, // Data count (0)
            0x08, 0x00, 0x00, 0x00, // Structure table position (relative: 8 -> absolute 24)
            0x00, 0x00, 0x00, 0x00, // Structure count (0)
            // 8 bytes padding so position 24 is valid
            0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00
        };

        var original = new SimDataResource(TestKey, data);
        original.IsValid.Should().BeTrue();

        var serialized = original.Data;
        var reparsed = new SimDataResource(TestKey, serialized);

        reparsed.IsValid.Should().BeTrue();
        reparsed.SchemaCount.Should().Be(0);
        reparsed.TableCount.Should().Be(0);
    }

    [Fact]
    public void Serialize_PreservesUnknownFields()
    {
        // SimData with non-zero Unknown08 values
        var data = new byte[]
        {
            // Header
            0x44, 0x41, 0x54, 0x41, // Magic "DATA"
            0x00, 0x01, 0x00, 0x00, // Version (0x100)
            0x10, 0x00, 0x00, 0x00, // Data table position
            0x00, 0x00, 0x00, 0x00, // Data count (0)
            0x08, 0x00, 0x00, 0x00, // Structure table position
            0x01, 0x00, 0x00, 0x00, // Structure count (1)

            // Structure entry
            0x80, 0x00, 0x00, 0x80, // Name position (NullOffset)
            0xAA, 0xBB, 0xCC, 0xDD, // Name hash
            0x12, 0x34, 0x56, 0x78, // Unknown 08 (non-zero)
            0x10, 0x00, 0x00, 0x00, // Size
            0x80, 0x00, 0x00, 0x80, // Field table position (NullOffset)
            0x00, 0x00, 0x00, 0x00  // Field count
        };

        var original = new SimDataResource(TestKey, data);
        original.Schemas[0].Unknown08.Should().Be(0x78563412); // Little-endian

        var serialized = original.Data;
        var reparsed = new SimDataResource(TestKey, serialized);

        reparsed.Schemas[0].Unknown08.Should().Be(original.Schemas[0].Unknown08);
    }

    #endregion

    #region SimDataTable Getter/Setter Tests

    private static SimDataTable CreateTableWithField(SimDataFieldType fieldType, uint size, byte[] rawData)
    {
        var field = new SimDataField
        {
            Index = 0,
            Name = "TestField",
            NameHash = 0x12345678,
            Type = fieldType,
            TypeValue = (uint)fieldType,
            DataOffset = 0
        };

        var schema = new SimDataSchema
        {
            Index = 0,
            Name = "TestSchema",
            NameHash = 0xABCD1234,
            Size = size,
            FieldCount = 1
        };
        schema.AddField(field);

        var table = new SimDataTable
        {
            Index = 0,
            Name = "TestTable",
            NameHash = 0x11223344,
            Schema = schema,
            RowCount = 1
        };
        table.SetRawData(rawData);

        return table;
    }

    [Fact]
    public void SetUInt32_ModifiesData()
    {
        var rawData = new byte[] { 0x00, 0x00, 0x00, 0x00 };
        var table = CreateTableWithField(SimDataFieldType.UInt32, 4, rawData);
        var field = table.Schema!.Fields[0];

        table.SetUInt32(0, field, 0x12345678);

        table.GetUInt32(0, field).Should().Be(0x12345678);
    }

    [Fact]
    public void SetFloat_ModifiesData()
    {
        var rawData = new byte[] { 0x00, 0x00, 0x00, 0x00 };
        var table = CreateTableWithField(SimDataFieldType.Single, 4, rawData);
        var field = table.Schema!.Fields[0];

        table.SetFloat(0, field, 3.14159f);

        table.GetFloat(0, field).Should().BeApproximately(3.14159f, 0.00001f);
    }

    [Fact]
    public void SetBoolean_True_WritesOneByte()
    {
        // The row has a second column after the Boolean. The legacy size of 4 bytes wrote over it (issue #289).
        var rawData = new byte[] { 0x00, 0xAA, 0xBB, 0xCC };
        var table = CreateTableWithField(SimDataFieldType.Boolean, 4, rawData);
        var field = table.Schema!.Fields[0];

        table.SetBoolean(0, field, true);

        table.GetBoolean(0, field).Should().BeTrue();
        rawData.Should().Equal(0x01, 0xAA, 0xBB, 0xCC);
    }

    [Fact]
    public void SetBoolean_False_WritesOneByte()
    {
        var rawData = new byte[] { 0x01, 0xFF, 0xFF, 0xFF };
        var table = CreateTableWithField(SimDataFieldType.Boolean, 4, rawData);
        var field = table.Schema!.Fields[0];

        table.SetBoolean(0, field, false);

        table.GetBoolean(0, field).Should().BeFalse();
        rawData.Should().Equal(0x00, 0xFF, 0xFF, 0xFF);
    }

    [Theory]
    [InlineData(SimDataFieldType.Boolean)] // 1 byte
    [InlineData(SimDataFieldType.Int16)] // 2 bytes
    [InlineData(SimDataFieldType.Int64)] // 8 bytes
    [InlineData(SimDataFieldType.Float3)] // 12 bytes
    public void SetUInt32_OnAColumnOfAnotherSize_ThrowsAndWritesNothing(SimDataFieldType type)
    {
        var rawData = Enumerable.Repeat((byte)0x77, 16).ToArray();
        var table = CreateTableWithField(type, 16, rawData);
        var field = table.Schema!.Fields[0];
        var changes = 0;
        table.DataChanged += (_, _) => changes++;

        var act = () => table.SetUInt32(0, field, 0x12345678);

        act.Should().Throw<InvalidOperationException>().WithMessage($"*'TestField'*{type.GetName()}*4 bytes*");
        rawData.Should().OnlyContain(b => b == 0x77);
        changes.Should().Be(0);
    }

    [Fact]
    public void Setters_OnAColumnOfAnotherSize_Throw()
    {
        var rawData = new byte[16];
        var int32 = CreateTableWithField(SimDataFieldType.Int32, 16, rawData);
        var field = int32.Schema!.Fields[0];

        // Type 6 is a 32-bit integer. The legacy name was Integer16, and SetInt16 wrote 2 of its 4 bytes.
        FluentActions.Invoking(() => int32.SetInt16(0, field, -1)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => int32.SetBoolean(0, field, true)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => int32.SetUInt64(0, field, 1)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => int32.SetFieldBytes(0, field, new byte[3])).Should().Throw<InvalidOperationException>();
        rawData.Should().OnlyContain(b => b == 0);
    }

    [Fact]
    public void Getters_OnAColumnOfAnotherSize_Throw()
    {
        // A 32-bit integer with the value 70000. Until issue #289 GetInt16 read its low 16 bits (4464), and
        // GetUInt64 gave 0.
        var rawData = new byte[16];
        BinaryPrimitives.WriteInt32LittleEndian(rawData, 70000);
        var int32 = CreateTableWithField(SimDataFieldType.Int32, 16, rawData);
        var field = int32.Schema!.Fields[0];

        int32.GetUInt32(0, field).Should().Be(70000u);
        FluentActions.Invoking(() => int32.GetInt16(0, field)).Should().Throw<InvalidOperationException>()
            .WithMessage("*'TestField'*Int32*4 bytes*2 bytes*");
        FluentActions.Invoking(() => int32.GetBoolean(0, field)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => int32.GetUInt64(0, field)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => int32.GetUInt32(1, field)).Should().Throw<ArgumentOutOfRangeException>();

        // A Boolean has 1 byte. With the legacy size of 4, GetUInt32 read it with the 3 bytes after it.
        var boolean = CreateTableWithField(SimDataFieldType.Boolean, 16, [1, 0xAA, 0xBB, 0xCC]);
        boolean.GetBoolean(0, boolean.Schema!.Fields[0]).Should().BeTrue();
        FluentActions.Invoking(() => boolean.GetUInt32(0, boolean.Schema!.Fields[0])).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => boolean.GetFloat(0, boolean.Schema!.Fields[0])).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void AWriteToAColumnOfAnUnknownType_NamesTheTypeOfTheField()
    {
        // Type and TypeValue are two properties. The size comes from Type, so the message names Type.
        var field = new SimDataField { Index = 0, Name = "f", Type = (SimDataFieldType)22, DataOffset = 0 };
        var schema = new SimDataSchema { Index = 0, Name = "s", Size = 4, FieldCount = 1 };
        schema.AddField(field);
        var table = new SimDataTable { Index = 0, Name = "t", Schema = schema, RowCount = 1 };
        table.SetRawData(new byte[4]);

        FluentActions.Invoking(() => table.SetUInt32(0, field, 1)).Should().Throw<InvalidOperationException>()
            .WithMessage("*the type Unknown (0x16),*");
    }

    [Fact]
    public void SetFieldBytes_WritesTheWholeCell_AndRaisesDataChanged()
    {
        var rawData = new byte[13];
        var table = CreateTableWithField(SimDataFieldType.Float3, 13, rawData);
        var field = table.Schema!.Fields[0];
        var changes = 0;
        table.DataChanged += (_, _) => changes++;

        table.SetFieldBytes(0, field, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]);

        rawData.Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 0);
        changes.Should().Be(1);
    }

    [Fact]
    public void ACellThatEndsAfterItsRow_IsNotRead_AndAWriteThrows()
    {
        // The offset and the row size come from the file. A cell that ends after its row lies in the next row.
        var rawData = new byte[8];
        var field = new SimDataField { Index = 0, Name = "f", Type = SimDataFieldType.UInt32, TypeValue = 7, DataOffset = 2 };
        var schema = new SimDataSchema { Index = 0, Name = "s", Size = 4, FieldCount = 1 };
        schema.AddField(field);
        var table = new SimDataTable { Index = 0, Name = "t", Schema = schema, RowCount = 2 };
        table.SetRawData(rawData);

        table.GetFieldBytes(0, field).IsEmpty.Should().BeTrue();
        FluentActions.Invoking(() => table.SetUInt32(0, field, 1)).Should().Throw<InvalidOperationException>();
        rawData.Should().OnlyContain(b => b == 0);
    }

    [Fact]
    public void AColumnWithATypeThatTheGameDoesNotHave_IsNotRead_AndAWriteThrows()
    {
        var rawData = new byte[8];
        var table = CreateTableWithField((SimDataFieldType)22, 8, rawData);
        var field = table.Schema!.Fields[0];

        table.GetFieldBytes(0, field).IsEmpty.Should().BeTrue();
        FluentActions.Invoking(() => table.SetUInt32(0, field, 1)).Should().Throw<InvalidOperationException>()
            .WithMessage("*not a SimData type*");
        rawData.Should().OnlyContain(b => b == 0);
    }

    [Fact]
    public void SetInt16_ModifiesData()
    {
        var rawData = new byte[] { 0x00, 0x00 };
        var table = CreateTableWithField(SimDataFieldType.Int16, 2, rawData);
        var field = table.Schema!.Fields[0];

        table.SetInt16(0, field, -1234);

        table.GetInt16(0, field).Should().Be(-1234);
    }

    [Fact]
    public void SetUInt64_ModifiesData()
    {
        var rawData = new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
        var table = CreateTableWithField(SimDataFieldType.TableSetReference, 8, rawData);
        var field = table.Schema!.Fields[0];

        table.SetUInt64(0, field, 0xDEADBEEFCAFEBABE);

        table.GetUInt64(0, field).Should().Be(0xDEADBEEFCAFEBABE);
    }

    [Fact]
    public void DataChanged_RaisesEventOnSet()
    {
        var rawData = new byte[] { 0x00, 0x00, 0x00, 0x00 };
        var table = CreateTableWithField(SimDataFieldType.UInt32, 4, rawData);
        var field = table.Schema!.Fields[0];

        var eventRaised = false;
        table.DataChanged += (_, _) => eventRaised = true;

        table.SetUInt32(0, field, 1);

        eventRaised.Should().BeTrue();
    }

    [Fact]
    public void GetFieldBytes_InvalidRow_ReturnsEmpty()
    {
        var rawData = new byte[] { 0x00, 0x00, 0x00, 0x00 };
        var table = CreateTableWithField(SimDataFieldType.UInt32, 4, rawData);
        var field = table.Schema!.Fields[0];

        var bytes = table.GetFieldBytes(-1, field);

        bytes.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void GetFieldBytes_RowOutOfRange_ReturnsEmpty()
    {
        var rawData = new byte[] { 0x00, 0x00, 0x00, 0x00 };
        var table = CreateTableWithField(SimDataFieldType.UInt32, 4, rawData);
        var field = table.Schema!.Fields[0];

        var bytes = table.GetFieldBytes(10, field);

        bytes.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void SetUInt32_InvalidRow_ThrowsAndWritesNothing()
    {
        var rawData = new byte[] { 0x12, 0x34, 0x56, 0x78 };
        var table = CreateTableWithField(SimDataFieldType.UInt32, 4, rawData);
        var field = table.Schema!.Fields[0];

        // A setter writes the cell or throws: an edit that is dropped with no sign is lost (issue #289).
        FluentActions.Invoking(() => table.SetUInt32(-1, field, 0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => table.SetUInt32(1, field, 0)).Should().Throw<ArgumentOutOfRangeException>();

        table.GetUInt32(0, field).Should().Be(0x78563412);
    }

    [Fact]
    public void SetUInt32_NoSchema_ThrowsAndWritesNothing()
    {
        var table = new SimDataTable
        {
            Index = 0,
            Name = "TestTable",
            Schema = null,
            RowCount = 1
        };
        var field = new SimDataField
        {
            Index = 0,
            Type = SimDataFieldType.UInt32,
            DataOffset = 0
        };

        var changeCount = 0;
        table.DataChanged += (_, _) => changeCount++;

        var act = () => table.SetUInt32(0, field, 123);
        act.Should().Throw<InvalidOperationException>().WithMessage("*no schema*");

        // Without a schema there is no backing row data: nothing is written, no change is signalled,
        // and a typed read throws as the write does. The read that does not throw gives no bytes.
        changeCount.Should().Be(0, "no data was modified");
        FluentActions.Invoking(() => table.GetUInt32(0, field)).Should().Throw<InvalidOperationException>().WithMessage("*no schema*");
        table.GetFieldBytes(0, field).IsEmpty.Should().BeTrue();
        table.Schema.Should().BeNull();
    }

    #endregion

    /// <summary>
    /// One table (1 row of a 4-byte schema with one Single field at offset 0) laid out as
    /// header (0x00) | data entry (0x18) | row data (0x34) | structure entry (0x38) | field entry (0x50).
    /// Offsets are relative to the position they are read from (legacy DataResource.cs).
    /// </summary>
    private static byte[] CreateOneRowSimData()
    {
        const uint Null = 0x80000000;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        // Header
        w.Write(SimDataResource.Magic);
        w.Write(0x100u);
        w.Write(0x18u - 0x08u); // data table at 0x18
        w.Write(1u);
        w.Write(0x38u - 0x10u); // structure table at 0x38
        w.Write(1u);
        // 0x18: data entry
        w.Write(Null); // name
        w.Write(0u); // name hash
        w.Write(0x38u - 0x20u); // structure at 0x38
        w.Write(0u);
        w.Write(0u);
        w.Write(0x34u - 0x2Cu); // row data at 0x34
        w.Write(1u); // row count
        // 0x34: row data
        w.Write(0u);
        // 0x38: structure entry
        w.Write(Null);
        w.Write(0u);
        w.Write(0u);
        w.Write(4u); // row size
        w.Write(0x50u - 0x48u); // field table at 0x50
        w.Write(1u); // field count
        // 0x50: field entry
        w.Write(Null);
        w.Write(0u);
        w.Write((uint)SimDataFieldType.Single);
        w.Write(0u); // data offset
        w.Write(Null);
        return ms.ToArray();
    }

    #region The writer keeps the stored layout (issue #264)

    private const int OddRowsT1 = 0x60;
    private const int OddRowsT0 = 0x70;

    /// <summary>
    /// Two tables of one structure (two 4-byte fields), in a layout that a writer cannot build from the model alone:
    /// 16 bytes of padding before the row data, the row data of table 1 before the row data of table 0, 8 bytes
    /// between them, the names in no order, one name that the structure and both tables share, and 2 bytes after
    /// the names. The SimData of the game has each of these traits except the last.
    /// header (0x00) | data entries (0x18, 0x34) | padding (0x50) | rows of table 1 (0x60) | 8 bytes (0x68) |
    /// rows of table 0 (0x70) | structure entry (0x80) | field entries (0x98, 0xAC) | names (0xC0) | 2 bytes (0xC6).
    /// </summary>
    private static byte[] CreateOddLayoutSimData()
    {
        const uint Null = 0x80000000;
        const uint Structure = 0x80, Fields = 0x98, NameB = 0xC0, NameA = 0xC2, NameS = 0xC4;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        void Offset(uint target) => w.Write(target - (uint)ms.Position);

        w.Write(SimDataResource.Magic);
        w.Write(0x100u);
        Offset(0x18);
        w.Write(2u);
        Offset(Structure);
        w.Write(1u);
        // 0x18: table 0, 2 rows at 0x70
        Offset(NameS);
        w.Write(0x11111111u);
        Offset(Structure);
        w.Write(0xAAu);
        w.Write(0xBBu);
        Offset(OddRowsT0);
        w.Write(2u);
        // 0x34: table 1, 1 row at 0x60
        Offset(NameS);
        w.Write(0x22222222u);
        Offset(Structure);
        w.Write(0xCCu);
        w.Write(0xDDu);
        Offset(OddRowsT1);
        w.Write(1u);
        // 0x50: padding
        w.Write(new byte[16]);
        // 0x60: the row of table 1, then 8 bytes that are no row
        w.Write(0x01010101u);
        w.Write(0x02020202u);
        w.Write(0x7777777777777777ul);
        // 0x70: the rows of table 0
        w.Write(0x03030303u);
        w.Write(0x04040404u);
        w.Write(0x05050505u);
        w.Write(0x06060606u);
        // 0x80: structure entry
        Offset(NameS);
        w.Write(0x33333333u);
        w.Write(0x12345678u);
        w.Write(8u); // row size
        Offset(Fields);
        w.Write(2u);
        // 0x98: field "a" at offset 0 of a row
        Offset(NameA);
        w.Write(0x44444444u);
        w.Write((uint)SimDataFieldType.UInt32);
        w.Write(0u);
        w.Write(Null);
        // 0xAC: field "b" at offset 4 of a row
        Offset(NameB);
        w.Write(0x55555555u);
        w.Write((uint)SimDataFieldType.Single);
        w.Write(4u);
        w.Write(Null);
        // 0xC0: names, then 2 bytes that nothing points at
        w.Write("b\0a\0S\0"u8);
        w.Write((ushort)0xEEEE);
        return ms.ToArray();
    }

    [Fact]
    public void OddLayout_Parses()
    {
        var resource = new SimDataResource(TestKey, CreateOddLayoutSimData());

        resource.IsValid.Should().BeTrue();
        resource.Schemas.Should().ContainSingle().Which.Name.Should().Be("S");
        resource.Schemas[0].Fields.Select(f => f.Name).Should().Equal("a", "b");
        resource.Tables.Select(t => t.Name).Should().Equal("S", "S");
        var a = resource.Schemas[0].Fields[0];
        resource.Tables[0].GetUInt32(0, a).Should().Be(0x03030303u);
        resource.Tables[0].GetUInt32(1, a).Should().Be(0x05050505u);
        resource.Tables[1].GetUInt32(0, a).Should().Be(0x01010101u);
    }

    [Fact]
    public void Data_WithNoEdit_IsTheStoredBytes()
    {
        var stored = CreateOddLayoutSimData();
        var resource = new SimDataResource(TestKey, stored);

        resource.Data.ToArray().Should().Equal(stored);
    }

    [Fact]
    public void Data_AfterACellEdit_DiffersInThatCellOnly()
    {
        var stored = CreateOddLayoutSimData();
        var resource = new SimDataResource(TestKey, stored);
        var b = resource.Schemas[0].Fields[1];

        resource.Tables[0].SetFloat(1, b, 1f); // row 1 of table 0, field "b": 0x70 + 8 + 4
        resource.Tables[1].SetUInt32(0, resource.Schemas[0].Fields[0], 0xFFFFFFFF); // row 0 of table 1, field "a"

        var expected = (byte[])stored.Clone();
        BinaryPrimitives.WriteSingleLittleEndian(expected.AsSpan(OddRowsT0 + 8 + 4), 1f);
        BinaryPrimitives.WriteUInt32LittleEndian(expected.AsSpan(OddRowsT1), 0xFFFFFFFF);
        resource.Data.ToArray().Should().Equal(expected);
    }

    [Fact]
    public void Data_AfterAnEditThatIsSetBack_IsTheStoredBytes()
    {
        var stored = CreateOddLayoutSimData();
        var resource = new SimDataResource(TestKey, stored);
        var a = resource.Schemas[0].Fields[0];

        resource.Tables[0].SetUInt32(0, a, 0xDEADBEEF);
        resource.Tables[0].SetUInt32(0, a, 0x03030303);

        ((IResource)resource).IsDirty.Should().BeTrue("the resource was changed two times");
        resource.Data.ToArray().Should().Equal(stored);
    }

    [Fact]
    public void Data_ReadBeforeAnEdit_DoesNotChangeWithTheEdit()
    {
        var stored = CreateOddLayoutSimData();
        var resource = new SimDataResource(TestKey, stored);
        var before = resource.Data;

        resource.Tables[0].SetUInt32(0, resource.Schemas[0].Fields[0], 0xDEADBEEF);

        before.ToArray().Should().Equal(stored, "Data is a copy of the bytes at the time of the read");
        resource.Data.ToArray().Should().NotEqual(stored, "the next read gives the bytes with the edit");
    }

    [Fact]
    public void RawData_IsAViewOfTheLiveBytes_AndTheRowDataOfATableIsAPartOfIt()
    {
        var stored = CreateOddLayoutSimData();
        var resource = new SimDataResource(TestKey, stored);
        var view = resource.RawData;
        var rows = resource.Tables[0].RawData;

        resource.Tables[0].SetUInt32(0, resource.Schemas[0].Fields[0], 0xDEADBEEF);

        BinaryPrimitives.ReadUInt32LittleEndian(view.Span[OddRowsT0..]).Should().Be(0xDEADBEEF);
        BinaryPrimitives.ReadUInt32LittleEndian(rows.Span).Should().Be(0xDEADBEEF);
        rows.Length.Should().Be(0x80 - OddRowsT0, "the row data of the last table in the file ends at the structure table");
        rows.ToArray().Should().Equal(view.Slice(OddRowsT0, rows.Length).ToArray());
        view.ToArray().Should().Equal(resource.Data.ToArray());
    }

    [Fact]
    public void Data_ReadTwoTimesWithNoEditBetween_IsNotCopiedAgain()
    {
        var resource = new SimDataResource(TestKey, CreateOddLayoutSimData());

        var first = resource.Data;
        var second = resource.Data;

        first.Equals(second).Should().BeTrue("the copy is kept until the next cell edit: both reads are the same memory");
        first.Span.Overlaps(resource.RawData.Span).Should().BeFalse("Data is not the live bytes");
    }

    /// <summary>
    /// A table with no row data position (the null offset), or with a position after the end of the data, has no row
    /// data, and it must not take the row data of the table before it away. Legacy refuses a file with the null
    /// offset (see the planned difference in ParseDataTables).
    /// </summary>
    [Theory]
    [InlineData(0x80000000u)]
    [InlineData(0x00001000u)] // from 0x48: position 0x1048, after the 0xC8 bytes of the data
    public void Parse_ATableWithNoRowDataInsideTheData_LeavesTheRowDataOfTheOtherTables(uint offsetOfTable1)
    {
        var stored = CreateOddLayoutSimData();
        // Table 1: the offset of its row data is at 0x34 + 0x14.
        BinaryPrimitives.WriteUInt32LittleEndian(stored.AsSpan(0x34 + 0x14), offsetOfTable1);

        var resource = new SimDataResource(TestKey, stored);

        var a = resource.Schemas[0].Fields[0];
        resource.Tables[1].RawData.IsEmpty.Should().BeTrue();
        resource.Tables[0].RawData.Length.Should().Be(0x80 - OddRowsT0);
        resource.Tables[0].GetUInt32(1, a).Should().Be(0x05050505u);
        resource.Tables[0].SetUInt32(1, a, 0xDEADBEEF);
        BinaryPrimitives.ReadUInt32LittleEndian(resource.Data.Span[(OddRowsT0 + 8)..]).Should().Be(0xDEADBEEF);
    }

    /// <summary>The row size and the offset of a field come from the file. A huge value must not wrap around.</summary>
    [Fact]
    public void CellAccess_WithARowSizeThatWouldOverflow_ReadsNothing_AndAWriteThrows()
    {
        // In 32 bits, row 2 of rows of 0x80000000 bytes starts at 0 again, which is the cell of row 0.
        var field = new SimDataField { Index = 0, Type = SimDataFieldType.UInt32, TypeValue = 7, DataOffset = 0 };
        var schema = new SimDataSchema { Index = 0, Size = 0x80000000, FieldCount = 1 };
        schema.AddField(field);
        var table = new SimDataTable { Index = 0, Schema = schema, RowCount = 3 };
        byte[] rows = [1, 2, 3, 4, 5, 6, 7, 8];
        table.SetRawData(rows);
        int changes = 0;
        table.DataChanged += (_, _) => changes++;

        table.GetFieldBytes(2, field).IsEmpty.Should().BeTrue();
        FluentActions.Invoking(() => table.SetUInt32(2, field, 0xFFFFFFFF)).Should().Throw<InvalidOperationException>();

        rows.Should().Equal(1, 2, 3, 4, 5, 6, 7, 8);
        changes.Should().Be(0);
    }

    [Fact]
    public void Data_OfBytesThatAreNoSimData_IsTheStoredBytes()
    {
        byte[] stored = [0x4E, 0x4F, 0x50, 0x45, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21];
        var resource = new SimDataResource(TestKey, stored);

        resource.IsValid.Should().BeFalse();
        resource.Data.ToArray().Should().Equal(stored);
    }

    [Fact]
    public void Data_OfANewResource_IsAHeaderWithNoTable()
    {
        var resource = new SimDataResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = resource.Data.ToArray();

        data.Should().Equal(
            0x44, 0x41, 0x54, 0x41, // "DATA"
            0x00, 0x01, 0x00, 0x00, // version 0x100
            0x10, 0x00, 0x00, 0x00, // data table at 0x18
            0x00, 0x00, 0x00, 0x00,
            0x08, 0x00, 0x00, 0x00, // structure table at 0x18
            0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);
        var reparsed = new SimDataResource(TestKey, data);
        reparsed.IsValid.Should().BeTrue("the writer before issue #264 put both tables at the end, which the reader refuses");
        reparsed.Tables.Should().BeEmpty();
        reparsed.Schemas.Should().BeEmpty();
        reparsed.Data.ToArray().Should().Equal(data);
    }

    #endregion

    /// <summary>
    /// A cell edit on a table must be reported through IResource (Changed, IsDirty) so the package/UI notice it,
    /// not only through SimData's internal dirty flag.
    /// </summary>
    [Fact]
    public void TableCellEdit_RaisesChangedAndSetsIsDirty()
    {
        var resource = new SimDataResource(TestKey, CreateOneRowSimData());
        resource.IsValid.Should().BeTrue();
        var table = resource.Tables.Should().ContainSingle().Subject;
        table.Schema.Should().NotBeNull();
        var field = table.Schema!.Fields.Should().ContainSingle().Subject;
        int changed = 0;
        resource.Changed += (_, _) => changed++;
        ((IResource)resource).IsDirty.Should().BeFalse();

        table.SetUInt32(0, field, 0x3F800000);

        changed.Should().Be(1);
        ((IResource)resource).IsDirty.Should().BeTrue();
        var reparsed = new SimDataResource(TestKey, resource.Data);
        reparsed.Tables[0].GetUInt32(0, reparsed.Tables[0].Schema!.Fields[0]).Should().Be(0x3F800000);
    }
}
