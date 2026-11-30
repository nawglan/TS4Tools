using AwesomeAssertions;
using TS4Tools.Wrappers.ProtobufResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.ProtobufResource;

/// <summary>
/// Tests for <see cref="ProtobufWireReader"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no protobuf reader; the protobuf-based types it would serve (TRAY 0x2A8A5E22, HHBN 0xB3C438F0)
///   are only named in legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt lines 79 and 195.
/// - The rules come from the Protocol Buffers encoding specification: tag = (field number &lt;&lt; 3) | wire type,
///   varints of at most 10 bytes, wire types 0 (varint), 1 (fixed64), 2 (length-delimited), 5 (fixed32); 3 and 4
///   (groups) are refused, as are 6 and 7.
/// - The literal below is the start of a real TRAY message (2A8A5E22:00000001:0275FA44B0F3D320).
/// </summary>
public class ProtobufWireReaderTests
{
    /// <summary>id (field 1), type (field 2), name (field 4) of a real tray item.</summary>
    private static readonly byte[] TrayStart =
    [
        0x08, 0xA0, 0xA6, 0xCF, 0x87, 0xCB, 0xC8, 0xFE, 0xBA, 0x02,   // 1: varint 0x0275FA44B0F3D320
        0x10, 0x01,                                                   // 2: varint 1
        0x22, 0x07, 0x4C, 0x27, 0x41, 0x6D, 0x6F, 0x75, 0x72,         // 4: "L'Amour"
    ];

    [Fact]
    public void ReadFields_RealMessage_ListsFieldsInOrder()
    {
        var fields = ProtobufWireReader.ReadFields(TrayStart);

        fields.Should().HaveCount(3);
        fields[0].Should().Be(new ProtobufField(1, ProtobufWireType.Varint, 0x0275FA44B0F3D320, 1, 9));
        fields[1].Should().Be(new ProtobufField(2, ProtobufWireType.Varint, 1, 11, 1));
        fields[2].Should().Be(new ProtobufField(4, ProtobufWireType.LengthDelimited, 0, 14, 7));
        Encoding.UTF8.GetString(fields[2].Slice(TrayStart)).Should().Be("L'Amour");
    }

    [Fact]
    public void ReadFields_FixedTypes_ReadLittleEndian()
    {
        byte[] data =
        [
            0x09, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08,   // 1: fixed64
            0x15, 0x00, 0x00, 0x80, 0x3F,                           // 2: fixed32 (1.0f)
        ];

        var fields = ProtobufWireReader.ReadFields(data);

        fields[0].Should().Be(new ProtobufField(1, ProtobufWireType.Fixed64, 0x0807060504030201, 1, 8));
        fields[1].Should().Be(new ProtobufField(2, ProtobufWireType.Fixed32, 0x3F800000, 10, 4));
        BitConverter.Int32BitsToSingle((int)fields[1].Value).Should().Be(1.0f);
    }

    [Fact]
    public void ReadFields_EmptyMessage_IsAccepted()
    {
        ProtobufWireReader.ReadFields([]).Should().BeEmpty();
    }

    [Fact]
    public void ReadFields_MaxVarintAndFieldNumber_AreAccepted()
    {
        // Field 536870911 (tag 0xFFFFFFF8 as varint), value ulong.MaxValue (10 bytes ending in 0x01).
        byte[] data =
        [
            0xF8, 0xFF, 0xFF, 0xFF, 0x0F,
            0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x01,
        ];

        var field = ProtobufWireReader.ReadFields(data).Single();

        field.Number.Should().Be(ProtobufWireReader.MaxFieldNumber);
        field.Value.Should().Be(ulong.MaxValue);
    }

