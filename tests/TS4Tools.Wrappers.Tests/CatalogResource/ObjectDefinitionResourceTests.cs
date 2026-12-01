using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Tests for <see cref="ObjectDefinitionResource"/>.
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/ObjectDefinitionResource.cs
/// - Type ID: 0xC0DB5AE7
/// - Table-based format with property IDs pointing to data at offsets
/// - TGI blocks use swapped instance (high/low 32 bits swapped)
/// </summary>
public class ObjectDefinitionResourceTests
{
    private static readonly ResourceKey TestKey = new(ObjectDefinitionResource.TypeId, 0, 0);

    [Fact]
    public void TypeId_IsCorrect()
    {
        ObjectDefinitionResource.TypeId.Should().Be(0xC0DB5AE7);
    }

    [Fact]
    public void CreateEmpty_HasDefaultValues()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);

        resource.Version.Should().Be(1);
        resource.Name.Should().BeNull();
        resource.Tuning.Should().BeNull();
        resource.SimoleonPrice.Should().BeNull();
    }

    [Fact]
    public void RoundTrip_NameProperty_PreservesData()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Name);
        resource.Name = "TestObject";

        var data = resource.Data.ToArray();
        var parsed = new ObjectDefinitionResource(TestKey, data);

        parsed.HasProperty(ObjectDefinitionPropertyId.Name).Should().BeTrue();
        parsed.Name.Should().Be("TestObject");
    }

    [Fact]
    public void RoundTrip_BasicProperties_PreservesData()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.SimoleonPrice);
        resource.AddProperty(ObjectDefinitionPropertyId.PositiveEnvironmentScore);
        resource.AddProperty(ObjectDefinitionPropertyId.NegativeEnvironmentScore);
        resource.AddProperty(ObjectDefinitionPropertyId.ThumbnailGeometryState);
        resource.SimoleonPrice = 1234;
        resource.PositiveEnvironmentScore = 2.5f;
        resource.NegativeEnvironmentScore = -1.5f;
        resource.ThumbnailGeometryState = 0xABCDEF01;

        var data = resource.Data.ToArray();
        var parsed = new ObjectDefinitionResource(TestKey, data);

        parsed.SimoleonPrice.Should().Be(1234);
        parsed.PositiveEnvironmentScore.Should().Be(2.5f);
        parsed.NegativeEnvironmentScore.Should().Be(-1.5f);
        parsed.ThumbnailGeometryState.Should().Be(0xABCDEF01);
    }

    [Fact]
    public void RoundTrip_StringProperties_PreservesData()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Name);
        resource.AddProperty(ObjectDefinitionPropertyId.Tuning);
        resource.AddProperty(ObjectDefinitionPropertyId.MaterialVariant);
        resource.Name = "MyObject";
        resource.Tuning = "object_tuning_12345";
        resource.MaterialVariant = "wood_oak";

        var data = resource.Data.ToArray();
        var parsed = new ObjectDefinitionResource(TestKey, data);

        parsed.Name.Should().Be("MyObject");
        parsed.Tuning.Should().Be("object_tuning_12345");
        parsed.MaterialVariant.Should().Be("wood_oak");
    }

    [Fact]
    public void RoundTrip_TuningId_PreservesData()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.TuningId);
        resource.TuningId = 0x123456789ABCDEF0;

        var data = resource.Data.ToArray();
        var parsed = new ObjectDefinitionResource(TestKey, data);

        parsed.TuningId.Should().Be(0x123456789ABCDEF0);
    }

    [Fact]
    public void RoundTrip_Components_PreservesData()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Components);
        resource.Components = [0x11111111, 0x22222222, 0x33333333];

        var data = resource.Data.ToArray();
        var parsed = new ObjectDefinitionResource(TestKey, data);

        parsed.Components.Should().NotBeNull();
        parsed.Components.Should().HaveCount(3);
        parsed.Components![0].Should().Be(0x11111111);
        parsed.Components![1].Should().Be(0x22222222);
        parsed.Components![2].Should().Be(0x33333333);
    }

    [Fact]
    public void RoundTrip_BooleanProperties_PreservesData()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Unknown2);
        resource.AddProperty(ObjectDefinitionPropertyId.IsBaby);
        resource.Unknown2 = true;
        resource.IsBaby = false;

        var data = resource.Data.ToArray();
        var parsed = new ObjectDefinitionResource(TestKey, data);

        parsed.Unknown2.Should().BeTrue();
        parsed.IsBaby.Should().BeFalse();
    }

    [Fact]
    public void RoundTrip_EnvironmentScoreEmotionTags_PreservesData()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.EnvironmentScoreEmotionTags);
        resource.EnvironmentScoreEmotionTags = [0x1234, 0x5678, 0x9ABC];

        var data = resource.Data.ToArray();
        var parsed = new ObjectDefinitionResource(TestKey, data);

        parsed.EnvironmentScoreEmotionTags.Should().NotBeNull();
        parsed.EnvironmentScoreEmotionTags.Should().HaveCount(3);
        parsed.EnvironmentScoreEmotionTags![0].Should().Be(0x1234);
        parsed.EnvironmentScoreEmotionTags![1].Should().Be(0x5678);
        parsed.EnvironmentScoreEmotionTags![2].Should().Be(0x9ABC);
    }

    [Fact]
    public void RoundTrip_EnvironmentScores_PreservesData()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.EnvironmentScores);
        resource.EnvironmentScores = [1.0f, 2.5f, -0.5f];

        var data = resource.Data.ToArray();
        var parsed = new ObjectDefinitionResource(TestKey, data);

        parsed.EnvironmentScores.Should().NotBeNull();
        parsed.EnvironmentScores.Should().HaveCount(3);
        parsed.EnvironmentScores![0].Should().Be(1.0f);
        parsed.EnvironmentScores![1].Should().Be(2.5f);
        parsed.EnvironmentScores![2].Should().Be(-0.5f);
    }

    [Fact]
    public void RoundTrip_Unknown4_PreservesData()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Unknown4);
        resource.Unknown4 = [0x11, 0x22, 0x33, 0x44, 0x55];

        var data = resource.Data.ToArray();
        var parsed = new ObjectDefinitionResource(TestKey, data);

        parsed.Unknown4.Should().NotBeNull();
        parsed.Unknown4.Should().HaveCount(5);
        parsed.Unknown4.Should().BeEquivalentTo(new byte[] { 0x11, 0x22, 0x33, 0x44, 0x55 });
    }

    [Fact]
    public void RoundTrip_TgiBlockList_PreservesSwappedInstance()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Icon);
        // Instance: 0xAABBCCDD11223344 should be stored swapped as 0x11223344AABBCCDD
        resource.Icon =
        [
            new TgiReference(0xAABBCCDD11223344, 0x12345678, 0x87654321)
        ];

        var data = resource.Data.ToArray();
        var parsed = new ObjectDefinitionResource(TestKey, data);

        parsed.Icon.Should().NotBeNull();
        parsed.Icon.Should().HaveCount(1);
        parsed.Icon![0].Instance.Should().Be(0xAABBCCDD11223344);
        parsed.Icon![0].Type.Should().Be(0x12345678);
        parsed.Icon![0].Group.Should().Be(0x87654321);
    }

    [Fact]
    public void RoundTrip_MultipleTgiBlockLists_PreservesData()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Icon);
        resource.AddProperty(ObjectDefinitionPropertyId.Model);
        resource.AddProperty(ObjectDefinitionPropertyId.Rig);

        resource.Icon = [new TgiReference(0x1111111122222222, 0x11111111, 0x11111111)];
        resource.Model = [new TgiReference(0x3333333344444444, 0x22222222, 0x22222222)];
        resource.Rig = [new TgiReference(0x5555555566666666, 0x33333333, 0x33333333)];

        var data = resource.Data.ToArray();
        var parsed = new ObjectDefinitionResource(TestKey, data);

        parsed.Icon![0].Instance.Should().Be(0x1111111122222222);
        parsed.Model![0].Instance.Should().Be(0x3333333344444444);
        parsed.Rig![0].Instance.Should().Be(0x5555555566666666);
    }

    [Fact]
    public void RoundTrip_FullResource_ByteForByte()
    {
        var original = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);

        // Add various properties
        original.AddProperty(ObjectDefinitionPropertyId.Name);
        original.AddProperty(ObjectDefinitionPropertyId.TuningId);
        original.AddProperty(ObjectDefinitionPropertyId.SimoleonPrice);
        original.AddProperty(ObjectDefinitionPropertyId.Components);
        original.AddProperty(ObjectDefinitionPropertyId.Icon);

        original.Name = "TestChair";
        original.TuningId = 0x0123456789ABCDEF;
        original.SimoleonPrice = 500;
        original.Components = [0xAAAAAAAA, 0xBBBBBBBB];
        original.Icon = [new TgiReference(0xFEDCBA9876543210, 0x12345678, 0x87654321)];

        // Serialize twice
        var data1 = original.Data.ToArray();
        var parsed = new ObjectDefinitionResource(TestKey, data1);
        var data2 = parsed.Data.ToArray();

        data2.Should().BeEquivalentTo(data1, "round-trip should produce identical bytes");
    }

    [Fact]
    public void PropertyId_Values_AreCorrect()
    {
        ((uint)ObjectDefinitionPropertyId.Name).Should().Be(0xE7F07786);
        ((uint)ObjectDefinitionPropertyId.SimoleonPrice).Should().Be(0xE4F4FAA4);
        ((uint)ObjectDefinitionPropertyId.Icon).Should().Be(0xCADED888);
        ((uint)ObjectDefinitionPropertyId.IsBaby).Should().Be(0xAEE67A1C);
    }

    [Fact]
    public void HasProperty_ReturnsFalseForMissingProperty()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Name);

        resource.HasProperty(ObjectDefinitionPropertyId.Name).Should().BeTrue();
        resource.HasProperty(ObjectDefinitionPropertyId.SimoleonPrice).Should().BeFalse();
    }

    [Fact]
    public void AddProperty_DoesNotDuplicateExisting()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Name);
        resource.AddProperty(ObjectDefinitionPropertyId.Name);
        resource.Name = "Test";

        var data = resource.Data.ToArray();
        var parsed = new ObjectDefinitionResource(TestKey, data);

        // Should only have one Name property
        parsed.Name.Should().Be("Test");
    }

    [Fact]
    public void RemoveProperty_RemovesProperty()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Name);
        resource.AddProperty(ObjectDefinitionPropertyId.SimoleonPrice);
        resource.Name = "Test";
        resource.SimoleonPrice = 100;

        resource.RemoveProperty(ObjectDefinitionPropertyId.Name);

        var data = resource.Data.ToArray();
        var parsed = new ObjectDefinitionResource(TestKey, data);

        parsed.HasProperty(ObjectDefinitionPropertyId.Name).Should().BeFalse();
        parsed.HasProperty(ObjectDefinitionPropertyId.SimoleonPrice).Should().BeTrue();
        parsed.SimoleonPrice.Should().Be(100);
    }

    [Fact]
    public void Factory_Create_ReturnsCorrectType()
    {
        var factory = new ObjectDefinitionResourceFactory();
        var resource = factory.Create(TestKey, ReadOnlyMemory<byte>.Empty);

        resource.Should().BeOfType<ObjectDefinitionResource>();
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsResourceWithDefaults()
    {
        var factory = new ObjectDefinitionResourceFactory();
        var resource = factory.CreateEmpty(TestKey) as ObjectDefinitionResource;

        resource.Should().NotBeNull();
        resource!.Version.Should().Be(1);
    }

    /// <summary>
    /// Swapped-TGI lists (Icon, Rig, Slot, Model, Footprint; legacy ObjectDefinitionResource.cs lines 298-326) store
    /// a count read from the data. A negative or oversized count must be rejected before it sizes the list.
    /// </summary>
    [Theory]
    [InlineData(-4)]
    [InlineData(0x7FFFFFFC)]
    public void Parse_SwappedTgiCountTooLarge_Throws(int countValue)
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Model);
        resource.Model = [new TgiReference(0x1111111122222222, 0x33333333, 0x44444444)];
        byte[] data = resource.Data.ToArray();
        // The instance is written with its 32-bit halves swapped, little-endian, right after the count.
        int instance = data.AsSpan().IndexOf(new byte[] { 0x11, 0x11, 0x11, 0x11, 0x22, 0x22, 0x22, 0x22 });
        instance.Should().BeGreaterThan(4);
        BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(instance - 4)).Should().Be(4, "count is stored as count * 4");
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(instance - 4), countValue);

        var act = () => new ObjectDefinitionResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*OBJD TGI count*");
    }

    /// <summary>
    /// A string stores a character count and UTF-8 bytes, not a byte count (legacy lines 328-332 assume ASCII).
    /// A base game object name holds a no-break space (C2 A0): count 42, 43 bytes. The layout below is the same.
    /// </summary>
    [Fact]
    public void Parse_NameWithNonAsciiCharacter_ReadsAllBytesAndRoundTrips()
    {
        const string name = "paperStack\u00A0_set1";
        byte[] nameBytes = Encoding.UTF8.GetBytes(name);
        nameBytes.Length.Should().Be(name.Length + 1);

        // version, table position, Name (count + bytes), Unknown1 (1 byte), table (2 entries)
        int unknown1Offset = 6 + 4 + nameBytes.Length;
        int tablePosition = unknown1Offset + 1;
        byte[] data = new byte[tablePosition + 2 + (2 * 8)];
        BinaryPrimitives.WriteUInt16LittleEndian(data, 2);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(2), (uint)tablePosition);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(6), name.Length);
        nameBytes.CopyTo(data, 10);
        data[unknown1Offset] = 7;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(tablePosition), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(tablePosition + 2), (uint)ObjectDefinitionPropertyId.Name);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(tablePosition + 6), 6);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(tablePosition + 10), (uint)ObjectDefinitionPropertyId.Unknown1);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(tablePosition + 14), (uint)unknown1Offset);

        var resource = new ObjectDefinitionResource(TestKey, data);

        resource.Name.Should().Be(name);
        resource.Unknown1.Should().Be(7);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_StringCountPastEndOfData_Throws()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Name);
        resource.Name = "abc";
        byte[] data = resource.Data.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(6), 9000);

        var act = () => new ObjectDefinitionResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*OBJD Name string*");
    }

    /// <summary>
    /// A byte inside the string that is not valid UTF-8 is not an error: it reads as U+FFFD, as in the other
    /// resources that use LegacyChars (legacy BinaryReader.ReadChars with UTF-8).
    /// </summary>
    [Fact]
    public void Parse_NameWithInvalidUtf8Byte_ReadsReplacementCharacter()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Name);
        resource.Name = "abc";
        byte[] data = resource.Data.ToArray();
        data[11] = 0xE9;

        var parsed = new ObjectDefinitionResource(TestKey, data);

        parsed.Name.Should().Be("a\uFFFDc");
    }

    /// <summary>
    /// An incomplete UTF-8 sequence in the last position of the string is an error: the reader does not take
    /// the missing byte from the next property. Here C3 ends the name and Unknown1 is A9. Together they are
    /// a valid "\u00E9", so a reader without the property bound gives "ab\u00E9" and no error.
    /// </summary>
    [Fact]
    public void Parse_NameEndsWithIncompleteUtf8Sequence_Throws()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Name);
        resource.AddProperty(ObjectDefinitionPropertyId.Unknown1);
        resource.Name = "abc";
        resource.Unknown1 = 0xA9;
        byte[] data = resource.Data.ToArray();
        data[13].Should().Be(0xA9);
        data[12] = 0xC3;

        var act = () => new ObjectDefinitionResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*OBJD Name string*");
    }

    /// <summary>
    /// A string must end inside its own property. Here the count of Name is 1 too high, so the read would
    /// take the first byte of Unknown1. The legacy reader (lines 328-332) has no such check.
    /// </summary>
    [Fact]
    public void Parse_StringCountRunsIntoNextProperty_Throws()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Name);
        resource.AddProperty(ObjectDefinitionPropertyId.Unknown1);
        resource.Name = "abc";
        byte[] data = resource.Data.ToArray();
        BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(6)).Should().Be(3);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(6), 4);

        var act = () => new ObjectDefinitionResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*OBJD Name string*");
    }

    /// <summary>
    /// Every property must end inside its own extent, not only the strings. Here the count of Components is
    /// 1 too high, so the read would take the bytes of TuningId as a second component. The legacy reader
    /// (lines 86-184) has no such check.
    /// </summary>
    [Fact]
    public void Parse_ComponentCountRunsIntoNextProperty_Throws()
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(ObjectDefinitionPropertyId.Components);
        resource.AddProperty(ObjectDefinitionPropertyId.TuningId);
        resource.Components = [0x11111111];
        resource.TuningId = 0x2222222222222222;
        byte[] data = resource.Data.ToArray();
        BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(6)).Should().Be(1);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(6), 2);

        var act = () => new ObjectDefinitionResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*OBJD component*");
    }

    /// <summary>
    /// The three string properties share one layout: a count of UTF-16 chars, then UTF-8 bytes. A character
    /// outside the BMP is 2 chars and 4 bytes.
    /// </summary>
    [Theory]
    [InlineData(ObjectDefinitionPropertyId.Name, "paper\u00A0stack", 12)]
    [InlineData(ObjectDefinitionPropertyId.Tuning, "tuning\u00E9", 8)]
    [InlineData(ObjectDefinitionPropertyId.MaterialVariant, "variant\u00A0A", 10)]
    [InlineData(ObjectDefinitionPropertyId.Name, "a\U0001F600b", 6)]
    public void Serialize_NonAsciiString_WritesCharCountAndUtf8AndRoundTrips(
        ObjectDefinitionPropertyId id, string value, int expectedByteCount)
    {
        var resource = new ObjectDefinitionResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.AddProperty(id);
        SetString(resource, id, value);

        byte[] data = resource.Data.ToArray();

        BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(6)).Should().Be(value.Length);
        data.AsSpan(10, expectedByteCount).ToArray().Should().Equal(Encoding.UTF8.GetBytes(value));
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(2)).Should().Be((uint)(10 + expectedByteCount));

        var parsed = new ObjectDefinitionResource(TestKey, data);
        GetString(parsed, id).Should().Be(value);
        parsed.Data.ToArray().Should().Equal(data);
    }

    private static void SetString(ObjectDefinitionResource resource, ObjectDefinitionPropertyId id, string value)
    {
        switch (id)
        {
            case ObjectDefinitionPropertyId.Name: resource.Name = value; break;
            case ObjectDefinitionPropertyId.Tuning: resource.Tuning = value; break;
            case ObjectDefinitionPropertyId.MaterialVariant: resource.MaterialVariant = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(id), id, "Not a string property");
        }
    }

    private static string? GetString(ObjectDefinitionResource resource, ObjectDefinitionPropertyId id) => id switch
    {
        ObjectDefinitionPropertyId.Name => resource.Name,
        ObjectDefinitionPropertyId.Tuning => resource.Tuning,
        ObjectDefinitionPropertyId.MaterialVariant => resource.MaterialVariant,
        _ => throw new ArgumentOutOfRangeException(nameof(id), id, "Not a string property"),
    };
}
