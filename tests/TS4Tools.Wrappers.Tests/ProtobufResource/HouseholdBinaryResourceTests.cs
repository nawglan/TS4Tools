using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.ProtobufResource;

/// <summary>
/// Tests for <see cref="HouseholdBinaryResource"/> (<c>HHBN</c> 0xB3C438F0).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; the type is only named in
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 195 (0xB3C438F0 HHBN .householdbinary).
/// - Layout verified against all 372 game resources, three header versions:
///   v0 (36): uint32 0, uint32 length, message;
///   v1 (122): uint32 1, uint32 length, message, one 0 byte;
///   v2 (214): uint32 2, 8 zero bytes, uint32 length, message, one 0 byte.
/// - The message below is a shortened copy of B3C438F0:00000000:0275FA44B0F3D320 (family_account with accountid,
///   familyid, familyname "L'Amour" and money 20000, then lastplayed_idx, lastplayed_simid 0x09E2000AC1600042,
///   lastplayed_simtime and homezone_id 0), with the values of its Sims4Studio export.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class HouseholdBinaryResourceTests
{
    private static readonly ResourceKey Key = new(HouseholdBinaryResource.TypeId, 0, 0x0275FA44B0F3D320);

    /// <summary>The 50-byte protobuf message.</summary>
    private static readonly byte[] Message =
    [
        0x0A, 0x1D,                                                   // 1 family_account (29 bytes)
        0x08, 0x98, 0xBB, 0xC8, 0xEC, 0x2D,                           //   1 accountid
        0x10, 0xA0, 0xA6, 0xCF, 0x87, 0xCB, 0xC8, 0xFE, 0xBA, 0x02,   //   2 familyid
        0x1A, 0x07, 0x4C, 0x27, 0x41, 0x6D, 0x6F, 0x75, 0x72,         //   3 familyname "L'Amour"
        0x20, 0xA0, 0x9C, 0x01,                                       //   4 money 20000
        0x10, 0x00,                                                   // 2 lastplayed_idx
        0x18, 0xC2, 0x80, 0x80, 0x8B, 0xAC, 0x81, 0x80, 0xF1, 0x09,   // 3 lastplayed_simid
        0x25, 0x00, 0x00, 0x00, 0x00,                                 // 4 lastplayed_simtime (float)
        0x28, 0x00,                                                   // 5 homezone_id
    ];

    private static byte[] Build(uint version)
    {
        byte[] header = version switch
        {
            0 => [0x00, 0x00, 0x00, 0x00, 0x32, 0x00, 0x00, 0x00],
            1 => [0x01, 0x00, 0x00, 0x00, 0x32, 0x00, 0x00, 0x00],
            _ => [0x02, 0x00, 0x00, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, 0x32, 0x00, 0x00, 0x00],
        };
        byte[] trailer = version == 0 ? [] : [0x00];
        return [.. header, .. Message, .. trailer];
    }

    private static byte[] Wrap(params byte[][] fields)
    {
        byte[] message = [.. fields.SelectMany(f => f)];
        return [0, 0, 0, 0, (byte)message.Length, 0, 0, 0, .. message];
    }

    [Fact]
    public void Parse_RealMessage_ReadsTheSchemaScalars()
    {
        var hh = new HouseholdBinaryResource(Key, Build(0));

        hh.AccountId.Should().Be(0x2dd921d98ul);
        hh.LastPlayedIdx.Should().Be(0ul);
        hh.LastPlayedSimTime.Should().Be(0f);
        hh.Dirty.Should().BeNull();
        hh.ResponseCode.Should().BeNull();
        hh.FamilyZoneId.Should().BeNull();
    }

    [Fact]
    public void Parse_SchemaScalars_AreRead()
    {
        var data = Wrap(
            [0x0A, 0x08, 0x08, 0x2A, 0x28, 0x01, 0x38, 0x07, 0x40, 0x09],   // 1 family_account: accountid 42, dirty, responsecode 7, familyzoneid 9
            [0x10, 0x03],                                                     // 2 lastplayed_idx 3
            [0x25, 0x00, 0x00, 0xC0, 0x3F]);                                  // 4 lastplayed_simtime 1.5

        var hh = new HouseholdBinaryResource(Key, data);

        hh.AccountId.Should().Be(42ul);
        hh.Dirty.Should().BeTrue();
        hh.ResponseCode.Should().Be(7u);
        hh.FamilyZoneId.Should().Be(9ul);
        hh.LastPlayedIdx.Should().Be(3ul);
        hh.LastPlayedSimTime.Should().Be(1.5f);
        hh.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_ResponseCodeAbove32Bits_KeepsTheLow32Bits()
    {
        // family_account { responsecode = 2^32 + 5 }: a uint32 keeps the low 32 bits, as the protobuf specification says.
        byte[] account = [0x0A, 0x06, 0x38, 0x85, 0x80, 0x80, 0x80, 0x10];

        new HouseholdBinaryResource(Key, Wrap(account)).ResponseCode.Should().Be(5u);
    }

    [Fact]
    public void Parse_SimTimeWithWrongWireType_IsRefused()
    {
        var act = () => new HouseholdBinaryResource(Key, Wrap([0x20, 0x01]));

        act.Should().Throw<ResourceFormatException>().WithMessage("*lastplayed_simtime*Fixed32*");
    }

    [Fact]
    public void Parse_LastPlayedIdxWithWrongWireType_IsRefused()
    {
        var act = () => new HouseholdBinaryResource(Key, Wrap([0x15, 0, 0, 0, 0]));

        act.Should().Throw<ResourceFormatException>().WithMessage("*(field 2)*expected Varint*");
    }

    [Theory]
    [InlineData(0u, 58)]
    [InlineData(1u, 59)]
    [InlineData(2u, 67)]
    public void Parse_EachVersion_IsAccepted(uint version, int length)
    {
        var data = Build(version);

        var hh = new HouseholdBinaryResource(Key, data);

        hh.IsEmpty.Should().BeFalse();
        hh.Length.Should().Be(length);
        hh.Version.Should().Be(version);
        hh.MessageLength.Should().Be(50u);
        hh.Message.ToArray().Should().Equal(Message);
        hh.Fields.Select(f => f.Number).Should().Equal(1, 2, 3, 4, 5);
        hh.Fields[3].WireType.Should().Be(ProtobufWireType.Fixed32);
        hh.FamilyId.Should().Be(0x0275FA44B0F3D320);
        hh.FamilyName.Should().Be("L'Amour");
        hh.Money.Should().Be(20000ul);
        hh.LastPlayedSimId.Should().Be(0x09E2000AC1600042);
        hh.HomeZoneId.Should().Be(0ul);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(2u)]
    public void RoundTrip_IsByteIdentical(uint version)
    {
        var data = Build(version);

        new HouseholdBinaryResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_EmptyMessage_IsAccepted()
    {
        byte[] data = [0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x00];

        var hh = new HouseholdBinaryResource(Key, data);

        hh.Fields.Should().BeEmpty();
        hh.FamilyName.Should().BeNull();
        hh.FamilyId.Should().BeNull();
        hh.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var hh = new HouseholdBinaryResource(Key, ReadOnlyMemory<byte>.Empty);

        hh.IsEmpty.Should().BeTrue();
        hh.Fields.Should().BeEmpty();
        hh.Message.Length.Should().Be(0);
        hh.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(3u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_UnknownVersion_IsRefused(uint version)
    {
        var data = Build(2);
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new HouseholdBinaryResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*version*");
    }

    [Theory]
    [InlineData(0u, 49u)]
    [InlineData(0u, 51u)]
    [InlineData(1u, 51u)]       // the trailing byte is not part of the message
    [InlineData(1u, 0xFFFFFFFFu)]
    [InlineData(2u, 51u)]
    [InlineData(2u, 0u)]
    public void Parse_WrongLength_IsRefused(uint version, uint length)
    {
        var data = Build(version);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(version == 2 ? 12 : 4), length);

        var act = () => new HouseholdBinaryResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0u, 7)]
    [InlineData(1u, 58)]        // trailing byte missing
    [InlineData(2u, 15)]        // header truncated
    [InlineData(2u, 66)]
    public void Parse_Truncated_IsRefused(uint version, int length)
    {
        var act = () => new HouseholdBinaryResource(Key, Build(version).AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_Version0WithTrailingByte_IsRefused()
    {
        byte[] data = [.. Build(0), 0x00];

        var act = () => new HouseholdBinaryResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(2u)]
    public void Parse_NonZeroTrailingByte_IsRefused(uint version)
    {
        var data = Build(version);
        data[^1] = 0x01;

        var act = () => new HouseholdBinaryResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(4)]
    [InlineData(11)]
    public void Parse_Version2NonZeroReservedBytes_IsRefused(int index)
    {
        var data = Build(2);
        data[index] = 0x01;

        var act = () => new HouseholdBinaryResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TruncatedVarint_IsRefused()
    {
        // v0 message: lastplayed_simid tag and the first 3 bytes of its varint.
        byte[] data = [0, 0, 0, 0, 4, 0, 0, 0, 0x18, 0xC2, 0x80, 0x80];

        var act = () => new HouseholdBinaryResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_GroupWireType_IsRefused()
    {
        var data = Build(0);
        data[8 + 50 - 2] = 0x2B;    // homezone_id tag 0x28 -> 0x2B (field 5, start group)

        var act = () => new HouseholdBinaryResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*group*");
    }

    [Fact]
    public void Parse_MalformedFamilyAccount_IsRefused()
    {
        var data = Build(0);
        data[8 + 2] = 0x0B;         // first family_account field tag 0x08 -> 0x0B (start group)

        var act = () => new HouseholdBinaryResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        HouseholdBinaryResource.TypeId.Should().Be(0xB3C438F0);
        registry.GetWrapperType(HouseholdBinaryResource.TypeId).Should().Be<HouseholdBinaryResourceFactory>();

        var data = Build(2);
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<HouseholdBinaryResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new HouseholdBinaryResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<HouseholdBinaryResource>().Which.IsEmpty.Should().BeTrue();
        resource.Data.Length.Should().Be(0);
    }
}
