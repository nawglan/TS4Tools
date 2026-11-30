using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests for <see cref="ClipCompanionResource"/> (0x06AC244F).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper and does not name the type (it is not in Extensions.txt).
/// - Layout verified against all 4,205 game resources (versions 4, 5 and 6): uint32 version, uint32 recordCount,
///   recordCount * (uint32 kind, uint32 unknown1, uint32 unknown2, payload of a fixed length per kind), uint32 setCount,
///   setCount * (uint64 schemaInstance, and when it is not 0: uint32 pointCount, pointCount * (uint32, float, float)).
/// - The literals below are real resources (named in each comment). The sync point set of 2C68A2109419B0DF refers to
///   the sync point schema 2D277213:00000000:2640942F73C87153, whose single target is 0xF0010B13 with timecode 0.5.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class ClipCompanionResourceTests
{
    private static readonly ResourceKey Key = new(ClipCompanionResource.TypeId, 0, 0x434142521A77BD00);

    /// <summary>06AC244F:00000000:434142521A77BD00 (Delta/EP07), version 6, 144 bytes: kinds 4, 4, 0x2D48E903, 1, 1.</summary>
    private static byte[] FiveRecords() => Convert.FromHexString(
        "060000000500000004000000000000000000000068000000A831BA925C8FA2BF040000000000000000000000680000005CCB00CE0E2DC23F" +
        "03E9482D000000000000000025000000010000000100000000000000000000000C000000751F9F25000000000000000000000000010000000F" +
        "000000000000000B0000003233B3A500000000000000000000000000000000");

    private const int RecordCountOffset = 4;
    private const int FirstKindOffset = 8;
    private const int SetCountOffset = 140;

    /// <summary>06AC244F:00000000:0599623C4B13EC9D (Delta/EP10), version 6, 212 bytes, 9 records of 4 kinds.</summary>
    private static byte[] NineRecords() => Convert.FromHexString(
        "060000000900000001000000000000000000000004000000805DB0CA0000000000000000000000009D7B80070000000000000000656C8999" +
        "9D7B800700000000000000004D90A37A9D7B8007000000000000000062DFB13CD164D8F60100000000000000D282587B33630C870000D164" +
        "D8F60100000000000000D282587BCD7858040000D164D8F601000000000000001172821E8E7A22E80000D164D8F60100000000000000974C" +
        "8E9AB46EB3F40000020000001600000000000000070000001B42D7ED07000000000000000000000000000000");

    /// <summary>06AC244F:00000000:2C68A2109419B0DF (Delta/EP06), version 6, 36 bytes: no record, one sync point set.</summary>
    private static byte[] OneSyncPointSet() =>
        Convert.FromHexString("0600000000000000010000005371C8732F94402601000000130B01F08988883E0000003F");

    /// <summary>06AC244F:00000000:19F086F375D890A3 (EP19), version 6, 68 bytes: a set whose schema id is 0.</summary>
    private static byte[] ZeroSchemaInstance() => Convert.FromHexString(
        "0600000002000000040000000000000000000000420000005CCB00CE0000A04104000000000000000000000042000000A831BA9200000000" +
        "010000000000000000000000");

    /// <summary>06AC244F:00000000:175C43B6121506F8 (GP09 full build), version 4, 28 bytes: one 0x986E1E25 record.</summary>
    private static byte[] Version4Record() =>
        Convert.FromHexString("0400000001000000251E6E980000000000000000F100000000000000");

    /// <summary>The same resource in Delta/GP09, version 6, 36 bytes: the 0x986E1E25 payload is 12 bytes.</summary>
    private static byte[] Version6Record() =>
        Convert.FromHexString("0600000001000000251E6E980000000000000000F1000000000000000000000000000000");

    [Fact]
    public void Parse_FiveRecords_ReadsKindsHeadersAndPayloads()
    {
        var data = FiveRecords();
        data.Should().HaveCount(144);

        var resource = new ClipCompanionResource(Key, data);

        resource.IsEmpty.Should().BeFalse();
        resource.Version.Should().Be(6u);
        resource.Records.Select(r => r.Kind).Should().Equal(4u, 4u, 0x2D48E903u, 1u, 1u);
        resource.Records[0].Unknown1.Should().Be(0u);
        resource.Records[0].Payload.ToArray().Should().Equal(Convert.FromHexString("68000000A831BA925C8FA2BF"));
        resource.Records[2].Payload.ToArray().Should().Equal(Convert.FromHexString("2500000001000000"));
        resource.Records[4].Unknown1.Should().Be(0x0Fu);
        resource.Records[4].Unknown2.Should().Be(0u);
        resource.Records[4].Payload.Length.Should().Be(20);
        resource.SyncPointSets.Should().BeEmpty();
    }

    [Fact]
    public void Parse_NineRecords_ReadsTheTenByteAndFourByteKinds()
    {
        var resource = new ClipCompanionResource(Key, NineRecords());

        resource.Records.Should().HaveCount(9);
        resource.Records.Select(r => r.Kind).Should().Equal(
            1u, 0x07807B9Du, 0x07807B9Du, 0x07807B9Du, 0xF6D864D1u, 0xF6D864D1u, 0xF6D864D1u, 0xF6D864D1u, 2u);
        resource.Records[1].Payload.ToArray().Should().Equal(Convert.FromHexString("656C8999"));
        resource.Records[4].Unknown1.Should().Be(1u);
        resource.Records[4].Payload.ToArray().Should().Equal(Convert.FromHexString("D282587B33630C870000"));
        resource.Records[8].Unknown1.Should().Be(0x16u);
        resource.SyncPointSets.Should().BeEmpty();
    }

    [Fact]
    public void Record_Equality_ComparesThePayloadByContent()
    {
        var a = new ClipCompanionRecord(3, 1, 2, new byte[] { 1, 2, 3, 4 });
        var sameBytes = new ClipCompanionRecord(3, 1, 2, new byte[] { 1, 2, 3, 4 });
        var otherBytes = new ClipCompanionRecord(3, 1, 2, new byte[] { 1, 2, 3, 5 });
        var otherKind = new ClipCompanionRecord(4, 1, 2, new byte[] { 1, 2, 3, 4 });

        a.Should().Be(sameBytes);
        (a == sameBytes).Should().BeTrue();
        a.GetHashCode().Should().Be(sameBytes.GetHashCode());
        a.Should().NotBe(otherBytes);
        a.Should().NotBe(otherKind);
    }

    [Fact]
    public void Records_OfTwoParsesOfTheSameData_AreEqual()
    {
        var first = new ClipCompanionResource(Key, FiveRecords());
        var second = new ClipCompanionResource(Key, FiveRecords());

        first.Records.Should().Equal(second.Records);
    }

    [Fact]
    public void PayloadSizes_AreNotMutable()
    {
        var sizes = (IDictionary<uint, int>)ClipCompanionResource.PayloadSizes;

        sizes.Invoking(d => d[1] = 99).Should().Throw<NotSupportedException>();
        sizes.Invoking(d => d.Add(0xDEADBEEF, 1)).Should().Throw<NotSupportedException>();
        ClipCompanionResource.PayloadSizes[1].Should().Be(20);
    }

    [Fact]
    public void Parse_SyncPointSet_ReadsSchemaInstanceAndPoints()
    {
        var resource = new ClipCompanionResource(Key, OneSyncPointSet());

        resource.Records.Should().BeEmpty();
        resource.SyncPointSets.Should().HaveCount(1);
        resource.SyncPointSets[0].SchemaInstance.Should().Be(0x2640942F73C87153UL);
        resource.SyncPointSets[0].Points.Should().Equal(
            new SyncPoint(0xF0010B13, BitConverter.UInt32BitsToSingle(0x3E888889), 0.5f));
    }

    [Fact]
    public void Parse_ZeroSchemaInstance_HasNoPointList()
    {
        var resource = new ClipCompanionResource(Key, ZeroSchemaInstance());

        resource.Records.Should().HaveCount(2);
        resource.Records[0].Payload.ToArray().Should().Equal(Convert.FromHexString("420000005CCB00CE0000A041"));
        resource.SyncPointSets.Should().ContainSingle();
        resource.SyncPointSets[0].SchemaInstance.Should().Be(0UL);
        resource.SyncPointSets[0].Points.Should().BeEmpty();
    }

    [Fact]
    public void Parse_VersionDependentKind_HasFourBytesInVersion4AndTwelveLater()
    {
        var v4 = new ClipCompanionResource(Key, Version4Record());
        var v6 = new ClipCompanionResource(Key, Version6Record());

        v4.Records.Should().ContainSingle().Which.Kind.Should().Be(ClipCompanionResource.VersionDependentKind);
        v4.Records[0].Payload.ToArray().Should().Equal(Convert.FromHexString("F1000000"));
        v6.Records[0].Payload.ToArray().Should().Equal(Convert.FromHexString("F10000000000000000000000"));
        ClipCompanionResource.GetPayloadSize(ClipCompanionResource.VersionDependentKind, 4).Should().Be(4);
        ClipCompanionResource.GetPayloadSize(ClipCompanionResource.VersionDependentKind, 5).Should().Be(12);
        ClipCompanionResource.GetPayloadSize(0x12345678, 6).Should().BeNull();
    }

    [Fact]
    public void Parse_VersionDependentKind_WrongVersionForLength_IsRefused()
    {
        // The version 6 bytes read as version 4 leave 8 bytes over; the version 4 bytes read as version 6 run short.
        var v6AsV4 = Version6Record();
        BinaryPrimitives.WriteUInt32LittleEndian(v6AsV4, 4);
        var v4AsV6 = Version4Record();
        BinaryPrimitives.WriteUInt32LittleEndian(v4AsV6, 6);

        ((Action)(() => _ = new ClipCompanionResource(Key, v6AsV4))).Should().Throw<ResourceFormatException>();
        ((Action)(() => _ = new ClipCompanionResource(Key, v4AsV6))).Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Record_ToString_ShowsKindAndPayloadInHex()
    {
        var resource = new ClipCompanionResource(Key, FiveRecords());

        resource.Records[2].ToString().Should().Be("0x2D48E903: 0, 0, payload 2500000001000000");
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        foreach (var data in new[] { FiveRecords(), NineRecords(), OneSyncPointSet(), ZeroSchemaInstance(), Version4Record() })
            new ClipCompanionResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var resource = new ClipCompanionResource(Key, ReadOnlyMemory<byte>.Empty);

        resource.IsEmpty.Should().BeTrue();
        resource.Version.Should().Be(0u);
        resource.Records.Should().BeEmpty();
        resource.SyncPointSets.Should().BeEmpty();
        resource.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(3u)]
    [InlineData(7u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = FiveRecords();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new ClipCompanionResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Parse_UnknownKind_IsRefused()
    {
        var data = FiveRecords();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(FirstKindOffset), 5);

        var act = () => new ClipCompanionResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*kind 0x00000005*");
    }

    [Theory]
    [InlineData(3)]
    [InlineData(7)]      // record count truncated
    [InlineData(19)]     // record header truncated
    [InlineData(25)]     // payload truncated
    [InlineData(140)]    // no set count
    [InlineData(143)]
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new ClipCompanionResource(Key, FiveRecords().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(20)]     // schema id truncated
    [InlineData(23)]     // point count truncated
    [InlineData(35)]     // point truncated
    public void Parse_TruncatedSyncPointSet_IsRefused(int length)
    {
        var act = () => new ClipCompanionResource(Key, OneSyncPointSet().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TrailingBytes_IsRefused()
    {
        byte[] data = [.. FiveRecords(), 0];

        var act = () => new ClipCompanionResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(RecordCountOffset, 6u)]
    [InlineData(RecordCountOffset, 0x15555556u)]   // count * 12 overflows 32 bits
    [InlineData(RecordCountOffset, 0xFFFFFFFFu)]
    [InlineData(SetCountOffset, 1u)]
    [InlineData(SetCountOffset, 0xFFFFFFFFu)]
    public void Parse_CountLargerThanData_IsRefused(int offset, uint count)
    {
        var data = FiveRecords();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), count);

        var act = () => new ClipCompanionResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(2u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_PointCountLargerThanData_IsRefused(uint count)
    {
        var data = OneSyncPointSet();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20), count);

        var act = () => new ClipCompanionResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        ClipCompanionResource.TypeId.Should().Be(0x06AC244F);
        registry.GetWrapperType(ClipCompanionResource.TypeId).Should().Be<ClipCompanionResourceFactory>();

        var data = FiveRecords();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<ClipCompanionResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new ClipCompanionResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<ClipCompanionResource>().Which.IsEmpty.Should().BeTrue();
    }
}