    [Theory]
    [InlineData(new byte[] { 0x08 })]                                     // varint value missing
    [InlineData(new byte[] { 0x08, 0x80 })]                               // varint value truncated
    [InlineData(new byte[] { 0x80 })]                                     // tag truncated
    [InlineData(new byte[] { 0x09, 0x01, 0x02, 0x03 })]                   // fixed64 truncated
    [InlineData(new byte[] { 0x15, 0x01, 0x02 })]                         // fixed32 truncated
    [InlineData(new byte[] { 0x22, 0x07, 0x4C, 0x27 })]                   // length-delimited runs past the end
    [InlineData(new byte[] { 0x22 })]                                     // length missing
    [InlineData(new byte[] { 0x22, 0xFF, 0xFF, 0xFF, 0xFF, 0x0F })]       // length far past the end
    public void ReadFields_Truncated_IsRefused(byte[] data)
    {
        var act = () => ProtobufWireReader.ReadFields(data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(new byte[] { 0x0B, 0x0C })]      // field 1, wire type 3 (start group) and its end group
    [InlineData(new byte[] { 0x0C })]            // field 1, wire type 4 (end group)
    public void ReadFields_GroupWireType_IsRefused(byte[] data)
    {
        var act = () => ProtobufWireReader.ReadFields(data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*group*");
    }

    [Theory]
    [InlineData(new byte[] { 0x0E, 0x00 })]      // wire type 6
    [InlineData(new byte[] { 0x0F, 0x00 })]      // wire type 7
    public void ReadFields_ReservedWireType_IsRefused(byte[] data)
    {
        var act = () => ProtobufWireReader.ReadFields(data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(new byte[] { 0x00, 0x00 })]                      // field 0, varint
    [InlineData(new byte[] { 0x02, 0x00 })]                      // field 0, length-delimited
    [InlineData(new byte[] { 0x80, 0x80, 0x80, 0x80, 0x10 })]    // tag above 32 bits
    public void ReadFields_InvalidFieldNumber_IsRefused(byte[] data)
    {
        var act = () => ProtobufWireReader.ReadFields(data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(new byte[] { 0x08, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x80, 0x01 })]  // 11 bytes
    [InlineData(new byte[] { 0x08, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x02 })]        // overflows 64 bits
    public void ReadFields_OverlongVarint_IsRefused(byte[] data)
    {
        var act = () => ProtobufWireReader.ReadFields(data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void ReadVarint_AdvancesOffset()
    {
        int offset = 1;

        ProtobufWireReader.ReadVarint(TrayStart, ref offset).Should().Be(0x0275FA44B0F3D320);

        offset.Should().Be(10);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(22)]
    public void ReadVarint_OffsetOutsideData_IsRefused(int start)
    {
        var act = () =>
        {
            int offset = start;
            return ProtobufWireReader.ReadVarint(TrayStart, ref offset);
        };

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void ReadFields_FieldCountAtTheLimit_IsAccepted_AndOneMore_IsRefused()
    {
        // Each field is the 2 bytes 08 00 (field 1, varint 0). The limit keeps a large message of tiny fields from
        // costing 12 times its size in memory.
        var data = new byte[(ProtobufWireReader.MaxFieldCount + 1) * 2];
        for (int i = 0; i < data.Length; i += 2)
            data[i] = 0x08;

        ProtobufWireReader.ReadFields(data.AsSpan(0, ProtobufWireReader.MaxFieldCount * 2))
            .Should().HaveCount(ProtobufWireReader.MaxFieldCount);

        var act = () => ProtobufWireReader.ReadFields(data);
        act.Should().Throw<ResourceFormatException>().WithMessage("*top-level fields*");
    }

    [Fact]
    public void FindLast_ReturnsLastOccurrenceOrNull()
    {
        byte[] data = [0x08, 0x01, 0x10, 0x05, 0x08, 0x02];
        var fields = ProtobufWireReader.ReadFields(data);

        ProtobufWireReader.FindLast(fields, 1)!.Value.Value.Should().Be(2);
        ProtobufWireReader.FindLast(fields, 3).Should().BeNull();
    }
}
