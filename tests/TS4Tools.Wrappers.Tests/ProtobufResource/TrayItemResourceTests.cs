using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.ProtobufResource;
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
        tray.Length.Should().Be(29);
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
