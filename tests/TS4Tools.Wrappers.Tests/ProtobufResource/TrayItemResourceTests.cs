using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.ProtobufResource;

/// <summary>
/// Tests for <see cref="TrayItemResource"/> (<c>TRAY</c> 0x2A8A5E22).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; the type is only named in
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 79 (0x2A8A5E22 TRAY .trayitem), and
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/FileNameConverter.cs lines 38-41 map the tray extensions.
/// - Layout verified against all 101 game resources: uint32 U1 = 0, uint32 message length = resource length - 8, then
///   a protobuf message (100 resources), or no data at all (1 resource).
/// - The literal below is the real header and the first three fields of 2A8A5E22:00000001:0275FA44B0F3D320, whose
///   Sims4Studio export shows id 0x0275FA44B0F3D320 and name "L'Amour".
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class TrayItemResourceTests
{
    private static readonly ResourceKey Key = new(TrayItemResource.TypeId, 1, 0x0275FA44B0F3D320);

    /// <summary>U1 0, length 21, then id, type and name.</summary>
    private static byte[] Tray() =>
    [
        0x00, 0x00, 0x00, 0x00, 0x15, 0x00, 0x00, 0x00,
        0x08, 0xA0, 0xA6, 0xCF, 0x87, 0xCB, 0xC8, 0xFE, 0xBA, 0x02,   // 1 id
        0x10, 0x01,                                                   // 2 type
        0x22, 0x07, 0x4C, 0x27, 0x41, 0x6D, 0x6F, 0x75, 0x72,         // 4 name "L'Amour"
    ];

    [Fact]
    public void Parse_RealHeader_IsAccepted()
    {
        var data = Tray();

        var tray = new TrayItemResource(Key, data);

        tray.IsEmpty.Should().BeFalse();
        tray.U1.Should().Be(0u);
        tray.MessageLength.Should().Be(21u);
        tray.Message.Length.Should().Be(21);
        tray.Fields.Select(f => f.Number).Should().Equal(1, 2, 4);
        tray.Id.Should().Be(0x0275FA44B0F3D320);
        tray.Name.Should().Be("L'Amour");
        tray.Type.Should().Be(ExchangeItemType.Household);
        tray.Length.Should().Be(29);
    }

    private static byte[] Wrap(params byte[][] fields)
    {
        byte[] message = [.. fields.SelectMany(f => f)];
        return [0, 0, 0, 0, (byte)message.Length, 0, 0, 0, .. message];
    }

    private static byte[] Varint(ulong value)
    {
        var bytes = new List<byte>();
        while (value >= 0x80)
        {
            bytes.Add((byte)(value | 0x80));
            value >>= 7;
        }

        bytes.Add((byte)value);
        return [.. bytes];
    }

    private static byte[] VarintField(int number, ulong value) => [.. Varint((ulong)number << 3), .. Varint(value)];

    private static byte[] TextField(int number, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return [.. Varint(((ulong)number << 3) | 2), .. Varint((ulong)bytes.Length), .. bytes];
    }

    [Fact]
    public void Parse_ScalarFieldsOfTheSchema_AreRead()
    {
        var data = Wrap(
            VarintField(2, 2), TextField(5, "A lot"), VarintField(6, 0x1122334455), TextField(7, "creator"),
            VarintField(8, 3), VarintField(9, 400), VarintField(11, 1700000000), VarintField(14, 77),
            TextField(15, "modifier"), VarintField(17, 12345), VarintField(20, 2), VarintField(21, 4));

        var tray = new TrayItemResource(Key, data);

        tray.Type.Should().Be(ExchangeItemType.Blueprint);
        tray.Description.Should().Be("A lot");
        tray.CreatorId.Should().Be(0x1122334455ul);
        tray.CreatorName.Should().Be("creator");
        tray.Favorites.Should().Be(3ul);
        tray.Downloads.Should().Be(400ul);
        tray.ItemTimestamp.Should().Be(1700000000ul);
        tray.ModifierId.Should().Be(77ul);
        tray.ModifierName.Should().Be("modifier");
        tray.VerifyCode.Should().Be(12345);
        tray.CustomImageCount.Should().Be(2u);
        tray.MannequinCount.Should().Be(4u);
        tray.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_ScalarFieldsOfTheSchema_AreNullWhenAbsent()
    {
        var tray = new TrayItemResource(Key, Wrap());

        tray.Type.Should().BeNull();
        tray.Description.Should().BeNull();
        tray.CreatorId.Should().BeNull();
        tray.CreatorName.Should().BeNull();
        tray.Favorites.Should().BeNull();
        tray.Downloads.Should().BeNull();
        tray.ItemTimestamp.Should().BeNull();
        tray.ModifierId.Should().BeNull();
        tray.ModifierName.Should().BeNull();
        tray.VerifyCode.Should().BeNull();
        tray.CustomImageCount.Should().BeNull();
        tray.MannequinCount.Should().BeNull();
    }

    [Fact]
    public void Parse_NegativeVerifyCodeAndUnnamedType_AreRead()
    {
        // verify_code is an int32 (a sign-extended 10-byte varint when negative); a type the enum does not name is kept.
        var tray = new TrayItemResource(Key, Wrap(VarintField(17, ulong.MaxValue), VarintField(2, 99)));

        tray.VerifyCode.Should().Be(-1);
        tray.Type.Should().Be((ExchangeItemType)99);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(21)]
    public void Parse_CountAbove32Bits_KeepsTheLow32Bits(int number)
    {
        // The protobuf specification reads a uint32 field from a wider varint by keeping its low 32 bits.
        var tray = new TrayItemResource(Key, Wrap(VarintField(number, 0x1_0000_0005)));

        (number == 20 ? tray.CustomImageCount : tray.MannequinCount).Should().Be(5u);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(11)]
    [InlineData(14)]
    [InlineData(17)]
    [InlineData(20)]
    [InlineData(21)]
    public void Parse_VarintFieldWithWrongWireType_IsRefused(int number)
    {
        byte[] field = [.. Varint(((ulong)number << 3) | 2), 0];

        var act = () => new TrayItemResource(Key, Wrap(field));

        act.Should().Throw<ResourceFormatException>().WithMessage($"*(field {number})*expected Varint*");
    }

    [Theory]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(15)]
    public void Parse_TextFieldWithWrongWireType_IsRefused(int number)
    {
        var act = () => new TrayItemResource(Key, Wrap(VarintField(number, 1)));

        act.Should().Throw<ResourceFormatException>().WithMessage($"*(field {number})*expected LengthDelimited*");
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        var data = Tray();

        new TrayItemResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_EmptyMessage_IsAccepted()
    {
        byte[] data = [0, 0, 0, 0, 0, 0, 0, 0];

        var tray = new TrayItemResource(Key, data);

        tray.Fields.Should().BeEmpty();
        tray.Id.Should().BeNull();
        tray.Name.Should().BeNull();
        tray.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var tray = new TrayItemResource(Key, ReadOnlyMemory<byte>.Empty);

        tray.IsEmpty.Should().BeTrue();
        tray.Fields.Should().BeEmpty();
        tray.Message.Length.Should().Be(0);
        tray.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]     // header truncated
    [InlineData(8)]     // declared length no longer matches
    [InlineData(28)]
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new TrayItemResource(Key, Tray().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(20u)]
    [InlineData(22u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_WrongLength_IsRefused(uint length)
    {
        var data = Tray();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), length);

        var act = () => new TrayItemResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(2u)]
    public void Parse_NonZeroU1_IsRefused(uint u1)
    {
        var data = Tray();
        BinaryPrimitives.WriteUInt32LittleEndian(data, u1);

        var act = () => new TrayItemResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TruncatedVarint_IsRefused()
    {
        // Message is the id tag and the first 4 bytes of its 9-byte varint.
        byte[] data = [0, 0, 0, 0, 5, 0, 0, 0, 0x08, 0xA0, 0xA6, 0xCF, 0x87];

        var act = () => new TrayItemResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_GroupWireType_IsRefused()
    {
        var data = Tray();
        data[18] = 0x13;    // field 2 tag 0x10 -> 0x13 (start group)

        var act = () => new TrayItemResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_NamedFieldWithWrongWireType_IsRefused()
    {
        byte[] data = [0, 0, 0, 0, 5, 0, 0, 0, 0x0D, 0x01, 0x00, 0x00, 0x00];   // id (field 1) as fixed32

        var act = () => new TrayItemResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*wire type*");
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        TrayItemResource.TypeId.Should().Be(0x2A8A5E22);
        registry.GetWrapperType(TrayItemResource.TypeId).Should().Be<TrayItemResourceFactory>();

        var data = Tray();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<TrayItemResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new TrayItemResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<TrayItemResource>().Which.IsEmpty.Should().BeTrue();
        resource.Data.Length.Should().Be(0);
    }
}
